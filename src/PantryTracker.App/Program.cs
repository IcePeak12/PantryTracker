using System.Globalization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using PantryTracker.App;
using PantryTracker.App.Services;
using PantryTracker.Core.Authentication;
using PantryTracker.Core.Households;
using PantryTracker.Core.Inventory;
using PantryTracker.Supabase.Authentication;
using PantryTracker.Supabase.Configuration;
using PantryTracker.Supabase.Database;
using PantryTracker.Supabase.Households;
using PantryTracker.Supabase.Inventory;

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
builder.Services.AddScoped<IInventoryQueryService>(provider => provider.GetRequiredService<SupabaseInventoryService>());
builder.Services.AddScoped<IInventoryCommandService>(provider => provider.GetRequiredService<SupabaseInventoryService>());
builder.Services.AddScoped<AppState>();
builder.Services.AddScoped<HouseholdBootstrapper>();
builder.Services.AddScoped<ToastService>();

await builder.Build().RunAsync();
