using System.Collections.Concurrent;
using Slide.Browser.Engine;

namespace Slide.Browser.Browser;

/// <summary>The engine, its connection, and the pages open in it.</summary>
public sealed partial class BrowserSession : IAsyncDisposable
{
    private readonly EngineHost? _host;
    private readonly CdpConnection _cdp;
    private readonly string _userAgent;
    private readonly ConcurrentDictionary<string, PageSession> _pages = new();
    /// <summary>Where each window that a page opened is headed.</summary>
    private readonly ConcurrentDictionary<string, string> _opened = new();

    private readonly Uploads _uploads = new(Path.Combine(Path.GetTempPath(), "Slide", "upload"));
    /// <summary>Sites the user has agreed to visit without HTTPS.</summary>
    private readonly ConcurrentDictionary<string, bool> _plain = new(StringComparer.OrdinalIgnoreCase);

    private BrowserSession(EngineHost? host, CdpConnection cdp, string userAgent)
    {
        (_host, _cdp, _userAgent) = (host, cdp, userAgent);
    }

    /// <summary>The engine's process, or null when attached to one that was already running.</summary>
    internal int? ProcessId => _host?.ProcessId;

    /// <summary>The engine's last words that speak of a fault.</summary>
    internal string Complaints => string.Join('\n', (_host?.Log ?? "").Split('\n').Where(line =>
        line.Contains("panic", StringComparison.OrdinalIgnoreCase) || line.Contains("assert", StringComparison.OrdinalIgnoreCase)
        || line.Contains("error", StringComparison.OrdinalIgnoreCase)));

    /// <summary>A screencast picture and the page it shows. The handler must dispose it.</summary>
    public event Action<PageSession, ScreencastFrame>? Frame;
    /// <summary>The engine is gone.</summary>
    public event Action? Lost;
    /// <summary>A script or a link opened a window: its target, and its opener's.</summary>
    public event Action<string, string>? PopupOpened;
    /// <summary>A page's process ended without being asked to.</summary>
    public event Action<PageSession>? PageCrashed;
    /// <summary>A page closed itself.</summary>
    public event Action<PageSession>? PageClosed;

    public static async Task<BrowserSession> StartAsync(CancellationToken cancel = default, bool blockThirdPartyCookies = true)
    {
        EngineHost? host = null;
        CdpConnection? cdp = null;
        try
        {
            // SLIDE_CDP attaches to an engine that is already running, for development.
            if (Environment.GetEnvironmentVariable("SLIDE_CDP") is { Length: > 0 } running)
            {
                cdp = await CdpConnection.ConnectAsync(new Uri(running), null, cancel).ConfigureAwait(false);
            }
            else
            {
                var path = EngineHost.Find()
                    ?? throw new CdpException("The engine is not here. Build it with scripts/build-engine.ps1.");
                host = await EngineHost.StartAsync(path, cancel, blockThirdPartyCookies).ConfigureAwait(false);
                cdp = await CdpConnection.ConnectAsync(host.Address, host.Token, cancel).ConfigureAwait(false);
            }
            var version = default(System.Text.Json.JsonElement);
            cdp.Start();
            version = await cdp.SendAsync("Browser.getVersion").ConfigureAwait(false);
            var session = new BrowserSession(host, cdp, version.GetProperty("userAgent").GetString()!);
            session.Listen();
            // Title and address changes arrive as target events.
            await cdp.SendAsync("Target.setDiscoverTargets", p => p.WriteBoolean("discover", true)).ConfigureAwait(false);
            // Each page has a clipboard of its own, not the system's. This lets us move text between the two.
            await cdp.SendAsync("Browser.grantPermissions", p =>
            {
                p.WriteStartArray("permissions");
                p.WriteStringValue("clipboardReadWrite");
                p.WriteStringValue("clipboardSanitizedWrite");
                p.WriteEndArray();
            }).ConfigureAwait(false);
            return session;
        }
        catch
        {
            if (cdp is not null) await cdp.DisposeAsync().ConfigureAwait(false);
            host?.Dispose();
            throw;
        }
    }

    private void Listen()
    {
        _cdp.Event += e =>
        {
            if (e.Session is { } session)
            {
                if (_pages.TryGetValue(session, out var page)) page.Handle(e);
            }
            else if (e.Method == "Target.targetInfoChanged")
            {
                var id = e.Params.GetProperty("targetInfo").GetProperty("targetId").GetString()!;
                if (_opened.ContainsKey(id)) _opened[id] = e.Params.GetProperty("targetInfo").GetProperty("url").GetString() ?? "";
                _pages.Values.FirstOrDefault(p => p.TargetId == id)?.Handle(e);
            }
            else if (e.Method == "Target.targetCreated")
            {
                var info = e.Params.GetProperty("targetInfo");
                if (info.GetProperty("type").GetString() == "page" && info.TryGetProperty("openerId", out var opener)
                    && opener.GetString() is { Length: > 0 } from)
                {
                    var target = info.GetProperty("targetId").GetString()!;
                    _opened[target] = "";
                    PopupOpened?.Invoke(target, from);
                }
            }
            else if (e.Method is "Browser.downloadWillBegin" or "Browser.downloadProgress")
            {
                Downloading?.Invoke(e.Method, e.Params);
            }
            else if (e.Method == "Target.targetCrashed")
            {
                var id = e.Params.GetProperty("targetId").GetString();
                if (_pages.Values.FirstOrDefault(p => p.TargetId == id) is { } broken && _pages.TryRemove(broken.Session, out _))
                    PageCrashed?.Invoke(broken);
            }
            else if (e.Method == "Target.targetDestroyed")
            {
                var id = e.Params.GetProperty("targetId").GetString();
                if (_pages.Values.FirstOrDefault(p => p.TargetId == id) is { } gone && _pages.TryRemove(gone.Session, out _))
                    PageClosed?.Invoke(gone);
            }
        };
        _cdp.Frame += frame =>
        {
            if (frame.Session is { } session && _pages.TryGetValue(session, out var page) && Frame is { } handler)
                handler(page, frame);
            else frame.Dispose();
        };
        _cdp.Closed += () => Lost?.Invoke();
    }

    /// <summary>What pages do not fetch. Set before the first one is opened.</summary>
    public AdBlock Ads { get; private set; } = AdBlock.Off;

    /// <summary>The choice, for the pages that are open and those to come.</summary>
    public async Task UseAsync(AdBlock ads)
    {
        Ads = ads;
        foreach (var page in _pages.Values) await page.UseAsync(ads).ConfigureAwait(false);
    }

    public async Task<PageSession> OpenPageAsync()
    {
        var page = await PageSession.CreateAsync(_cdp, SystemRegion.Current, _userAgent).ConfigureAwait(false);
        Adopt(page);
        await page.UseAsync(Ads).ConfigureAwait(false);
        return page;
    }

    private void Adopt(PageSession page)
    {
        (page.PlainHosts, page.Uploads) = (_plain, _uploads);
        _pages[page.Session] = page;
    }

    /// <summary>The page of a window that a script or a link opened.</summary>
    public async Task<PageSession> AttachPageAsync(string target)
    {
        var page = await PageSession.AttachAsync(_cdp, target, SystemRegion.Current, _userAgent).ConfigureAwait(false);
        Adopt(page);
        await page.SyncAsync().ConfigureAwait(false);
        await page.UseAsync(Ads).ConfigureAwait(false);
        // It set off before we could watch it: one headed somewhere plain is sent again, securely.
        if (NavigationRules.Secured(page.Url) is not null) await page.NavigateAsync(page.Url).ConfigureAwait(false);
        return page;
    }

    /// <summary>Closes a window nobody asked for, and says where it was going.</summary>
    public async Task<string> RefuseAsync(string target)
    {
        // The address follows the window by a moment.
        for (var i = 0; i < 50 && _opened.GetValueOrDefault(target) is null or ""; i++)
            await Task.Delay(10).ConfigureAwait(false);
        _opened.TryRemove(target, out var url);
        await _cdp.SendAsync("Target.closeTarget", p => p.WriteString("targetId", target)).ConfigureAwait(false);
        return url ?? "";
    }

    public async ValueTask DisposeAsync()
    {
        await _cdp.DisposeAsync().ConfigureAwait(false);
        _uploads.Dispose();
        _host?.Dispose();
    }
}
