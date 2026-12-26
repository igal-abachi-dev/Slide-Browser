namespace Slide.Browser.Data;

/// <summary>A file that was downloaded in an earlier run.</summary>
public sealed record DownloadEntry(string Url, string Path, long Bytes);

public sealed partial class Store
{
    private const int DownloadsKept = 200;

    public Task AddDownloadAsync(string url, string path, long bytes) => Run(() =>
    {
        Execute("INSERT INTO downloads(url, path, bytes, finished) VALUES($url, $path, $bytes, $now)",
            ("$url", Keepable(url) ?? ""), ("$path", path), ("$bytes", bytes), ("$now", Now));
        Execute("DELETE FROM downloads WHERE id IN (SELECT id FROM downloads ORDER BY id DESC LIMIT -1 OFFSET $kept)",
            ("$kept", DownloadsKept));
    });

    /// <summary>Newest first.</summary>
    public Task<IReadOnlyList<DownloadEntry>> DownloadsAsync() => Run(() =>
    {
        using var command = Command("SELECT url, path, bytes FROM downloads ORDER BY id DESC");
        using var reader = command.ExecuteReader();
        var found = new List<DownloadEntry>();
        while (reader.Read()) found.Add(new DownloadEntry(reader.GetString(0), reader.GetString(1), reader.GetInt64(2)));
        return (IReadOnlyList<DownloadEntry>)found;
    }, []);

    public Task ForgetDownloadAsync(string path) =>
        Run(() => Execute("DELETE FROM downloads WHERE path = $path", ("$path", path)));
}
