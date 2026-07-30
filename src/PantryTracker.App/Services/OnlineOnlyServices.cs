using PantryTracker.Core.Barcodes;
using PantryTracker.Core.Catalog;
using PantryTracker.Core.Synchronization;
using PantryTracker.Core.Thumbnails;

namespace PantryTracker.App.Services;

public sealed class ResilientBarcodeLookupService(IBarcodeLookupService remote, IOfflineDataStore store, AppState state) : IBarcodeLookupService
{
    public async Task<BarcodeLookupResult?> FindAsync(Guid householdId, string code, bool includeInactive = true, CancellationToken cancellationToken = default)
    {
        var normalized = BarcodeRules.Normalize(code);
        if (state.IsOnline)
        {
            var result = await remote.FindAsync(householdId, normalized, includeInactive, cancellationToken);
            if (result is not null)
            {
                var snapshot = await store.GetSnapshotAsync(householdId, cancellationToken);
                if (snapshot is not null)
                {
                    var barcodes = (snapshot.Barcodes ?? []).Where(item => item.Code != normalized).Append(result).ToArray();
                    await store.SaveSnapshotAsync(snapshot with { Barcodes = barcodes, SavedAt = DateTimeOffset.UtcNow }, cancellationToken);
                }
            }
            return result;
        }
        var cached = await store.GetSnapshotAsync(householdId, cancellationToken);
        return cached?.Barcodes?.FirstOrDefault(item => item.Code == normalized && (includeInactive || item.IsBarcodeActive));
    }
}

public sealed class OnlineOnlyBarcodeCatalogService(IBarcodeCatalogService remote, AppState state) : IBarcodeCatalogService
{
    public Task<IReadOnlyList<BarcodeProductChoice>> SearchProductsAsync(Guid householdId, string search, CancellationToken cancellationToken = default) => EnsureOnline(() => remote.SearchProductsAsync(householdId, search, cancellationToken));
    public Task<BarcodeCatalogMutationResult> AttachAsync(AttachBarcodeRequest request, CancellationToken cancellationToken = default) => EnsureOnline(() => remote.AttachAsync(request, cancellationToken));
    public Task<BarcodeCatalogMutationResult> CreateProductWithBarcodeAsync(CreateProductWithBarcodeRequest request, CancellationToken cancellationToken = default) => EnsureOnline(() => remote.CreateProductWithBarcodeAsync(request, cancellationToken));
    private Task<T> EnsureOnline<T>(Func<Task<T>> action) => state.IsOnline ? action() : Task.FromException<T>(new OfflineOperationNotAllowedException("Neznámý barcode nelze offline přiřadit ani vytvořit."));
}

public sealed class OnlineOnlyCatalogAdministrationService(ICatalogAdministrationService remote, AppState state) : ICatalogAdministrationService
{
    public Task<CatalogSnapshot> GetAsync(Guid householdId, CancellationToken cancellationToken = default) => state.IsOnline ? remote.GetAsync(householdId, cancellationToken) : Task.FromException<CatalogSnapshot>(new OfflineOperationNotAllowedException("Administrace katalogu vyžaduje připojení."));
    public Task SaveProductAsync(ProductEdit edit, CancellationToken cancellationToken = default) => EnsureOnline(() => remote.SaveProductAsync(edit, cancellationToken));
    public Task SaveBarcodeAsync(BarcodeEdit edit, CancellationToken cancellationToken = default) => EnsureOnline(() => remote.SaveBarcodeAsync(edit, cancellationToken));
    public Task SaveCategoryAsync(CategoryEdit edit, CancellationToken cancellationToken = default) => EnsureOnline(() => remote.SaveCategoryAsync(edit, cancellationToken));
    public Task SaveLocationAsync(LocationEdit edit, CancellationToken cancellationToken = default) => EnsureOnline(() => remote.SaveLocationAsync(edit, cancellationToken));
    private Task EnsureOnline(Func<Task> action) => state.IsOnline ? action() : Task.FromException(new OfflineOperationNotAllowedException("Administrativní změny vyžadují připojení."));
}

public sealed class OnlineOnlyProductThumbnailService(IProductThumbnailService remote, AppState state) : IProductThumbnailService
{
    public string CreateStoragePath(Guid householdId, Guid productId, string extension) => remote.CreateStoragePath(householdId, productId, extension);
    public Task<string?> GetSignedUrlAsync(string? storagePath, CancellationToken cancellationToken = default) => state.IsOnline ? remote.GetSignedUrlAsync(storagePath, cancellationToken) : Task.FromResult<string?>(null);
    public Task<string> ReplaceAsync(ThumbnailUpload upload, string? previousPath, CancellationToken cancellationToken = default) => state.IsOnline ? remote.ReplaceAsync(upload, previousPath, cancellationToken) : Task.FromException<string>(new OfflineOperationNotAllowedException("Nahrávání obrázků vyžaduje připojení."));
    public Task RemoveAsync(Guid householdId, Guid productId, string storagePath, CancellationToken cancellationToken = default) => state.IsOnline ? remote.RemoveAsync(householdId, productId, storagePath, cancellationToken) : Task.FromException(new OfflineOperationNotAllowedException("Odstranění obrázku vyžaduje připojení."));
    public void Invalidate(string storagePath) => remote.Invalidate(storagePath);
}
