namespace PantryTracker.Core.Barcodes;

public enum BarcodeFormat
{
    Unknown,
    Ean13,
    Ean8,
    UpcA,
    UpcE,
    Code128
}

public enum BarcodeScannerError
{
    None,
    PermissionDenied,
    NotSupported,
    InsecureContext,
    CameraUnavailable,
    Unknown
}

public sealed record BarcodeCamera(string DeviceId, string Label);

public sealed record BarcodeScannerOptions(
    string? CameraId = null,
    int IdealWidth = 1280,
    int IdealHeight = 720,
    int DebounceMilliseconds = 1500,
    int CooldownMilliseconds = 900,
    bool Vibrate = true,
    bool Sound = false);

public sealed record BarcodeScanResult(
    string RawText,
    string NormalizedText,
    BarcodeFormat Format,
    DateTimeOffset Timestamp,
    bool HasValidChecksum);

public sealed record BarcodeScannerState(
    bool IsRunning,
    bool IsPaused,
    bool IsTorchAvailable,
    IReadOnlyList<BarcodeCamera> Cameras,
    string? ActiveCameraId = null);

public sealed class BarcodeScannerException(BarcodeScannerError error, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public BarcodeScannerError Error { get; } = error;
}

public interface IBarcodeScanner : IAsyncDisposable
{
    event EventHandler<BarcodeScanResult>? Detected;
    Task<BarcodeScannerState> StartAsync(string videoElementId, BarcodeScannerOptions options, CancellationToken cancellationToken = default);
    Task PauseAsync(CancellationToken cancellationToken = default);
    Task ResumeAsync(CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
    Task<BarcodeScannerState> SwitchCameraAsync(string cameraId, CancellationToken cancellationToken = default);
    Task SetTorchAsync(bool enabled, CancellationToken cancellationToken = default);
}

public static class BarcodeRules
{
    public static string Normalize(string? value) => (value ?? string.Empty).Trim().Replace(" ", string.Empty, StringComparison.Ordinal);

    public static BarcodeFormat ParseFormat(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "EAN_13" or "EAN-13" => BarcodeFormat.Ean13,
        "EAN_8" or "EAN-8" => BarcodeFormat.Ean8,
        "UPC_A" or "UPC-A" => BarcodeFormat.UpcA,
        "UPC_E" or "UPC-E" => BarcodeFormat.UpcE,
        "CODE_128" or "CODE 128" or "CODE-128" => BarcodeFormat.Code128,
        _ => BarcodeFormat.Unknown
    };

    public static string ToDatabaseValue(BarcodeFormat format) => format switch
    {
        BarcodeFormat.Ean13 => "EAN-13",
        BarcodeFormat.Ean8 => "EAN-8",
        BarcodeFormat.UpcA => "UPC-A",
        BarcodeFormat.UpcE => "UPC-E",
        BarcodeFormat.Code128 => "Code 128",
        _ => "Unknown"
    };

    public static bool HasValidChecksum(string code, BarcodeFormat format)
    {
        var normalized = Normalize(code);
        var expectedLength = format switch
        {
            BarcodeFormat.Ean13 => 13,
            BarcodeFormat.Ean8 => 8,
            BarcodeFormat.UpcA => 12,
            _ => 0
        };
        if (expectedLength == 0 || normalized.Length != expectedLength || normalized.Any(character => character is < '0' or > '9'))
        {
            return format is BarcodeFormat.UpcE or BarcodeFormat.Code128 or BarcodeFormat.Unknown;
        }

        var sum = 0;
        for (var index = 0; index < normalized.Length - 1; index++)
        {
            var digit = normalized[index] - '0';
            var weight = ((normalized.Length - 1 - index) % 2 == 1) ? 3 : 1;
            sum += digit * weight;
        }
        var checksum = (10 - sum % 10) % 10;
        return checksum == normalized[^1] - '0';
    }

    public static BarcodeScanResult CreateResult(string rawText, string? format, DateTimeOffset timestamp)
    {
        var normalized = Normalize(rawText);
        var parsedFormat = ParseFormat(format);
        if (parsedFormat == BarcodeFormat.Unknown && normalized.All(character => character is >= '0' and <= '9'))
        {
            parsedFormat = normalized.Length switch { 13 => BarcodeFormat.Ean13, 12 => BarcodeFormat.UpcA, 8 => BarcodeFormat.Ean8, _ => BarcodeFormat.Unknown };
        }
        return new BarcodeScanResult(rawText, normalized, parsedFormat, timestamp, HasValidChecksum(normalized, parsedFormat));
    }
}

public sealed class BarcodeResultGate(TimeSpan debounce, TimeSpan cooldown)
{
    private readonly Dictionary<string, DateTimeOffset> seen = new(StringComparer.Ordinal);
    private DateTimeOffset cooldownUntil;
    private bool stopped;

    public bool TryAccept(BarcodeScanResult result)
    {
        if (stopped || result.Timestamp < cooldownUntil || string.IsNullOrEmpty(result.NormalizedText)) return false;
        if (seen.TryGetValue(result.NormalizedText, out var last) && result.Timestamp - last < debounce) return false;
        seen[result.NormalizedText] = result.Timestamp;
        cooldownUntil = result.Timestamp + cooldown;
        foreach (var old in seen.Where(item => result.Timestamp - item.Value >= debounce).Select(item => item.Key).ToArray()) seen.Remove(old);
        return true;
    }

    public void Stop() { stopped = true; seen.Clear(); }
    public void Resume() => stopped = false;
}
