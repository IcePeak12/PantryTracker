using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using PantryTracker.App.Components;
using PantryTracker.App.Pages;
using PantryTracker.App.Services;
using PantryTracker.Core.Households;
using PantryTracker.Core.Inventory;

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
        var product = InventoryRulesTests.Product("Rýže", 3, [new(Guid.NewGuid(), "Spíž", 2), new(Guid.NewGuid(), "Sklep", 1)]);
        var cut = context.Render<ProductCard>(parameters => parameters.Add(item => item.Product, product));
        Assert.Contains("Spíž 2", cut.Markup, StringComparison.Ordinal);
        Assert.NotNull(cut.Find("button[aria-label='Přidat Rýže']"));
        Assert.NotNull(cut.Find("button[aria-label='Odebrat Rýže']"));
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
    public Task<InventorySnapshot> GetInventoryAsync(Guid householdId, bool forceRefresh = false, CancellationToken cancellationToken = default) =>
        Task.FromResult(new InventorySnapshot([], [], DateTimeOffset.UtcNow));
    public Task<PantryTracker.Core.Inventory.ProductDetail?> GetProductDetailAsync(Guid householdId, Guid productId, CancellationToken cancellationToken = default) => Task.FromResult<PantryTracker.Core.Inventory.ProductDetail?>(null);
    public void Invalidate(Guid householdId, Guid? productId = null) { }
}

internal sealed class EmptyHouseholdService : IHouseholdService
{
    public Task<IReadOnlyList<HouseholdMembership>> GetCurrentUserHouseholdsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<HouseholdMembership>>([]);
    public Task<HouseholdMembership> CreateWithDefaultsAsync(string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
