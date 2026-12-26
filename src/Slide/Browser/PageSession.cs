using System.Text.Json;
using Slide.Browser.Engine;

namespace Slide.Browser.Browser;

/// <summary>
/// One page in the engine. Its state comes only from engine events; the UI never guesses.
/// <see cref="Changed"/> is raised on the receiving task.
/// </summary>
public sealed partial class PageSession
{
    private readonly CdpConnection _cdp;
    private readonly string _frame;

    private PageSession(CdpConnection cdp, string target, string session, string frame)
    {
        (_cdp, TargetId, Session, _frame) = (cdp, target, session, frame);
    }

    public string TargetId { get; }
    public string Session { get; }
    public string Url { get; private set; } = "about:blank";
    public string Title { get; private set; } = "";
    public bool IsLoading { get; private set; }
    /// <summary>There is something of a web page to look at, not just the blank one it started as.</summary>
    public bool HasContent { get; private set; }
    public bool CanGoBack { get; private set; }
    public bool CanGoForward { get; private set; }
    /// <summary>Why the last navigation failed, or null.</summary>
    public string? Error { get; private set; }

    public event Action? Changed;
    /// <summary>A document has finished arriving, or the address changed within it.</summary>
    public event Action? Arrived;
    private bool _arriving;
    /// <summary>A file input was clicked: its node, and whether it takes several files.</summary>
    public event Action<long, bool>? FileChooser;
    /// <summary>The page shows alert, confirm, prompt or a leave-page question, and waits.</summary>
    public event Action<PageDialog>? Dialog;

    public static async Task<PageSession> CreateAsync(CdpConnection cdp, SystemRegion region, string userAgent)
    {
        var target = (await cdp.SendAsync("Target.createTarget", p => p.WriteString("url", "about:blank"))
            .ConfigureAwait(false)).GetProperty("targetId").GetString()!;
        return await AttachAsync(cdp, target, region, userAgent).ConfigureAwait(false);
    }

    /// <summary>Takes hold of a page the engine already has, such as one a script opened.</summary>
    public static async Task<PageSession> AttachAsync(CdpConnection cdp, string target, SystemRegion region, string userAgent)
    {
        var session = (await cdp.SendAsync("Target.attachToTarget", p =>
        {
            p.WriteString("targetId", target);
            p.WriteBoolean("flatten", true);
        }).ConfigureAwait(false)).GetProperty("sessionId").GetString()!;
        await cdp.SendAsync("Page.enable", session: session).ConfigureAwait(false);
        var tree = await cdp.SendAsync("Page.getFrameTree", session: session).ConfigureAwait(false);
        var frame = tree.GetProperty("frameTree").GetProperty("frame").GetProperty("id").GetString()!;
        await region.ApplyAsync(cdp, session, userAgent).ConfigureAwait(false);
        // We show the file picker; only what the user picks is ever sent.
        await cdp.SendAsync("Page.setInterceptFileChooserDialog", p => p.WriteBoolean("enabled", true), session)
            .ConfigureAwait(false);
        await GuardAsync(cdp, session).ConfigureAwait(false);
        return new PageSession(cdp, target, session, frame);
    }

    /// <summary>Asks the page to close, letting it object if it has unsaved work.</summary>
    public Task RequestCloseAsync() => _cdp.SendAsync("Page.close", session: Session);

    public Task CloseAsync() => _cdp.SendAsync("Target.closeTarget", p => p.WriteString("targetId", TargetId));

    /// <summary>Reads where a page that was already under way is.</summary>
    public async Task SyncAsync()
    {
        var history = await History().ConfigureAwait(false);
        var index = history.GetProperty("currentIndex").GetInt32();
        var entries = history.GetProperty("entries");
        if (index >= 0 && index < entries.GetArrayLength()) Url = entries[index].GetProperty("url").GetString() ?? Url;
        HasContent = Url != "about:blank";
        await RefreshAsync().ConfigureAwait(false);
    }

    public async Task NavigateAsync(string url)
    {
        // Shown at once; the engine's events correct it, after a redirect for example.
        Url = url;
        Error = null;
        Forget();
        Changed?.Invoke();
        await BlockAsync(url).ConfigureAwait(false);
        var result = await _cdp.SendAsync("Page.navigate", p => p.WriteString("url", url), Session, TimeSpan.FromMinutes(1))
            .ConfigureAwait(false);
        if (result.TryGetProperty("errorText", out var error) && error.GetString() is { Length: > 0 } text)
        {
            Error = text;
            Changed?.Invoke();
        }
    }

    public Task ReloadAsync() => _cdp.SendAsync("Page.reload", session: Session);
    public Task StopAsync()
    {
        Forget();
        return _cdp.SendAsync("Page.stopLoading", session: Session);
    }
    public Task BackAsync() => MoveAsync(-1);
    public Task ForwardAsync() => MoveAsync(+1);

    private async Task MoveAsync(int by)
    {
        var history = await History().ConfigureAwait(false);
        var index = history.GetProperty("currentIndex").GetInt32() + by;
        var entries = history.GetProperty("entries");
        if (index < 0 || index >= entries.GetArrayLength()) return;
        var id = entries[index].GetProperty("id").GetInt32();
        Error = null;
        Forget();
        await _cdp.SendAsync("Page.navigateToHistoryEntry", p => p.WriteNumber("entryId", id), Session).ConfigureAwait(false);
    }

    private Task<JsonElement> History() => _cdp.SendAsync("Page.getNavigationHistory", session: Session);

    /// <summary>The page as the engine paints it now, as PNG.</summary>
    public async Task<byte[]> ScreenshotAsync() =>
        (await _cdp.SendAsync("Page.captureScreenshot", session: Session).ConfigureAwait(false))
            .GetProperty("data").GetBytesFromBase64();

    public Task AckFrameAsync(int ack) =>
        _cdp.SendAsync("Page.screencastFrameAck", p => p.WriteNumber("sessionId", ack), Session);

    internal void Handle(CdpEvent e)
    {
        switch (e.Method)
        {
            case "Page.frameStartedLoading" when IsMainFrame(e.Params):
                IsLoading = true;
                break;
            case "Page.frameStoppedLoading" when IsMainFrame(e.Params):
                IsLoading = false;
                Stopped();
                _ = RefreshAsync(arrived: _arriving);
                _arriving = false;
                break;
            case "Page.frameNavigated" when !e.Params.GetProperty("frame").TryGetProperty("parentId", out _):
                Url = e.Params.GetProperty("frame").GetProperty("url").GetString() ?? Url;
                Error = null;
                Insecure = null;
                (_upgraded, _upgrades) = (null, 0);
                _world = null; // The new document has worlds of its own.
                NewDocument();
                HasContent = Url != "about:blank";
                _arriving = true;
                _ = BlockAsync(Url);
                _ = RefreshAsync();
                break;
            case "Page.navigatedWithinDocument" when IsMainFrame(e.Params):
                Url = e.Params.GetProperty("url").GetString() ?? Url;
                _ = RefreshAsync(arrived: true);
                break;
            case "Target.targetInfoChanged":
                var info = e.Params.GetProperty("targetInfo");
                var title = info.GetProperty("title").GetString() ?? "";
                var url = info.GetProperty("url").GetString() ?? Url;
                // A document under way has no title yet; keep the one we have for this address.
                if (title.Length > 0 || url != Url) Title = title;
                Url = url;
                break;
            case "Fetch.requestPaused":
                Paused(e.Params);
                return;
            case "Page.fileChooserOpened":
                if (e.Params.TryGetProperty("backendNodeId", out var node))
                    FileChooser?.Invoke(node.GetInt64(), e.Params.GetProperty("mode").GetString() == "selectMultiple");
                return;
            case "Page.javascriptDialogOpening":
                Dialog?.Invoke(new PageDialog(e.Params.GetProperty("type").GetString()!, e.Params.GetProperty("message").GetString()!,
                    e.Params.TryGetProperty("defaultPrompt", out var prompt) ? prompt.GetString() ?? "" : ""));
                return;
            default:
                return;
        }
        Changed?.Invoke();
    }

    private bool IsMainFrame(JsonElement parameters) => parameters.GetProperty("frameId").GetString() == _frame;

    /// <summary>Whether back and forward lead anywhere, and the current entry's title.</summary>
    private async Task RefreshAsync(bool arrived = false)
    {
        try
        {
            var history = await History().ConfigureAwait(false);
            var index = history.GetProperty("currentIndex").GetInt32();
            var entries = history.GetProperty("entries");
            CanGoBack = index > 0;
            CanGoForward = index < entries.GetArrayLength() - 1;
            if (index >= 0 && index < entries.GetArrayLength())
                Title = entries[index].GetProperty("title").GetString() ?? Title;
            Changed?.Invoke();
            if (arrived && Error is null) Arrived?.Invoke();
        }
        catch (CdpException)
        {
            // The page is closing, or the engine has gone; either is reported elsewhere.
        }
    }
}
