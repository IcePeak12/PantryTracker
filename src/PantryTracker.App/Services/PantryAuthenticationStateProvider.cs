using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using PantryTracker.Core.Authentication;

namespace PantryTracker.App.Services;

public sealed class PantryAuthenticationStateProvider : AuthenticationStateProvider, IDisposable
{
    private static readonly ClaimsPrincipal Anonymous = new(new ClaimsIdentity());
    private readonly IAuthenticationService authentication;
    private readonly TaskCompletionSource<AuthenticationResult> restoration =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int restorationStarted;

    public PantryAuthenticationStateProvider(IAuthenticationService authentication)
    {
        this.authentication = authentication;
        authentication.SessionChanged += HandleSessionChanged;
    }

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        if (Interlocked.CompareExchange(ref restorationStarted, 1, 0) == 0)
        {
            _ = RestoreAfterInitialRenderAsync();
        }
        await restoration.Task;
        return new AuthenticationState(CreatePrincipal(authentication.CurrentUser));
    }

    private async Task RestoreAfterInitialRenderAsync()
    {
        try
        {
            // The completion source already exists when Supabase can synchronously raise
            // SessionChanged, so every observer waits for the same restoration attempt.
            await Task.Yield();
            restoration.TrySetResult(await authentication.RestoreSessionAsync());
        }
        catch (OperationCanceledException exception)
        {
            restoration.TrySetCanceled(exception.CancellationToken);
        }
        catch (Exception exception)
        {
            restoration.TrySetException(exception);
        }
    }

    private void HandleSessionChanged(object? sender, EventArgs eventArgs) =>
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());

    private static ClaimsPrincipal CreatePrincipal(ApplicationUser? user)
    {
        if (user is null) return Anonymous;
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString("D")),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Name, user.DisplayName)
        ], "Supabase");
        return new ClaimsPrincipal(identity);
    }

    public void Dispose() => authentication.SessionChanged -= HandleSessionChanged;
}
