using System.Text.Json.Serialization;
using PantryTracker.Core.Barcodes;
using PantryTracker.Core.Inventory;
using PantryTracker.Supabase.Database;

namespace PantryTracker.Supabase.Barcodes;

public sealed class SupabaseBarcodeService(ISupabaseRestClient rest, IInventoryQueryService inventory) : IBarcodeLookupService, IBarcodeCatalogService
{
    public async Task<BarcodeLookupResult?> FindAsync(Guid householdId, string code, bool includeInactive = true, CancellationToken cancellationToken = default)
    {
        var normalized = BarcodeRules.Normalize(code);
        if (normalized.Length == 0) return null;
        var activeFilter = includeInactive ? string.Empty : "&is_active=eq.true";
        var path = $"rest/v1/product_barcodes?household_id=eq.{householdId:D}&code=eq.{Uri.EscapeDataString(normalized)}{activeFilter}&select=id,product_id,code,format,label,brand,package_quantity,is_active&limit=1";
        var row = (await rest.GetAsync<BarcodeRow[]>(path, cancellationToken) ?? []).FirstOrDefault();
        if (row is null) return null;
        var snapshot = await inventory.GetInventoryAsync(householdId, cancellationToken: cancellationToken);
        var product = snapshot.Products.FirstOrDefault(item => item.Id == row.ProductId);
        if (product is null)
        {
            var overview = (await rest.GetAsync<OverviewRow[]>($"rest/v1/inventory_product_overview?household_id=eq.{householdId:D}&product_id=eq.{row.ProductId:D}&select=*&limit=1", cancellationToken) ?? []).FirstOrDefault();
            if (overview is not null)
            {
                var locations = await rest.GetAsync<LocationRow[]>($"rest/v1/storage_locations?household_id=eq.{householdId:D}&select=id,name&order=sort_order,name", cancellationToken) ?? [];
                product = new InventoryProduct(overview.ProductId, overview.Name, overview.CategoryName, overview.CategoryIcon, overview.CategoryColor, ParseUnit(overview.StockUnit), overview.MinimumQuantity, overview.TotalQuantity,
                    locations.Select(location => new LocationQuantity(location.Id, location.Name, overview.Locations?.FirstOrDefault(item => item.LocationId == location.Id)?.Quantity ?? 0)).ToArray(),
                    overview.DefaultLocationId, overview.ThumbnailUrl, overview.IsActive);
            }
        }
        return product is null ? null : new BarcodeLookupResult(row.Id, row.Code, BarcodeRules.ParseFormat(row.Format), row.Label, row.Brand, row.PackageQuantity, row.IsActive, product);
    }

    public async Task<IReadOnlyList<BarcodeProductChoice>> SearchProductsAsync(Guid householdId, string search, CancellationToken cancellationToken = default)
    {
        var query = search.Trim();
        var filter = query.Length == 0 ? string.Empty : $"&name=ilike.*{Uri.EscapeDataString(query)}*";
        var rows = await rest.GetAsync<ProductRow[]>($"rest/v1/products?household_id=eq.{householdId:D}&select=id,name,stock_unit,is_active{filter}&order=name&limit=1000", cancellationToken) ?? [];
        return rows.Select(row => new BarcodeProductChoice(row.Id, row.Name, ParseUnit(row.StockUnit), row.IsActive)).ToArray();
    }

    public async Task<BarcodeCatalogMutationResult> AttachAsync(AttachBarcodeRequest request, CancellationToken cancellationToken = default)
    {
        BarcodeCatalogRules.Validate(request.Code, request.PackageQuantity);
        var result = await rest.RpcAsync<MutationRow>("attach_product_barcode", new
        {
            p_household_id = request.HouseholdId,
            p_product_id = request.ProductId,
            p_code = BarcodeRules.Normalize(request.Code),
            p_format = BarcodeRules.ToDatabaseValue(request.Format),
            p_package_quantity = request.PackageQuantity,
            p_brand = NullIfEmpty(request.Brand),
            p_label = NullIfEmpty(request.Label)
        }, cancellationToken) ?? throw new InvalidOperationException("Databáze nevrátila vytvořený barcode.");
        inventory.Invalidate(request.HouseholdId, request.ProductId);
        return new(result.ProductId, result.BarcodeId, result.BarcodeAlreadyExists);
    }

    public async Task<BarcodeCatalogMutationResult> CreateProductWithBarcodeAsync(CreateProductWithBarcodeRequest request, CancellationToken cancellationToken = default)
    {
        request = BarcodeCatalogRules.Normalize(request);
        var result = await rest.RpcAsync<MutationRow>("create_product_with_barcode", new
        {
            p_household_id = request.HouseholdId,
            p_product_name = request.ProductName,
            p_category_id = request.CategoryId,
            p_stock_unit = UnitValue(request.Unit),
            p_package_quantity = request.PackageQuantity,
            p_default_location_id = request.DefaultLocationId,
            p_minimum_quantity = request.MinimumQuantity ?? 0,
            p_code = request.Code,
            p_format = BarcodeRules.ToDatabaseValue(request.Format),
            p_brand = request.Brand,
            p_label = request.Label
        }, cancellationToken) ?? throw new InvalidOperationException("Databáze nevrátila vytvořený produkt.");
        inventory.Invalidate(request.HouseholdId, result.ProductId);
        return new(result.ProductId, result.BarcodeId, result.BarcodeAlreadyExists);
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    internal static StockUnit ParseUnit(string value) => value switch { "kg" => StockUnit.Kg, "g" => StockUnit.G, "l" => StockUnit.L, "ml" => StockUnit.Ml, _ => StockUnit.Piece };
    internal static string UnitValue(StockUnit value) => value switch { StockUnit.Kg => "kg", StockUnit.G => "g", StockUnit.L => "l", StockUnit.Ml => "ml", _ => "piece" };

    private sealed record BarcodeRow(Guid Id, [property: JsonPropertyName("product_id")] Guid ProductId, string Code, string Format, string? Label, string? Brand, [property: JsonPropertyName("package_quantity")] decimal PackageQuantity, [property: JsonPropertyName("is_active")] bool IsActive);
    private sealed record ProductRow(Guid Id, string Name, [property: JsonPropertyName("stock_unit")] string StockUnit, [property: JsonPropertyName("is_active")] bool IsActive);
    private sealed record LocationRow(Guid Id, string Name);
    private sealed record OverviewRow([property: JsonPropertyName("product_id")] Guid ProductId, string Name, [property: JsonPropertyName("category_name")] string? CategoryName, [property: JsonPropertyName("category_icon")] string? CategoryIcon, [property: JsonPropertyName("category_color")] string? CategoryColor, [property: JsonPropertyName("stock_unit")] string StockUnit, [property: JsonPropertyName("minimum_quantity")] decimal MinimumQuantity, [property: JsonPropertyName("total_quantity")] decimal TotalQuantity, IReadOnlyList<LocationQuantity>? Locations, [property: JsonPropertyName("default_location_id")] Guid? DefaultLocationId, [property: JsonPropertyName("thumbnail_url")] string? ThumbnailUrl, [property: JsonPropertyName("is_active")] bool IsActive);
    private sealed record MutationRow([property: JsonPropertyName("product_id")] Guid ProductId, [property: JsonPropertyName("barcode_id")] Guid BarcodeId, [property: JsonPropertyName("barcode_already_exists")] bool BarcodeAlreadyExists);
}
