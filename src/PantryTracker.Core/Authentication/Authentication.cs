namespace PantryTracker.Core.Authentication;

public sealed record ApplicationUser(Guid Id, string Email, string DisplayName);

public sealed record AuthenticationResult(bool Succeeded, ApplicationUser? User = null, string? Error = null)
{
    public static AuthenticationResult Success(ApplicationUser? user) => new(true, user);
    public static AuthenticationResult Failure(string error) => new(false, null, error);
}

public sealed record PersistedSession(string AccessToken, string RefreshToken, string? Email = null);

public interface ITokenSessionStore
{
    ValueTask<PersistedSession?> GetAsync(CancellationToken cancellationToken = default);
    ValueTask SaveAsync(PersistedSession session, CancellationToken cancellationToken = default);
    ValueTask ClearAsync(CancellationToken cancellationToken = default);
}

public interface IUserSessionAccessor
{
    ApplicationUser? CurrentUser { get; }
    bool IsAuthenticated { get; }
    bool IsRestoring { get; }
    event EventHandler? SessionChanged;
}

public interface IAuthenticationService : IUserSessionAccessor
{
    Task<AuthenticationResult> RegisterAsync(string email, string password, CancellationToken cancellationToken = default);
    Task<AuthenticationResult> SignInAsync(string email, string password, CancellationToken cancellationToken = default);
    Task SignOutAsync(CancellationToken cancellationToken = default);
    Task<AuthenticationResult> RestoreSessionAsync(CancellationToken cancellationToken = default);
    Task<AuthenticationResult> RefreshSessionAsync(CancellationToken cancellationToken = default);
    Task<AuthenticationResult> CompleteCallbackAsync(string accessToken, string refreshToken, CancellationToken cancellationToken = default);
    Task<AuthenticationResult> RequestPasswordResetAsync(string email, Uri redirectTo, CancellationToken cancellationToken = default);
}
