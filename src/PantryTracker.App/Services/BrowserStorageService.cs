using System.Text.Json;
using Microsoft.JSInterop;
using PantryTracker.Core.Authentication;
using PantryTracker.Core.Households;

namespace PantryTracker.App.Services;

public interface ILocalPreferenceStore
{
    ValueTask<string?> GetValueAsync(string key, CancellationToken cancellationToken = default);
    ValueTask SetValueAsync(string key, string value, CancellationToken cancellationToken = default);
}

public sealed class BrowserStorageService(IJSRuntime jsRuntime) : ITokenSessionStore, IActiveHouseholdStore, ILocalPreferenceStore, IAsyncDisposable
{
    private IJSObjectReference? module;

    public async ValueTask<PersistedSession?> GetAsync(CancellationToken cancellationToken = default)
    {
        var value = await (await GetModuleAsync()).InvokeAsync<string?>("storageGet", cancellationToken, "pantry.auth.session");
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!value.StartsWith('{'))
        {
            var parts = value.Split('|', 2);
            return parts.Length == 2 ? new PersistedSession(parts[0], parts[1]) : null;
        }

        try
        {
            return JsonSerializer.Deserialize<PersistedSession>(value);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async ValueTask SaveAsync(PersistedSession session, CancellationToken cancellationToken = default) =>
        await (await GetModuleAsync()).InvokeVoidAsync("storageSet", cancellationToken, "pantry.auth.session", JsonSerializer.Serialize(session));

    async ValueTask ITokenSessionStore.ClearAsync(CancellationToken cancellationToken) =>
        await (await GetModuleAsync()).InvokeVoidAsync("storageRemove", cancellationToken, "pantry.auth.session");

    async ValueTask<Guid?> IActiveHouseholdStore.GetAsync(CancellationToken cancellationToken)
    {
        var value = await (await GetModuleAsync()).InvokeAsync<string?>("storageGet", cancellationToken, "pantry.active-household");
        return Guid.TryParse(value, out var id) ? id : null;
    }

    async ValueTask IActiveHouseholdStore.SetAsync(Guid householdId, CancellationToken cancellationToken) =>
        await (await GetModuleAsync()).InvokeVoidAsync("storageSet", cancellationToken, "pantry.active-household", householdId.ToString("D"));

    async ValueTask IActiveHouseholdStore.ClearAsync(CancellationToken cancellationToken) =>
        await (await GetModuleAsync()).InvokeVoidAsync("storageRemove", cancellationToken, "pantry.active-household");

    public async ValueTask<string?> GetValueAsync(string key, CancellationToken cancellationToken = default) =>
        await (await GetModuleAsync()).InvokeAsync<string?>("storageGet", cancellationToken, key);

    public async ValueTask SetValueAsync(string key, string value, CancellationToken cancellationToken = default) =>
        await (await GetModuleAsync()).InvokeVoidAsync("storageSet", cancellationToken, key, value);

    private async ValueTask<IJSObjectReference> GetModuleAsync() =>
        module ??= await jsRuntime.InvokeAsync<IJSObjectReference>("import", "./js/app.bundle.js");

    public async ValueTask DisposeAsync()
    {
        if (module is not null)
        {
            try { await module.DisposeAsync(); }
            catch (JSDisconnectedException) { }
        }
    }
}
