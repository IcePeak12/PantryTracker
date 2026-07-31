namespace PantryTracker.Core.Thumbnails;

public sealed record ProcessedThumbnail(byte[] Data, string ContentType, string Extension, string PreviewUrl);
public sealed record ThumbnailUpload(Guid HouseholdId, Guid ProductId, ProcessedThumbnail Thumbnail);

public interface IThumbnailProcessor
{
    Task<ProcessedThumbnail> ProcessAsync(object browserFile, CancellationToken cancellationToken = default);
}

public interface IProductThumbnailService
{
    string CreateStoragePath(Guid householdId, Guid productId, string extension);
    Task<string?> GetSignedUrlAsync(string? storagePath, CancellationToken cancellationToken = default);
    Task<string> ReplaceAsync(ThumbnailUpload upload, string? previousPath, CancellationToken cancellationToken = default);
    Task RemoveAsync(Guid householdId, Guid productId, string storagePath, CancellationToken cancellationToken = default);
    void Invalidate(string storagePath);
}

public static class ThumbnailRules
{
    public const long MaximumInputBytes = 10 * 1024 * 1024;
    public static readonly ISet<string> AllowedTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp", "image/heic", "image/heif" };

    public static void Validate(string contentType, long length)
    {
        if (!AllowedTypes.Contains(contentType)) throw new ArgumentException("Použijte obrázek JPEG, PNG, WebP, HEIC nebo HEIF.", nameof(contentType));
        if (length <= 0 || length > MaximumInputBytes) throw new ArgumentOutOfRangeException(nameof(length), "Obrázek může mít nejvýše 10 MB.");
    }

    public static string CreateStoragePath(Guid householdId, Guid productId, Guid fileId, string extension) =>
        $"{householdId:D}/{productId:D}/{fileId:N}.{extension.TrimStart('.').ToLowerInvariant()}";
}
