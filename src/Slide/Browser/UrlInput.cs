using System.Net;

namespace Slide.Browser.Browser;

/// <summary>Turns what was typed in the address bar into a URL: an address, or else a search.</summary>
public static class UrlInput
{
    public const string SearchPrefix = "https://duckduckgo.com/?q=";

    /// <summary>The URL to open, or null when there is nothing to open: empty or refused input.</summary>
    public static string? ToUrl(string input, string searchPrefix = SearchPrefix)
    {
        var text = input.Trim();
        if (text.Length == 0) return null;

        var scheme = SchemeOf(text);
        if (scheme is "javascript" or "file") return null;
        if (scheme is "http" or "https" or "about" or "data") return text;

        if (!text.Any(char.IsWhiteSpace))
        {
            var end = text.IndexOfAny(['/', '?', '#']);
            var authority = end < 0 ? text : text[..end];
            if (IsLocal(authority)) return "http://" + text;
            if (IsDomain(authority)) return "https://" + text;
        }
        return searchPrefix + Uri.EscapeDataString(text);
    }

    private static string? SchemeOf(string text)
    {
        var colon = text.IndexOf(':');
        if (colon < 1 || !char.IsAsciiLetter(text[0])) return null;
        var scheme = text[..colon];
        return scheme.All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.')
            ? scheme.ToLowerInvariant()
            : null;
    }

    /// <summary>localhost, an IP address, or a bare machine name with a port.</summary>
    private static bool IsLocal(string authority)
    {
        if (authority.StartsWith('['))
        {
            var close = authority.IndexOf(']');
            return close > 1 && IPAddress.TryParse(authority[1..close], out _)
                && (close == authority.Length - 1 || IsPort(authority[(close + 1)..]));
        }
        var colon = authority.LastIndexOf(':');
        var host = colon < 0 ? authority : authority[..colon];
        if (colon >= 0 && !IsPort(authority[colon..])) return false;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        // IPAddress also reads "1.5" as an address, so ask for all four parts.
        if (host.Count(c => c == '.') == 3 && IPAddress.TryParse(host, out _)) return true;
        return colon >= 0 && !host.Contains('.') && IsLabel(host) && !host.All(char.IsAsciiDigit);
    }

    /// <summary>A dotted name whose last part could be a top-level domain.</summary>
    private static bool IsDomain(string authority)
    {
        var colon = authority.LastIndexOf(':');
        if (colon >= 0 && !IsPort(authority[colon..])) return false;
        var labels = (colon < 0 ? authority : authority[..colon]).TrimEnd('.').Split('.');
        return labels.Length >= 2 && labels.All(IsLabel) && labels[^1].Length >= 2 && !labels[^1].All(char.IsDigit);
    }

    private static bool IsLabel(string label) =>
        label.Length > 0 && label.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' || IsMark(c));

    private static bool IsMark(char c) => char.GetUnicodeCategory(c)
        is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark;

    private static bool IsPort(string colonPort) =>
        colonPort.Length > 1 && colonPort[0] == ':' && ushort.TryParse(colonPort.AsSpan(1), out _);
}
