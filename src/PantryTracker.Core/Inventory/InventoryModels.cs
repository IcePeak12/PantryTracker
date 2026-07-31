namespace PantryTracker.Core.Inventory;

public enum StockUnit { Piece, Kg, G, L, Ml }
public enum StockStatus { InStock, LowStock, OutOfStock }
public enum InventoryFilter { All, LowStock, OutOfStock }
public enum AdjustmentMode { Add, Remove }

public sealed record LocationQuantity(Guid LocationId, string LocationName, decimal Quantity);

public sealed record InventoryProduct(
    Guid Id,
    string Name,
    string? Category,
    string? CategoryIcon,
    string? CategoryColor,
    StockUnit Unit,
    decimal MinimumQuantity,
    decimal TotalQuantity,
    IReadOnlyList<LocationQuantity> Locations,
    Guid? DefaultLocationId,
    string? ThumbnailUrl,
    bool IsActive = true)
{
    public StockStatus Status => InventoryRules.GetStatus(TotalQuantity, MinimumQuantity);
    public decimal QuantityAt(Guid? locationId) => locationId is null
        ? TotalQuantity
        : Locations.FirstOrDefault(location => location.LocationId == locationId)?.Quantity ?? 0;
}

public sealed record InventorySummary(int ActiveProducts, int LowStock, int OutOfStock);

public sealed record InventorySnapshot(
    IReadOnlyList<InventoryProduct> Products,
    IReadOnlyList<Households.StorageLocation> Locations,
    DateTimeOffset SynchronizedAt);

public sealed record InventoryTransaction(
    Guid Id,
    decimal Delta,
    decimal ResultingQuantity,
    string Reason,
    DateTimeOffset CreatedAt,
    string LocationName);

public sealed record ProductDetail(InventoryProduct Product, IReadOnlyList<InventoryTransaction> RecentTransactions);

public sealed record BarcodeReference(Guid Id, string Code, decimal PackageQuantity);

public sealed record InventoryChange(
    Guid HouseholdId,
    Guid ProductId,
    Guid LocationId,
    decimal Delta,
    string Reason,
    Guid ClientOperationId,
    Guid? BarcodeId = null);

public sealed record InventoryChangeResult(Guid TransactionId, decimal NewQuantity, bool WasAlreadyApplied, bool IsQueued = false);

public interface IInventoryQueryService
{
    Task<InventorySnapshot> GetInventoryAsync(Guid householdId, bool forceRefresh = false, CancellationToken cancellationToken = default);
    Task<ProductDetail?> GetProductDetailAsync(Guid householdId, Guid productId, CancellationToken cancellationToken = default);
    void Invalidate(Guid householdId, Guid? productId = null);
}

public interface IInventoryCommandService
{
    Task<InventoryChangeResult> ApplyAsync(InventoryChange change, CancellationToken cancellationToken = default);
}
