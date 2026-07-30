using PantryTracker.Core.Synchronization;
using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;
using Supabase.Realtime.Interfaces;
using Supabase.Realtime.PostgresChanges;

namespace PantryTracker.Supabase.Synchronization;

public sealed class SupabaseHouseholdRealtimeTransport(global::Supabase.Client client) : IHouseholdRealtimeTransport
{
    public async Task<IHouseholdRealtimeSubscription> SubscribeAsync(Guid householdId, Action<HouseholdRealtimeChange> onChange, Action<RealtimeStatus> onStatus, CancellationToken cancellationToken = default)
    {
        var channel = client.Realtime.Channel($"household:{householdId:D}:{Guid.NewGuid():N}");
        var filter = $"household_id=eq.{householdId:D}";
        Register(channel, "inventory_balances", filter, (_, response) =>
        {
            var row = GetModel<BalanceRealtimeRow>(response);
            onChange(new(row.HouseholdId, RealtimeEntity.InventoryBalance, row.ProductId));
        });
        Register(channel, "inventory_transactions", filter, (_, response) =>
        {
            var row = GetModel<TransactionRealtimeRow>(response);
            onChange(new(row.HouseholdId, RealtimeEntity.InventoryTransaction, row.ProductId, row.ClientOperationId));
        });
        Register(channel, "shopping_list_items", filter, (_, response) =>
        {
            var row = GetModel<ShoppingRealtimeRow>(response);
            onChange(new(row.HouseholdId, RealtimeEntity.ShoppingList, row.ProductId));
        });
        channel.AddStateChangedHandler((_, state) => onStatus(new(MapState(state))));
        channel.AddErrorHandler((_, _) => onStatus(new(RealtimeConnectionState.Unavailable)));
        await channel.Subscribe().WaitAsync(cancellationToken);
        return new Subscription(channel);
    }

    private static void Register(global::Supabase.Realtime.RealtimeChannel channel, string table, string filter, IRealtimeChannel.PostgresChangesHandler handler)
    {
        channel.Register(new PostgresChangesOptions("public", table, PostgresChangesOptions.ListenType.All, filter));
        channel.AddPostgresChangeHandler(PostgresChangesOptions.ListenType.All, handler);
    }

    private static T GetModel<T>(PostgresChangesResponse response) where T : HouseholdRealtimeRow, new()
    {
        var model = response.Model<T>();
        if (model is not null && model.HouseholdId != Guid.Empty) return model;
        return response.OldModel<T>() ?? new T();
    }

    private static RealtimeConnectionState MapState(global::Supabase.Realtime.Constants.ChannelState state) => state.ToString() switch
    {
        "Joined" => RealtimeConnectionState.Connected,
        "Joining" => RealtimeConnectionState.Connecting,
        "Errored" => RealtimeConnectionState.Unavailable,
        "Leaving" or "Closed" => RealtimeConnectionState.Disconnected,
        _ => RealtimeConnectionState.Reconnecting
    };

    private sealed class Subscription(IRealtimeChannel channel) : IHouseholdRealtimeSubscription
    {
        public ValueTask DisposeAsync() { channel.ClearPostgresChangeHandlers(); channel.ClearStateChangedHandlers(); channel.ClearErrorHandlers(); channel.Unsubscribe(); return ValueTask.CompletedTask; }
    }

    private abstract class HouseholdRealtimeRow : BaseModel { [Column("household_id")] public Guid HouseholdId { get; set; } }
    [Table("inventory_balances")]
    private sealed class BalanceRealtimeRow : HouseholdRealtimeRow { [Column("product_id")] public Guid ProductId { get; set; } }
    [Table("inventory_transactions")]
    private sealed class TransactionRealtimeRow : HouseholdRealtimeRow { [Column("product_id")] public Guid ProductId { get; set; } [Column("client_operation_id")] public Guid ClientOperationId { get; set; } }
    [Table("shopping_list_items")]
    private sealed class ShoppingRealtimeRow : HouseholdRealtimeRow { [Column("product_id")] public Guid? ProductId { get; set; } }
}
