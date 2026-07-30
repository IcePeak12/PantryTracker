using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using PantryTracker.Core.Authentication;

namespace PantryTracker.App.Services;

public sealed class PantryAuthenticationStateProvider : AuthenticationStateProvider, IDisposable
{
    private static readonly ClaimsPrincipal Anonymous = new(new ClaimsIdentity());
    private readonly IAuthenticationService authentication;
    private Task<AuthenticationResult>? restoration;
    private bool restorationStarted;

    public PantryAuthenticationStateProvider(IAuthenticationService authentication)
    {
        this.authentication = authentication;
        authentication.SessionChanged += HandleSessionChanged;
    }

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        if (!restorationStarted)
        {
            restorationStarted = true;
            restoration = authentication.RestoreSessionAsync();
        }
        if (restoration is not null) await restoration;
        return new AuthenticationState(CreatePrincipal(authentication.CurrentUser));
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
