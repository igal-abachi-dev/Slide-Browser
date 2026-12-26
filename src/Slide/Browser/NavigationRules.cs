using System.Net;

namespace Slide.Browser.Browser;

/// <summary>What Slide changes about a document's address before the engine fetches it.</summary>
public static class NavigationRules
{
    /// <summary>Query parameters that only say who clicked what. utm_* counts too.</summary>
    private static readonly string[] Tracking =
    [
        "gclid", "gclsrc", "dclid", "gbraid", "wbraid", "fbclid", "msclkid", "yclid", "twclid", "ttclid", "igshid",
        "mc_eid", "mc_cid", "_hsenc", "_hsmi", "mkt_tok", "oly_anon_id", "oly_enc_id", "vero_id", "_openstat",
    ];

    /// <summary>Names that only mean something on the local network, where HTTPS is rare.</summary>
    private static readonly string[] Local =
        [".local", ".lan", ".internal", ".intranet", ".corp", ".home.arpa", ".localhost", ".test"];

    /// <summary>The addresses that have to be looked at before they are fetched.</summary>
    public static IReadOnlyList<string> Patterns { get; } =
        ["http://*", "*utm_*", .. Tracking.Select(name => $"*{name}=*")];

    /// <summary>The address without tracking parameters; the same string when it has none.</summary>
    public static string Cleaned(string url)
    {
        var query = url.IndexOf('?');
        var hash = url.IndexOf('#');
        if (query < 0 || (hash >= 0 && hash < query)) return url;
        var end = hash < 0 ? url.Length : hash;
        var parts = url[(query + 1)..end].Split('&');
        var kept = parts.Where(part => !Tracks(part.Split('=')[0])).ToArray();
        if (kept.Length == parts.Length) return url;
        return url[..query] + (kept.Length > 0 ? "?" + string.Join('&', kept) : "") + url[end..];
    }

    private static bool Tracks(string name) =>
        name.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) || Tracking.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>The HTTPS address to try instead of a plain one; null when this one is left as it is.</summary>
    public static string? Secured(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttp
            || !address.IsDefaultPort || !IsPublic(address)) return null;
        return new UriBuilder(address) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri.AbsoluteUri;
    }

    /// <summary>A name on the internet: not an address in numbers, a bare machine name or a local one.</summary>
    private static bool IsPublic(Uri address)
    {
        var host = address.IdnHost.TrimEnd('.');
        return !IPAddress.TryParse(host.Trim('[', ']'), out _) && host.Contains('.')
            && !Local.Any(end => host.EndsWith(end, StringComparison.OrdinalIgnoreCase));
    }
}
