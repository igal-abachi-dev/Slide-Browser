using System.Text;

namespace Slide.Browser.Data;

/// <summary>
/// Bookmarks are the one thing here that was asked for by name, so they are also kept in a small text
/// file of their own, and come back from it if the database is ever damaged. Only bookmarks: a copy of
/// the whole database would keep history that had since been cleared.
/// </summary>
public sealed partial class Store
{
    private string _bookmarkFile = "";

    private void WriteBookmarks()
    {
        var lines = new StringBuilder();
        using (var command = Command("SELECT url, title FROM pages WHERE bookmarked = 1 ORDER BY id"))
        using (var reader = command.ExecuteReader())
            while (reader.Read())
                lines.Append(reader.GetString(0)).Append('\t').Append(reader.GetString(1).ReplaceLineEndings(" ").Replace('\t', ' '))
                    .Append('\n');
        try
        {
            var next = _bookmarkFile + ".new";
            using (var file = new FileStream(next, FileMode.Create))
            {
                file.Write(Encoding.UTF8.GetBytes(lines.ToString()));
                file.Flush(flushToDisk: true);
            }
            File.Move(next, _bookmarkFile, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // The database still has them.
    }

    private void RestoreBookmarks()
    {
        string[] lines;
        try { lines = File.ReadAllLines(_bookmarkFile); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        foreach (var line in lines)
        {
            var at = line.IndexOf('\t');
            if (at > 0 && Keepable(line[..at]) is { } url)
                Execute("INSERT OR IGNORE INTO pages(url, title, visits, last_visit, bookmarked) VALUES($url, $title, 0, 0, 1)",
                    ("$url", url), ("$title", Trimmed(line[(at + 1)..])));
        }
    }
}
