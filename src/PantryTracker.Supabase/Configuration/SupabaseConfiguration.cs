using PantryTracker.Core.Common;
using System.Text;
using System.Text.Json;

namespace PantryTracker.Supabase.Configuration;

public sealed class SupabaseConfiguration
{
    public const string SectionName = "Supabase";
    public string Url { get; set; } = string.Empty;
    public string PublishableKey { get; set; } = string.Empty;
    public int DefaultTimeoutSeconds { get; set; } = 30;
    public StorageBucketConfiguration StorageBuckets { get; set; } = new();

    public void Validate()
    {
        if (!Uri.TryCreate(Url, UriKind.Absolute, out _))
        {
            throw new ConfigurationException("Chybí platná adresa Supabase. Doplňte Supabase:Url v konfiguraci.");
        }

        if (string.IsNullOrWhiteSpace(PublishableKey))
        {
            throw new ConfigurationException("Chybí Supabase publishable/anon klíč. Service-role klíč do klienta nepatří.");
        }

        if (PublishableKey.StartsWith("sb_secret_", StringComparison.OrdinalIgnoreCase)
            || PublishableKey.Contains("service_role", StringComparison.OrdinalIgnoreCase)
            || IsServiceRoleJwt(PublishableKey))
        {
            throw new ConfigurationException("Klientská konfigurace nesmí obsahovat service-role klíč.");
        }

        if (DefaultTimeoutSeconds is < 1 or > 120)
        {
            throw new ConfigurationException("Supabase timeout musí být mezi 1 a 120 sekundami.");
        }
    }

    private static bool IsServiceRoleJwt(string key)
    {
        var parts = key.Split('.');
        if (parts.Length != 3) return false;
        try
        {
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + ((4 - payload.Length % 4) % 4), '=');
            using var json = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
            return json.RootElement.TryGetProperty("role", out var role)
                && string.Equals(role.GetString(), "service_role", StringComparison.OrdinalIgnoreCase);
        }
        catch (FormatException)
        {
            return false;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

public sealed class StorageBucketConfiguration
{
    public string ProductThumbnails { get; set; } = "product-thumbnails";
}
