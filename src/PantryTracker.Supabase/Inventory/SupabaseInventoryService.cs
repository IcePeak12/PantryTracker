using System.Text.Json.Serialization;
using PantryTracker.Core.Inventory;
using PantryTracker.Supabase.Database;

namespace PantryTracker.Supabase.Inventory;

public sealed class SupabaseInventoryService(ISupabaseRestClient restClient) : IInventoryQueryService, IInventoryCommandService
{
    private readonly Dictionary<Guid, (DateTimeOffset ExpiresAt, InventorySnapshot Snapshot)> cache = [];

    public async Task<InventorySnapshot> GetInventoryAsync(Guid householdId, bool forceRefresh = false, CancellationToken cancellationToken = default)
    {
        if (!forceRefresh && cache.TryGetValue(householdId, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow)
        {
            return cached.Snapshot;
        }

        var path = $"rest/v1/inventory_product_overview?household_id=eq.{householdId:D}&is_active=eq.true&select=*&order=name";
        var locationsPath = $"rest/v1/storage_locations?household_id=eq.{householdId:D}&is_active=eq.true&select=id,household_id,name,icon,color,sort_order,is_active&order=sort_order,name";
        var productsTask = restClient.GetAsync<OverviewRow[]>(path, cancellationToken);
        var locationsTask = restClient.GetAsync<StorageLocationRow[]>(locationsPath, cancellationToken);
        await Task.WhenAll(productsTask, locationsTask);
        var rows = await productsTask ?? [];
        var locations = (await locationsTask ?? []).Select(row => new Core.Households.StorageLocation(row.Id, row.HouseholdId, row.Name, row.Icon, row.Color, row.SortOrder, row.IsActive)).ToArray();
        var products = rows.Select(MapProduct).Select(product => product with
        {
            Locations = locations.Select(location => new LocationQuantity(
                location.Id,
                location.Name,
                product.Locations.FirstOrDefault(item => item.LocationId == location.Id)?.Quantity ?? 0)).ToArray()
        }).ToArray();
        var snapshot = new InventorySnapshot(products, locations, DateTimeOffset.UtcNow);
        cache[householdId] = (DateTimeOffset.UtcNow.AddSeconds(30), snapshot);
        return snapshot;
    }

    public async Task<ProductDetail?> GetProductDetailAsync(Guid householdId, Guid productId, CancellationToken cancellationToken = default)
    {
        var snapshot = await GetInventoryAsync(householdId, cancellationToken: cancellationToken);
        var product = snapshot.Products.FirstOrDefault(item => item.Id == productId);
        if (product is null)
        {
            return null;
        }

        var path = $"rest/v1/inventory_transactions?household_id=eq.{householdId:D}&product_id=eq.{productId:D}&select=id,delta,resulting_quantity,reason,created_at,storage_locations!inner(name)&order=created_at.desc&limit=20";
        var rows = await restClient.GetAsync<TransactionRow[]>(path, cancellationToken) ?? [];
        return new ProductDetail(product, rows.Select(row => new InventoryTransaction(
            row.Id, row.Delta, row.ResultingQuantity, row.Reason, row.CreatedAt, row.Location.Name)).ToArray());
    }

    public void Invalidate(Guid householdId, Guid? productId = null)
    {
        _ = productId;
        cache.Remove(householdId);
    }

    public async Task<InventoryChangeResult> ApplyAsync(InventoryChange change, CancellationToken cancellationToken = default)
    {
        if (change.Delta == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(change), "Změna zásoby nesmí být nulová.");
        }
        var result = await restClient.RpcAsync<ChangeRow>("apply_inventory_change", new
        {
            p_household_id = change.HouseholdId,
            p_product_id = change.ProductId,
            p_storage_location_id = change.LocationId,
            p_delta = change.Delta,
            p_reason = change.Reason,
            p_barcode_id = change.BarcodeId,
            p_client_operation_id = change.ClientOperationId
        }, cancellationToken) ?? throw new InvalidOperationException("Supabase nevrátil výsledek změny zásoby.");
        Invalidate(change.HouseholdId, change.ProductId);
        return new InventoryChangeResult(result.TransactionId, result.NewQuantity, result.WasAlreadyApplied);
    }

    private static InventoryProduct MapProduct(OverviewRow row) => new(
        row.ProductId, row.Name, row.CategoryName, row.CategoryIcon, row.CategoryColor, ParseUnit(row.StockUnit), row.MinimumQuantity,
        row.TotalQuantity, row.Locations ?? [], row.DefaultLocationId, row.ThumbnailUrl, row.IsActive);

    private static StockUnit ParseUnit(string value) => value switch
    {
        "piece" => StockUnit.Piece,
        "kg" => StockUnit.Kg,
        "g" => StockUnit.G,
        "l" => StockUnit.L,
        "ml" => StockUnit.Ml,
        _ => StockUnit.Piece
    };

    private sealed record OverviewRow(
        [property: JsonPropertyName("product_id")] Guid ProductId,
        string Name,
        [property: JsonPropertyName("category_name")] string? CategoryName,
        [property: JsonPropertyName("category_icon")] string? CategoryIcon,
        [property: JsonPropertyName("category_color")] string? CategoryColor,
        [property: JsonPropertyName("stock_unit")] string StockUnit,
        [property: JsonPropertyName("minimum_quantity")] decimal MinimumQuantity,
        [property: JsonPropertyName("total_quantity")] decimal TotalQuantity,
        IReadOnlyList<LocationQuantity>? Locations,
        [property: JsonPropertyName("default_location_id")] Guid? DefaultLocationId,
        [property: JsonPropertyName("thumbnail_url")] string? ThumbnailUrl,
        [property: JsonPropertyName("is_active")] bool IsActive);

    private sealed record TransactionRow(Guid Id, decimal Delta,
        [property: JsonPropertyName("resulting_quantity")] decimal ResultingQuantity,
        string Reason, [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
        [property: JsonPropertyName("storage_locations")] NestedLocationRow Location);
    private sealed record NestedLocationRow(string Name);
    private sealed record StorageLocationRow(Guid Id, [property: JsonPropertyName("household_id")] Guid HouseholdId,
        string Name, string? Icon, string? Color, [property: JsonPropertyName("sort_order")] int SortOrder,
        [property: JsonPropertyName("is_active")] bool IsActive);
    private sealed record ChangeRow([property: JsonPropertyName("transaction_id")] Guid TransactionId,
        [property: JsonPropertyName("new_quantity")] decimal NewQuantity,
        [property: JsonPropertyName("was_already_applied")] bool WasAlreadyApplied);
}
