using PantryTracker.Core.Barcodes;
using PantryTracker.Core.Catalog;
using PantryTracker.Core.Inventory;
using PantryTracker.Core.Shopping;
using PantryTracker.Core.Thumbnails;

namespace PantryTracker.Tests;

public sealed class BarcodeAndShoppingTests
{
    [Theory]
    [InlineData("EAN_13", BarcodeFormat.Ean13)]
    [InlineData("EAN-8", BarcodeFormat.Ean8)]
    [InlineData("UPC_A", BarcodeFormat.UpcA)]
    [InlineData("UPC-E", BarcodeFormat.UpcE)]
    [InlineData("CODE_128", BarcodeFormat.Code128)]
    [InlineData("QR_CODE", BarcodeFormat.Unknown)]
    public void ParseFormat_MapsOnlySupportedFormats(string value, BarcodeFormat expected) => Assert.Equal(expected, BarcodeRules.ParseFormat(value));

    [Fact]
    public void Normalize_PreservesLeadingZeroes() => Assert.Equal("0012345678905", BarcodeRules.Normalize(" 00123 45678905 "));

    [Theory]
    [InlineData("4006381333931", BarcodeFormat.Ean13, true)]
    [InlineData("4006381333932", BarcodeFormat.Ean13, false)]
    [InlineData("96385074", BarcodeFormat.Ean8, true)]
    [InlineData("96385075", BarcodeFormat.Ean8, false)]
    [InlineData("036000291452", BarcodeFormat.UpcA, true)]
    [InlineData("036000291453", BarcodeFormat.UpcA, false)]
    public void Checksum_ValidatesRetailCodes(string code, BarcodeFormat format, bool expected) => Assert.Equal(expected, BarcodeRules.HasValidChecksum(code, format));

    [Fact]
    public void ResultGate_SuppressesDuplicatesCooldownAndCallbacksAfterStop()
    {
        var start = DateTimeOffset.UtcNow;
        var gate = new BarcodeResultGate(TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(500));
        Assert.True(gate.TryAccept(BarcodeRules.CreateResult("001", "CODE_128", start)));
        Assert.False(gate.TryAccept(BarcodeRules.CreateResult("001", "CODE_128", start.AddMilliseconds(600))));
        Assert.True(gate.TryAccept(BarcodeRules.CreateResult("002", "CODE_128", start.AddMilliseconds(600))));
        gate.Stop();
        Assert.False(gate.TryAccept(BarcodeRules.CreateResult("003", "CODE_128", start.AddSeconds(3))));
    }

    [Fact]
    public void UnknownBarcodeValidation_RejectsInvalidQuantityAndKeepsTextCode()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BarcodeCatalogRules.Validate("00123", 0));
        var normalized = BarcodeCatalogRules.Normalize(new(Guid.NewGuid(), " Mouka ", null, StockUnit.Kg, 1, Guid.NewGuid(), null, " 00123 ", BarcodeFormat.Ean13, " Penam ", null));
        Assert.Equal("00123", normalized.Code);
        Assert.Equal("Mouka", normalized.ProductName);
    }

    [Fact]
    public void ShoppingSuggestions_UseMinimumAndSkipListedOrUnsetProducts()
    {
        var suggested = InventoryRulesTests.Product("Mouka", .25m) with { MinimumQuantity = 1 };
        var outOfStock = InventoryRulesTests.Product("Rýže", 0) with { MinimumQuantity = 2 };
        var noMinimum = InventoryRulesTests.Product("Sůl", 0) with { MinimumQuantity = 0 };
        var suggestions = ShoppingRules.Suggestions([suggested, outOfStock, noMinimum], new HashSet<Guid> { outOfStock.Id });
        var item = Assert.Single(suggestions);
        Assert.Equal(suggested.Id, item.ProductId);
        Assert.Equal(.75m, item.RequestedQuantity);
    }

    [Fact]
    public void CatalogRules_BlockUnsafeUnitAndLocationChanges()
    {
        var product = new CatalogProduct(Guid.NewGuid(), "Mouka", null, StockUnit.Kg, 1, null, null, true, 2, false, []);
        Assert.False(CatalogRules.CanChangeUnit(product, StockUnit.G));
        Assert.False(CatalogRules.CanDeactivate(new(Guid.NewGuid(), "Spíž", null, null, 0, true, 1)));
    }

    [Fact]
    public void CatalogColorPresets_AllowOnlyConfiguredValues()
    {
        Assert.Equal("teal", CatalogColorPresets.Normalize("teal"));
        Assert.Null(CatalogColorPresets.Normalize(" "));
        Assert.Throws<ArgumentException>(() => CatalogColorPresets.Normalize("#13c56b"));
    }

    [Fact]
    public void ThumbnailPath_IsHouseholdAndProductScoped()
    {
        var household = Guid.NewGuid(); var product = Guid.NewGuid(); var file = Guid.NewGuid();
        Assert.Equal($"{household:D}/{product:D}/{file:N}.webp", ThumbnailRules.CreateStoragePath(household, product, file, ".WebP"));
        ThumbnailRules.Validate("image/heic", 100);
        ThumbnailRules.Validate("image/heif", 100);
        Assert.Throws<ArgumentException>(() => ThumbnailRules.Validate("image/gif", 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => ThumbnailRules.Validate("image/jpeg", ThumbnailRules.MaximumInputBytes + 1));
    }
}
