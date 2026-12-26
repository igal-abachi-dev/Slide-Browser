using Avalonia.Threading;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>Files that pages send.</summary>
public sealed partial class MainWindow
{
    private Downloads? _downloads;
    private bool _showingDownloads;

    /// <summary>Where finished downloads go. Set in tests; otherwise the settings, or the system's folder.</summary>
    public string? DownloadFolder { get; init; }

    /// <summary>Shows a file in its folder. Replaced in tests.</summary>
    public Action<string> Reveal { get; init; } = DownloadFolders.Reveal;

    private async Task WireDownloadsAsync()
    {
        var incoming = Path.Combine(Profile?.Folder ?? Path.Combine(Path.GetTempPath(), "Slide"), "incoming");
        var downloads = _downloads = new Downloads(incoming, () => DownloadFolder
            ?? (Profile?.Settings.DownloadFolder is { Length: > 0 } chosen ? chosen : DownloadFolders.Default()));
        if (Profile is { Settings.Remember: true, Store: { } earlier }) downloads.Restore(await earlier.DownloadsAsync());
        downloads.Changed += ShowDownloadsSoon;
        downloads.Arrived += done =>
        {
            if (Profile is { Settings.Remember: true, Store: { } store }) _ = store.AddDownloadAsync(done.Url, done.Path, done.Received);
        };
        Downloaded.Chosen += (what, item) =>
        {
            if (what == "keep") downloads.Keep(item);
            else if (what == "discard") downloads.Discard(item);
            else if (what == "cancel" && _session is { } engine) Run(engine.CancelDownloadAsync(item.Id));
            else if (what == "show") Reveal(item.Path);
            else if (what == "remove")
            {
                if (item.State == DownloadState.Done) _ = Profile?.Store?.ForgetDownloadAsync(item.Path);
                downloads.Forget(item);
            }
        };
        Downloaded.Closed += () => Page.Focus();
        Closed += (_, _) => downloads.Dispose();
        Directory.CreateDirectory(downloads.Incoming);
        await AttachDownloadsAsync(_session!);
    }

    /// <summary>Hears an engine's downloads and tells it where to put them.</summary>
    private async Task AttachDownloadsAsync(BrowserSession session)
    {
        if (_downloads is not { } downloads) return;
        session.Downloading += (method, e) =>
        {
            var copy = e.Clone();
            Dispatcher.UIThread.Post(() => downloads.Handle(method, copy));
        };
        await session.SetDownloadFolderAsync(downloads.Incoming);
    }

    private void OpenDownloads()
    {
        if (_downloads is null) return;
        CloseViews();
        Downloaded.Open(_downloads.All);
    }

    /// <summary>Progress comes with every piece that arrives: a few pictures a second are enough.</summary>
    private void ShowDownloadsSoon()
    {
        if (_showingDownloads) return;
        _showingDownloads = true;
        DispatcherTimer.RunOnce(() =>
        {
            _showingDownloads = false;
            if (_downloads is null) return;
            Downloaded.Show(_downloads.All);
            Toolbar.ShowDownloads(_downloads.All);
        }, TimeSpan.FromMilliseconds(100));
    }
}
