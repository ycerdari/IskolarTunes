using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace IskolarTunes.Services;

public static class PagedUrlExtensions
{
    // "page" is reserved by Razor Pages. Add it after MVC selects the attribute route.
    public static string PagedAction(this IUrlHelper url, string action, int page, object? values = null)
    {
        var path = url.Action(action, values)
            ?? throw new InvalidOperationException($"No route for {action}.");
        return QueryHelpers.AddQueryString(path, "page", page.ToString(CultureInfo.InvariantCulture));
    }
}
