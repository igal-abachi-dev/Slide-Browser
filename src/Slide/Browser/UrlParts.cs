namespace Slide.Browser.Browser;

/// <summary>An address cut where the reader's eye should go: the host that is really being visited.</summary>
public static class UrlParts
{
    private const int LongestHost = 48;

    public static (string Before, string Host, string After) Split(string url)
    {
        var scheme = url.IndexOf("://", StringComparison.Ordinal);
        if (scheme < 0) return ("", url, "");
        var start = scheme + 3;
        // Web addresses treat a backslash as a slash: what follows one is not part of the host.
        var end = url.IndexOfAny(['/', '\\', '?', '#'], start);
        if (end < 0) end = url.Length;
        var authority = url[start..end];
        // Whatever stands before an @ is not the host, however much it looks like one: left out.
        var host = authority[(authority.LastIndexOf('@') + 1)..];
        // A very long host is cut at the front, so the domain that owns it stays in sight.
        if (host.Length > LongestHost) host = "…" + host[^(LongestHost - 1)..];
        return (url[..start], host, url[end..]);
    }
}
