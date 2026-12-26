using Avalonia.Input;
using Avalonia.Interactivity;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>What the chrome does when asked: by its buttons, the mouse's side buttons, or keys.</summary>
public sealed partial class MainWindow
{
    private void WireChrome()
    {
        Tabs.NewRequested += () => _tabs?.Open();
        Tabs.Chosen += id => WithTab(id, tab => _tabs!.Select(tab));
        Tabs.CloseRequested += id => WithTab(id, CloseTab);
        Tabs.Moved += (id, index) => WithTab(id, tab => _tabs!.Move(tab, index));

        Toolbar.Submitted += typed =>
        {
            if (UrlInput.ToUrl(typed, SearchPrefix) is { } url) Go(url);
        };
        Question.Answered += Answer;
        Toolbar.BlockedClicked += OpenBlocked;
        Page.Drawn += Scroll.Refresh;
        Toolbar.StarClicked += () => Page.Focus();
        Toolbar.BackClicked += () => OnPage(p => p.BackAsync());
        Toolbar.ForwardClicked += () => OnPage(p => p.ForwardAsync());
        Toolbar.ReloadClicked += () =>
        {
            if (Current is { IsLoading: true } loading) Run(loading.StopAsync());
            else ReloadActive();
        };
        Retry.Click += (_, _) => ReloadActive();
        Stay.Click += (_, _) => OnPage(p => p.StayAsync());
        Plain.Click += (_, _) => OnPage(p => p.ContinuePlainAsync());
        Page.HistoryRequested += by => OnPage(p => by < 0 ? p.BackAsync() : p.ForwardAsync());

        // Before the page sees the key.
        AddHandler(KeyDownEvent, (_, e) => e.Handled = !AboutCard.IsVisible && Shortcut(e.Key, e.KeyModifiers),
            RoutingStrategies.Tunnel);
    }

    private bool Shortcut(Key key, KeyModifiers modifiers)
    {
        var command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        var history = OperatingSystem.IsMacOS() ? Key.Y : Key.H; // Cmd+H hides the app there.
        if (modifiers == command && key == Key.L || modifiers == KeyModifiers.None && key == Key.F6)
        {
            History.Close();
            Toolbar.Edit();
            return true;
        }
        if (modifiers == KeyModifiers.None && key == Key.F10 || modifiers == KeyModifiers.Alt && key == Key.F)
        {
            Toolbar.OpenMenu();
            return true;
        }
        if (_tabs is not { Active: { } tab } tabs) return false;
        if (modifiers == command && key == history)
        {
            if (History.IsVisible) History.Close();
            else OpenHistory();
            return true;
        }
        // The history view covers the page; keys that act on the page leave it first.
        if (Source.IsVisible)
        {
            if (modifiers != command || key is not (Key.T or Key.W)) return false;
            Source.Close();
        }
        if (SettingsPage.IsVisible)
        {
            if (modifiers != command || key is not (Key.T or Key.W)) return false;
            SettingsPage.Close();
        }
        if (Downloaded.IsVisible)
        {
            if (modifiers != command || key is not (Key.T or Key.W)) return false;
            Downloaded.Close();
        }
        if (History.IsVisible)
        {
            if (modifiers != command || key is not (Key.T or Key.W)) return false;
            History.Close();
        }

        if (modifiers == command && key == Key.T) tabs.Open();
        else if (modifiers == command && key == Key.D) _memory?.ToggleBookmarkAsync();
        else if (modifiers == command && key == Key.OemComma) OpenSettings();
        else if (modifiers == command && key == Key.F) FindInPage();
        else if (modifiers == (OperatingSystem.IsMacOS() ? command | KeyModifiers.Shift : command) && key == Key.J) OpenDownloads();
        else if (modifiers == command && key == Key.P) Run(SaveAsPdfAsync());
        else if (modifiers == command && key == Key.U) Run(ViewSourceAsync());
        else if (modifiers == (command | KeyModifiers.Shift) && key == Key.O) OpenHistory(bookmarksOnly: true);
        else if ((modifiers & ~KeyModifiers.Shift) == command && key is Key.OemPlus or Key.Add) Zoom(1);
        else if (modifiers == command && key is Key.OemMinus or Key.Subtract) Zoom(-1);
        else if (modifiers == command && key is Key.D0 or Key.NumPad0) Zoom(0);
        else if (modifiers == command && key == Key.W) CloseTab(tab);
        else if (modifiers == (command | KeyModifiers.Shift) && key == Key.T) tabs.Reopen();
        else if (modifiers == KeyModifiers.Control && key == Key.Tab) tabs.Step(1);
        else if (modifiers == (KeyModifiers.Control | KeyModifiers.Shift) && key == Key.Tab) tabs.Step(-1);
        else if (modifiers == (command | KeyModifiers.Shift) && key is Key.PageUp or Key.PageDown)
            tabs.Move(tab, tabs.All.ToList().IndexOf(tab) + (key == Key.PageUp ? -1 : 1)); // Dragging, by keyboard.
        else if (modifiers == command && key is >= Key.D1 and <= Key.D9)
            // 9 is the last slide, however many there are.
            tabs.Select(tabs.All[key == Key.D9 ? tabs.All.Count - 1 : Math.Min(key - Key.D1, tabs.All.Count - 1)]);
        else if (modifiers == KeyModifiers.Shift && key == Key.F10 || key == Key.Apps) Run(ShowKeyboardMenuAsync());
        else if (modifiers == KeyModifiers.Alt && key == Key.Left) OnPage(p => p.BackAsync());
        else if (modifiers == KeyModifiers.Alt && key == Key.Right) OnPage(p => p.ForwardAsync());
        else if (modifiers == command && key == Key.R || modifiers == KeyModifiers.None && key == Key.F5)
            ReloadActive();
        else if (modifiers == KeyModifiers.None && key == Key.Escape && tab.IsLoading && !Finder.IsVisible) OnPage(p => p.StopAsync());
        else return false;
        return true;
    }

    private void WithTab(int id, Action<PageTab> act)
    {
        if (_tabs?.All.FirstOrDefault(t => t.Id == id) is { } tab) act(tab);
    }

    private void OnPage(Func<PageSession, Task> command)
    {
        if (Current is { } page) Run(command(page));
    }

    private static async void Run(Task command)
    {
        try { await command; }
        catch (Engine.CdpException) { } // The page's own events say what went wrong.
    }
}
