namespace PantryTracker.Core.Synchronization;

public enum RealtimeEntity { InventoryBalance, InventoryTransaction, ShoppingList }
public enum RealtimeConnectionState { Disconnected, Connecting, Connected, Reconnecting, Unavailable }

public sealed record HouseholdRealtimeChange(Guid HouseholdId, RealtimeEntity Entity, Guid? ProductId = null, Guid? ClientOperationId = null);
public sealed record RealtimeStatus(RealtimeConnectionState State, int ReconnectAttempt = 0);

public interface IHouseholdRealtimeSubscription : IAsyncDisposable { }

public interface IHouseholdRealtimeTransport
{
    Task<IHouseholdRealtimeSubscription> SubscribeAsync(
        Guid householdId,
        Action<HouseholdRealtimeChange> onChange,
        Action<RealtimeStatus> onStatus,
        CancellationToken cancellationToken = default);
}

public interface IHouseholdRealtimeService : IAsyncDisposable
{
    RealtimeStatus Status { get; }
    event EventHandler<RealtimeStatus>? StatusChanged;
    event EventHandler<HouseholdRealtimeChange>? Changed;
    Task SelectHouseholdAsync(Guid? householdId, CancellationToken cancellationToken = default);
    void SuppressLocalOperation(Guid clientOperationId);
}
