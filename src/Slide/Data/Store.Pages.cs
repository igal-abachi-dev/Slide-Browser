using Microsoft.Data.Sqlite;
using Slide.Browser.Browser;

namespace Slide.Browser.Data;

/// <summary>A page that was visited or bookmarked.</summary>
public sealed record PageEntry(string Url, string Title, bool Bookmarked, long LastVisit);

/// <summary>History, bookmarks and what the address bar suggests: one table.</summary>
public sealed partial class Store
{
    private const int LongestUrl = 4096, LongestTitle = 300, Kept = 20_000;
    private int _visits;

    /// <summary>
    /// The address as it may be kept, or null if it must not be: only web pages, and never a user name
    /// or password written into the address.
    /// </summary>
    internal static string? Keepable(string url)
    {
        if (url.Length > LongestUrl || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")) return null;
        if (uri.UserInfo.Length == 0) return url.WellFormed();
        var start = url.IndexOf("//", StringComparison.Ordinal) + 2;
        var end = url.IndexOfAny(['/', '\\', '?', '#'], start);
        var at = url.LastIndexOf('@', (end < 0 ? url.Length : end) - 1);
        return at < start ? null : url.Remove(start, at + 1 - start).WellFormed();
    }

    private static string Trimmed(string title) =>
        (title.Length > LongestTitle ? title[..LongestTitle] : title).WellFormed();

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public Task VisitAsync(string url, string title) => Run(() =>
    {
        if (Keepable(url) is not { } kept) return;
        Execute("""
            INSERT INTO pages(url, title, visits, last_visit) VALUES($url, $title, 1, $now)
            ON CONFLICT(url) DO UPDATE SET visits = visits + 1, last_visit = $now,
              title = CASE WHEN $title <> '' THEN $title ELSE title END
            """, ("$url", kept), ("$title", Trimmed(title)), ("$now", Now));
        if (++_visits % 200 == 0)
            Execute("""
                DELETE FROM pages WHERE id IN
                  (SELECT id FROM pages WHERE bookmarked = 0 ORDER BY last_visit DESC LIMIT -1 OFFSET $kept)
                """, ("$kept", Kept));
    });

    public Task RetitleAsync(string url, string title) => Run(() =>
    {
        if (Keepable(url) is { } kept && title.Length > 0)
            Execute("UPDATE pages SET title = $title WHERE url = $url", ("$url", kept), ("$title", Trimmed(title)));
    });

    /// <summary>The best matches for what is being typed: bookmarks, then hosts that start so, then use.</summary>
    public Task<IReadOnlyList<PageEntry>> SuggestAsync(string typed, int limit = 6) => Run(() =>
    {
        var text = typed.Trim();
        if (text.Length is 0 or > 200) return [];
        var like = Escaped(text);
        return Read("""
            SELECT url, title, bookmarked, last_visit FROM pages
            WHERE url LIKE $any ESCAPE '\' OR title LIKE $any ESCAPE '\'
            ORDER BY bookmarked DESC,
              (url LIKE 'https://' || $start ESCAPE '\' OR url LIKE 'https://www.' || $start ESCAPE '\'
                OR url LIKE 'http://' || $start ESCAPE '\' OR url LIKE 'http://www.' || $start ESCAPE '\') DESC,
              visits / (1.0 + ($now - last_visit) / 604800.0) DESC, length(url)
            LIMIT $limit
            """, ("$any", $"%{like}%"), ("$start", $"{like}%"), ("$now", Now), ("$limit", limit));
    }, (IReadOnlyList<PageEntry>)[]);

    /// <summary>Everything, newest first, or what matches <paramref name="search"/>.</summary>
    public Task<IReadOnlyList<PageEntry>> HistoryAsync(string search = "", int limit = 200, bool bookmarksOnly = false) => Run(() =>
        Read("""
            SELECT url, title, bookmarked, last_visit FROM pages
            WHERE (url LIKE $any ESCAPE '\' OR title LIKE $any ESCAPE '\') AND bookmarked >= $marked
            ORDER BY last_visit DESC, id DESC LIMIT $limit
            """, ("$any", $"%{Escaped(search.Trim())}%"), ("$marked", bookmarksOnly ? 1 : 0), ("$limit", limit)),
        (IReadOnlyList<PageEntry>)[]);

    private static string Escaped(string text) =>
        text.WellFormed().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private IReadOnlyList<PageEntry> Read(string sql, params ReadOnlySpan<(string, object)> values)
    {
        using var command = Command(sql, values);
        using var rows = command.ExecuteReader();
        var found = new List<PageEntry>();
        while (rows.Read())
            found.Add(new PageEntry(rows.GetString(0), rows.GetString(1), rows.GetInt64(2) != 0, rows.GetInt64(3)));
        return found;
    }

    public Task<bool> IsBookmarkedAsync(string url) => Run(() => Keepable(url) is { } kept
        && Scalar("SELECT bookmarked FROM pages WHERE url = $url", ("$url", kept)) == 1, false);

    public Task SetBookmarkAsync(string url, string title, bool on) => Run(() =>
    {
        if (Keepable(url) is not { } kept) return;
        Execute("""
            INSERT INTO pages(url, title, visits, last_visit, bookmarked) VALUES($url, $title, 0, 0, $on)
            ON CONFLICT(url) DO UPDATE SET bookmarked = $on
            """, ("$url", kept), ("$title", Trimmed(title)), ("$on", on ? 1 : 0));
        // A row that was only a bookmark goes with it.
        Execute("DELETE FROM pages WHERE url = $url AND bookmarked = 0 AND visits = 0", ("$url", kept));
        WriteBookmarks();
    });

    public Task DeleteAsync(string url) => Run(() =>
    {
        Execute("DELETE FROM pages WHERE url = $url", ("$url", url));
        WriteBookmarks();
    });

    /// <summary>Forgets every visit. Bookmarks stay, without saying when they were seen.</summary>
    public Task ClearHistoryAsync() => Run(() =>
    {
        Execute("DELETE FROM pages WHERE bookmarked = 0; UPDATE pages SET visits = 0, last_visit = 0;");
        Execute("DELETE FROM downloads"); // The list; the files stay.
        Execute("PRAGMA wal_checkpoint(TRUNCATE)"); // Nothing of it left in the log either.
    });
}
