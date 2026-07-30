using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using PantryTracker.Core.Common;
using PantryTracker.Supabase.Configuration;

namespace PantryTracker.Supabase.Database;

public interface ISupabaseRestClient
{
    Task<T?> GetAsync<T>(string path, CancellationToken cancellationToken = default);
    Task<T?> RpcAsync<T>(string functionName, object parameters, CancellationToken cancellationToken = default);
}

public sealed class SupabaseRestClient(
    HttpClient httpClient,
    global::Supabase.Client client,
    SupabaseConfiguration configuration) : ISupabaseRestClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<T?> GetAsync<T>(string path, CancellationToken cancellationToken = default) =>
        SendAsync<T>(HttpMethod.Get, path, null, allowRetry: true, cancellationToken);

    public Task<T?> RpcAsync<T>(string functionName, object parameters, CancellationToken cancellationToken = default) =>
        SendAsync<T>(HttpMethod.Post, $"rest/v1/rpc/{functionName}", parameters, allowRetry: false, cancellationToken);

    private async Task<T?> SendAsync<T>(HttpMethod method, string path, object? body, bool allowRetry, CancellationToken cancellationToken)
    {
        configuration.Validate();
        var attempts = allowRetry ? 2 : 1;
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            using var request = new HttpRequestMessage(method, new Uri(new Uri(configuration.Url.TrimEnd('/') + "/"), path));
            request.Headers.Add("apikey", configuration.PublishableKey);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            var token = client.Auth.CurrentSession?.AccessToken;
            if (!string.IsNullOrWhiteSpace(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: JsonOptions);
            }

            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(configuration.DefaultTimeoutSeconds));
                using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (response.IsSuccessStatusCode)
                {
                    return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
                }

                var error = await response.Content.ReadAsStringAsync(cancellationToken);
                if (allowRetry && attempt < attempts && response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout)
                {
                    continue;
                }
                throw MapDatabaseError(response.StatusCode, error);
            }
            catch (HttpRequestException exception) when (allowRetry && attempt < attempts)
            {
                _ = exception;
            }
            catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                throw new NetworkUnavailableException("Požadavek na Supabase vypršel.", exception);
            }
        }

        throw new NetworkUnavailableException("Supabase není dostupný.");
    }

    private static PantryTrackerException MapDatabaseError(HttpStatusCode statusCode, string payload)
    {
        if (payload.Contains("insufficient_stock", StringComparison.OrdinalIgnoreCase) || payload.Contains("pod nulou", StringComparison.OrdinalIgnoreCase))
        {
            return new InsufficientStockException("Nelze odebrat více, než je aktuálně skladem.");
        }
        if (statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return new PantryTrackerException("K této operaci nemáte oprávnění.");
        }
        return new PantryTrackerException("Databázovou operaci se nepodařilo dokončit.");
    }
}
