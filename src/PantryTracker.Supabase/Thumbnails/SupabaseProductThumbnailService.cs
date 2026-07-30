using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using PantryTracker.Core.Thumbnails;
using PantryTracker.Supabase.Configuration;
using PantryTracker.Supabase.Database;

namespace PantryTracker.Supabase.Thumbnails;

public sealed class SupabaseProductThumbnailService(HttpClient http, global::Supabase.Client client, SupabaseConfiguration configuration, ISupabaseRestClient rest, ILogger<SupabaseProductThumbnailService> logger) : IProductThumbnailService
{
    private static readonly Action<ILogger, Guid, Exception?> LogOrphanCleanupFailure = LoggerMessage.Define<Guid>(LogLevel.Warning, new EventId(2101, "ThumbnailOrphanCleanupFailure"), "Nepodařilo se uklidit nový osiřelý thumbnail pro produkt {ProductId}.");
    private static readonly Action<ILogger, Guid, Exception?> LogPreviousCleanupFailure = LoggerMessage.Define<Guid>(LogLevel.Warning, new EventId(2102, "ThumbnailPreviousCleanupFailure"), "Nepodařilo se odstranit nahrazený thumbnail produktu {ProductId}.");
    private readonly Dictionary<string, (string Url, DateTimeOffset RefreshAt)> cache = new(StringComparer.Ordinal);

    public string CreateStoragePath(Guid householdId, Guid productId, string extension) => ThumbnailRules.CreateStoragePath(householdId, productId, Guid.NewGuid(), extension);

    public async Task<string?> GetSignedUrlAsync(string? storagePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(storagePath)) return null;
        if (cache.TryGetValue(storagePath, out var cached) && cached.RefreshAt > DateTimeOffset.UtcNow) return cached.Url;
        using var request = CreateRequest(HttpMethod.Post, $"storage/v1/object/sign/product-thumbnails/{EscapePath(storagePath)}");
        request.Content = JsonContent.Create(new { expiresIn = 300 });
        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var value = await response.Content.ReadFromJsonAsync<SignedUrl>(cancellationToken: cancellationToken) ?? throw new InvalidOperationException("Storage nevrátil podepsanou URL.");
        var url = value.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? value.Url : configuration.Url.TrimEnd('/') + "/storage/v1" + value.Url;
        cache[storagePath] = (url, DateTimeOffset.UtcNow.AddMinutes(4));
        return url;
    }

    public async Task<string> ReplaceAsync(ThumbnailUpload upload, string? previousPath, CancellationToken cancellationToken = default)
    {
        var path = CreateStoragePath(upload.HouseholdId, upload.ProductId, upload.Thumbnail.Extension);
        await UploadAsync(path, upload.Thumbnail, cancellationToken);
        try { await rest.RpcAsync<object>("set_product_thumbnail_path", new { p_household_id = upload.HouseholdId, p_product_id = upload.ProductId, p_thumbnail_path = path }, cancellationToken); }
        catch
        {
            try { await DeleteObjectAsync(path, cancellationToken); }
            catch (Exception cleanupError) { LogOrphanCleanupFailure(logger, upload.ProductId, cleanupError); }
            throw;
        }
        if (!string.IsNullOrWhiteSpace(previousPath))
        {
            try { await DeleteObjectAsync(previousPath, cancellationToken); }
            catch (Exception cleanupError) { LogPreviousCleanupFailure(logger, upload.ProductId, cleanupError); }
            Invalidate(previousPath);
        }
        return path;
    }

    public async Task RemoveAsync(Guid householdId, Guid productId, string storagePath, CancellationToken cancellationToken = default)
    {
        await rest.RpcAsync<object>("set_product_thumbnail_path", new { p_household_id = householdId, p_product_id = productId, p_thumbnail_path = (string?)null }, cancellationToken);
        await DeleteObjectAsync(storagePath, cancellationToken);
        Invalidate(storagePath);
    }

    public void Invalidate(string storagePath) => cache.Remove(storagePath);

    private async Task UploadAsync(string path, ProcessedThumbnail thumbnail, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Post, $"storage/v1/object/product-thumbnails/{EscapePath(path)}");
        request.Headers.Add("x-upsert", "false");
        request.Content = new ByteArrayContent(thumbnail.Data);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(thumbnail.ContentType);
        using var response = await http.SendAsync(request, cancellationToken); response.EnsureSuccessStatusCode();
    }

    private async Task DeleteObjectAsync(string path, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Delete, $"storage/v1/object/product-thumbnails/{EscapePath(path)}");
        using var response = await http.SendAsync(request, cancellationToken); response.EnsureSuccessStatusCode();
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string relative)
    {
        configuration.Validate();
        var request = new HttpRequestMessage(method, new Uri(new Uri(configuration.Url.TrimEnd('/') + "/"), relative));
        request.Headers.Add("apikey", configuration.PublishableKey);
        var token = client.Auth.CurrentSession?.AccessToken;
        if (!string.IsNullOrWhiteSpace(token)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }
    private static string EscapePath(string path) => string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
    private sealed record SignedUrl([property: JsonPropertyName("signedURL")] string Url);
}
