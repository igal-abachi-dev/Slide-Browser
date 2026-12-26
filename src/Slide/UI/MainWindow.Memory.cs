using Slide.Browser.Browser;
using Slide.Browser.Data;

namespace Slide.Browser.UI;

/// <summary>What the window remembers between runs. Without a profile it remembers nothing.</summary>
public sealed partial class MainWindow
{
    private Memory? _memory;

    private readonly Profile? _profile;

    /// <summary>Set before the window is shown, so that the chosen theme is there from the first picture.</summary>
    public Profile? Profile
    {
        get => _profile;
        init
        {
            _profile = value;
            if (value is null) return;
            ApplyTheme(value.Settings.Theme);
            Blank.FirstRun = !value.Settings.Welcomed;
        }
    }

    private void OpenHistory(bool bookmarksOnly = false)
    {
        CloseViews();
        _memory?.OpenHistory(bookmarksOnly);
    }

    /// <summary>How the search engine is asked for suggestions.</summary>
    public Func<Uri, CancellationToken, Task<string>> FetchSuggestions { get; init; } = SearchSuggest.Fetch;

    private string SearchPrefix => Profile?.Settings.SearchPrefix ?? UrlInput.SearchPrefix;

    private void WireMemory()
    {
        History.Chosen += url => Go(url);
        History.Closed += () => Page.Focus();
        // The program may end as soon as the window has: these wait for the writes, briefly.
        Closing += (_, _) => _memory?.FinishAsync().Wait(TimeSpan.FromSeconds(2));
        Closed += (_, _) => Profile?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
    }

    private void Remember(TabSet tabs)
    {
        if (Profile is { Store: { } store } profile)
            _memory = new Memory(profile, store, tabs, Toolbar, History, FetchSuggestions);
    }

    /// <summary>The first page visited ends the welcome, for good.</summary>
    private void Welcomed(string url)
    {
        if (url == "about:blank" || Profile is not { Settings.Welcomed: false } profile) return;
        profile.Update(profile.Settings with { Welcomed = true });
        Blank.FirstRun = false;
    }

    private void Go(string url)
    {
        if (_tabs is not { Active: { } tab } tabs) return;
        Page.Focus();
        Run(tabs.NavigateAsync(tab, url));
    }
}
