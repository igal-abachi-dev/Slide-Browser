namespace Slide.Browser.Data;

/// <summary>A tab as it is brought back at the next start: its address, not its contents.</summary>
public sealed record SavedTab(string Url, string Title, bool Active);

public sealed partial class Store
{
    public Task SaveTabsAsync(IReadOnlyList<SavedTab> tabs) => Run(() =>
    {
        using var all = _db.BeginTransaction(); // All of them, or the list as it was.
        void Do(string sql, params ReadOnlySpan<(string, object)> values)
        {
            using var command = Command(sql, values);
            command.Transaction = all;
            command.ExecuteNonQuery();
        }
        Do("DELETE FROM tabs");
        var position = 0;
        foreach (var tab in tabs)
        {
            if (Keepable(tab.Url) is not { } url) continue;
            Do("INSERT INTO tabs(position, url, title, active) VALUES($position, $url, $title, $active)",
                ("$position", position++), ("$url", url), ("$title", Trimmed(tab.Title)), ("$active", tab.Active ? 1 : 0));
        }
        all.Commit();
    });

    public Task<IReadOnlyList<SavedTab>> LoadTabsAsync() => Run(() =>
    {
        using var command = Command("SELECT url, title, active FROM tabs ORDER BY position LIMIT 500");
        using var rows = command.ExecuteReader();
        var tabs = new List<SavedTab>();
        while (rows.Read()) tabs.Add(new SavedTab(rows.GetString(0), rows.GetString(1), rows.GetInt64(2) != 0));
        return (IReadOnlyList<SavedTab>)tabs;
    }, []);
}
