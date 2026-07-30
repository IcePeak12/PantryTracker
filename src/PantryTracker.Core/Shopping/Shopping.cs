using PantryTracker.Core.Inventory;

namespace PantryTracker.Core.Shopping;

public sealed record ShoppingListItem(Guid Id, Guid? ProductId, string Text, decimal RequestedQuantity, StockUnit Unit, bool IsCompleted, int SortOrder, DateTimeOffset CreatedAt);
public sealed record ShoppingSuggestion(Guid ProductId, string ProductName, decimal RequestedQuantity, StockUnit Unit, StockStatus Status);
public sealed record ShoppingListSnapshot(IReadOnlyList<ShoppingListItem> Items, IReadOnlyList<ShoppingSuggestion> Suggestions);
public sealed record AddShoppingItem(Guid HouseholdId, Guid? ProductId, string? CustomText, decimal RequestedQuantity, StockUnit Unit);

public interface IShoppingListService
{
    Task<ShoppingListSnapshot> GetAsync(Guid householdId, CancellationToken cancellationToken = default);
    Task<ShoppingListItem> AddAsync(AddShoppingItem item, CancellationToken cancellationToken = default);
    Task SetCompletedAsync(Guid householdId, Guid itemId, bool completed, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid householdId, Guid itemId, CancellationToken cancellationToken = default);
    Task CompleteForProductAsync(Guid householdId, Guid productId, CancellationToken cancellationToken = default);
}

public static class ShoppingRules
{
    public static decimal QuantityToMinimum(InventoryProduct product) => product.MinimumQuantity <= 0
        ? 0
        : Math.Max(0, product.MinimumQuantity - product.TotalQuantity);

    public static IReadOnlyList<ShoppingSuggestion> Suggestions(IEnumerable<InventoryProduct> products, ISet<Guid> listedProductIds) => products
        .Where(product => product.IsActive && product.MinimumQuantity > 0 && product.TotalQuantity <= product.MinimumQuantity && !listedProductIds.Contains(product.Id))
        .Select(product => new ShoppingSuggestion(product.Id, product.Name, QuantityToMinimum(product), product.Unit, product.Status))
        .OrderBy(item => item.ProductName, StringComparer.CurrentCultureIgnoreCase)
        .ToArray();

    public static void Validate(AddShoppingItem item)
    {
        if (item.ProductId is null && string.IsNullOrWhiteSpace(item.CustomText)) throw new ArgumentException("Vyberte produkt nebo zadejte vlastní položku.", nameof(item));
        if (item.RequestedQuantity <= 0) throw new ArgumentOutOfRangeException(nameof(item), "Množství musí být větší než nula.");
    }
}
