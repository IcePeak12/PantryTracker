using System.Globalization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using PantryTracker.App;
using PantryTracker.App.Services;
using PantryTracker.Core.Authentication;
using PantryTracker.Core.Barcodes;
using PantryTracker.Core.Catalog;
using PantryTracker.Core.Households;
using PantryTracker.Core.Inventory;
using PantryTracker.Core.Shopping;
using PantryTracker.Core.Synchronization;
using PantryTracker.Core.Thumbnails;
using PantryTracker.Supabase.Authentication;
using PantryTracker.Supabase.Barcodes;
using PantryTracker.Supabase.Catalog;
using PantryTracker.Supabase.Configuration;
using PantryTracker.Supabase.Database;
using PantryTracker.Supabase.Households;
using PantryTracker.Supabase.Inventory;
using PantryTracker.Supabase.Shopping;
using PantryTracker.Supabase.Synchronization;
using PantryTracker.Supabase.Thumbnails;

var culture = CultureInfo.GetCultureInfo("cs-CZ");
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
if (builder.HostEnvironment.IsDevelopment())
{
    builder.Configuration.AddJsonFile("appsettings.Development.local.json", optional: true);
}
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var configuration = new SupabaseConfiguration();
builder.Configuration.GetSection(SupabaseConfiguration.SectionName).Bind(configuration);
builder.Services.AddSingleton(configuration);
builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddScoped(_ => new global::Supabase.Client(
    string.IsNullOrWhiteSpace(configuration.Url) ? "http://127.0.0.1:54321" : configuration.Url,
    string.IsNullOrWhiteSpace(configuration.PublishableKey) ? "not-configured" : configuration.PublishableKey,
    new global::Supabase.SupabaseOptions { AutoRefreshToken = true, AutoConnectRealtime = false }));

builder.Services.AddAuthorizationCore();
builder.Services.AddScoped<BrowserStorageService>();
builder.Services.AddScoped<ILocalPreferenceStore>(provider => provider.GetRequiredService<BrowserStorageService>());
builder.Services.AddScoped<ITokenSessionStore>(provider => provider.GetRequiredService<BrowserStorageService>());
builder.Services.AddScoped<IActiveHouseholdStore>(provider => provider.GetRequiredService<BrowserStorageService>());
builder.Services.AddScoped<IAuthenticationService, SupabaseAuthenticationService>();
builder.Services.AddScoped<IUserSessionAccessor>(provider => provider.GetRequiredService<IAuthenticationService>());
builder.Services.AddScoped<PantryAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(provider => provider.GetRequiredService<PantryAuthenticationStateProvider>());
builder.Services.AddScoped<ISupabaseRestClient, SupabaseRestClient>();
builder.Services.AddScoped<IHouseholdService, SupabaseHouseholdService>();
builder.Services.AddScoped<HouseholdSelectionService>();
builder.Services.AddScoped<SupabaseInventoryService>();
builder.Services.AddTransient<IBarcodeScanner, JavaScriptBarcodeScanner>();
builder.Services.AddScoped<SupabaseBarcodeService>();
builder.Services.AddScoped<SupabaseCatalogAdministrationService>();
builder.Services.AddScoped<SupabaseShoppingListService>();
builder.Services.AddTransient<IThumbnailProcessor, JavaScriptThumbnailProcessor>();
builder.Services.AddScoped<SupabaseProductThumbnailService>();
builder.Services.AddScoped<IOfflineDataStore, IndexedDbOfflineDataStore>();
builder.Services.AddScoped<IHouseholdRealtimeTransport, SupabaseHouseholdRealtimeTransport>();
builder.Services.AddScoped<IHouseholdRealtimeService, HouseholdRealtimeService>();
builder.Services.AddScoped<OfflineSyncService>(provider => new OfflineSyncService(
    provider.GetRequiredService<IOfflineDataStore>(), provider.GetRequiredService<SupabaseInventoryService>(),
    provider.GetRequiredService<SupabaseInventoryService>(), provider.GetRequiredService<IAuthenticationService>(),
    provider.GetRequiredService<AppState>(), provider.GetRequiredService<ToastService>()));
builder.Services.AddScoped<IOfflineSyncService>(provider => provider.GetRequiredService<OfflineSyncService>());
builder.Services.AddScoped<IInventoryQueryService>(provider => new ResilientInventoryQueryService(
    provider.GetRequiredService<SupabaseInventoryService>(), provider.GetRequiredService<IOfflineDataStore>(),
    provider.GetRequiredService<IOfflineSyncService>(), provider.GetRequiredService<AppState>()));
builder.Services.AddScoped<IInventoryCommandService>(provider => new ResilientInventoryCommandService(
    provider.GetRequiredService<SupabaseInventoryService>(), provider.GetRequiredService<IOfflineSyncService>(),
    provider.GetRequiredService<IHouseholdRealtimeService>(), provider.GetRequiredService<AppState>()));
builder.Services.AddScoped<IShoppingListService>(provider => new ResilientShoppingListService(
    provider.GetRequiredService<SupabaseShoppingListService>(), provider.GetRequiredService<IOfflineDataStore>(), provider.GetRequiredService<AppState>()));
builder.Services.AddScoped<IBarcodeLookupService>(provider => new ResilientBarcodeLookupService(
    provider.GetRequiredService<SupabaseBarcodeService>(), provider.GetRequiredService<IOfflineDataStore>(), provider.GetRequiredService<AppState>()));
builder.Services.AddScoped<IBarcodeCatalogService>(provider => new OnlineOnlyBarcodeCatalogService(provider.GetRequiredService<SupabaseBarcodeService>(), provider.GetRequiredService<AppState>()));
builder.Services.AddScoped<ICatalogAdministrationService>(provider => new OnlineOnlyCatalogAdministrationService(provider.GetRequiredService<SupabaseCatalogAdministrationService>(), provider.GetRequiredService<AppState>()));
builder.Services.AddScoped<IProductThumbnailService>(provider => new OnlineOnlyProductThumbnailService(provider.GetRequiredService<SupabaseProductThumbnailService>(), provider.GetRequiredService<AppState>()));
builder.Services.AddScoped<AppState>();
builder.Services.AddScoped<HouseholdBootstrapper>();
builder.Services.AddScoped<ToastService>();

await builder.Build().RunAsync();
