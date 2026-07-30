using Microsoft.JSInterop;
using PantryTracker.Core.Barcodes;

namespace PantryTracker.App.Services;

public sealed class JavaScriptBarcodeScanner(IJSRuntime jsRuntime) : IBarcodeScanner
{
    private IJSObjectReference? module;
    private IJSObjectReference? scanner;
    private DotNetObjectReference<JavaScriptBarcodeScanner>? reference;
    private BarcodeScannerError lastError;
    private bool stopped = true;
    private bool disposed;

    public event EventHandler<BarcodeScanResult>? Detected;

    public async Task<BarcodeScannerState> StartAsync(string videoElementId, BarcodeScannerOptions options, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        module ??= await jsRuntime.InvokeAsync<IJSObjectReference>("import", cancellationToken, "./js/app.bundle.js");
        reference ??= DotNetObjectReference.Create(this);
        scanner ??= await module.InvokeAsync<IJSObjectReference>("createBarcodeScanner", cancellationToken, reference);
        lastError = BarcodeScannerError.None;
        stopped = false;
        try
        {
            return await scanner.InvokeAsync<BarcodeScannerState>("start", cancellationToken, videoElementId, options);
        }
        catch (JSException exception)
        {
            stopped = true;
            var error = lastError is BarcodeScannerError.None ? MapError(exception.Message) : lastError;
            throw new BarcodeScannerException(error, GetMessage(error), exception);
        }
    }

    public Task PauseAsync(CancellationToken cancellationToken = default) => InvokeAsync("pause", cancellationToken);
    public Task ResumeAsync(CancellationToken cancellationToken = default) => InvokeAsync("resume", cancellationToken);

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        stopped = true;
        if (scanner is not null) await scanner.InvokeVoidAsync("stop", cancellationToken);
    }

    public async Task<BarcodeScannerState> SwitchCameraAsync(string cameraId, CancellationToken cancellationToken = default)
    {
        if (scanner is null) throw new InvalidOperationException("Skener není spuštěný.");
        return await scanner.InvokeAsync<BarcodeScannerState>("switchCamera", cancellationToken, cameraId);
    }

    public Task SetTorchAsync(bool enabled, CancellationToken cancellationToken = default) => InvokeAsync("setTorch", cancellationToken, enabled);

    [JSInvokable]
    public void OnBarcodeDetected(string rawText, string normalizedText, string format, string timestamp)
    {
        if (stopped || disposed) return;
        var result = BarcodeRules.CreateResult(rawText, format, DateTimeOffset.TryParse(timestamp, out var parsed) ? parsed : DateTimeOffset.UtcNow);
        if (!string.Equals(result.NormalizedText, normalizedText, StringComparison.Ordinal)) return;
        Detected?.Invoke(this, result);
    }

    [JSInvokable]
    public void OnScannerError(string code) => lastError = MapError(code);

    private async Task InvokeAsync(string method, CancellationToken cancellationToken, params object[] arguments)
    {
        if (scanner is null || stopped) return;
        await scanner.InvokeVoidAsync(method, cancellationToken, arguments);
    }

    private static BarcodeScannerError MapError(string value) => value switch
    {
        var text when text.Contains("permission-denied", StringComparison.OrdinalIgnoreCase) || text.Contains("NotAllowedError", StringComparison.OrdinalIgnoreCase) => BarcodeScannerError.PermissionDenied,
        var text when text.Contains("insecure-context", StringComparison.OrdinalIgnoreCase) => BarcodeScannerError.InsecureContext,
        var text when text.Contains("not-supported", StringComparison.OrdinalIgnoreCase) => BarcodeScannerError.NotSupported,
        var text when text.Contains("camera-unavailable", StringComparison.OrdinalIgnoreCase) || text.Contains("NotFoundError", StringComparison.OrdinalIgnoreCase) => BarcodeScannerError.CameraUnavailable,
        _ => BarcodeScannerError.Unknown
    };

    private static string GetMessage(BarcodeScannerError error) => error switch
    {
        BarcodeScannerError.PermissionDenied => "Přístup ke kameře byl zamítnut. Povolte jej v nastavení prohlížeče.",
        BarcodeScannerError.InsecureContext => "Kamera vyžaduje zabezpečené HTTPS připojení nebo localhost.",
        BarcodeScannerError.NotSupported => "Tento prohlížeč nepodporuje použití kamery.",
        BarcodeScannerError.CameraUnavailable => "Nebyla nalezena použitelná kamera.",
        _ => "Skener se nepodařilo spustit."
    };

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        stopped = true;
        Detected = null;
        if (scanner is not null)
        {
            try { await scanner.InvokeVoidAsync("dispose"); }
            catch (JSDisconnectedException) { }
            await scanner.DisposeAsync();
        }
        reference?.Dispose();
        if (module is not null) await module.DisposeAsync();
    }
}
