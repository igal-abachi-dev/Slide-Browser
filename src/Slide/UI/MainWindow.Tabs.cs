using Avalonia.Threading;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>The engine, the slides in it, and showing the one on the stage.</summary>
public sealed partial class MainWindow
{
    private TabSet? _tabs;
    private PageTab? _onStage;
    private int _rendering;

    /// <summary>The page on screen, once the engine is running.</summary>
    public PageSession? Current => _tabs?.Active?.Page;

    /// <summary>The open slides, once the engine is running.</summary>
    public TabSet? Slides => _tabs;

    /// <summary>Starts the engine and opens a page. Problems are said where the page would be.</summary>
    private void AddPopup(BrowserSession session, string target, string opener)
    {
        if (_tabs is not { } tabs) return;
        var from = tabs.All.ToList().FindIndex(t => t.Page?.TargetId == opener);
        if (from < 0) return;
        var tab = tabs.All[from];
        if (tab.Page!.TakeActivation())
            tabs.Open(index: from + 1, page: () => session.AttachPageAsync(target), opener: tab);
        else Run(Block(session, tab, target));
    }

    /// <summary>A window nobody asked for is closed, and can still be opened from the address bar.</summary>
    private async Task Block(BrowserSession session, PageTab tab, string target)
    {
        var url = await session.RefuseAsync(target);
        if (url.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !tab.Blocked.Contains(url) && tab.Blocked.Count < 20)
            tab.Blocked.Add(url);
        Render();
    }

    private void OpenBlocked()
    {
        if (_tabs is not { Active: { Blocked: [.., var last] } tab } tabs) return;
        tab.Blocked.Remove(last);
        tabs.Open(last, index: tabs.All.ToList().IndexOf(tab) + 1, opener: tab);
        Render();
    }

    private void CloseTab(PageTab tab)
    {
        if (_tabs is not { } tabs) return;
        tabs.Close(tab);
        if (tabs.All.Count == 0) Close(); // The last slide closes the window.
    }

    private void Listen(PageTab tab)
    {
        var page = tab.Page!;
        _memory?.Follow(page);
        var at = page.Url;
        page.Changed += () =>
        {
            // What one document tried says nothing about the next.
            if (at != page.Url) tab.Blocked.Clear();
            at = page.Url;
            Render();
        };
        page.Dialog += dialog => Dispatcher.UIThread.Post(() => Asked(tab, dialog));
        // A log-in usually ends in a new page.
        page.Arrived += () => Dispatcher.UIThread.Post(() => Run(SaveLoginsAsync()));
        page.FileChooser += (node, many) => Dispatcher.UIThread.Post(() => Run(ChooseFilesAsync(page, node, many)));
    }

    private void Asked(PageTab tab, PageDialog dialog)
    {
        // A page asked to make room, that would rather not be left: it stays, without bothering anyone.
        if (dialog.Kind == "beforeunload" && _tabs?.Stays(tab) == true)
        {
            Run(tab.Page!.AnswerDialogAsync(false));
            return;
        }
        tab.Dialog = dialog;
        // Leaving is the one question that cannot wait to be visited.
        if (dialog.Kind == "beforeunload") _tabs?.Object(tab);
        if (tab == _tabs?.Active) Question.Present(dialog, tab.Url);
    }

    private void Answer(bool accept, string? text)
    {
        if (_tabs is not { Active: { Page: { } page } tab }) return;
        tab.Dialog = null;
        Question.Present(null, tab.Url);
        Page.Focus();
        Run(page.AnswerDialogAsync(accept, text));
    }

    /// <summary>Puts a tab on the stage: the picture it was left with at once, then live.</summary>
    private void Stage(PageTab tab)
    {
        var switched = tab != _onStage;
        if (switched && _onStage is { Page: { } left } old) old.Picture = Page.PictureOf(left);
        _onStage = tab;
        if (tab.Page is { } page) _ = Page.ShowAsync(page, tab.Picture);
        else Page.Clear();
        ApplyZoom(tab.Url);
        Scroll.Show(tab.Page);
        if (!switched) return;
        Picking.Close();
        Finder.Close();
        Source.Close();
        LinkBox.IsVisible = false;
        Question.Present(tab.Dialog, tab.Url);
        Toolbar.Reset(tab.Url);
        // A new slide waits for an address; a page takes the keyboard.
        if (tab.Url == "about:blank") Toolbar.Edit();
        else Page.Focus();
    }

    /// <summary>Redraws the chrome once, however many events asked. Safe from any thread.</summary>
    private void Render()
    {
        if (Interlocked.Exchange(ref _rendering, 1) != 0) return;
        Dispatcher.UIThread.Post(() =>
        {
            Volatile.Write(ref _rendering, 0);
            if (_tabs is not { Active: { } tab } tabs) return;
            Tabs.Show([.. tabs.All.Select(t => t.Show(t == tab))]);
            var name = tab.Name;
            Title = name == "New slide" ? "Slide" : $"{name} - Slide";
            var (url, loading, error) = (tab.Url, tab.IsLoading, tab.Error);
            Toolbar.Show(url);
            Welcomed(url);
            Toolbar.ShowNavigation(tab.Page?.CanGoBack == true, tab.Page?.CanGoForward == true, loading);
            LoadLine.Classes.Set("on", loading);
            Blank.IsVisible = url == "about:blank" && !loading;
            Waiting.IsVisible = loading && tab.Page?.HasContent != true;
            WaitingText.Text = Uri.TryCreate(url, UriKind.Absolute, out var going) && going.Host.Length > 0
                ? $"Loading {going.Host}…" : "Loading…";
            Toolbar.ShowBlocked(tab.Blocked);
            // Not before the page is really there: its address is shown while it is still blank.
            Toolbar.ShowRestore(tab is { Lost: { } lost, Page: { HasContent: true, IsLoading: false } } && lost.Url == url);
            ApplyZoom(url);
            Scroll.Refresh(); // What arrived may have made the page longer.
            _memory?.Show(url);
            _memory?.Changed();
            var refused = error == "net::ERR_BLOCKED_BY_CLIENT"
                ? "This address is a known ad or tracking server, so it was not opened.\nThe button beside the address can allow it."
                : $"This page did not load.\n{error}";
            var insecure = tab.Page?.Insecure;
            Say(insecure is not null ? Unsafe(insecure) : error is null ? null : tab.Failure ?? refused, warning: true);
            Retry.IsVisible = tab.Failure is not null;
            Unsecured.IsVisible = insecure is not null;
        });
    }
}
