using System.Text;
using Slide.Browser.Browser;
using Slide.Browser.Data;
using Slide.Browser.Tests.Fuzz;
using Xunit;

namespace Slide.Browser.Tests.Data;

public sealed class StoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("slide-store-").FullName;
    private string File_ => Path.Combine(_folder, "slide.db");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static async Task<string> Urls(Task<IReadOnlyList<PageEntry>> pages) =>
        string.Join(' ', (await pages).Select(p => p.Url));

    [Fact]
    public async Task Suggestions_put_the_host_that_starts_so_first_then_the_most_used()
    {
        await using var store = Store.Open(File_);
        await store.VisitAsync("https://example.com/all-about-bank", "An article");
        await store.VisitAsync("https://www.bankof.example/", "Bank");
        await store.VisitAsync("https://bankers.example/a", "Rarely");
        await store.VisitAsync("https://bankers.example/b", "Often");
        for (var i = 0; i < 3; i++) await store.VisitAsync("https://bankers.example/b", "");

        // Equal use: the shorter address first.
        Assert.Equal("https://bankers.example/b https://bankers.example/a https://www.bankof.example/ https://example.com/all-about-bank",
            await Urls(store.SuggestAsync("bank")));
        Assert.Equal("Often", (await store.SuggestAsync("bankers"))[0].Title);
        await store.SetBookmarkAsync("https://example.com/all-about-bank", "An article", true);
        Assert.StartsWith("https://example.com/", await Urls(store.SuggestAsync("bank")));
    }

    [Fact]
    public async Task Passwords_in_addresses_and_other_schemes_are_not_kept()
    {
        await using var store = Store.Open(File_);
        await store.VisitAsync("https://alice:hunter2@example.com/x@y?q=a@b", "With a password");
        await store.VisitAsync("data:text/html,secret", "Data");
        await store.VisitAsync("about:blank", "");
        await store.VisitAsync("https://example.com/" + new string('a', 5000), "Too long");

        Assert.Equal("https://example.com/x@y?q=a@b", await Urls(store.HistoryAsync()));
        Assert.Empty(await store.SuggestAsync("hunter2"));
    }

    [Fact]
    public async Task A_search_takes_signs_literally_and_finds_hebrew()
    {
        await using var store = Store.Open(File_);
        await store.VisitAsync("https://a.example/100%25", "100% sure");
        await store.VisitAsync("https://b.example/x_y", "חשבונית מס");

        Assert.Equal("https://a.example/100%25", await Urls(store.SuggestAsync("100% s")));
        Assert.Equal("https://b.example/x_y", await Urls(store.SuggestAsync("x_y")));
        Assert.Equal("https://b.example/x_y", await Urls(store.SuggestAsync("בונית")));
        Assert.Empty(await store.SuggestAsync("%_%"));
        foreach (var typed in Nasty.Strings(2000, 9)) await store.SuggestAsync(typed);
        foreach (var url in Nasty.Strings(2000, 10)) await store.VisitAsync("https://" + url, url);
        Assert.NotEmpty(await store.HistoryAsync("100%"));
    }

    [Fact]
    public async Task Cleared_history_is_gone_from_the_file_and_bookmarks_stay()
    {
        await using (var store = Store.Open(File_))
        {
            await store.VisitAsync("https://forgetme-7f3a.example/", "Forget Me Title 7f3a");
            await store.VisitAsync("https://keepme.example/", "Kept");
            await store.SetBookmarkAsync("https://keepme.example/", "Kept", true);
            await store.ClearHistoryAsync();
        }
        foreach (var file in Directory.GetFiles(_folder))
            Assert.DoesNotContain("7f3a", Encoding.Latin1.GetString(await File.ReadAllBytesAsync(file, TestContext.Current.CancellationToken)));

        await using var reopened = Store.Open(File_);
        var kept = Assert.Single(await reopened.HistoryAsync());
        Assert.Equal(("https://keepme.example/", true, 0L), (kept.Url, kept.Bookmarked, kept.LastVisit));
        await reopened.SetBookmarkAsync(kept.Url, kept.Title, false);
        Assert.Empty(await reopened.HistoryAsync()); // It was nothing but a bookmark.
    }

    [Fact]
    public async Task Tabs_come_back_in_order_and_a_damaged_file_is_replaced()
    {
        SavedTab[] tabs = [new("https://one.example/", "One", false), new("https://two.example/", "Two", true)];
        await using (var store = Store.Open(File_))
        {
            await store.SaveTabsAsync(tabs);
            Assert.Equal(tabs, await store.LoadTabsAsync());
            await store.SetBookmarkAsync("https://kept.example/", "Kept\tby name", true);
            await store.SetBookmarkAsync("https://dropped.example/", "Dropped", true);
            await store.SetBookmarkAsync("https://dropped.example/", "Dropped", false);
        }
        await File.WriteAllTextAsync(File_, string.Concat(Enumerable.Repeat("not a database ", 500)), TestContext.Current.CancellationToken);

        await using var replaced = Store.Open(File_);
        Assert.Empty(await replaced.LoadTabsAsync());
        Assert.True(File.Exists(File_ + ".damaged"));
        // The bookmarks come back; what had been unbookmarked does not.
        var back = Assert.Single(await replaced.HistoryAsync(bookmarksOnly: true));
        Assert.Equal(("https://kept.example/", "Kept by name"), (back.Url, back.Title));
    }

    [Fact]
    public async Task Only_the_first_window_keeps_the_tab_list_and_partial_settings_keep_their_defaults()
    {
        File.WriteAllText(Path.Combine(_folder, "settings.json"), """{"theme":"Dark"}""");
        var first = Profile.Open(_folder);
        var second = Profile.Open(_folder);

        Assert.True(first.OwnsTabs);
        Assert.False(second.OwnsTabs);
        Assert.Equal((ThemeChoice.Dark, true, UrlInput.SearchPrefix, ""),
            (first.Settings.Theme, first.Settings.Remember, first.Settings.SearchPrefix, first.Settings.DownloadFolder));
        Assert.Equal(new Settings { Theme = ThemeChoice.Dark }, first.Settings);

        await second.DisposeAsync();
        await first.DisposeAsync();
    }
}
