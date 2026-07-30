using PantryTracker.Core.Barcodes;
using PantryTracker.Core.Households;
using PantryTracker.Core.Inventory;

namespace PantryTracker.Core.Catalog;

public sealed record CatalogCategory(Guid Id, string Name, string? Icon, int SortOrder, bool IsActive);
public sealed record CatalogLocation(Guid Id, string Name, string? Icon, int SortOrder, bool IsActive, decimal TotalQuantity);
public sealed record CatalogBarcode(Guid Id, string Code, BarcodeFormat Format, string? Brand, string? Label, decimal PackageQuantity, bool IsActive, bool HasTransactions);
public sealed record CatalogProduct(Guid Id, string Name, Guid? CategoryId, StockUnit Unit, decimal MinimumQuantity, Guid? DefaultLocationId, string? ThumbnailPath, bool IsActive, decimal TotalQuantity, bool HasTransactions, IReadOnlyList<CatalogBarcode> Barcodes);
public sealed record CatalogSnapshot(IReadOnlyList<CatalogProduct> Products, IReadOnlyList<CatalogCategory> Categories, IReadOnlyList<CatalogLocation> Locations);

public sealed record ProductEdit(Guid HouseholdId, Guid ProductId, string Name, Guid? CategoryId, StockUnit Unit, decimal MinimumQuantity, Guid? DefaultLocationId, bool IsActive);
public sealed record CategoryEdit(Guid HouseholdId, Guid? Id, string Name, string? Icon, int SortOrder, bool IsActive);
public sealed record LocationEdit(Guid HouseholdId, Guid? Id, string Name, string? Icon, int SortOrder, bool IsActive);
public sealed record BarcodeEdit(Guid HouseholdId, Guid? Id, Guid ProductId, string Code, BarcodeFormat Format, string? Brand, string? Label, decimal PackageQuantity, bool IsActive);

public interface ICatalogAdministrationService
{
    Task<CatalogSnapshot> GetAsync(Guid householdId, CancellationToken cancellationToken = default);
    Task SaveProductAsync(ProductEdit edit, CancellationToken cancellationToken = default);
    Task SaveBarcodeAsync(BarcodeEdit edit, CancellationToken cancellationToken = default);
    Task SaveCategoryAsync(CategoryEdit edit, CancellationToken cancellationToken = default);
    Task SaveLocationAsync(LocationEdit edit, CancellationToken cancellationToken = default);
}

public static class CatalogRules
{
    public static bool CanChangeUnit(CatalogProduct product, StockUnit requestedUnit) =>
        product.Unit == requestedUnit || (product.TotalQuantity == 0 && !product.HasTransactions);
    public static bool CanDeactivate(CatalogLocation location) => location.TotalQuantity == 0;
    public static string NormalizeName(string value) => string.IsNullOrWhiteSpace(value)
        ? throw new ArgumentException("Název je povinný.", nameof(value))
        : value.Trim();
}
