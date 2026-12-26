using System.Text.Json;

namespace Slide.Browser.Browser;

/// <summary>What the search engine would complete the typed words to.</summary>
public static class SearchSuggest
{
    private const int Longest = 100;

    private static readonly HttpClient Web = new(new SocketsHttpHandler { UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(3),
        MaxResponseContentBufferSize = 64 * 1024,
    };

    /// <summary>
    /// Where to ask, or null when the text must not leave this PC: anything that is or may be an address,
    /// holds an @, or is too long to be a search someone is typing.
    /// </summary>
    public static Uri? Endpoint(string searchPrefix, string typed)
    {
        var text = typed.Trim();
        if (text.Length is < 2 or > Longest || text.Contains('@') || text.Contains('\\') || text.StartsWith('/')
            || text.Contains("://", StringComparison.Ordinal)
            || UrlInput.ToUrl(text, searchPrefix) is not { } url || !url.StartsWith(searchPrefix, StringComparison.Ordinal)
            || !Uri.TryCreate(searchPrefix, UriKind.Absolute, out var engine)) return null;

        var asked = Uri.EscapeDataString(text.WellFormed());
        var host = engine.Host.StartsWith("www.", StringComparison.Ordinal) ? engine.Host[4..] : engine.Host;
        return host switch
        {
            "duckduckgo.com" => new Uri($"https://duckduckgo.com/ac/?type=list&q={asked}"),
            "google.com" => new Uri($"https://suggestqueries.google.com/complete/search?client=firefox&q={asked}"),
            "bing.com" => new Uri($"https://api.bing.com/osjson.aspx?query={asked}"),
            _ => null,
        };
    }

    public static Task<string> Fetch(Uri address, CancellationToken cancel) => Web.GetStringAsync(address, cancel);

    /// <summary>Reads <c>["typed", ["one", "two"]]</c>. Anything else gives nothing.</summary>
    public static IReadOnlyList<string> Parse(string json)
    {
        try
        {
            using var read = JsonDocument.Parse(json.WellFormed());
            var found = new List<string>();
            foreach (var item in read.RootElement[1].EnumerateArray())
            {
                var term = item.GetString()?.Trim() ?? "";
                if (term.Length is > 0 and <= Longest && !term.Any(char.IsControl)) found.Add(term);
                if (found.Count == 8) break;
            }
            return found;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or IndexOutOfRangeException or KeyNotFoundException)
        {
            return [];
        }
    }
}
