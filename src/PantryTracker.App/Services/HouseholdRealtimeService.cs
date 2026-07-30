using PantryTracker.Core.Inventory;
using PantryTracker.Core.Synchronization;

namespace PantryTracker.App.Services;

public sealed class HouseholdRealtimeService(IHouseholdRealtimeTransport transport, IInventoryQueryService inventory, AppState appState) : IHouseholdRealtimeService
{
    private readonly object sync = new();
    private readonly Dictionary<Guid, DateTimeOffset> suppressedOperations = [];
    private readonly Dictionary<Guid, HouseholdRealtimeChange> pendingProducts = [];
    private CancellationTokenSource lifetime = new();
    private IHouseholdRealtimeSubscription? subscription;
    private Guid? activeHouseholdId;
    private bool shoppingPending;
    private bool debounceScheduled;
    private bool disposed;
    private int reconnectAttempt;

    public RealtimeStatus Status { get; private set; } = new(RealtimeConnectionState.Disconnected);
    public event EventHandler<RealtimeStatus>? StatusChanged;
    public event EventHandler<HouseholdRealtimeChange>? Changed;

    public async Task SelectHouseholdAsync(Guid? householdId, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        lifetime.Cancel();
        lifetime.Dispose();
        lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (subscription is not null) { await subscription.DisposeAsync(); subscription = null; }
        lock (sync) { pendingProducts.Clear(); shoppingPending = false; debounceScheduled = false; suppressedOperations.Clear(); }
        activeHouseholdId = householdId;
        reconnectAttempt = 0;
        if (householdId is null) { SetStatus(new(RealtimeConnectionState.Disconnected)); return; }
        await SubscribeOnceAsync(lifetime.Token);
    }

    public void SuppressLocalOperation(Guid clientOperationId)
    {
        lock (sync)
        {
            suppressedOperations[clientOperationId] = DateTimeOffset.UtcNow.AddSeconds(15);
            foreach (var expired in suppressedOperations.Where(item => item.Value <= DateTimeOffset.UtcNow).Select(item => item.Key).ToArray()) suppressedOperations.Remove(expired);
        }
    }

    private async Task SubscribeOnceAsync(CancellationToken cancellationToken)
    {
        if (activeHouseholdId is not Guid id || cancellationToken.IsCancellationRequested) return;
        SetStatus(new(reconnectAttempt == 0 ? RealtimeConnectionState.Connecting : RealtimeConnectionState.Reconnecting, reconnectAttempt));
        try
        {
            subscription = await transport.SubscribeAsync(id, HandleChange, HandleTransportStatus, cancellationToken);
            reconnectAttempt = 0;
            SetStatus(new(RealtimeConnectionState.Connected));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception)
        {
            SetStatus(new(RealtimeConnectionState.Unavailable, reconnectAttempt));
            ScheduleReconnect();
        }
    }

    private void HandleTransportStatus(RealtimeStatus status)
    {
        if (disposed || lifetime.IsCancellationRequested) return;
        SetStatus(status);
        if (status.State is RealtimeConnectionState.Disconnected or RealtimeConnectionState.Unavailable) ScheduleReconnect();
    }

    private void ScheduleReconnect()
    {
        if (disposed || activeHouseholdId is null || lifetime.IsCancellationRequested) return;
        reconnectAttempt++;
        var delay = TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, Math.Min(reconnectAttempt - 1, 5))));
        _ = ReconnectAfterDelayAsync(delay, lifetime.Token);
    }

    private async Task ReconnectAfterDelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, cancellationToken);
            if (subscription is not null) { await subscription.DisposeAsync(); subscription = null; }
            await SubscribeOnceAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    private void HandleChange(HouseholdRealtimeChange change)
    {
        if (disposed || change.HouseholdId != activeHouseholdId) return;
        lock (sync)
        {
            if (change.ClientOperationId is Guid operationId && suppressedOperations.TryGetValue(operationId, out var until) && until > DateTimeOffset.UtcNow) return;
            if (change.Entity == RealtimeEntity.ShoppingList) shoppingPending = true;
            else if (change.ProductId is Guid productId) pendingProducts[productId] = change;
            else pendingProducts[Guid.Empty] = change;
            if (debounceScheduled) return;
            debounceScheduled = true;
        }
        _ = FlushAfterDebounceAsync(lifetime.Token);
    }

    private async Task FlushAfterDebounceAsync(CancellationToken cancellationToken)
    {
        try { await Task.Delay(250, cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
        HouseholdRealtimeChange[] productChanges;
        bool refreshShopping;
        lock (sync)
        {
            productChanges = pendingProducts.Values.ToArray(); pendingProducts.Clear();
            refreshShopping = shoppingPending; shoppingPending = false; debounceScheduled = false;
        }
        if (activeHouseholdId is not Guid id) return;
        foreach (var change in productChanges)
        {
            var affectedProduct = change.ProductId is Guid productId && productId != Guid.Empty ? productId : (Guid?)null;
            inventory.Invalidate(id, affectedProduct);
            appState.RequestInventoryRefresh(change.ProductId ?? Guid.Empty);
            Changed?.Invoke(this, change);
        }
        if (refreshShopping)
        {
            appState.RequestShoppingRefresh();
            Changed?.Invoke(this, new HouseholdRealtimeChange(id, RealtimeEntity.ShoppingList));
        }
    }

    private void SetStatus(RealtimeStatus status) { Status = status; StatusChanged?.Invoke(this, status); }

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true; lifetime.Cancel();
        if (subscription is not null) await subscription.DisposeAsync();
        lifetime.Dispose();
    }
}
