using System.Text.Json;

namespace Slide.Browser.Browser;

/// <summary>
/// The files pages send. The engine writes each into a folder of our own under a name it cannot choose;
/// only then does the file go where the user keeps downloads. Nothing is ever opened by Slide.
/// Called from one thread.
/// </summary>
public sealed class Downloads : IDisposable
{
    private const int Listed = 200;
    private readonly List<Download> _all = [];
    private readonly Func<string> _folder;

    public Downloads(string incoming, Func<string> folder)
    {
        _folder = folder;
        Incoming = Path.Combine(incoming, Guid.NewGuid().ToString("N"));
        Sweep(incoming);
    }

    /// <summary>Where the engine writes. The window's own, and gone with it.</summary>
    public string Incoming { get; }
    /// <summary>Newest first.</summary>
    public IReadOnlyList<Download> All => _all;
    public event Action? Changed;
    /// <summary>A file has reached the download folder.</summary>
    public event Action<Download>? Arrived;

    /// <summary>Lists what earlier runs downloaded, after what this one has.</summary>
    public void Restore(IEnumerable<Data.DownloadEntry> earlier)
    {
        foreach (var entry in earlier)
        {
            _all.Add(new Download
            {
                Id = $"saved-{_all.Count}", Url = entry.Url, Name = System.IO.Path.GetFileName(entry.Path),
                State = DownloadState.Done, Path = entry.Path, Received = entry.Bytes, Total = entry.Bytes,
            });
        }
    }

    /// <summary>An event of the engine's about a download.</summary>
    public void Handle(string method, JsonElement e)
    {
        var id = e.GetProperty("guid").GetString()!;
        if (method == "Browser.downloadWillBegin")
        {
            var url = e.GetProperty("url").GetString() ?? "";
            var name = FileNames.Safe(e.GetProperty("suggestedFilename").GetString() ?? "");
            _all.Insert(0, new Download { Id = id, Url = url, Name = name });
            if (_all.Count > Listed && _all.FindLastIndex(d => d.State != DownloadState.Running) is var old and >= 0) _all.RemoveAt(old);
        }
        else if (_all.Find(d => d.Id == id) is { State: DownloadState.Running } download)
        {
            download.Received = Number(e, "receivedBytes");
            download.Total = Number(e, "totalBytes");
            switch (e.GetProperty("state").GetString())
            {
                case "completed":
                    Finish(download, e.TryGetProperty("filePath", out var path) ? path.GetString() ?? "" : "");
                    break;
                case "canceled":
                    download.State = DownloadState.Cancelled;
                    break;
            }
        }
        else
        {
            return;
        }
        Changed?.Invoke();
    }

    private static long Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var value) && value.TryGetDouble(out var number) && number is >= 0 and < long.MaxValue
            ? (long)number : 0;

    private void Finish(Download download, string staged)
    {
        // The file must be the one this download was given, inside our folder.
        var expected = Path.Combine(Incoming, Path.GetFileName(download.Id));
        if (staged.Length == 0 || !string.Equals(Path.GetFullPath(staged), Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase))
        {
            download.State = DownloadState.Failed;
            return;
        }
        download.Path = expected;
        if (IsProgram(download.Name)) download.State = DownloadState.Waiting;
        else Deliver(download);
    }

    /// <summary>The engine that was fetching them is gone.</summary>
    public void Abandon()
    {
        var running = _all.FindAll(d => d.State == DownloadState.Running);
        foreach (var download in running) download.State = DownloadState.Failed;
        if (running.Count > 0) Changed?.Invoke();
    }

    /// <summary>The user wants a waiting program.</summary>
    public void Keep(Download download)
    {
        if (download.State != DownloadState.Waiting) return;
        Deliver(download);
        Changed?.Invoke();
    }

    public void Discard(Download download)
    {
        if (download.State != DownloadState.Waiting) return;
        TryDelete(download.Path);
        (download.State, download.Path) = (DownloadState.Cancelled, "");
        Changed?.Invoke();
    }

    /// <summary>Takes one that is over off the list. The file stays.</summary>
    public void Forget(Download download)
    {
        if (download.State == DownloadState.Running) return;
        Discard(download);
        if (_all.Remove(download)) Changed?.Invoke();
    }

    private void Deliver(Download download)
    {
        try
        {
            var folder = _folder();
            Directory.CreateDirectory(folder);
            var stem = Path.GetFileNameWithoutExtension(download.Name);
            var extension = Path.GetExtension(download.Name);
            var path = Path.Combine(folder, download.Name);
            for (var n = 2; File.Exists(path) || Directory.Exists(path); n++)
                path = Path.Combine(folder, $"{stem} ({n}){extension}");
            File.Move(download.Path, path);
            MarkAsFromTheWeb(path, download.Url);
            (download.Path, download.State) = (path, DownloadState.Done);
            Arrived?.Invoke(download);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            download.State = DownloadState.Failed;
        }
    }

    /// <summary>
    /// What Windows reads to warn before opening a file and to open documents in a protected view.
    /// Only NTFS keeps it.
    /// </summary>
    private static void MarkAsFromTheWeb(string path, string url)
    {
        if (!OperatingSystem.IsWindows()) return;
        var from = Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            ? $"HostUrl={uri.GetComponents(UriComponents.HttpRequestUrl, UriFormat.UriEscaped)}\r\n"
            : "";
        try { File.WriteAllText(path + ":Zone.Identifier", $"[ZoneTransfer]\r\nZoneId=3\r\n{from}"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) { }
    }

    /// <summary>Kinds of file that do something when opened.</summary>
    public static bool IsProgram(string name) => Path.GetExtension(name).ToLowerInvariant() is
        ".exe" or ".msi" or ".msp" or ".com" or ".scr" or ".pif" or ".cpl" or ".bat" or ".cmd" or ".ps1" or ".psm1"
        or ".vbs" or ".vbe" or ".js" or ".jse" or ".wsf" or ".wsh" or ".hta" or ".msc" or ".jar" or ".lnk" or ".url"
        or ".reg" or ".inf" or ".dll" or ".sys" or ".msix" or ".msixbundle" or ".appx" or ".appxbundle" or ".appinstaller"
        or ".application" or ".gadget" or ".chm" or ".iso" or ".img" or ".vhd" or ".vhdx" or ".one" or ".xll" or ".xlam"
        or ".docm" or ".xlsm" or ".pptm" or ".sh" or ".command" or ".app" or ".dmg" or ".pkg" or ".deb" or ".rpm"
        or ".appimage" or ".desktop" or ".run";

    /// <summary>Folders that windows which did not close left behind.</summary>
    private static void Sweep(string incoming)
    {
        try
        {
            if (!Directory.Exists(incoming)) return;
            foreach (var folder in Directory.GetDirectories(incoming))
                if (Directory.GetLastWriteTimeUtc(folder) < DateTime.UtcNow.AddDays(-2)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        try { if (Directory.Exists(Incoming)) Directory.Delete(Incoming, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
