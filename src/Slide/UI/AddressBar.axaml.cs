using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

public sealed partial class AddressBar : UserControl
{
    private string _url = "";
    /// <summary>What the user has typed, which the field may show completed.</summary>
    private string _typed = "";
    private (string Text, string Url)? _completed;
    private bool _mayComplete, _shown;

    public AddressBar()
    {
        InitializeComponent();
        Address.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                // A completed host goes to the address it was completed from, scheme and all.
                Submit(Matches.Selected?.Url
                    ?? (_completed is { } done && done.Text == Address.Text ? done.Url : Address.Text ?? ""));
            else if (e.Key == Key.Escape && Matches.IsOpen) Matches.Close();
            else if (e.Key == Key.Escape) { Address.Text = _url; Address.SelectAll(); }
            else if (e.Key is Key.Down or Key.Up && Matches.IsOpen) Matches.Step(e.Key == Key.Down ? 1 : -1);
            else return;
            e.Handled = true;
        };
        // Only what the user types is looked up, not an address the page puts there.
        Address.TextChanged += (_, _) =>
        {
            var text = Address.Text ?? "";
            if (_completed is { } done && done.Text == text) return; // Our own doing.
            _completed = null;
            // Completing what is being deleted would make it impossible to delete.
            _mayComplete = !_typed.StartsWith(text, StringComparison.OrdinalIgnoreCase) && Address.CaretIndex == text.Length;
            (_typed, _shown) = (text, false);
            if (Address.IsFocused && text != _url && text.Length > 0) Typed?.Invoke(text);
            else Matches.Close();
        };
        Matches.Chosen += Submit;
        Star.Click += (_, _) => StarClicked?.Invoke();
        Address.GotFocus += (_, _) =>
        {
            _typed = "";
            Dress();
        };
        Address.LostFocus += (_, _) =>
        {
            Matches.Close();
            Dress();
        };
        Back.Click += (_, _) => BackClicked?.Invoke();
        Forward.Click += (_, _) => ForwardClicked?.Invoke();
        Reload.Click += (_, _) => ReloadClicked?.Invoke();
        Blocked.Click += (_, _) => BlockedClicked?.Invoke();
        Transfers.Click += (_, _) => MenuChosen?.Invoke("downloads");
        Restore.Click += (_, _) => RestoreClicked?.Invoke();
        var flyout = new Flyout { Content = About, Placement = PlacementMode.BottomEdgeAlignedLeft };
        flyout.Opening += (_, _) =>
        {
            About.Show(_url);
            SiteOpened?.Invoke();
        };
        Site.Flyout = flyout;
        About.Chosen += chosen => MenuChosen?.Invoke(chosen);
        About.ForgetClicked += () =>
        {
            flyout.Hide();
            ForgetSiteClicked?.Invoke();
        };
    }

    public event Action<string>? Typed;
    public event Action? StarClicked;
    /// <summary>A menu item was chosen: its tag says which.</summary>
    public event Action<string>? MenuChosen;

    private void OnMenu(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string chosen }) MenuChosen?.Invoke(chosen);
    }

    /// <summary>The panel behind the site button.</summary>
    internal SiteInfo About { get; } = new();
    public event Action? SiteOpened;
    public event Action? ForgetSiteClicked;

    /// <summary>For the keyboard: opens the browser menu.</summary>
    public void OpenMenu()
    {
        var flyout = (MenuFlyout)Menu.Flyout!;
        flyout.ShowAt(Menu);
        // Arrows and Enter go to what has the focus: it has to be in the menu.
        Dispatcher.UIThread.Post(() => flyout.Items.OfType<MenuItem>().FirstOrDefault()?.Focus(NavigationMethod.Tab),
            DispatcherPriority.Loaded);
    }

    public void ShowZoom(double zoom)
    {
        var level = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{zoom * 100:F0}%");
        ZoomItem.Header = $"Zoom ({level})";
        About.ShowZoom(level);
    }

    private void Submit(string text)
    {
        Matches.Close();
        (_typed, _completed) = ("", null);
        Submitted?.Invoke(text);
    }

    /// <summary>Matches for <paramref name="typed"/>, unless the field has moved on.</summary>
    public void ShowSuggestions(string typed, IReadOnlyList<Suggestion> found)
    {
        if (!Address.IsFocused || _typed != typed) return;
        Matches.Show(Field, found, more: _shown);
        _shown = true;
        if (_mayComplete) Complete(found);
    }

    /// <summary>Fills in the rest of a visited host, selected, so that typing on replaces it.</summary>
    private void Complete(IReadOnlyList<Suggestion> found)
    {
        if (_typed.Contains(' ')) return;
        foreach (var page in found)
        {
            if (page.IsSearch || !Uri.TryCreate(page.Url, UriKind.Absolute, out var uri)) continue;
            var host = uri.Authority;
            if (host.StartsWith("www.", StringComparison.Ordinal) && !_typed.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
                host = host[4..];
            if (host.Length <= _typed.Length || !host.StartsWith(_typed, StringComparison.OrdinalIgnoreCase)) continue;
            _completed = (_typed + host[_typed.Length..], uri.GetLeftPart(UriPartial.Authority) + "/");
            _mayComplete = false;
            Address.Text = _completed.Value.Text;
            Address.SelectionStart = _typed.Length;
            Address.SelectionEnd = _completed.Value.Text.Length;
            return;
        }
    }

    /// <summary>A word about the files coming in, once there are any; it opens the list.</summary>
    public void ShowDownloads(IReadOnlyList<Browser.Download> all)
    {
        var running = all.Where(d => d.State == Browser.DownloadState.Running).ToArray();
        var total = running.Sum(d => d.Total);
        Transfers.IsVisible = all.Count > 0;
        Transfers.Content = all.Any(d => d.State == Browser.DownloadState.Waiting) ? "Keep file?"
            : running.Length == 0 ? "Downloads"
            : total > 0 && running.All(d => d.Total > 0) ? $"Downloading {100 * running.Sum(d => d.Received) / total}%"
            : "Downloading…";
    }

    /// <summary>Offered after a crash, when something typed can be put back.</summary>
    public event Action? RestoreClicked;

    public void ShowRestore(bool offered) => Restore.IsVisible = offered;

    public void ShowStar(bool offered, bool on)
    {
        Star.IsVisible = offered;
        StarGlyph.Classes.Set("on", on);
        var name = on ? "Remove bookmark" : "Bookmark this page";
        Avalonia.Automation.AutomationProperties.SetName(Star, name);
        ToolTip.SetTip(Star, $"{name} (Ctrl+D)");
    }

    public event Action<string>? Submitted;
    public event Action? BackClicked;
    public event Action? ForwardClicked;
    public event Action? BlockedClicked;

    /// <summary>Offers what the page tried to open unasked, if anything.</summary>
    public void ShowBlocked(IReadOnlyList<string> urls)
    {
        Blocked.IsVisible = urls.Count > 0;
        if (urls.Count > 0) ToolTip.SetTip(Blocked, $"Open {urls[^1]}");
    }

    /// <summary>Reload, or stop while the page is loading.</summary>
    public event Action? ReloadClicked;

    /// <summary>The page's address. What is being typed is never overwritten.</summary>
    public void Show(string url)
    {
        var shown = url == "about:blank" ? "" : url;
        var typing = Address.IsFocused && Address.Text != _url;
        _url = shown;
        if (!typing)
        {
            (_typed, _completed) = (shown, null);
            Address.Text = shown;
        }
        Dress();
    }

    /// <summary>Another tab's address: what was being typed belongs to the one left.</summary>
    public void Reset(string url)
    {
        Matches.Close();
        _url = url == "about:blank" ? "" : url;
        (_typed, _completed) = (_url, null);
        Address.Text = _url;
        Dress();
    }

    /// <summary>At rest the host stands out; while typing it is plain text.</summary>
    private void Dress()
    {
        NotSecure.IsVisible = _url.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
        Site.IsVisible = _url.StartsWith("http", StringComparison.OrdinalIgnoreCase);
        var resting = !Address.IsFocused && _url.Length > 0 && Address.Text == _url;
        Address.Classes.Set("resting", resting);
        Location.IsVisible = resting;
        if (!resting) return;
        var (before, host, after) = UrlParts.Split(_url);
        var emphasized = new Run(host);
        emphasized.Classes.Add("host");
        Location.Inlines!.Clear();
        Location.Inlines.AddRange([new Run(before), emphasized, new Run(after)]);
    }

    public void ShowNavigation(bool canGoBack, bool canGoForward, bool loading)
    {
        Back.IsEnabled = canGoBack;
        Forward.IsEnabled = canGoForward;
        ReloadIcon.Data = (Geometry)this.FindResource(loading ? "CloseIcon" : "ReloadIcon")!;
        Avalonia.Automation.AutomationProperties.SetName(Reload, loading ? "Stop" : "Reload");
        ToolTip.SetTip(Reload, loading ? "Stop (Esc)" : "Reload (Ctrl+R)");
    }

    public void Edit()
    {
        _typed = ""; // What comes next is new, not a shortening of the address shown.
        Address.Focus();
        Address.SelectAll();
    }
}
