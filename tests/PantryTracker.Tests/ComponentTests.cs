using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using PantryTracker.App.Components;
using PantryTracker.App.Pages;
using PantryTracker.App.Services;
using PantryTracker.Core.Barcodes;
using PantryTracker.Core.Households;
using PantryTracker.Core.Inventory;
using PantryTracker.Core.Shopping;
using PantryTracker.Core.Thumbnails;

namespace PantryTracker.Tests;

public sealed class ComponentTests
{
    [Fact]
    public void Sidebar_HidesAdministrationForMember()
    {
        using var context = new BunitContext();
        var state = new AppState();
        var membership = HouseholdSelectionTests.Membership("Domov", HouseholdRole.Member);
        state.SetMemberships([membership], membership);
        context.Services.AddSingleton(state);
        var cut = context.Render<Sidebar>();
        Assert.DoesNotContain("Administrace", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Sidebar_ShowsAdministrationForAdmin()
    {
        using var context = new BunitContext();
        var state = new AppState();
        var membership = HouseholdSelectionTests.Membership("Domov", HouseholdRole.Admin);
        state.SetMemberships([membership], membership);
        context.Services.AddSingleton(state);
        Assert.Contains("Administrace", context.Render<Sidebar>().Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void BottomNavigation_HasAllMobileActions()
    {
        using var context = new BunitContext();
        var cut = context.Render<BottomNavigation>();
        Assert.Equal(4, cut.FindAll(".bottom-nav__link").Count);
        Assert.Equal(4, cut.FindAll(".bottom-nav__link svg.nav-icon").Count);
        Assert.Contains("Skenovat", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Sidebar_ProvidesDesktopNavigationLandmark()
    {
        using var context = new BunitContext();
        context.Services.AddSingleton(new AppState());
        var aside = context.Render<Sidebar>().Find("aside.app-sidebar");
        Assert.Equal("Hlavní navigace", aside.GetAttribute("aria-label"));
    }

    [Fact]
    public void ProductCard_ShowsMultipleLocationsAndAccessibleActions()
    {
        using var context = new BunitContext();
        var thumbnails = new FakeThumbnailService();
        context.Services.AddSingleton<IProductThumbnailService>(thumbnails);
        var product = InventoryRulesTests.Product("Rýže", 3, [new(Guid.NewGuid(), "Spíž", 2), new(Guid.NewGuid(), "Sklep", 1)]) with { ThumbnailUrl = "household/product/thumbnail.webp" };
        var cut = context.Render<ProductCard>(parameters => parameters.Add(item => item.Product, product));
        Assert.Contains("Spíž 2", cut.Find(".product-card__locations").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("text-truncate", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Skladem", cut.Markup, StringComparison.Ordinal);
        Assert.Equal(2, cut.FindAll(".quantity-actions .btn").Count);
        Assert.NotNull(cut.Find("button[aria-label='Přidat Rýže']"));
        Assert.NotNull(cut.Find("button[aria-label='Odebrat Rýže']"));
        Assert.Equal("−", cut.Find("button[aria-label='Odebrat Rýže']").TextContent.Trim());
        Assert.Equal("+", cut.Find("button[aria-label='Přidat Rýže']").TextContent.Trim());
        Assert.Equal(product.ThumbnailUrl, thumbnails.LastRequestedStoragePath);
    }

    [Fact]
    public void ProductThumbnail_UsesCategoryIconAndColorWhenPhotoIsMissing()
    {
        using var context = new BunitContext();
        context.Services.AddSingleton<IProductThumbnailService>(new FakeThumbnailService());

        var cut = context.Render<ProductThumbnail>(parameters => parameters
            .Add(item => item.ProductName, "Rýže")
            .Add(item => item.CategoryIcon, "bowl")
            .Add(item => item.CategoryColor, "green"));

        Assert.Contains("product-thumb--category", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("bg-green-lt", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("tabler-food/bowl.svg", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("assets/tabler-food", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void StockAdjustmentSheet_UsesBarcodePackageQuantity()
    {
        using var context = CreateStockContext(out var state, out _);
        var product = InventoryRulesTests.Product("Rýže", 2);
        var membership = HouseholdSelectionTests.Membership("Domov", HouseholdRole.Owner);
        state.SetMemberships([membership], membership);
        var barcode = new BarcodeReference(Guid.NewGuid(), "859123", .5m);
        var cut = context.Render<StockAdjustmentSheet>(parameters => parameters
            .Add(item => item.Visible, true).Add(item => item.Product, product).Add(item => item.Barcode, barcode));
        Assert.Equal("0.5", cut.Find("#stock-amount").GetAttribute("value"));
    }

    [Fact]
    public void StockAdjustmentSheet_SelectsProductDefaultLocation()
    {
        using var context = CreateStockContext(out var state, out _);
        var pantry = Guid.NewGuid();
        var cellar = Guid.NewGuid();
        var product = InventoryRulesTests.Product("Rýže", 2, [new(pantry, "Spíž", 1), new(cellar, "Sklep", 1)]) with { DefaultLocationId = cellar };
        var membership = HouseholdSelectionTests.Membership("Domov", HouseholdRole.Owner);
        state.SetMemberships([membership], membership);

        var cut = context.Render<StockAdjustmentSheet>(parameters => parameters.Add(item => item.Visible, true).Add(item => item.Product, product));

        Assert.Equal(cellar.ToString(), cut.Find("#stock-location").GetAttribute("value"));
    }

    [Fact]
    public async Task StockAdjustmentSheet_AddCallsCommandAndRaisesRefresh()
    {
        using var context = CreateStockContext(out var state, out var command);
        var product = InventoryRulesTests.Product("Rýže", 2);
        var membership = HouseholdSelectionTests.Membership("Domov", HouseholdRole.Owner);
        state.SetMemberships([membership], membership);
        Guid? refreshed = null;
        state.InventoryRefreshRequested += (_, id) => refreshed = id;
        var cut = context.Render<StockAdjustmentSheet>(parameters => parameters.Add(item => item.Visible, true).Add(item => item.Product, product));
        await cut.Find("button.btn-primary.btn-lg").ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        Assert.Single(command.Changes);
        Assert.True(command.Changes[0].Delta > 0);
        Assert.Equal(product.Id, refreshed);
    }

    [Fact]
    public async Task StockAdjustmentSheet_RemoveSendsNegativeDelta()
    {
        using var context = CreateStockContext(out var state, out var command);
        var product = InventoryRulesTests.Product("Rýže", 2);
        var membership = HouseholdSelectionTests.Membership("Domov", HouseholdRole.Owner);
        state.SetMemberships([membership], membership);
        var cut = context.Render<StockAdjustmentSheet>(parameters => parameters
            .Add(item => item.Visible, true).Add(item => item.Product, product).Add(item => item.DefaultMode, AdjustmentMode.Remove));
        await cut.Find("button.btn-primary.btn-lg").ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        Assert.True(command.Changes.Single().Delta < 0);
    }

    [Fact]
    public async Task StockAdjustmentSheet_ShowsInsufficientStockError()
    {
        using var context = CreateStockContext(out var state, out var command);
        command.Handler = _ => throw new PantryTracker.Core.Common.InsufficientStockException("Nelze odebrat více, než je skladem.");
        var product = InventoryRulesTests.Product("Rýže", 2);
        var membership = HouseholdSelectionTests.Membership("Domov", HouseholdRole.Owner);
        state.SetMemberships([membership], membership);
        var cut = context.Render<StockAdjustmentSheet>(parameters => parameters.Add(item => item.Visible, true).Add(item => item.Product, product).Add(item => item.DefaultMode, AdjustmentMode.Remove));
        await cut.Find("button.btn-primary.btn-lg").ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        Assert.Contains("Nelze odebrat více", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StockAdjustmentSheet_RetryKeepsOperationId()
    {
        using var context = CreateStockContext(out var state, out var command);
        var attempt = 0;
        command.Handler = change => ++attempt == 1
            ? throw new PantryTracker.Core.Common.NetworkUnavailableException("offline")
            : new InventoryChangeResult(Guid.NewGuid(), 3, true);
        var product = InventoryRulesTests.Product("Rýže", 2);
        var membership = HouseholdSelectionTests.Membership("Domov", HouseholdRole.Owner);
        state.SetMemberships([membership], membership);
        var cut = context.Render<StockAdjustmentSheet>(parameters => parameters.Add(item => item.Visible, true).Add(item => item.Product, product));
        await cut.Find("button.btn-primary.btn-lg").ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        await cut.Find("button.btn-primary.btn-lg").ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        Assert.Equal(2, command.Changes.Count);
        Assert.Equal(command.Changes[0].ClientOperationId, command.Changes[1].ClientOperationId);
    }

    [Fact]
    public void Home_ShowsEmptyHouseholdState()
    {
        using var context = new BunitContext();
        var state = new AppState();
        var membership = HouseholdSelectionTests.Membership("Domov", HouseholdRole.Owner);
        state.SetMemberships([membership], membership);
        var activeStore = new FakeActiveHouseholdStore { Value = membership.Household.Id };
        context.Services.AddSingleton(state);
        context.Services.AddSingleton<ILocalPreferenceStore>(new FakePreferences());
        context.Services.AddSingleton<IInventoryQueryService>(new EmptyInventoryQuery());
        context.Services.AddSingleton<IInventoryCommandService>(new FakeInventoryCommand());
        context.Services.AddSingleton(new ToastService());
        context.Services.AddSingleton<IHouseholdService>(new EmptyHouseholdService());
        context.Services.AddSingleton<IActiveHouseholdStore>(activeStore);
        context.Services.AddSingleton(new HouseholdSelectionService(activeStore));
        context.Services.AddSingleton<HouseholdBootstrapper>();
        var cut = context.Render<Home>();
        Assert.Contains("zatím nemá žádné produkty", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Home_LoadsAutomaticallyWhenConcurrentHouseholdBootstrapFinishes()
    {
        using var context = new BunitContext();
        var state = new AppState();
        state.StartLoading();
        var membership = HouseholdSelectionTests.Membership("Domov", HouseholdRole.Owner);
        var activeStore = new FakeActiveHouseholdStore { Value = membership.Household.Id };
        var inventory = new EmptyInventoryQuery();
        context.Services.AddSingleton(state);
        context.Services.AddSingleton<ILocalPreferenceStore>(new FakePreferences());
        context.Services.AddSingleton<IInventoryQueryService>(inventory);
        context.Services.AddSingleton<IInventoryCommandService>(new FakeInventoryCommand());
        context.Services.AddSingleton(new ToastService());
        context.Services.AddSingleton<IHouseholdService>(new EmptyHouseholdService());
        context.Services.AddSingleton<IActiveHouseholdStore>(activeStore);
        context.Services.AddSingleton(new HouseholdSelectionService(activeStore));
        context.Services.AddSingleton<HouseholdBootstrapper>();
        var cut = context.Render<Home>();

        await cut.InvokeAsync(() => state.SetMemberships([membership], membership));
        Assert.Equal(1, inventory.Calls);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("zatím nemá žádné produkty", cut.Markup, StringComparison.Ordinal);
            Assert.Equal(1, inventory.Calls);
        });
    }

    [Fact]
    public async Task Scan_ManualEntryPreservesLeadingZeroAndShowsUnknownFlow()
    {
        using var context = CreateScanContext(out var scanner, out var lookup);
        var cut = context.Render<Scan>();
        cut.WaitForAssertion(() => Assert.Contains("Připraveno ke skenování", cut.Markup, StringComparison.Ordinal));
        await cut.Find("button.btn-light").ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        cut.Find("#manual-barcode").Change("001234");
        await cut.Find(".scanner-manual").SubmitAsync();
        cut.WaitForAssertion(() => Assert.Contains("Neznámý čárový kód", cut.Markup, StringComparison.Ordinal));
        Assert.Equal("001234", lookup.LastCode);
        Assert.True(scanner.PauseCalls > 0);
    }

    [Fact]
    public async Task Scan_ShowsUnsupportedCameraAndStopsOnDispose()
    {
        using var context = CreateScanContext(out var scanner, out _);
        scanner.StartError = new BarcodeScannerException(BarcodeScannerError.NotSupported, "Tento prohlížeč nepodporuje použití kamery.");
        var cut = context.Render<Scan>();
        cut.WaitForAssertion(() => Assert.Contains("nepodporuje použití kamery", cut.Markup, StringComparison.OrdinalIgnoreCase));
        await ((IAsyncDisposable)cut.Instance).DisposeAsync();
        cut.Dispose();
        Assert.True(scanner.StopCalls > 0);
        Assert.True(scanner.DisposeCalls > 0);
    }

    private static BunitContext CreateStockContext(out AppState state, out FakeInventoryCommand command)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        state = new AppState(); command = new FakeInventoryCommand();
        context.Services.AddSingleton(state);
        context.Services.AddSingleton<IInventoryCommandService>(command);
        context.Services.AddSingleton<ILocalPreferenceStore>(new FakePreferences());
        context.Services.AddSingleton(new ToastService());
        return context;
    }

    private static BunitContext CreateScanContext(out FakeBarcodeScanner scanner, out FakeBarcodeLookup lookup)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var state = new AppState();
        var membership = HouseholdSelectionTests.Membership("Domov", HouseholdRole.Member);
        state.SetMemberships([membership], membership);
        scanner = new FakeBarcodeScanner(); lookup = new FakeBarcodeLookup();
        context.Services.AddSingleton(state);
        context.Services.AddSingleton<IBarcodeScanner>(scanner);
        context.Services.AddSingleton<IBarcodeLookupService>(lookup);
        context.Services.AddSingleton<IBarcodeCatalogService>(new FakeBarcodeCatalog());
        context.Services.AddSingleton<IInventoryQueryService>(new EmptyInventoryQuery());
        context.Services.AddSingleton<IInventoryCommandService>(new FakeInventoryCommand());
        context.Services.AddSingleton<IShoppingListService>(new FakeShoppingList());
        context.Services.AddSingleton<ILocalPreferenceStore>(new FakePreferences());
        context.Services.AddSingleton(new ToastService());
        return context;
    }
}

internal sealed class FakeBarcodeScanner : IBarcodeScanner
{
    public event EventHandler<BarcodeScanResult>? Detected;
    public BarcodeScannerException? StartError { get; set; }
    public int PauseCalls { get; private set; }
    public int StopCalls { get; private set; }
    public int DisposeCalls { get; private set; }
    public void Emit(BarcodeScanResult result) => Detected?.Invoke(this, result);
    public Task<BarcodeScannerState> StartAsync(string videoElementId, BarcodeScannerOptions options, CancellationToken cancellationToken = default) => StartError is null ? Task.FromResult(new BarcodeScannerState(true, false, false, [])) : Task.FromException<BarcodeScannerState>(StartError);
    public Task PauseAsync(CancellationToken cancellationToken = default) { PauseCalls++; return Task.CompletedTask; }
    public Task ResumeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task StopAsync(CancellationToken cancellationToken = default) { StopCalls++; return Task.CompletedTask; }
    public Task<BarcodeScannerState> SwitchCameraAsync(string cameraId, CancellationToken cancellationToken = default) => Task.FromResult(new BarcodeScannerState(true, false, false, [], cameraId));
    public Task SetTorchAsync(bool enabled, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public ValueTask DisposeAsync() { DisposeCalls++; Detected = null; return ValueTask.CompletedTask; }
}

internal sealed class FakeBarcodeLookup : IBarcodeLookupService
{
    public string? LastCode { get; private set; }
    public Task<BarcodeLookupResult?> FindAsync(Guid householdId, string code, bool includeInactive = true, CancellationToken cancellationToken = default) { LastCode = code; return Task.FromResult<BarcodeLookupResult?>(null); }
}

internal sealed class FakeBarcodeCatalog : IBarcodeCatalogService
{
    public Task<IReadOnlyList<BarcodeProductChoice>> SearchProductsAsync(Guid householdId, string search, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<BarcodeProductChoice>>([]);
    public Task<BarcodeCatalogMutationResult> AttachAsync(AttachBarcodeRequest request, CancellationToken cancellationToken = default) => Task.FromResult(new BarcodeCatalogMutationResult(request.ProductId, Guid.NewGuid(), false));
    public Task<BarcodeCatalogMutationResult> CreateProductWithBarcodeAsync(CreateProductWithBarcodeRequest request, CancellationToken cancellationToken = default) => Task.FromResult(new BarcodeCatalogMutationResult(Guid.NewGuid(), Guid.NewGuid(), false));
}

internal sealed class FakeShoppingList : IShoppingListService
{
    public Task<ShoppingListSnapshot> GetAsync(Guid householdId, CancellationToken cancellationToken = default) => Task.FromResult(new ShoppingListSnapshot([], []));
    public Task<ShoppingListItem> AddAsync(AddShoppingItem item, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task SetCompletedAsync(Guid householdId, Guid itemId, bool completed, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteAsync(Guid householdId, Guid itemId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task CompleteForProductAsync(Guid householdId, Guid productId, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

internal sealed class FakeThumbnailService : IProductThumbnailService
{
    public string? LastRequestedStoragePath { get; private set; }
    public string CreateStoragePath(Guid householdId, Guid productId, string extension) => ThumbnailRules.CreateStoragePath(householdId, productId, Guid.NewGuid(), extension);
    public Task<string?> GetSignedUrlAsync(string? storagePath, CancellationToken cancellationToken = default) { LastRequestedStoragePath = storagePath; return Task.FromResult(storagePath); }
    public Task<string> ReplaceAsync(ThumbnailUpload upload, string? previousPath, CancellationToken cancellationToken = default) => Task.FromResult(string.Empty);
    public Task RemoveAsync(Guid householdId, Guid productId, string storagePath, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public void Invalidate(string storagePath) { }
}

internal sealed class FakePreferences : ILocalPreferenceStore
{
    private readonly Dictionary<string, string> values = [];
    public ValueTask<string?> GetValueAsync(string key, CancellationToken cancellationToken = default) => ValueTask.FromResult(values.GetValueOrDefault(key));
    public ValueTask SetValueAsync(string key, string value, CancellationToken cancellationToken = default) { values[key] = value; return ValueTask.CompletedTask; }
}

internal sealed class FakeInventoryCommand : IInventoryCommandService
{
    public List<InventoryChange> Changes { get; } = [];
    public Func<InventoryChange, InventoryChangeResult>? Handler { get; set; }
    public Task<InventoryChangeResult> ApplyAsync(InventoryChange change, CancellationToken cancellationToken = default)
    {
        Changes.Add(change);
        return Task.FromResult(Handler?.Invoke(change) ?? new InventoryChangeResult(Guid.NewGuid(), 3, false));
    }
}

internal sealed class EmptyInventoryQuery : IInventoryQueryService
{
    public int Calls { get; private set; }
    public Task<InventorySnapshot> GetInventoryAsync(Guid householdId, bool forceRefresh = false, CancellationToken cancellationToken = default) =>
        Task.FromResult(CreateSnapshot());
    private InventorySnapshot CreateSnapshot() { Calls++; return new([], [], DateTimeOffset.UtcNow); }
    public Task<PantryTracker.Core.Inventory.ProductDetail?> GetProductDetailAsync(Guid householdId, Guid productId, CancellationToken cancellationToken = default) => Task.FromResult<PantryTracker.Core.Inventory.ProductDetail?>(null);
    public void Invalidate(Guid householdId, Guid? productId = null) { }
}

internal sealed class EmptyHouseholdService : IHouseholdService
{
    public Task<IReadOnlyList<HouseholdMembership>> GetCurrentUserHouseholdsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<HouseholdMembership>>([]);
    public Task<HouseholdMembership> CreateWithDefaultsAsync(string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
