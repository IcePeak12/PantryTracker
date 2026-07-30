using PantryTracker.App.Services;
using PantryTracker.Core.Authentication;
using PantryTracker.Core.Common;
using PantryTracker.Supabase.Authentication;
using PantryTracker.Supabase.Configuration;

namespace PantryTracker.Tests;

public sealed class AuthenticationTests
{
    [Fact]
    public async Task AuthenticationState_IsAnonymousWithoutSession()
    {
        using var auth = new FakeAuthenticationService();
        using var provider = new PantryAuthenticationStateProvider(auth);
        var state = await provider.GetAuthenticationStateAsync();
        Assert.False(state.User.Identity?.IsAuthenticated);
    }

    [Fact]
    public async Task AuthenticationState_ContainsSignedInUser()
    {
        using var auth = new FakeAuthenticationService { User = new(Guid.NewGuid(), "test@example.cz", "Test") };
        using var provider = new PantryAuthenticationStateProvider(auth);
        var state = await provider.GetAuthenticationStateAsync();
        Assert.True(state.User.Identity?.IsAuthenticated);
        Assert.Equal("test@example.cz", state.User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value);
    }

    [Fact]
    public async Task SignOut_ClearsFakeSession()
    {
        using var auth = new FakeAuthenticationService { User = new(Guid.NewGuid(), "test@example.cz", "Test") };
        await auth.SignOutAsync();
        Assert.False(auth.IsAuthenticated);
    }

    [Fact]
    public void Configuration_ExplainsMissingValues()
    {
        var exception = Assert.Throws<ConfigurationException>(() => new SupabaseConfiguration().Validate());
        Assert.Contains("Supabase", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Configuration_RejectsServiceRoleMarker() =>
        Assert.Throws<ConfigurationException>(() => new SupabaseConfiguration { Url = "https://example.supabase.co", PublishableKey = "service_role secret" }.Validate());

    [Fact]
    public void Configuration_RejectsSecretKeyPrefix() =>
        Assert.Throws<ConfigurationException>(() => new SupabaseConfiguration { Url = "https://example.supabase.co", PublishableKey = "sb_secret_example" }.Validate());

    [Fact]
    public void AuthenticationError_IsMappedToCzechMessage()
    {
        var message = SupabaseAuthenticationService.MapError(new InvalidOperationException("invalid login credentials"));
        Assert.Equal("Nesprávný e-mail nebo heslo.", message);
    }

    [Fact]
    public void AuthenticationService_HasNoLoggerDependencyThatCouldCaptureTokens()
    {
        var parameters = typeof(SupabaseAuthenticationService).GetConstructors().Single().GetParameters();
        Assert.DoesNotContain(parameters, parameter => parameter.ParameterType.Name.Contains("Logger", StringComparison.Ordinal));
    }
}

internal sealed class FakeAuthenticationService : IAuthenticationService, IDisposable
{
    public ApplicationUser? User { get; set; }
    public ApplicationUser? CurrentUser => User;
    public bool IsAuthenticated => User is not null;
    public bool IsRestoring { get; private set; }
    public event EventHandler? SessionChanged;
    public Task<AuthenticationResult> RegisterAsync(string email, string password, CancellationToken cancellationToken = default) => Task.FromResult(AuthenticationResult.Success(User));
    public Task<AuthenticationResult> SignInAsync(string email, string password, CancellationToken cancellationToken = default) => Task.FromResult(AuthenticationResult.Success(User));
    public Task SignOutAsync(CancellationToken cancellationToken = default) { User = null; SessionChanged?.Invoke(this, EventArgs.Empty); return Task.CompletedTask; }
    public Task<AuthenticationResult> RestoreSessionAsync(CancellationToken cancellationToken = default) { IsRestoring = false; return Task.FromResult(AuthenticationResult.Success(User)); }
    public Task<AuthenticationResult> RefreshSessionAsync(CancellationToken cancellationToken = default) => Task.FromResult(AuthenticationResult.Success(User));
    public Task<AuthenticationResult> CompleteCallbackAsync(string accessToken, string refreshToken, CancellationToken cancellationToken = default) => Task.FromResult(AuthenticationResult.Success(User));
    public Task<AuthenticationResult> RequestPasswordResetAsync(string email, Uri redirectTo, CancellationToken cancellationToken = default) => Task.FromResult(AuthenticationResult.Success(null));
    public void Dispose() { }
}
