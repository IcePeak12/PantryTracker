using Microsoft.AspNetCore.Components;

namespace PantryTracker.App.Services;

public static class BasePathNavigation
{
    public static string CurrentRelativeRoute(NavigationManager navigation)
    {
        var relative = navigation.ToBaseRelativePath(navigation.Uri);
        return relative == "/" ? string.Empty : relative.TrimStart('/');
    }

    public static string SafeRelativeReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl)) return string.Empty;
        var value = returnUrl.Trim();
        if (value.StartsWith("//", StringComparison.Ordinal) || value.Contains('\\')) return string.Empty;
        var relative = value.TrimStart('/');
        return Uri.TryCreate(relative, UriKind.Absolute, out _) ? string.Empty : relative;
    }
}
