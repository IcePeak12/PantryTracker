using System.Text;
using System.Text.Json;
using PantryTracker.Core.Authentication;
using PantryTracker.Core.Common;
using PantryTracker.Supabase.Configuration;
using Supabase.Gotrue;

namespace PantryTracker.Supabase.Authentication;

public sealed class SupabaseAuthenticationService(
    global::Supabase.Client client,
    SupabaseConfiguration configuration,
    ITokenSessionStore sessionStore) : IAuthenticationService, IDisposable
{
    private readonly SemaphoreSlim initializationLock = new(1, 1);
    private bool initialized;

    public ApplicationUser? CurrentUser { get; private set; }
    public bool IsAuthenticated => CurrentUser is not null;
    public bool IsRestoring { get; private set; }
    public event EventHandler? SessionChanged;

    public async Task<AuthenticationResult> RegisterAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureInitializedAsync(cancellationToken);
            var session = await client.Auth.SignUp(email.Trim(), password).WaitAsync(cancellationToken);
            return await AcceptSessionAsync(session, "Registrace proběhla. Zkontrolujte potvrzovací e-mail.", cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return AuthenticationResult.Failure(MapError(exception));
        }
    }

    public async Task<AuthenticationResult> SignInAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureInitializedAsync(cancellationToken);
            var session = await client.Auth.SignIn(email.Trim(), password).WaitAsync(cancellationToken);
            return await AcceptSessionAsync(session, "Přihlášení se nepodařilo.", cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return AuthenticationResult.Failure(MapError(exception));
        }
    }

    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        try
        {
            await client.Auth.SignOut().WaitAsync(cancellationToken);
        }
        finally
        {
            CurrentUser = null;
            await sessionStore.ClearAsync(cancellationToken);
            SessionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task<AuthenticationResult> RestoreSessionAsync(CancellationToken cancellationToken = default)
    {
        IsRestoring = true;
        SessionChanged?.Invoke(this, EventArgs.Empty);
        try
        {
            await EnsureInitializedAsync(cancellationToken);
            var persisted = await sessionStore.GetAsync(cancellationToken);
            if (persisted is null)
            {
                CurrentUser = null;
                return AuthenticationResult.Success(null);
            }

            var session = await client.Auth.SetSession(persisted.AccessToken, persisted.RefreshToken, true).WaitAsync(cancellationToken);
            return await AcceptSessionAsync(session, "Uložené přihlášení již není platné.", cancellationToken, persisted.Email);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            CurrentUser = null;
            await sessionStore.ClearAsync(cancellationToken);
            return AuthenticationResult.Failure(MapError(exception));
        }
        finally
        {
            IsRestoring = false;
            SessionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task<AuthenticationResult> RefreshSessionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureInitializedAsync(cancellationToken);
            var session = await client.Auth.RefreshSession().WaitAsync(cancellationToken);
            return await AcceptSessionAsync(session, "Relaci se nepodařilo obnovit.", cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return AuthenticationResult.Failure(MapError(exception));
        }
    }

    public async Task<AuthenticationResult> RequestPasswordResetAsync(string email, Uri redirectTo, CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureInitializedAsync(cancellationToken);
            var options = new ResetPasswordForEmailOptions(email.Trim()) { RedirectTo = redirectTo.ToString() };
            await client.Auth.ResetPasswordForEmail(options).WaitAsync(cancellationToken);
            return AuthenticationResult.Success(null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return AuthenticationResult.Failure(MapError(exception));
        }
    }

    public async Task<AuthenticationResult> CompleteCallbackAsync(string accessToken, string refreshToken, CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureInitializedAsync(cancellationToken);
            var session = await client.Auth.SetSession(accessToken, refreshToken, true).WaitAsync(cancellationToken);
            return await AcceptSessionAsync(session, "Ověřovací odkaz není platný nebo vypršel.", cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return AuthenticationResult.Failure(MapError(exception));
        }
    }

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        if (initialized)
        {
            return;
        }

        configuration.Validate();
        await initializationLock.WaitAsync(cancellationToken);
        try
        {
            if (!initialized)
            {
                await client.InitializeAsync().WaitAsync(cancellationToken);
                initialized = true;
            }
        }
        finally
        {
            initializationLock.Release();
        }
    }

    private async Task<AuthenticationResult> AcceptSessionAsync(Session? session, string emptyMessage, CancellationToken cancellationToken, string? persistedEmail = null)
    {
        if (session?.User is null || string.IsNullOrWhiteSpace(session.AccessToken) || string.IsNullOrWhiteSpace(session.RefreshToken))
        {
            CurrentUser = null;
            SessionChanged?.Invoke(this, EventArgs.Empty);
            return AuthenticationResult.Failure(emptyMessage);
        }

        if (!Guid.TryParse(session.User.Id, out var userId))
        {
            return AuthenticationResult.Failure("Supabase vrátil neplatný identifikátor uživatele.");
        }
        var email = session.User.Email ?? client.Auth.CurrentUser?.Email ?? EmailFromAccessToken(session.AccessToken) ?? persistedEmail ?? string.Empty;
        var displayName = string.IsNullOrWhiteSpace(email) ? "Uživatel" : email.Split('@')[0];
        CurrentUser = new ApplicationUser(userId, email, displayName);
        await sessionStore.SaveAsync(new PersistedSession(session.AccessToken, session.RefreshToken, email), cancellationToken);
        SessionChanged?.Invoke(this, EventArgs.Empty);
        return AuthenticationResult.Success(CurrentUser);
    }

    public static string MapError(Exception exception)
    {
        var message = exception.Message;
        if (message.Contains("invalid login", StringComparison.OrdinalIgnoreCase) || message.Contains("invalid_credentials", StringComparison.OrdinalIgnoreCase))
        {
            return "Nesprávný e-mail nebo heslo.";
        }
        if (message.Contains("already registered", StringComparison.OrdinalIgnoreCase) || message.Contains("user_already_exists", StringComparison.OrdinalIgnoreCase))
        {
            return "Účet s tímto e-mailem už existuje.";
        }
        if (message.Contains("password", StringComparison.OrdinalIgnoreCase) && message.Contains("weak", StringComparison.OrdinalIgnoreCase))
        {
            return "Heslo nesplňuje bezpečnostní požadavky.";
        }
        if (exception is HttpRequestException or TimeoutException)
        {
            return "Supabase není dostupný. Zkontrolujte připojení a zkuste to znovu.";
        }
        if (exception is ConfigurationException)
        {
            return exception.Message;
        }
        return "Operaci se nepodařilo dokončit. Zkuste to prosím znovu.";
    }

    private static string? EmailFromAccessToken(string accessToken)
    {
        var parts = accessToken.Split('.');
        if (parts.Length < 2)
        {
            return null;
        }

        var payload = parts[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        try
        {
            using var document = JsonDocument.Parse(Convert.FromBase64String(payload));
            return document.RootElement.TryGetProperty("email", out var email) && email.ValueKind == JsonValueKind.String
                ? email.GetString()
                : null;
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return null;
        }
    }

    public void Dispose() => initializationLock.Dispose();
}
