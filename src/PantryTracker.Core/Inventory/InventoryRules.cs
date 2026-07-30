using System.Globalization;
using System.Text;

namespace PantryTracker.Core.Inventory;

public static class InventoryRules
{
    public static StockStatus GetStatus(decimal quantity, decimal minimumQuantity)
    {
        if (quantity <= 0)
        {
            return StockStatus.OutOfStock;
        }

        return quantity <= minimumQuantity ? StockStatus.LowStock : StockStatus.InStock;
    }

    public static IReadOnlyList<InventoryProduct> Filter(
        IEnumerable<InventoryProduct> products,
        Guid? locationId,
        InventoryFilter filter,
        string? search)
    {
        var normalizedSearch = Normalize(search);
        return products
            .Where(product => product.IsActive)
            .Where(product => locationId is null || product.Locations.Any(location => location.LocationId == locationId))
            .Where(product => filter switch
            {
                InventoryFilter.LowStock => GetStatus(product.QuantityAt(locationId), product.MinimumQuantity) == StockStatus.LowStock,
                InventoryFilter.OutOfStock => GetStatus(product.QuantityAt(locationId), product.MinimumQuantity) == StockStatus.OutOfStock,
                _ => true
            })
            .Where(product => normalizedSearch.Length == 0 || Normalize(product.Name).Contains(normalizedSearch, StringComparison.Ordinal))
            .OrderBy(product => product.Name, StringComparer.Create(CultureInfo.GetCultureInfo("cs-CZ"), true))
            .ToArray();
    }

    public static InventorySummary Summarize(IEnumerable<InventoryProduct> products)
    {
        var active = products.Where(product => product.IsActive).ToArray();
        return new(
            active.Length,
            active.Count(product => product.Status == StockStatus.LowStock),
            active.Count(product => product.Status == StockStatus.OutOfStock));
    }

    public static string FormatUnit(StockUnit unit) => unit switch
    {
        StockUnit.Piece => "ks",
        StockUnit.Kg => "kg",
        StockUnit.G => "g",
        StockUnit.L => "l",
        StockUnit.Ml => "ml",
        _ => string.Empty
    };

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
