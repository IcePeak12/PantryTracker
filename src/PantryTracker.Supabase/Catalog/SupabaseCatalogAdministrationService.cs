using System.Text.Json.Serialization;
using PantryTracker.Core.Barcodes;
using PantryTracker.Core.Catalog;
using PantryTracker.Supabase.Barcodes;
using PantryTracker.Supabase.Database;

namespace PantryTracker.Supabase.Catalog;

public sealed class SupabaseCatalogAdministrationService(ISupabaseRestClient rest) : ICatalogAdministrationService
{
    public async Task<CatalogSnapshot> GetAsync(Guid householdId, CancellationToken cancellationToken = default)
    {
        var productsTask = rest.GetAsync<ProductRow[]>($"rest/v1/catalog_product_overview?household_id=eq.{householdId:D}&select=*&order=name", cancellationToken);
        var categoriesTask = rest.GetAsync<CategoryRow[]>($"rest/v1/categories?household_id=eq.{householdId:D}&select=id,name,icon,color,sort_order,is_active&order=sort_order,name", cancellationToken);
        var locationsTask = rest.GetAsync<LocationRow[]>($"rest/v1/catalog_location_overview?household_id=eq.{householdId:D}&select=*&order=sort_order,name", cancellationToken);
        var barcodesTask = rest.GetAsync<BarcodeRow[]>($"rest/v1/product_barcodes?household_id=eq.{householdId:D}&select=id,product_id,code,format,brand,label,package_quantity,is_active&order=code", cancellationToken);
        var historyTask = rest.GetAsync<BarcodeHistoryRow[]>($"rest/v1/inventory_transactions?household_id=eq.{householdId:D}&barcode_id=not.is.null&select=barcode_id", cancellationToken);
        await Task.WhenAll(productsTask, categoriesTask, locationsTask, barcodesTask, historyTask);
        var barcodeHistory = (await historyTask ?? []).Select(item => item.BarcodeId).ToHashSet();
        var barcodes = (await barcodesTask ?? []).GroupBy(item => item.ProductId).ToDictionary(group => group.Key, group => (IReadOnlyList<CatalogBarcode>)group.Select(item => new CatalogBarcode(item.Id, item.Code, BarcodeRules.ParseFormat(item.Format), item.Brand, item.Label, item.PackageQuantity, item.IsActive, barcodeHistory.Contains(item.Id))).ToArray());
        return new CatalogSnapshot(
            (await productsTask ?? []).Select(item => new CatalogProduct(item.ProductId, item.Name, item.CategoryId, SupabaseBarcodeService.ParseUnit(item.StockUnit), item.MinimumQuantity, item.DefaultLocationId, item.ThumbnailPath, item.IsActive, item.TotalQuantity, item.HasTransactions, barcodes.GetValueOrDefault(item.ProductId) ?? [])).ToArray(),
            (await categoriesTask ?? []).Select(item => new CatalogCategory(item.Id, item.Name, item.Icon, item.Color, item.SortOrder, item.IsActive)).ToArray(),
            (await locationsTask ?? []).Select(item => new CatalogLocation(item.LocationId, item.Name, item.Icon, item.Color, item.SortOrder, item.IsActive, item.TotalQuantity)).ToArray());
    }

    public Task SaveProductAsync(ProductEdit edit, CancellationToken cancellationToken = default) => Execute("save_catalog_product", new { p_household_id = edit.HouseholdId, p_product_id = edit.ProductId, p_name = CatalogRules.NormalizeName(edit.Name), p_category_id = edit.CategoryId, p_stock_unit = SupabaseBarcodeService.UnitValue(edit.Unit), p_minimum_quantity = edit.MinimumQuantity, p_default_location_id = edit.DefaultLocationId, p_is_active = edit.IsActive }, cancellationToken);
    public Task SaveBarcodeAsync(BarcodeEdit edit, CancellationToken cancellationToken = default) { BarcodeCatalogRules.Validate(edit.Code, edit.PackageQuantity); return Execute("save_catalog_barcode", new { p_household_id = edit.HouseholdId, p_barcode_id = edit.Id, p_product_id = edit.ProductId, p_code = BarcodeRules.Normalize(edit.Code), p_format = BarcodeRules.ToDatabaseValue(edit.Format), p_brand = edit.Brand, p_label = edit.Label, p_package_quantity = edit.PackageQuantity, p_is_active = edit.IsActive }, cancellationToken); }
    public Task SaveCategoryAsync(CategoryEdit edit, CancellationToken cancellationToken = default) => Execute("save_catalog_category", new { p_household_id = edit.HouseholdId, p_category_id = edit.Id, p_name = CatalogRules.NormalizeName(edit.Name), p_icon = edit.Icon, p_color = CatalogColorPresets.Normalize(edit.Color), p_sort_order = edit.SortOrder, p_is_active = edit.IsActive }, cancellationToken);
    public Task SaveLocationAsync(LocationEdit edit, CancellationToken cancellationToken = default) => Execute("save_catalog_location", new { p_household_id = edit.HouseholdId, p_location_id = edit.Id, p_name = CatalogRules.NormalizeName(edit.Name), p_icon = edit.Icon, p_color = CatalogColorPresets.Normalize(edit.Color), p_sort_order = edit.SortOrder, p_is_active = edit.IsActive }, cancellationToken);

    private async Task Execute(string name, object parameters, CancellationToken cancellationToken) => _ = await rest.RpcAsync<object>(name, parameters, cancellationToken);
    private sealed record BarcodeRow(Guid Id, [property: JsonPropertyName("product_id")] Guid ProductId, string Code, string Format, string? Brand, string? Label, [property: JsonPropertyName("package_quantity")] decimal PackageQuantity, [property: JsonPropertyName("is_active")] bool IsActive);
    private sealed record BarcodeHistoryRow([property: JsonPropertyName("barcode_id")] Guid BarcodeId);
    private sealed record ProductRow([property: JsonPropertyName("product_id")] Guid ProductId, string Name, [property: JsonPropertyName("category_id")] Guid? CategoryId, [property: JsonPropertyName("stock_unit")] string StockUnit, [property: JsonPropertyName("minimum_quantity")] decimal MinimumQuantity, [property: JsonPropertyName("default_location_id")] Guid? DefaultLocationId, [property: JsonPropertyName("thumbnail_path")] string? ThumbnailPath, [property: JsonPropertyName("is_active")] bool IsActive, [property: JsonPropertyName("total_quantity")] decimal TotalQuantity, [property: JsonPropertyName("has_transactions")] bool HasTransactions);
    private sealed record CategoryRow(Guid Id, string Name, string? Icon, string? Color, [property: JsonPropertyName("sort_order")] int SortOrder, [property: JsonPropertyName("is_active")] bool IsActive);
    private sealed record LocationRow([property: JsonPropertyName("location_id")] Guid LocationId, string Name, string? Icon, string? Color, [property: JsonPropertyName("sort_order")] int SortOrder, [property: JsonPropertyName("is_active")] bool IsActive, [property: JsonPropertyName("total_quantity")] decimal TotalQuantity);
}
