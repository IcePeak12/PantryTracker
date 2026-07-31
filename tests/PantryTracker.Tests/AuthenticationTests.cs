using System.Net;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using PantryTracker.App.Services;
using PantryTracker.Core.Authentication;
using PantryTracker.Core.Common;
using PantryTracker.Supabase.Authentication;
using PantryTracker.Supabase.Configuration;
using PantryTracker.Supabase.Database;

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
    public async Task AuthenticationState_DoesNotReenterRestoreWhenSessionEventIsRaisedSynchronously()
    {
        using var auth = new FakeAuthenticationService { RaiseSessionChangedDuringRestore = true };
        using var provider = new PantryAuthenticationStateProvider(auth);

        var state = await provider.GetAuthenticationStateAsync();

        Assert.False(state.User.Identity?.IsAuthenticated);
        Assert.Equal(1, auth.RestoreCount);
    }

    [Fact]
    public async Task AuthenticationState_DoesNotPublishAnonymousStateWhileRestoreIsPending()
    {
        var user = new ApplicationUser(Guid.NewGuid(), "persisted@example.cz", "Persisted");
        using var auth = new FakeAuthenticationService { User = user, PauseRestore = true, RaiseSessionChangedDuringRestore = true };
        using var provider = new PantryAuthenticationStateProvider(auth);
        Task<AuthenticationState>? notifiedState = null;
        provider.AuthenticationStateChanged += task => notifiedState = task;

        var initialState = provider.GetAuthenticationStateAsync();
        await auth.RestoreStarted;

        Assert.NotNull(notifiedState);
        Assert.False(notifiedState.IsCompleted);
        auth.CompleteRestore();
        Assert.True((await initialState).User.Identity?.IsAuthenticated);
        Assert.True((await notifiedState).User.Identity?.IsAuthenticated);
        Assert.Equal(1, auth.RestoreCount);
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

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "Přihlášení vypršelo")]
    [InlineData(HttpStatusCode.Forbidden, "nemáte v domácnosti oprávnění")]
    [InlineData(HttpStatusCode.Conflict, "už existuje")]
    public void DatabaseErrors_AreMappedWithoutExposingServerPayload(HttpStatusCode statusCode, string expected)
    {
        var exception = SupabaseRestClient.MapDatabaseError(statusCode, "sensitive server payload");
        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("sensitive", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Timeout_IsMappedToRetryableNetworkError() =>
        Assert.IsType<NetworkUnavailableException>(SupabaseRestClient.MapDatabaseError(HttpStatusCode.GatewayTimeout, "timeout"));

    [Fact]
    public async Task RestClient_AcceptsSuccessfulRpcWithoutResponseBody()
    {
        using var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NoContent));
        using var http = new HttpClient(handler);
        var configuration = new SupabaseConfiguration { Url = "https://example.supabase.co", PublishableKey = "sb_publishable_example" };
        var client = new global::Supabase.Client(configuration.Url, configuration.PublishableKey);
        var rest = new SupabaseRestClient(http, client, configuration);

        var result = await rest.RpcAsync<object>("set_product_thumbnail_path", new { });

        Assert.Null(result);
        Assert.Equal(HttpMethod.Post, handler.LastRequest?.Method);
        Assert.EndsWith("/rest/v1/rpc/set_product_thumbnail_path", handler.LastRequest?.RequestUri?.AbsolutePath, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("/", "")]
    [InlineData("/admin?section=products", "admin?section=products")]
    [InlineData("scan", "scan")]
    [InlineData("//attacker.example", "")]
    [InlineData("https://attacker.example", "")]
    [InlineData("\\attacker.example", "")]
    public void ReturnUrl_IsSafeAndRelativeToApplicationBase(string? value, string expected) =>
        Assert.Equal(expected, BasePathNavigation.SafeRelativeReturnUrl(value));

    [Fact]
    public void CurrentRoute_RemovesGitHubPagesRepositoryBase()
    {
        var navigation = new TestNavigationManager(
            "https://icepeak12.github.io/PantryTracker/",
            "https://icepeak12.github.io/PantryTracker/admin?section=products");

        Assert.Equal("admin?section=products", BasePathNavigation.CurrentRelativeRoute(navigation));
    }
}

internal sealed class TestNavigationManager : NavigationManager
{
    public TestNavigationManager(string baseUri, string uri) => Initialize(baseUri, uri);
    protected override void NavigateToCore(string uri, NavigationOptions options) => throw new NotSupportedException();
}

internal sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
{
    public HttpRequestMessage? LastRequest { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        return Task.FromResult(responseFactory(request));
    }
}

internal sealed class FakeAuthenticationService : IAuthenticationService, IDisposable
{
    private readonly TaskCompletionSource restoreStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource restoreCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool RaiseSessionChangedDuringRestore { get; set; }
    public bool PauseRestore { get; set; }
    public int RestoreCount { get; private set; }
    public Task RestoreStarted => restoreStarted.Task;
    public ApplicationUser? User { get; set; }
    public ApplicationUser? CurrentUser => User;
    public bool IsAuthenticated => User is not null;
    public bool IsRestoring { get; private set; }
    public event EventHandler? SessionChanged;
    public Task<AuthenticationResult> RegisterAsync(string email, string password, CancellationToken cancellationToken = default) => Task.FromResult(AuthenticationResult.Success(User));
    public Task<AuthenticationResult> SignInAsync(string email, string password, CancellationToken cancellationToken = default) => Task.FromResult(AuthenticationResult.Success(User));
    public Task SignOutAsync(CancellationToken cancellationToken = default) { User = null; SessionChanged?.Invoke(this, EventArgs.Empty); return Task.CompletedTask; }
    public async Task<AuthenticationResult> RestoreSessionAsync(CancellationToken cancellationToken = default) { RestoreCount++; IsRestoring = true; if (RaiseSessionChangedDuringRestore) SessionChanged?.Invoke(this, EventArgs.Empty); restoreStarted.TrySetResult(); if (PauseRestore) await restoreCompletion.Task.WaitAsync(cancellationToken); IsRestoring = false; return AuthenticationResult.Success(User); }
    public void CompleteRestore() => restoreCompletion.TrySetResult();
    public Task<AuthenticationResult> RefreshSessionAsync(CancellationToken cancellationToken = default) => Task.FromResult(AuthenticationResult.Success(User));
    public Task<AuthenticationResult> CompleteCallbackAsync(string accessToken, string refreshToken, CancellationToken cancellationToken = default) => Task.FromResult(AuthenticationResult.Success(User));
    public Task<AuthenticationResult> RequestPasswordResetAsync(string email, Uri redirectTo, CancellationToken cancellationToken = default) => Task.FromResult(AuthenticationResult.Success(null));
    public void Dispose() { }
}
