using PantryTracker.Core.Barcodes;
using PantryTracker.Core.Common;
using PantryTracker.Core.Inventory;
using PantryTracker.Core.Shopping;

namespace PantryTracker.Core.Synchronization;

public enum OfflineOperationStatus { Pending, Failed, Synced }

public sealed record OfflineHouseholdSnapshot(Guid HouseholdId, InventorySnapshot Inventory, ShoppingListSnapshot Shopping, DateTimeOffset SavedAt, IReadOnlyList<BarcodeLookupResult>? Barcodes = null);

public sealed record OfflineInventoryOperation(
    Guid ClientOperationId,
    Guid HouseholdId,
    Guid ProductId,
    Guid LocationId,
    decimal Delta,
    string Reason,
    Guid? BarcodeId,
    DateTimeOffset CreatedAt,
    OfflineOperationStatus Status = OfflineOperationStatus.Pending,
    string? Error = null)
{
    public InventoryChange ToInventoryChange() => new(HouseholdId, ProductId, LocationId, Delta, Reason, ClientOperationId, BarcodeId);
}

public interface IOfflineDataStore
{
    Task<OfflineHouseholdSnapshot?> GetSnapshotAsync(Guid householdId, CancellationToken cancellationToken = default);
    Task SaveSnapshotAsync(OfflineHouseholdSnapshot snapshot, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OfflineInventoryOperation>> GetOperationsAsync(CancellationToken cancellationToken = default);
    Task SaveOperationAsync(OfflineInventoryOperation operation, CancellationToken cancellationToken = default);
    Task DeleteOperationAsync(Guid clientOperationId, CancellationToken cancellationToken = default);
}

public sealed record OfflineQueueState(int Pending, int Failed, bool IsSynchronizing);

public interface IOfflineSyncService
{
    OfflineQueueState State { get; }
    event EventHandler<OfflineQueueState>? StateChanged;
    Task<IReadOnlyList<OfflineInventoryOperation>> GetOperationsAsync(CancellationToken cancellationToken = default);
    Task<InventoryChangeResult> EnqueueAsync(InventoryChange change, CancellationToken cancellationToken = default);
    Task SynchronizeAsync(CancellationToken cancellationToken = default);
    Task RetryAsync(Guid clientOperationId, CancellationToken cancellationToken = default);
    Task DiscardAsync(Guid clientOperationId, CancellationToken cancellationToken = default);
}

public sealed class OfflineOperationNotAllowedException(string message) : InvalidOperationException(message);

public static class OfflineInventoryRules
{
    public static decimal ExpectedLocationQuantity(InventorySnapshot snapshot, InventoryChange change, IEnumerable<OfflineInventoryOperation> existing)
    {
        var product = snapshot.Products.FirstOrDefault(item => item.Id == change.ProductId)
            ?? throw new OfflineOperationNotAllowedException("Produkt není v posledním offline snapshotu.");
        var current = product.QuantityAt(change.LocationId);
        var queued = existing.Where(item => item.HouseholdId == change.HouseholdId && item.ProductId == change.ProductId && item.LocationId == change.LocationId && item.Status != OfflineOperationStatus.Synced).Sum(item => item.Delta);
        var expected = current + queued + change.Delta;
        if (expected < 0) throw new InsufficientStockException("Podle posledních uložených dat není pro offline odebrání dostatek zásoby.");
        return expected;
    }
}
