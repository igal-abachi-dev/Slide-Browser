using Avalonia.Threading;
using Slide.Browser.Browser;
using Slide.Browser.Data;

namespace Slide.Browser.UI;

/// <summary>
/// Joins the slides and the chrome to what is remembered: records visits, keeps the list of open
/// slides, suggests addresses, marks bookmarks and fills the history view. Used from the UI thread.
/// </summary>
internal sealed class Memory
{
    private readonly Profile _profile;
    private readonly Store _store;
    private readonly TabSet _tabs;
    private readonly AddressBar _bar;
    private readonly HistoryView _history;
    private readonly Func<Uri, CancellationToken, Task<string>> _fetch;
    private CancellationTokenSource? _asking;
    private string _starred = "";
    private bool _saving, _done, _restored;

    public Memory(Profile profile, Store store, TabSet tabs, AddressBar bar, HistoryView history,
        Func<Uri, CancellationToken, Task<string>> fetch)
    {
        (_profile, _store, _tabs, _bar, _history, _fetch) = (profile, store, tabs, bar, history, fetch);
        bar.Typed += SuggestAsync;
        bar.StarClicked += ToggleBookmarkAsync;
        history.Searched += ListAsync;
        history.Deleted += async url =>
        {
            await _store.DeleteAsync(url);
            Forget();
            ListAsync(_history.Search);
        };
        history.ClearRequested += async () =>
        {
            await _store.ClearHistoryAsync();
            ListAsync(_history.Search);
        };
    }

    private bool Keeps => _profile.Settings.Remember;

    /// <summary>The user no longer wants anything remembered. Bookmarks, which they asked for, stay.</summary>
    public async Task ForgetAllAsync()
    {
        await _store.ClearHistoryAsync();
        if (_profile.OwnsTabs) await _store.SaveTabsAsync([]);
    }

    /// <summary>Puts back the slides of last time. False when there are none to put back.</summary>
    public async Task<bool> RestoreAsync()
    {
        IReadOnlyList<SavedTab> saved = _profile.OwnsTabs && Keeps ? await _store.LoadTabsAsync() : [];
        // Only from here on may the list be written over.
        _restored = true;
        if (saved.Count == 0) return false;
        var active = saved.ToList().FindIndex(t => t.Active);
        _tabs.Restore(saved.Select(t => (t.Url, t.Title)), active < 0 ? saved.Count - 1 : active);
        return true;
    }

    public void Follow(PageSession page)
    {
        var (visited, titled) = ("", "");
        page.Arrived += () =>
        {
            if (!Keeps) return;
            if (page.Url == visited) return; // A reload is not another visit.
            (visited, titled) = (page.Url, page.Title);
            _ = _store.VisitAsync(visited, titled);
        };
        page.Changed += () =>
        {
            if (!Keeps || page.Url != visited || page.Title == titled) return;
            titled = page.Title;
            _ = _store.RetitleAsync(visited, titled);
        };
    }

    /// <summary>The slides changed: their list is written shortly, once for many changes.</summary>
    public void Changed()
    {
        if (_saving || _done) return;
        _saving = true;
        DispatcherTimer.RunOnce(() =>
        {
            _saving = false;
            if (!_done) _ = SaveAsync();
        }, TimeSpan.FromMilliseconds(500));
    }

    private Task SaveAsync() => _restored && _profile.OwnsTabs && Keeps
        ? _store.SaveTabsAsync([.. _tabs.All.Where(t => t.Url != "about:blank")
            .Select(t => new SavedTab(t.Url, t.Name, t == _tabs.Active))])
        : Task.CompletedTask;

    /// <summary>The window is closing: the list is written as it stands, and then left alone.</summary>
    public Task FinishAsync()
    {
        var saved = SaveAsync();
        _done = true;
        return saved;
    }

    /// <summary>Shows whether the address on screen is bookmarked.</summary>
    public async void Show(string url)
    {
        if (url == _starred) return;
        _starred = url;
        var can = Store.Keepable(url) is not null;
        _bar.ShowStar(can, false);
        if (can && await _store.IsBookmarkedAsync(url) && _starred == url) _bar.ShowStar(true, true);
    }

    private void Forget()
    {
        var url = _starred;
        _starred = "";
        Show(url);
    }

    public async void ToggleBookmarkAsync()
    {
        if (_tabs.Active is not { } tab || Store.Keepable(tab.Url) is null) return;
        var url = tab.Url;
        var on = !await _store.IsBookmarkedAsync(url);
        await _store.SetBookmarkAsync(url, tab.Name, on);
        Forget();
    }

    /// <summary>What is known here at once; what the search engine suggests a moment later.</summary>
    private async void SuggestAsync(string typed)
    {
        _asking?.Cancel();
        var cancel = (_asking = new CancellationTokenSource()).Token;
        var seen = (await _store.SuggestAsync(typed))
            .Select(p => new Suggestion(p.Url, p.Title.Length > 0 ? p.Title : p.Url, p.Url, p.Bookmarked, IsSearch: false))
            .ToList();
        if (cancel.IsCancellationRequested) return;
        _bar.ShowSuggestions(typed, seen);

        var prefix = _profile.Settings.SearchPrefix;
        if (!_profile.Settings.SearchSuggestions || SearchSuggest.Endpoint(prefix, typed) is not { } endpoint) return;
        try
        {
            await Task.Delay(150, cancel); // Not for every letter of a fast typist.
            var searches = SearchSuggest.Parse(await _fetch(endpoint, cancel)).Take(4)
                .Select(t => new Suggestion(prefix + Uri.EscapeDataString(t.WellFormed()), t, "", false, IsSearch: true));
            if (!cancel.IsCancellationRequested) _bar.ShowSuggestions(typed, [.. seen.Take(4), .. searches]);
        }
        catch (Exception e) when (e is OperationCanceledException or HttpRequestException or InvalidOperationException)
        {
            // Typed on, or no network: what was seen before is still offered.
        }
    }

    public void OpenHistory(bool bookmarksOnly = false)
    {
        _history.Open(bookmarksOnly);
        ListAsync("");
    }

    private async void ListAsync(string search)
    {
        var found = await _store.HistoryAsync(search, bookmarksOnly: _history.BookmarksOnly);
        if (search == _history.Search) _history.Show(found);
    }
}
