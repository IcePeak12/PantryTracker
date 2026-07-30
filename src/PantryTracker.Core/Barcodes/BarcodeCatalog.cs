using PantryTracker.Core.Households;
using PantryTracker.Core.Inventory;

namespace PantryTracker.Core.Barcodes;

public sealed record BarcodeLookupResult(
    Guid BarcodeId,
    string Code,
    BarcodeFormat Format,
    string? Label,
    string? Brand,
    decimal PackageQuantity,
    bool IsBarcodeActive,
    InventoryProduct Product);

public sealed record BarcodeProductChoice(Guid Id, string Name, StockUnit Unit, bool IsActive);

public sealed record AttachBarcodeRequest(
    Guid HouseholdId,
    Guid ProductId,
    string Code,
    BarcodeFormat Format,
    decimal PackageQuantity,
    string? Brand,
    string? Label);

public sealed record CreateProductWithBarcodeRequest(
    Guid HouseholdId,
    string ProductName,
    Guid? CategoryId,
    StockUnit Unit,
    decimal PackageQuantity,
    Guid DefaultLocationId,
    decimal? MinimumQuantity,
    string Code,
    BarcodeFormat Format,
    string? Brand,
    string? Label);

public sealed record BarcodeCatalogMutationResult(Guid ProductId, Guid BarcodeId, bool BarcodeAlreadyExists);

public interface IBarcodeLookupService
{
    Task<BarcodeLookupResult?> FindAsync(Guid householdId, string code, bool includeInactive = true, CancellationToken cancellationToken = default);
}

public interface IBarcodeCatalogService
{
    Task<IReadOnlyList<BarcodeProductChoice>> SearchProductsAsync(Guid householdId, string search, CancellationToken cancellationToken = default);
    Task<BarcodeCatalogMutationResult> AttachAsync(AttachBarcodeRequest request, CancellationToken cancellationToken = default);
    Task<BarcodeCatalogMutationResult> CreateProductWithBarcodeAsync(CreateProductWithBarcodeRequest request, CancellationToken cancellationToken = default);
}

public static class BarcodeCatalogRules
{
    public static void Validate(string code, decimal packageQuantity)
    {
        if (string.IsNullOrWhiteSpace(BarcodeRules.Normalize(code))) throw new ArgumentException("Kód nesmí být prázdný.", nameof(code));
        if (packageQuantity <= 0) throw new ArgumentOutOfRangeException(nameof(packageQuantity), "Velikost balení musí být větší než nula.");
    }

    public static CreateProductWithBarcodeRequest Normalize(CreateProductWithBarcodeRequest request)
    {
        Validate(request.Code, request.PackageQuantity);
        var name = request.ProductName.Trim();
        if (name.Length == 0) throw new ArgumentException("Název produktu nesmí být prázdný.", nameof(request));
        return request with
        {
            ProductName = name,
            Code = BarcodeRules.Normalize(request.Code),
            Brand = NullIfEmpty(request.Brand),
            Label = NullIfEmpty(request.Label)
        };
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
