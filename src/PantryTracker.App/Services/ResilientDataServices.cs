using PantryTracker.Core.Authentication;
using PantryTracker.Core.Common;
using PantryTracker.Core.Inventory;
using PantryTracker.Core.Shopping;
using PantryTracker.Core.Synchronization;

namespace PantryTracker.App.Services;

public sealed class ResilientInventoryQueryService(IInventoryQueryService remote, IOfflineDataStore store, IOfflineSyncService queue, AppState state) : IInventoryQueryService
{
    public async Task<InventorySnapshot> GetInventoryAsync(Guid householdId, bool forceRefresh = false, CancellationToken cancellationToken = default)
    {
        NetworkUnavailableException? networkFailure = null;
        if (state.IsOnline)
        {
            try
            {
                var current = await remote.GetInventoryAsync(householdId, forceRefresh, cancellationToken);
                var existing = await store.GetSnapshotAsync(householdId, cancellationToken);
                await store.SaveSnapshotAsync(new(householdId, current, existing?.Shopping ?? new([], []), DateTimeOffset.UtcNow, existing?.Barcodes), cancellationToken);
                return ApplyQueued(current, await queue.GetOperationsAsync(cancellationToken), householdId);
            }
            catch (NetworkUnavailableException exception) { networkFailure = exception; }
        }
        var cached = await store.GetSnapshotAsync(householdId, cancellationToken)
            ?? throw new NetworkUnavailableException("Offline snapshot pro tuto domácnost zatím není uložený.", networkFailure);
        return ApplyQueued(cached.Inventory, await queue.GetOperationsAsync(cancellationToken), householdId) with { SynchronizedAt = cached.SavedAt };
    }

    public Task<ProductDetail?> GetProductDetailAsync(Guid householdId, Guid productId, CancellationToken cancellationToken = default) => state.IsOnline ? remote.GetProductDetailAsync(householdId, productId, cancellationToken) : Task.FromResult<ProductDetail?>(null);
    public void Invalidate(Guid householdId, Guid? productId = null) => remote.Invalidate(householdId, productId);

    private static InventorySnapshot ApplyQueued(InventorySnapshot snapshot, IReadOnlyList<OfflineInventoryOperation> operations, Guid householdId)
    {
        var pending = operations.Where(item => item.HouseholdId == householdId && item.Status is OfflineOperationStatus.Pending or OfflineOperationStatus.Failed).ToArray();
        if (pending.Length == 0) return snapshot;
        var products = snapshot.Products.Select(product =>
        {
            var changes = pending.Where(item => item.ProductId == product.Id).ToArray();
            if (changes.Length == 0) return product;
            var locations = product.Locations.Select(location => location with { Quantity = Math.Max(0, location.Quantity + changes.Where(item => item.LocationId == location.LocationId).Sum(item => item.Delta)) }).ToArray();
            return product with { Locations = locations, TotalQuantity = locations.Sum(item => item.Quantity) };
        }).ToArray();
        return snapshot with { Products = products };
    }
}

public sealed class ResilientShoppingListService(IShoppingListService remote, IOfflineDataStore store, AppState state) : IShoppingListService
{
    public async Task<ShoppingListSnapshot> GetAsync(Guid householdId, CancellationToken cancellationToken = default)
    {
        NetworkUnavailableException? networkFailure = null;
        if (state.IsOnline)
        {
            try
            {
                var shopping = await remote.GetAsync(householdId, cancellationToken);
                var existing = await store.GetSnapshotAsync(householdId, cancellationToken);
                if (existing is not null) await store.SaveSnapshotAsync(existing with { Shopping = shopping, SavedAt = DateTimeOffset.UtcNow }, cancellationToken);
                return shopping;
            }
            catch (NetworkUnavailableException exception) { networkFailure = exception; }
        }
        var cached = await store.GetSnapshotAsync(householdId, cancellationToken);
        if (cached is not null) return cached.Shopping;
        throw new NetworkUnavailableException("Offline nákupní seznam pro tuto domácnost zatím není uložený.", networkFailure);
    }
    public Task<ShoppingListItem> AddAsync(AddShoppingItem item, CancellationToken cancellationToken = default) => state.IsOnline ? remote.AddAsync(item, cancellationToken) : Task.FromException<ShoppingListItem>(OfflineError());
    public Task SetCompletedAsync(Guid householdId, Guid itemId, bool completed, CancellationToken cancellationToken = default) => state.IsOnline ? remote.SetCompletedAsync(householdId, itemId, completed, cancellationToken) : Task.FromException(OfflineError());
    public Task DeleteAsync(Guid householdId, Guid itemId, CancellationToken cancellationToken = default) => state.IsOnline ? remote.DeleteAsync(householdId, itemId, cancellationToken) : Task.FromException(OfflineError());
    public Task CompleteForProductAsync(Guid householdId, Guid productId, CancellationToken cancellationToken = default) => state.IsOnline ? remote.CompleteForProductAsync(householdId, productId, cancellationToken) : Task.FromException(OfflineError());
    private static OfflineOperationNotAllowedException OfflineError() => new("Nákupní seznam lze offline prohlížet, změny vyžadují připojení.");
}

public sealed class ResilientInventoryCommandService(IInventoryCommandService remote, IOfflineSyncService offline, IHouseholdRealtimeService realtime, AppState state) : IInventoryCommandService
{
    public async Task<InventoryChangeResult> ApplyAsync(InventoryChange change, CancellationToken cancellationToken = default)
    {
        if (!state.IsOnline) return await offline.EnqueueAsync(change, cancellationToken);
        InventoryChangeResult result;
        try
        {
            result = await remote.ApplyAsync(change, cancellationToken);
        }
        catch (NetworkUnavailableException) when (state.IsOnline)
        {
            // apply_inventory_change is idempotent by ClientOperationId. A response can be
            // lost after PostgreSQL commits the transaction, so retry it once to confirm it.
            result = await remote.ApplyAsync(change, cancellationToken);
        }
        realtime.SuppressLocalOperation(change.ClientOperationId);
        return result;
    }
}

public sealed class OfflineSyncService(IOfflineDataStore store, IInventoryCommandService remote, IInventoryQueryService remoteQuery, IAuthenticationService authentication, AppState appState, ToastService toasts) : IOfflineSyncService, IDisposable
{
    private readonly SemaphoreSlim syncLock = new(1, 1);
    public OfflineQueueState State { get; private set; } = new(0, 0, false);
    public event EventHandler<OfflineQueueState>? StateChanged;

    public async Task<IReadOnlyList<OfflineInventoryOperation>> GetOperationsAsync(CancellationToken cancellationToken = default)
    {
        var items = await store.GetOperationsAsync(cancellationToken); UpdateState(items, State.IsSynchronizing); return items;
    }

    public async Task<InventoryChangeResult> EnqueueAsync(InventoryChange change, CancellationToken cancellationToken = default)
    {
        var snapshot = await store.GetSnapshotAsync(change.HouseholdId, cancellationToken) ?? throw new OfflineOperationNotAllowedException("Bez uloženého snapshotu nelze zásobu offline změnit.");
        var existing = await store.GetOperationsAsync(cancellationToken);
        var expected = OfflineInventoryRules.ExpectedLocationQuantity(snapshot.Inventory, change, existing);
        var operation = new OfflineInventoryOperation(change.ClientOperationId, change.HouseholdId, change.ProductId, change.LocationId, change.Delta, change.Reason, change.BarcodeId, DateTimeOffset.UtcNow);
        await store.SaveOperationAsync(operation, cancellationToken);
        UpdateState([.. existing.Where(item => item.ClientOperationId != operation.ClientOperationId), operation], false);
        appState.RequestInventoryRefresh(change.ProductId);
        return new(Guid.Empty, expected, false, true);
    }

    public async Task SynchronizeAsync(CancellationToken cancellationToken = default)
    {
        if (!appState.IsOnline || !await syncLock.WaitAsync(0, cancellationToken)) return;
        try
        {
            var items = await store.GetOperationsAsync(cancellationToken);
            UpdateState(items, true);
            var session = await authentication.RefreshSessionAsync(cancellationToken);
            if (!session.Succeeded) { toasts.Error("Přihlášení vypršelo. Přihlaste se znovu, aby se čekající změny odeslaly."); return; }
            var affected = new HashSet<(Guid Household, Guid Product)>();
            foreach (var item in items.Where(item => item.Status == OfflineOperationStatus.Pending).OrderBy(item => item.CreatedAt))
            {
                try
                {
                    await remote.ApplyAsync(item.ToInventoryChange(), cancellationToken);
                    await store.DeleteOperationAsync(item.ClientOperationId, cancellationToken);
                    affected.Add((item.HouseholdId, item.ProductId));
                }
                catch (NetworkUnavailableException exception) { _ = exception; break; }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception exception)
                {
                    var message = exception is InsufficientStockException ? "Po synchronizaci není dostatek zásoby." : "Změnu server odmítl. Zkontrolujte ji a zkuste znovu.";
                    await store.SaveOperationAsync(item with { Status = OfflineOperationStatus.Failed, Error = message }, cancellationToken);
                }
            }
            foreach (var item in affected) { remoteQuery.Invalidate(item.Household, item.Product); appState.RequestInventoryRefresh(item.Product); }
            if (affected.Count > 0) toasts.Success("Offline změny byly synchronizovány.");
        }
        finally { var remaining = await store.GetOperationsAsync(CancellationToken.None); UpdateState(remaining, false); syncLock.Release(); }
    }

    public async Task RetryAsync(Guid clientOperationId, CancellationToken cancellationToken = default)
    {
        var operation = (await store.GetOperationsAsync(cancellationToken)).FirstOrDefault(item => item.ClientOperationId == clientOperationId) ?? throw new InvalidOperationException("Offline operace už neexistuje.");
        await store.SaveOperationAsync(operation with { Status = OfflineOperationStatus.Pending, Error = null }, cancellationToken); await SynchronizeAsync(cancellationToken);
    }
    public async Task DiscardAsync(Guid clientOperationId, CancellationToken cancellationToken = default) { await store.DeleteOperationAsync(clientOperationId, cancellationToken); UpdateState(await store.GetOperationsAsync(cancellationToken), false); appState.RequestInventoryRefresh(Guid.Empty); }
    private void UpdateState(IReadOnlyList<OfflineInventoryOperation> items, bool syncing) { State = new(items.Count(item => item.Status == OfflineOperationStatus.Pending), items.Count(item => item.Status == OfflineOperationStatus.Failed), syncing); StateChanged?.Invoke(this, State); }
    public void Dispose() => syncLock.Dispose();
}
