using System.Text.Json.Serialization;
using PantryTracker.Core.Inventory;
using PantryTracker.Core.Shopping;
using PantryTracker.Supabase.Barcodes;
using PantryTracker.Supabase.Database;

namespace PantryTracker.Supabase.Shopping;

public sealed class SupabaseShoppingListService(ISupabaseRestClient rest, IInventoryQueryService inventory) : IShoppingListService
{
    public async Task<ShoppingListSnapshot> GetAsync(Guid householdId, CancellationToken cancellationToken = default)
    {
        var rows = await rest.GetAsync<ItemRow[]>($"rest/v1/shopping_list_items?household_id=eq.{householdId:D}&select=id,product_id,custom_text,requested_quantity,unit,completed,sort_order,created_at,products(name)&order=completed,sort_order,created_at.desc", cancellationToken) ?? [];
        var items = rows.Select(Map).ToArray();
        var stock = await inventory.GetInventoryAsync(householdId, cancellationToken: cancellationToken);
        return new(items, ShoppingRules.Suggestions(stock.Products, items.Where(item => item.ProductId is not null && !item.IsCompleted).Select(item => item.ProductId!.Value).ToHashSet()));
    }

    public async Task<ShoppingListItem> AddAsync(AddShoppingItem item, CancellationToken cancellationToken = default)
    {
        ShoppingRules.Validate(item);
        var result = await rest.RpcAsync<ItemRow>("add_shopping_list_item", new { p_household_id = item.HouseholdId, p_product_id = item.ProductId, p_custom_text = string.IsNullOrWhiteSpace(item.CustomText) ? null : item.CustomText.Trim(), p_requested_quantity = item.RequestedQuantity, p_unit = SupabaseBarcodeService.UnitValue(item.Unit) }, cancellationToken) ?? throw new InvalidOperationException("Položku se nepodařilo vytvořit.");
        return Map(result);
    }

    public async Task SetCompletedAsync(Guid householdId, Guid itemId, bool completed, CancellationToken cancellationToken = default) => _ = await rest.RpcAsync<object>("set_shopping_item_completed", new { p_household_id = householdId, p_item_id = itemId, p_completed = completed }, cancellationToken);
    public async Task DeleteAsync(Guid householdId, Guid itemId, CancellationToken cancellationToken = default) => _ = await rest.RpcAsync<object>("delete_shopping_list_item", new { p_household_id = householdId, p_item_id = itemId }, cancellationToken);
    public async Task CompleteForProductAsync(Guid householdId, Guid productId, CancellationToken cancellationToken = default) => _ = await rest.RpcAsync<object>("complete_shopping_items_for_product", new { p_household_id = householdId, p_product_id = productId }, cancellationToken);
    private static ShoppingListItem Map(ItemRow row) => new(row.Id, row.ProductId, row.Product?.Name ?? row.CustomText ?? string.Empty, row.RequestedQuantity, SupabaseBarcodeService.ParseUnit(row.Unit), row.Completed, row.SortOrder, row.CreatedAt);
    private sealed record ProductRow(string Name);
    private sealed record ItemRow(Guid Id, [property: JsonPropertyName("product_id")] Guid? ProductId, [property: JsonPropertyName("custom_text")] string? CustomText, [property: JsonPropertyName("requested_quantity")] decimal RequestedQuantity, string Unit, bool Completed, [property: JsonPropertyName("sort_order")] int SortOrder, [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt, [property: JsonPropertyName("products")] ProductRow? Product);
}
