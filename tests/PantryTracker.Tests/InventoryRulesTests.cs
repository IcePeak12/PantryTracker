using PantryTracker.Core.Inventory;

namespace PantryTracker.Tests;

public sealed class InventoryRulesTests
{
    [Theory]
    [InlineData(0, 1, StockStatus.OutOfStock)]
    [InlineData(1, 1, StockStatus.LowStock)]
    [InlineData(0.5, 1, StockStatus.LowStock)]
    [InlineData(1.001, 1, StockStatus.InStock)]
    public void GetStatus_ReturnsExpected(decimal quantity, decimal minimum, StockStatus expected) =>
        Assert.Equal(expected, InventoryRules.GetStatus(quantity, minimum));

    [Fact]
    public void Filter_SearchIgnoresCaseAndCzechDiacritics()
    {
        var products = new[] { Product("Červená čočka", 2), Product("Rýže", 1) };
        var result = InventoryRules.Filter(products, null, InventoryFilter.All, "CERVENA");
        Assert.Single(result);
        Assert.Equal("Červená čočka", result[0].Name);
    }

    [Fact]
    public void Filter_UsesQuantityAtSelectedLocation()
    {
        var pantry = Guid.NewGuid();
        var cellar = Guid.NewGuid();
        var product = Product("Mléko", 5, [new(pantry, "Spíž", 0), new(cellar, "Sklep", 5)]);
        var result = InventoryRules.Filter([product], pantry, InventoryFilter.OutOfStock, null);
        Assert.Single(result);
        Assert.Equal(0, result[0].QuantityAt(pantry));
    }

    [Fact]
    public void Filter_HidesInactiveProducts()
    {
        var inactive = Product("Skrytý", 2) with { IsActive = false };
        Assert.Empty(InventoryRules.Filter([inactive], null, InventoryFilter.All, null));
    }

    [Fact]
    public void Summarize_CountsAllStatuses()
    {
        var summary = InventoryRules.Summarize([Product("A", 0), Product("B", 1), Product("C", 4)]);
        Assert.Equal(new InventorySummary(3, 1, 1), summary);
    }

    internal static InventoryProduct Product(string name, decimal total, IReadOnlyList<LocationQuantity>? locations = null) =>
        new(Guid.NewGuid(), name, "Potraviny", null, null, StockUnit.Piece, 1, total,
            locations ?? [new(Guid.NewGuid(), "Spíž", total)], null, null);
}
