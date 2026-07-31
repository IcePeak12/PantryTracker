using PantryTracker.App.Services;
using PantryTracker.Core.Authentication;
using PantryTracker.Core.Catalog;
using PantryTracker.Core.Common;
using PantryTracker.Core.Households;
using PantryTracker.Core.Inventory;
using PantryTracker.Core.Shopping;
using PantryTracker.Core.Synchronization;

namespace PantryTracker.Tests;

public sealed class RealtimeSynchronizationTests
{
    [Fact]
    public async Task SelectHousehold_SubscribesAndSwitchDisposesPreviousSubscription()
    {
        var transport = new FakeRealtimeTransport();
        var query = new FakeInventoryQuery();
        await using var service = new HouseholdRealtimeService(transport, query, new AppState());
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        await service.SelectHouseholdAsync(first);
        var firstSubscription = transport.Subscriptions.Single();
        await service.SelectHouseholdAsync(second);

        Assert.Equal([first, second], transport.Households);
        Assert.True(firstSubscription.IsDisposed);
        Assert.Equal(RealtimeConnectionState.Connected, service.Status.State);
    }

    [Fact]
    public async Task Changes_AreDebouncedTargetedAndForeignOrLocalChangesAreIgnored()
    {
        var transport = new FakeRealtimeTransport();
        var query = new FakeInventoryQuery();
        var state = new AppState();
        var inventoryEvents = new List<Guid>();
        state.InventoryRefreshRequested += (_, id) => inventoryEvents.Add(id);
        await using var service = new HouseholdRealtimeService(transport, query, state);
        var household = Guid.NewGuid();
        var product = Guid.NewGuid();
        var localOperation = Guid.NewGuid();
        await service.SelectHouseholdAsync(household);

        transport.Emit(new(household, RealtimeEntity.InventoryBalance, product));
        transport.Emit(new(household, RealtimeEntity.InventoryTransaction, product));
        transport.Emit(new(Guid.NewGuid(), RealtimeEntity.InventoryBalance, Guid.NewGuid()));
        service.SuppressLocalOperation(localOperation);
        transport.Emit(new(household, RealtimeEntity.InventoryTransaction, Guid.NewGuid(), localOperation));
        await Task.Delay(400);

        Assert.Equal([(household, (Guid?)product)], query.Invalidations);
        Assert.Equal([product], inventoryEvents);
    }

    [Fact]
    public async Task Disconnection_ReconnectsWithBackoff()
    {
        var transport = new FakeRealtimeTransport();
        await using var service = new HouseholdRealtimeService(transport, new FakeInventoryQuery(), new AppState());
        await service.SelectHouseholdAsync(Guid.NewGuid());

        transport.Report(new(RealtimeConnectionState.Disconnected));
        await Task.Delay(1_300);

        Assert.Equal(2, transport.Households.Count);
        Assert.True(transport.Subscriptions[0].IsDisposed);
        Assert.Equal(RealtimeConnectionState.Connected, service.Status.State);
    }

    [Fact]
    public async Task LogoutAndDispose_Unsubscribe()
    {
        var transport = new FakeRealtimeTransport();
        var service = new HouseholdRealtimeService(transport, new FakeInventoryQuery(), new AppState());
        await service.SelectHouseholdAsync(Guid.NewGuid());
        var subscription = transport.Subscriptions.Single();

        await service.SelectHouseholdAsync(null);
        Assert.True(subscription.IsDisposed);
        Assert.Equal(RealtimeConnectionState.Disconnected, service.Status.State);

        await service.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => service.SelectHouseholdAsync(Guid.NewGuid()));
    }
}

public sealed class OfflineSynchronizationTests
{
    [Fact]
    public async Task OnlineInventoryChange_RetriesUnconfirmedIdempotentOperationOnce()
    {
        var state = new AppState();
        state.SetOnline(true);
        var remote = new RecordingInventoryCommand();
        var result = new InventoryChangeResult(Guid.NewGuid(), 3, true);
        var attempts = 0;
        remote.Handler = _ => ++attempts == 1
            ? Task.FromException<InventoryChangeResult>(new NetworkUnavailableException("timeout"))
            : Task.FromResult(result);
        var realtime = new FakeHouseholdRealtimeService();
        var service = new ResilientInventoryCommandService(remote, OfflineFixture.Create(0).Service, realtime, state);
        var change = new InventoryChange(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, "test", Guid.NewGuid());

        var applied = await service.ApplyAsync(change);

        Assert.Equal(result, applied);
        Assert.Equal([change.ClientOperationId, change.ClientOperationId], remote.Applied.Select(item => item.ClientOperationId));
        Assert.Equal(change.ClientOperationId, realtime.SuppressedOperationId);
    }

    [Fact]
    public async Task Queue_AddAndRemovePreserveOperationIdsAndExpectedQuantity()
    {
        var fixture = OfflineFixture.Create(10);
        var add = fixture.Change(3);
        var remove = fixture.Change(-4);

        var added = await fixture.Service.EnqueueAsync(add);
        var removed = await fixture.Service.EnqueueAsync(remove);
        var queued = await fixture.Store.GetOperationsAsync();

        Assert.Equal(13, added.NewQuantity);
        Assert.Equal(9, removed.NewQuantity);
        Assert.All(new[] { added, removed }, result => Assert.True(result.IsQueued));
        Assert.Equal([add.ClientOperationId, remove.ClientOperationId], queued.Select(item => item.ClientOperationId));
    }

    [Fact]
    public async Task Queue_RejectsRemoveBeyondLocalExpectedStock()
    {
        var fixture = OfflineFixture.Create(2);
        await Assert.ThrowsAsync<InsufficientStockException>(() => fixture.Service.EnqueueAsync(fixture.Change(-3)));
        Assert.Empty(await fixture.Store.GetOperationsAsync());
    }

    [Fact]
    public async Task Synchronize_TreatsIdempotentResponseAsSuccessAndReloadSeesPendingQueue()
    {
        var fixture = OfflineFixture.Create(10);
        var change = fixture.Change(1);
        await fixture.Service.EnqueueAsync(change);
        using var reloaded = fixture.NewService();
        Assert.Equal(change.ClientOperationId, (await reloaded.GetOperationsAsync()).Single().ClientOperationId);
        fixture.State.SetOnline(true);
        fixture.Command.Handler = item => Task.FromResult(new InventoryChangeResult(Guid.NewGuid(), 11, true));

        await reloaded.SynchronizeAsync();

        Assert.Empty(await fixture.Store.GetOperationsAsync());
        Assert.Equal(change.ClientOperationId, fixture.Command.Applied.Single().ClientOperationId);
    }

    [Fact]
    public async Task ExpiredSession_LeavesPendingOperation()
    {
        var fixture = OfflineFixture.Create(10);
        await fixture.Service.EnqueueAsync(fixture.Change(1));
        fixture.State.SetOnline(true);
        fixture.Authentication.RefreshResult = AuthenticationResult.Failure("expired");

        await fixture.Service.SynchronizeAsync();

        Assert.Equal(OfflineOperationStatus.Pending, (await fixture.Store.GetOperationsAsync()).Single().Status);
        Assert.Empty(fixture.Command.Applied);
    }

    [Fact]
    public async Task DomainConflict_IsFailedWithoutBlockingNextOperation_AndCanBeRetriedOrDiscarded()
    {
        var fixture = OfflineFixture.Create(10);
        var failed = fixture.Change(-2);
        var successful = fixture.Change(1);
        await fixture.Service.EnqueueAsync(failed);
        await fixture.Service.EnqueueAsync(successful);
        fixture.State.SetOnline(true);
        fixture.Command.Handler = item => item.ClientOperationId == failed.ClientOperationId
            ? Task.FromException<InventoryChangeResult>(new InsufficientStockException("insufficient_stock"))
            : Task.FromResult(new InventoryChangeResult(Guid.NewGuid(), 11, false));

        await fixture.Service.SynchronizeAsync();

        var remaining = Assert.Single(await fixture.Store.GetOperationsAsync());
        Assert.Equal(OfflineOperationStatus.Failed, remaining.Status);
        Assert.Contains("dostatek", remaining.Error, StringComparison.Ordinal);
        Assert.Equal(2, fixture.Command.Applied.Count);

        fixture.Command.Handler = _ => Task.FromResult(new InventoryChangeResult(Guid.NewGuid(), 8, false));
        await fixture.Service.RetryAsync(failed.ClientOperationId);
        Assert.Empty(await fixture.Store.GetOperationsAsync());

        var discard = fixture.Change(1);
        await fixture.Store.SaveOperationAsync(new(discard.ClientOperationId, discard.HouseholdId, discard.ProductId, discard.LocationId, discard.Delta, discard.Reason, null, DateTimeOffset.UtcNow, OfflineOperationStatus.Failed));
        await fixture.Service.DiscardAsync(discard.ClientOperationId);
        Assert.Empty(await fixture.Store.GetOperationsAsync());
    }

    [Fact]
    public async Task OfflineAdministration_IsExplicitlyRejected()
    {
        var state = new AppState();
        state.SetOnline(false);
        var service = new OnlineOnlyCatalogAdministrationService(new FakeCatalogAdministration(), state);

        await Assert.ThrowsAsync<OfflineOperationNotAllowedException>(() => service.SaveProductAsync(new(Guid.NewGuid(), Guid.NewGuid(), "Rýže", null, StockUnit.Kg, 1, null, true)));
    }

    [Fact]
    public async Task OfflineShoppingMutation_IsNotSilentlyAccepted()
    {
        var state = new AppState();
        state.SetOnline(false);
        var service = new ResilientShoppingListService(new FakeShoppingListService(), new MemoryOfflineStore(), state);

        await Assert.ThrowsAsync<OfflineOperationNotAllowedException>(() => service.CompleteForProductAsync(Guid.NewGuid(), Guid.NewGuid()));
    }
}

internal sealed class FakeRealtimeTransport : IHouseholdRealtimeTransport
{
    private Action<HouseholdRealtimeChange>? onChange;
    private Action<RealtimeStatus>? onStatus;
    public List<Guid> Households { get; } = [];
    public List<FakeRealtimeSubscription> Subscriptions { get; } = [];
    public Task<IHouseholdRealtimeSubscription> SubscribeAsync(Guid householdId, Action<HouseholdRealtimeChange> change, Action<RealtimeStatus> status, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Households.Add(householdId); onChange = change; onStatus = status;
        var subscription = new FakeRealtimeSubscription(); Subscriptions.Add(subscription);
        return Task.FromResult<IHouseholdRealtimeSubscription>(subscription);
    }
    public void Emit(HouseholdRealtimeChange change) => onChange?.Invoke(change);
    public void Report(RealtimeStatus status) => onStatus?.Invoke(status);
}

internal sealed class FakeRealtimeSubscription : IHouseholdRealtimeSubscription
{
    public bool IsDisposed { get; private set; }
    public ValueTask DisposeAsync() { IsDisposed = true; return ValueTask.CompletedTask; }
}

internal sealed class FakeHouseholdRealtimeService : IHouseholdRealtimeService
{
    public RealtimeStatus Status => new(RealtimeConnectionState.Connected);
    public Guid? SuppressedOperationId { get; private set; }
    public event EventHandler<RealtimeStatus>? StatusChanged { add { } remove { } }
    public event EventHandler<HouseholdRealtimeChange>? Changed { add { } remove { } }
    public Task SelectHouseholdAsync(Guid? householdId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public void SuppressLocalOperation(Guid clientOperationId) => SuppressedOperationId = clientOperationId;
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

internal sealed class FakeInventoryQuery : IInventoryQueryService
{
    public List<(Guid Household, Guid? Product)> Invalidations { get; } = [];
    public Task<InventorySnapshot> GetInventoryAsync(Guid householdId, bool forceRefresh = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<ProductDetail?> GetProductDetailAsync(Guid householdId, Guid productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public void Invalidate(Guid householdId, Guid? productId = null) => Invalidations.Add((householdId, productId));
}

internal sealed class MemoryOfflineStore : IOfflineDataStore
{
    private readonly Dictionary<Guid, OfflineHouseholdSnapshot> snapshots = [];
    private readonly Dictionary<Guid, OfflineInventoryOperation> operations = [];
    public Task<OfflineHouseholdSnapshot?> GetSnapshotAsync(Guid householdId, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); return Task.FromResult(snapshots.GetValueOrDefault(householdId)); }
    public Task SaveSnapshotAsync(OfflineHouseholdSnapshot snapshot, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); snapshots[snapshot.HouseholdId] = snapshot; return Task.CompletedTask; }
    public Task<IReadOnlyList<OfflineInventoryOperation>> GetOperationsAsync(CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); return Task.FromResult<IReadOnlyList<OfflineInventoryOperation>>(operations.Values.OrderBy(item => item.CreatedAt).ToArray()); }
    public Task SaveOperationAsync(OfflineInventoryOperation operation, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); operations[operation.ClientOperationId] = operation; return Task.CompletedTask; }
    public Task DeleteOperationAsync(Guid clientOperationId, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); operations.Remove(clientOperationId); return Task.CompletedTask; }
}

internal sealed class RecordingInventoryCommand : IInventoryCommandService
{
    public List<InventoryChange> Applied { get; } = [];
    public Func<InventoryChange, Task<InventoryChangeResult>> Handler { get; set; } = _ => Task.FromResult(new InventoryChangeResult(Guid.NewGuid(), 0, false));
    public Task<InventoryChangeResult> ApplyAsync(InventoryChange change, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); Applied.Add(change); return Handler(change); }
}

internal sealed class ConfigurableAuthenticationService : IAuthenticationService
{
    public AuthenticationResult RefreshResult { get; set; } = AuthenticationResult.Success(new(Guid.NewGuid(), "test@example.cz", "Test"));
    public ApplicationUser? CurrentUser => RefreshResult.User;
    public bool IsAuthenticated => CurrentUser is not null;
    public bool IsRestoring => false;
    public event EventHandler? SessionChanged { add { } remove { } }
    public Task<AuthenticationResult> RegisterAsync(string email, string password, CancellationToken cancellationToken = default) => Task.FromResult(RefreshResult);
    public Task<AuthenticationResult> SignInAsync(string email, string password, CancellationToken cancellationToken = default) => Task.FromResult(RefreshResult);
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<AuthenticationResult> RestoreSessionAsync(CancellationToken cancellationToken = default) => Task.FromResult(RefreshResult);
    public Task<AuthenticationResult> RefreshSessionAsync(CancellationToken cancellationToken = default) => Task.FromResult(RefreshResult);
    public Task<AuthenticationResult> CompleteCallbackAsync(string accessToken, string refreshToken, CancellationToken cancellationToken = default) => Task.FromResult(RefreshResult);
    public Task<AuthenticationResult> RequestPasswordResetAsync(string email, Uri redirectTo, CancellationToken cancellationToken = default) => Task.FromResult(AuthenticationResult.Success(null));
}

internal sealed class OfflineFixture
{
    private OfflineFixture(decimal quantity)
    {
        var location = new StorageLocation(LocationId, HouseholdId, "Spíž", null, null, 0, true);
        var product = new InventoryProduct(ProductId, "Rýže", null, null, null, StockUnit.Kg, 1, quantity, [new(LocationId, "Spíž", quantity)], LocationId, null);
        Store.SaveSnapshotAsync(new(HouseholdId, new([product], [location], DateTimeOffset.UtcNow), new([], []), DateTimeOffset.UtcNow)).GetAwaiter().GetResult();
        State.SetOnline(false);
        Service = NewService();
    }
    public Guid HouseholdId { get; } = Guid.NewGuid();
    public Guid ProductId { get; } = Guid.NewGuid();
    public Guid LocationId { get; } = Guid.NewGuid();
    public MemoryOfflineStore Store { get; } = new();
    public RecordingInventoryCommand Command { get; } = new();
    public FakeInventoryQuery Query { get; } = new();
    public ConfigurableAuthenticationService Authentication { get; } = new();
    public AppState State { get; } = new();
    public OfflineSyncService Service { get; }
    public static OfflineFixture Create(decimal quantity) => new(quantity);
    public InventoryChange Change(decimal delta) => new(HouseholdId, ProductId, LocationId, delta, "test", Guid.NewGuid());
    public OfflineSyncService NewService() => new(Store, Command, Query, Authentication, State, new ToastService());
}

internal sealed class FakeCatalogAdministration : ICatalogAdministrationService
{
    public Task<CatalogSnapshot> GetAsync(Guid householdId, CancellationToken cancellationToken = default) => Task.FromResult(new CatalogSnapshot([], [], []));
    public Task SaveProductAsync(ProductEdit edit, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SaveBarcodeAsync(PantryTracker.Core.Catalog.BarcodeEdit edit, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SaveCategoryAsync(CategoryEdit edit, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SaveLocationAsync(LocationEdit edit, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

internal sealed class FakeShoppingListService : IShoppingListService
{
    public Task<ShoppingListSnapshot> GetAsync(Guid householdId, CancellationToken cancellationToken = default) => Task.FromResult(new ShoppingListSnapshot([], []));
    public Task<ShoppingListItem> AddAsync(AddShoppingItem item, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task SetCompletedAsync(Guid householdId, Guid itemId, bool completed, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task DeleteAsync(Guid householdId, Guid itemId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task CompleteForProductAsync(Guid householdId, Guid productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
