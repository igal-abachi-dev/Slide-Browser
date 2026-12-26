using Avalonia.Threading;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>The engine behind the window: started, listened to, and started again if it stops.</summary>
public sealed partial class MainWindow
{
    private const int RestartsAllowed = 3;
    private readonly List<long> _restarts = [];
    private BrowserSession? _session;
    internal BrowserSession? EngineSession => _session;
    private bool _closing;

    /// <summary>For tests, which stop the engine to see it come back.</summary>
    internal int? EngineProcess => _session?.ProcessId;

    public async Task ConnectAsync()
    {
        Say("Starting the engine…");
        try
        {
            Closed += async (_, _) =>
            {
                _closing = true;
                if (_session is { } running) await running.DisposeAsync();
            };
            await StartSessionAsync();
            // Pages come from whichever engine is running when they are wanted.
            var tabs = _tabs = new TabSet(() => _session!.OpenPageAsync());
            tabs.Changed += Render;
            tabs.Selected += Stage;
            tabs.Attached += Listen;
            await WireDownloadsAsync();
            Say(null);
            Remember(tabs);
            var restored = _memory is not null && await _memory.RestoreAsync();
            // What Slide was asked to open comes after what was open before, the first of it in front.
            var asked = StartAddresses.Select(url => tabs.Open(url, activate: false)).ToArray();
            if (asked.Length > 0) tabs.Select(asked[0]);
            else if (!restored) tabs.Open();
            await tabs.Active!.Loaded;
        }
        catch (Exception e) when (IsEngineFailure(e))
        {
            Say(e.Message, warning: true);
        }
    }

    /// <summary>Addresses to open at start, from the command line.</summary>
    internal IReadOnlyList<string> StartAddresses { get; init; } = [];

    private static bool IsEngineFailure(Exception e) =>
        e is Engine.CdpException or System.Net.WebSockets.WebSocketException or UriFormatException;

    private async Task<BrowserSession> StartSessionAsync()
    {
        var session = await BrowserSession.StartAsync(default, Profile?.Settings.BlockThirdPartyCookies ?? true);
        _session = session;
        await session.UseAsync(Ads);
        await PutBackLoginsAsync(session);
        session.Frame += Page.Receive;
        session.Lost += () => Dispatcher.UIThread.Post(() => Run(RestartEngineAsync(session)));
        session.PopupOpened += (target, opener) => Dispatcher.UIThread.Post(() => AddPopup(session, target, opener));
        session.PageClosed += page => Dispatcher.UIThread.Post(() =>
        {
            _tabs?.Gone(page);
            if (_tabs?.All.Count == 0) Close(); // The last slide closes the window.
        });
        session.PageCrashed += page => Dispatcher.UIThread.Post(() => Cracked(page));
        return session;
    }

    private void Cracked(PageSession page)
    {
        if (_tabs is not { } tabs) return;
        Note("A page stopped.");
        if (tabs.Active?.Page == page)
        {
            Question.Present(null, page.Url);
            Picking.Close();
            Finder.Close();
        }
        tabs.Crashed(page);
        if (tabs.All.Count == 0) Close();
    }

    /// <summary>The engine is gone, and every page with it. The slides stay, and load again.</summary>
    private async Task RestartEngineAsync(BrowserSession lost)
    {
        if (_closing || _session != lost || _tabs is not { } tabs) return;
        LoadLine.Classes.Set("on", false);
        Note($"The engine stopped.\n{lost.Complaints}".TrimEnd());
        _downloads?.Abandon();
        // One that stops as soon as it starts would otherwise be started for ever.
        var now = Environment.TickCount64;
        _restarts.RemoveAll(at => now - at > 60_000);
        if (_restarts.Count >= RestartsAllowed)
        {
            Say("The engine keeps stopping. Restart Slide.", warning: true);
            return;
        }
        _restarts.Add(now);
        Say("The engine stopped. Starting it again…", warning: true);
        try
        {
            await lost.DisposeAsync();
            var session = await StartSessionAsync();
            await AttachDownloadsAsync(session);
            Question.Present(null, "");
            Picking.Close();
            Finder.Close();
            _onStage = null;
            Say(null);
            tabs.Reset();
        }
        catch (Exception e) when (IsEngineFailure(e))
        {
            Say(e.Message, warning: true);
        }
    }

    private void Note(string what)
    {
        if (Profile is { } profile) CrashLog.Write(profile.Folder, what);
    }

    /// <summary>Loads the slide again, giving it a new page if its old one stopped.</summary>
    private void ReloadActive()
    {
        if (_tabs?.Active is not { } tab) return;
        if (tab.Page is null && tab.Failure is not null) _tabs.Revive(tab);
        else OnPage(p => p.ReloadAsync());
    }
}
