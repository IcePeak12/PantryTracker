using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using PantryTracker.Core.Thumbnails;

namespace PantryTracker.App.Services;

public sealed class JavaScriptThumbnailProcessor(IJSRuntime jsRuntime) : IThumbnailProcessor, IAsyncDisposable
{
    private IJSObjectReference? module;

    public async Task<ProcessedThumbnail> ProcessAsync(object browserFile, CancellationToken cancellationToken = default)
    {
        if (browserFile is not IBrowserFile file) throw new ArgumentException("Očekáván soubor z prohlížeče.", nameof(browserFile));
        ThumbnailRules.Validate(file.ContentType, file.Size);
        module ??= await jsRuntime.InvokeAsync<IJSObjectReference>("import", cancellationToken, "./js/app.bundle.js");
        await using var stream = file.OpenReadStream(ThumbnailRules.MaximumInputBytes, cancellationToken);
        using var reference = new DotNetStreamReference(stream);
        return await module.InvokeAsync<ProcessedThumbnail>("processThumbnail", cancellationToken, reference, file.ContentType, file.Size);
    }

    public async ValueTask DisposeAsync() { if (module is not null) await module.DisposeAsync(); }
}
