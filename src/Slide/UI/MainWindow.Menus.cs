using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>The browser's menu, the menu of a right click, and zoom.</summary>
public sealed partial class MainWindow
{
    private static readonly double[] Zooms = [0.5, 0.67, 0.75, 0.8, 0.9, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5, 3];
    private readonly Dictionary<string, double> _zooms = new(StringComparer.OrdinalIgnoreCase);
    private MenuFlyout? _pageMenu;

    private void WireMenus()
    {
        Toolbar.MenuChosen += chosen =>
        {
            if (chosen == "new") _tabs?.Open();
            else if (chosen == "reopen") _tabs?.Reopen();
            else if (chosen == "history") OpenHistory();
            else if (chosen == "bookmarks") OpenHistory(bookmarksOnly: true);
            else if (chosen == "zoom-in") Zoom(1);
            else if (chosen == "zoom-out") Zoom(-1);
            else if (chosen == "zoom-reset") Zoom(0);
            else if (chosen == "downloads") OpenDownloads();
            else if (chosen == "settings") OpenSettings();
            else if (chosen == "find") FindInPage();
            else if (chosen == "pdf") Run(SaveAsPdfAsync());
            else if (chosen == "source") Run(ViewSourceAsync());
            else if (chosen == "about") AboutCard.Open();
        };
        Page.ZoomRequested += Zoom;
        Page.MenuRequested += at => ShowPageMenu(at);
        Finder.Closed += () => Page.Focus();
        Source.Closed += () => Page.Focus();
    }

    /// <summary>A step in (+1), out (-1) or back to actual size (0). Each site keeps its own.</summary>
    private void Zoom(int step)
    {
        if (_tabs?.Active is not { } tab) return;
        var now = Array.FindIndex(Zooms, z => z >= Page.Zoom - 0.001);
        var zoom = step == 0 ? 1 : Zooms[Math.Clamp(now + step, 0, Zooms.Length - 1)];
        if (zoom == 1) _zooms.Remove(Site(tab.Url));
        else _zooms[Site(tab.Url)] = zoom;
        ApplyZoom(tab.Url);
    }

    private static string Site(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Authority : "";

    private void ApplyZoom(string url)
    {
        var zoom = _zooms.GetValueOrDefault(Site(url), 1);
        if (zoom == Page.Zoom) return;
        Page.Zoom = zoom;
        Toolbar.ShowZoom(zoom);
    }

    /// <summary>The right-click menu: what fits what was clicked, then what always applies.</summary>
    private void ShowPageMenu(PageContext at, bool atPointer = true)
    {
        if (_tabs is not { Active: { Page: { } page } tab } tabs) return;
        var items = new List<Control>();
        void Add(string header, Action act, bool enabled = true)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            item.Click += (_, _) => act();
            items.Add(item);
        }
        void Line()
        {
            if (items.Count > 0 && items[^1] is not Separator) items.Add(new Separator());
        }
        void OpenBeside(string url) => tabs.Open(url, activate: false, index: tabs.All.ToList().IndexOf(tab) + 1, opener: tab);
        void CopyText(string text) => _ = Clipboard?.SetTextAsync(text);

        if (IsWeb(at.Link))
        {
            Add("Open link in new slide", () => OpenBeside(at.Link));
            Add("Copy link address", () => CopyText(at.Link));
            Add("Download link", () => Run(page.DownloadAsync(at.Link)));
            Line();
        }
        if (IsWeb(at.Image))
        {
            Add("Open image in new slide", () => OpenBeside(at.Image));
            Add("Copy image address", () => CopyText(at.Image));
            Add("Save image", () => Run(page.DownloadAsync(at.Image)));
            Line();
        }
        if (at.Editable)
        {
            Add("Cut", () => Page.Edit(Key.X), at.Selection.Length > 0);
            Add("Copy", () => Page.Edit(Key.C), at.Selection.Length > 0);
            Add("Paste", () => Page.Edit(Key.V));
            Line();
        }
        else if (at.Selection.Trim().Length > 0)
        {
            var words = at.Selection.Trim();
            var shown = words.Length > 24 ? words[..24].TrimEnd() + "…" : words;
            Add("Copy", () => Page.Edit(Key.C));
            // Always a search, even when the words look like an address.
            Add($"Search for “{shown.ReplaceLineEndings(" ")}”",
                () => tabs.Open(SearchPrefix + Uri.EscapeDataString(words.WellFormed()), index: tabs.All.ToList().IndexOf(tab) + 1, opener: tab));
            Line();
        }
        Add("Back", () => Run(page.BackAsync()), page.CanGoBack);
        Add("Forward", () => Run(page.ForwardAsync()), page.CanGoForward);
        Add("Reload", () => Run(page.ReloadAsync()));
        Line();
        Add("Select all", () => Page.Edit(Key.A));
        Line();
        Add("Save as PDF…", () => Run(SaveAsPdfAsync()));
        Add("View source", () => Run(ViewSourceAsync()));

        _pageMenu?.Hide();
        _pageMenu = new MenuFlyout { ItemsSource = items };
        _pageMenu.ShowAt(Page, showAtPointer: atPointer);
        if (!atPointer)
            Dispatcher.UIThread.Post(() => items.OfType<MenuItem>().FirstOrDefault(i => i.IsEnabled)?.Focus(NavigationMethod.Tab),
                DispatcherPriority.Loaded);
    }

    /// <summary>The right-click menu, for what has the focus.</summary>
    private async Task ShowKeyboardMenuAsync()
    {
        if (Current is not { } page) return;
        var (x, y) = await page.FocusPointAsync();
        var found = await page.ContextAsync(x, y);
        if (Current == page) ShowPageMenu(found, atPointer: false);
    }

    /// <summary>The menu now open on the page, if any.</summary>
    public MenuFlyout? PageMenu => _pageMenu is { IsOpen: true } ? _pageMenu : null;

    private static bool IsWeb(string url) =>
        url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
}
