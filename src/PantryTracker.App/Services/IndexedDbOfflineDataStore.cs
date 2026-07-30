using Microsoft.JSInterop;
using PantryTracker.Core.Synchronization;

namespace PantryTracker.App.Services;

public sealed class IndexedDbOfflineDataStore(IJSRuntime jsRuntime) : IOfflineDataStore, IAsyncDisposable
{
    private IJSObjectReference? module;
    private async ValueTask<IJSObjectReference> ModuleAsync(CancellationToken cancellationToken) => module ??= await jsRuntime.InvokeAsync<IJSObjectReference>("import", cancellationToken, "./js/app.bundle.js");
    public async Task<OfflineHouseholdSnapshot?> GetSnapshotAsync(Guid householdId, CancellationToken cancellationToken = default) => await (await ModuleAsync(cancellationToken)).InvokeAsync<OfflineHouseholdSnapshot?>("offlineGetSnapshot", cancellationToken, householdId);
    public async Task SaveSnapshotAsync(OfflineHouseholdSnapshot snapshot, CancellationToken cancellationToken = default) => await (await ModuleAsync(cancellationToken)).InvokeVoidAsync("offlineSaveSnapshot", cancellationToken, snapshot);
    public async Task<IReadOnlyList<OfflineInventoryOperation>> GetOperationsAsync(CancellationToken cancellationToken = default) => await (await ModuleAsync(cancellationToken)).InvokeAsync<OfflineInventoryOperation[]>("offlineGetOperations", cancellationToken);
    public async Task SaveOperationAsync(OfflineInventoryOperation operation, CancellationToken cancellationToken = default) => await (await ModuleAsync(cancellationToken)).InvokeVoidAsync("offlineSaveOperation", cancellationToken, operation);
    public async Task DeleteOperationAsync(Guid clientOperationId, CancellationToken cancellationToken = default) => await (await ModuleAsync(cancellationToken)).InvokeVoidAsync("offlineDeleteOperation", cancellationToken, clientOperationId);
    public async ValueTask DisposeAsync() { if (module is not null) { try { await module.DisposeAsync(); } catch (JSDisconnectedException) { } } }
}
