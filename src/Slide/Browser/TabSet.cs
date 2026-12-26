using Slide.Browser.Engine;

namespace Slide.Browser.Browser;

/// <summary>
/// The open slides, their order and which one is on the stage. A page is made when its tab is first
/// shown. Used from the UI thread only.
/// </summary>
public sealed partial class TabSet(Func<Task<PageSession>> open)
{
    private const int Remembered = 25;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    private readonly List<PageTab> _tabs = [];
    private readonly List<(string Url, int Index)> _closed = [];
    private int _ids;

    public IReadOnlyList<PageTab> All => _tabs;
    public PageTab? Active { get; private set; }

    /// <summary>Something about the list changed.</summary>
    public event Action? Changed;
    /// <summary>Another tab is on the stage, or the one on it got its page.</summary>
    public event Action<PageTab>? Selected;
    /// <summary>A tab got its page: listen to it.</summary>
    public event Action<PageTab>? Attached;

    /// <param name="page">Where the page comes from, if not a new one. A popup brings its own.</param>
    public PageTab Open(string url = "about:blank", bool activate = true, int? index = null,
        Func<Task<PageSession>>? page = null, PageTab? opener = null)
    {
        var tab = new PageTab(++_ids) { StartUrl = url, Opener = opener, Scripted = page is not null };
        _tabs.Insert(Math.Clamp(index ?? _tabs.Count, 0, _tabs.Count), tab);
        // A tab given an address loads it even while another is on the stage.
        if (page is not null) tab.Loaded = LoadAsync(tab, page);
        else if (url != "about:blank" && !activate) tab.Loaded = LoadAsync(tab, open);
        if (activate || Active is null) Select(tab);
        else Changed?.Invoke();
        return tab;
    }

    /// <summary>The slides of last time. Each gets its page when first shown.</summary>
    public void Restore(IEnumerable<(string Url, string Title)> saved, int active)
    {
        var first = _tabs.Count;
        foreach (var (url, title) in saved) _tabs.Add(new PageTab(++_ids) { StartUrl = url, SavedTitle = title });
        if (_tabs.Count > first) Select(_tabs[Math.Clamp(first + active, first, _tabs.Count - 1)]);
    }

    public void Select(PageTab tab)
    {
        if (Active == tab || !_tabs.Contains(tab)) return;
        if (Active is { } left) left.LastShown = Environment.TickCount64;
        Active = tab;
        var load = tab.Page is null && tab.Loaded.IsCompleted && tab.Failure is null;
        Selected?.Invoke(tab);
        if (load) tab.Loaded = LoadAsync(tab, open);
        Changed?.Invoke();
    }

    /// <summary>Loads <paramref name="url"/> in the tab, now or as soon as it has its page.</summary>
    public Task NavigateAsync(PageTab tab, string url)
    {
        if (tab.Page is { } page) return page.NavigateAsync(url);
        (tab.StartUrl, tab.ScrollTop) = (url, 0);
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Closes a slide. A page with something on it is asked, so it can object when work would be lost;
    /// its tab leaves the strip at once and comes back if it does.
    /// </summary>
    public void Close(PageTab tab)
    {
        if (!_tabs.Contains(tab) || tab.ClosingFrom is not null) return;
        // A page held up by its own alert cannot be asked anything: a loop of them must not trap the user.
        if (tab.Page is not { HasContent: true } page || tab.Dialog is { Kind: not "beforeunload" })
        {
            Drop(tab);
            if (tab.Page is { } blank) _ = Quietly(blank.CloseAsync());
            return;
        }
        tab.ClosingFrom = _tabs.IndexOf(tab);
        // The last one stays in sight until its page is gone: the window goes with it.
        if (_tabs.Count > 1) Drop(tab);
        _ = AskAsync(tab, page);
    }

    private async Task AskAsync(PageTab tab, PageSession page)
    {
        await Quietly(page.RequestCloseAsync());
        await Task.Delay(Patience);
        // Neither gone nor asking: it is stuck, and is closed regardless.
        if (tab.ClosingFrom is not null && tab.Dialog is not { Kind: "beforeunload" }) await Quietly(page.CloseAsync());
    }

    /// <summary>The page objects to closing: the slide returns to its place, in front, to ask the user.</summary>
    public void Object(PageTab tab)
    {
        if (tab.ClosingFrom is not { } at) return;
        tab.ClosingFrom = null;
        if (!_tabs.Contains(tab))
        {
            _tabs.Insert(Math.Min(at, _tabs.Count), tab);
            if (_closed.Count > 0 && _closed[^1].Url == tab.Url) _closed.RemoveAt(_closed.Count - 1);
        }
        Select(tab);
        Changed?.Invoke();
    }

    /// <summary>The engine says a page is gone, closed by us or by itself.</summary>
    public void Gone(PageSession page)
    {
        if (_tabs.FirstOrDefault(t => t.Page == page) is not { } tab) return;
        if (tab.Suspending && tab.ClosingFrom is null)
        {
            Suspended(tab);
            return;
        }
        tab.ClosingFrom = null;
        Drop(tab);
    }

    /// <summary>A page's process ended. Its slide stays, and can be loaded again.</summary>
    public void Crashed(PageSession page)
    {
        if (_tabs.FirstOrDefault(t => t.Page == page) is not { } tab) return;
        if (tab.ClosingFrom is not null)
        {
            tab.ClosingFrom = null;
            Drop(tab);
        }
        else
        {
            Unload(tab);
            tab.Failure = "This slide cracked: the page stopped working.";
            if (Active == tab) Selected?.Invoke(tab);
            Changed?.Invoke();
        }
        _ = Quietly(page.CloseAsync());
    }

    public void Revive(PageTab tab)
    {
        if (tab.Page is not null || tab.Failure is null || !_tabs.Contains(tab)) return;
        tab.Failure = null;
        tab.Loaded = LoadAsync(tab, open);
        if (Active == tab) Selected?.Invoke(tab);
        Changed?.Invoke();
    }

    /// <summary>Every page is gone with its engine: the slides stay, and get new ones as they are shown.</summary>
    public void Reset()
    {
        foreach (var tab in _tabs.ToArray())
        {
            // One that was being closed is closed.
            if (tab.ClosingFrom is not null) Drop(tab);
            else
            {
                Unload(tab);
                (tab.Failure, tab.Loaded) = (null, Task.CompletedTask);
            }
        }
        if (Active is not { } active) return;
        Active = null;
        Select(active);
    }

    /// <summary>Takes a tab's page from it, keeping where it was.</summary>
    private static void Unload(PageTab tab)
    {
        var (url, name) = (tab.Url, tab.Page?.Title ?? tab.SavedTitle);
        (tab.Page, tab.StartUrl, tab.SavedTitle, tab.Dialog) = (null, url, name, null);
        (tab.Lost, tab.Typed) = (tab.Typed ?? tab.Lost, null);
        tab.Suspending = false;
        tab.Generation++;
    }

    private void Drop(PageTab tab)
    {
        var at = _tabs.IndexOf(tab);
        _tabs.RemoveAt(at);
        if (tab.Url != "about:blank")
        {
            _closed.Add((tab.Url, at));
            if (_closed.Count > Remembered) _closed.RemoveAt(0);
        }
        if (Active == tab)
        {
            Active = null;
            // Back to where it was opened from, else the neighbour that slid into its place.
            var next = tab.Opener is { } from && _tabs.Contains(from) ? from
                : _tabs.Count > 0 ? _tabs[Math.Min(at, _tabs.Count - 1)] : null;
            if (next is not null) Select(next);
        }
        Changed?.Invoke();
    }

    /// <summary>The last closed slide, back where it was.</summary>
    public void Reopen()
    {
        if (_closed.Count == 0) return;
        var (url, index) = _closed[^1];
        _closed.RemoveAt(_closed.Count - 1);
        Open(url, index: index);
    }

    public void Move(PageTab tab, int index)
    {
        var at = _tabs.IndexOf(tab);
        index = Math.Clamp(index, 0, _tabs.Count - 1);
        if (at < 0 || at == index) return;
        _tabs.RemoveAt(at);
        _tabs.Insert(index, tab);
        Changed?.Invoke();
    }

    /// <summary>The next or previous slide, round the ends.</summary>
    public void Step(int by)
    {
        if (Active is { } active) Select(_tabs[(_tabs.IndexOf(active) + by + _tabs.Count) % _tabs.Count]);
    }

    private async Task LoadAsync(PageTab tab, Func<Task<PageSession>> source)
    {
        var generation = tab.Generation;
        await Task.Yield(); // The caller first puts this task on the tab.
        try
        {
            var page = await source();
            if (!_tabs.Contains(tab) || tab.Generation != generation)
            {
                await Quietly(page.CloseAsync());
                return;
            }
            tab.Page = page;
            Attached?.Invoke(tab);
            Return(tab, page);
            if (tab.StartUrl != "about:blank") _ = Quietly(page.NavigateAsync(tab.StartUrl));
            if (Active == tab) Selected?.Invoke(tab);
        }
        catch (CdpException e)
        {
            if (tab.Generation != generation) return;
            tab.Failure = e.Message;
            if (Active == tab) Selected?.Invoke(tab);
        }
        Changed?.Invoke();
    }

    private static async Task Quietly(Task command)
    {
        try { await command; }
        catch (CdpException) { } // A page that is going away, or an engine that has, says so elsewhere.
    }
}
