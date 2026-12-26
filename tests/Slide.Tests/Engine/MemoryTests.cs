using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Slide.Browser.Browser;
using Slide.Browser.Data;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>What the window remembers, used as a person would use it.</summary>
public sealed class MemoryTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("slide-memory-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); }
        catch (IOException) { } // The database may still be closing.
    }

    private static async Task Visit(MainWindow window, string address, string title)
    {
        await Go(window, address);
        await Until(() => window.Title == $"{title} - Slide" && window.Current is { IsLoading: false }, title);
    }

    private static Suggestions Matches(MainWindow window) =>
        Part<Suggestions>(Part<AddressBar>(window, "Toolbar"), "Matches");

    private static TextBox Field(MainWindow window) => Part<TextBox>(Part<AddressBar>(window, "Toolbar"), "Address");

    private static async Task<bool> Suggests(MainWindow window, string typed, string url)
    {
        Part<AddressBar>(window, "Toolbar").Edit();
        window.KeyTextInput(typed);
        for (var i = 0; i < 50; i++)
        {
            await Task.Delay(20, Cancel);
            if (Matches(window) is { IsOpen: true } open && Items(open).Any(e => e.Url == url)) return true;
        }
        return false;
    }

    private static IEnumerable<Suggestion> Items(Suggestions list) =>
        ((ListBox)((Border)list.FindControl<Avalonia.Controls.Primitives.Popup>("List")!.Child!).Child!).ItemsSource!
            .Cast<Suggestion>();

    [AvaloniaFact]
    public async Task A_visited_page_is_suggested_chosen_by_arrow_and_forgotten_when_history_is_cleared()
    {
        using var site = new TestSite();
        var window = await Open(profile: _folder);
        try
        {
            await Visit(window, site.Root + "ledger", "ledger");
            await Visit(window, site.Root + "other", "other");
            await Task.Delay(300, Cancel);

            Assert.True(await Suggests(window, "ledg", site.Root + "ledger"), "suggested");
            Press(window, PhysicalKey.ArrowDown);
            Press(window, PhysicalKey.Enter);
            await Until(() => window.Title == "ledger - Slide", "the suggestion opens");
            Assert.False(Matches(window).IsOpen);

            Press(window, PhysicalKey.H, RawInputModifiers.Control);
            var history = Part<HistoryView>(window, "History");
            var entries = Part<ListBox>(history, "Entries");
            await Until(() => history.IsVisible && entries.ItemCount == 2, "two pages in history");
            window.KeyTextInput("oth");
            await Until(() => entries.ItemCount == 1, "the search narrows");
            Click(window, Part<Button>(history, "Clear"));
            Click(window, Part<Button>(history, "Clear"));
            await Until(() => entries.ItemCount == 0, "cleared");
            Press(window, PhysicalKey.Escape);
            Assert.False(history.IsVisible);
            Assert.False(await Suggests(window, "ledg", site.Root + "ledger"), "nothing is left to suggest");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_visited_host_is_completed_and_searches_are_suggested_but_addresses_never_sent()
    {
        using var site = new TestSite();
        var asked = new List<Uri>();
        var window = await Open(profile: _folder, suggest: (uri, _) =>
        {
            asked.Add(uri);
            return Task.FromResult("""["vat",["vat rates","vat return"]]""");
        });
        try
        {
            var host = new Uri(site.Root).Authority;
            await Visit(window, site.Root + "ledger", "ledger");
            await Task.Delay(300, Cancel);

            Part<AddressBar>(window, "Toolbar").Edit();
            window.KeyTextInput("127");
            await Until(() => Field(window).Text == host, $"completed: {Field(window).Text}");
            Assert.Equal(host[3..], Field(window).SelectedText);
            Press(window, PhysicalKey.Backspace);
            await Task.Delay(200, Cancel);
            Assert.Equal("127", Field(window).Text); // What was deleted stays deleted.

            asked.Clear();
            Assert.True(await Suggests(window, "vat", UrlInput.SearchPrefix + "vat%20rates"), "search suggestions");
            Assert.Equal("https://duckduckgo.com/ac/?type=list&q=vat", Assert.Single(asked).AbsoluteUri);

            asked.Clear();
            foreach (var address in new[] { "intranet.example/payroll", "user@example.com", "https://bank.example", "10.0.0.7" })
            {
                Part<AddressBar>(window, "Toolbar").Edit();
                window.KeyTextInput(address);
                await Task.Delay(300, Cancel);
            }
            Assert.Empty(asked);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Tabs_come_back_after_a_restart_and_load_when_shown()
    {
        using var site = new TestSite();
        var window = await Open(profile: _folder);
        try
        {
            await Visit(window, site.Root + "first", "first");
            Press(window, PhysicalKey.T, RawInputModifiers.Control);
            await window.Slides!.Active!.Loaded;
            await Visit(window, site.Root + "second", "second");
            Press(window, PhysicalKey.T, RawInputModifiers.Control);
            await window.Slides.Active!.Loaded;
            await Visit(window, site.Root + "third", "third");
            Press(window, PhysicalKey.Digit2, RawInputModifiers.Control);
        }
        finally { window.Close(); }

        var (first, third) = (site.TimesAsked("first"), site.TimesAsked("third"));
        var again = await Open(profile: _folder);
        try
        {
            for (var i = 0; i < 300 && !(again.Title == "second - Slide" && again.Current is { IsLoading: false }); i++) await Task.Delay(20, Cancel);
            Assert.True(again.Title == "second - Slide", $"title {again.Title}; {string.Join(", ", again.Slides!.All.Select(t => $"{t.Name} [{t.Url}] page {t.Page is not null} active {t == again.Slides.Active} failure {t.Failure}"))}");
            Assert.Equal("first second third", string.Join(' ', again.Slides!.All.Select(t => t.Name)));
            Assert.Equal((first, third), (site.TimesAsked("first"), site.TimesAsked("third"))); // Not loaded yet.
            Press(again, PhysicalKey.Digit3, RawInputModifiers.Control);
            await Until(() => site.TimesAsked("third") > third && again.Title == "third - Slide", "loads when shown");
        }
        finally { again.Close(); }
    }

    [AvaloniaFact]
    public async Task The_star_keeps_a_bookmark_across_restarts_and_the_setting_turns_history_off()
    {
        using var site = new TestSite();
        var window = await Open(profile: _folder);
        try
        {
            await Visit(window, site.Root + "kept", "kept");
            var star = Part<Button>(Part<AddressBar>(window, "Toolbar"), "Star");
            await Until(() => star.IsVisible, "a web page can be bookmarked");
            Click(window, star);
            await Until(() => Avalonia.Automation.AutomationProperties.GetName(star) == "Remove bookmark", "bookmarked");
        }
        finally { window.Close(); }

        // With remembering off: the bookmark is still there, but visits and tabs are not recorded.
        await File.WriteAllTextAsync(Path.Combine(_folder, "settings.json"), """{"remember":false}""", Cancel);
        var private_ = await Open(profile: _folder);
        try
        {
            Assert.Equal("about:blank", Assert.Single(private_.Slides!.All).Url);
            await Visit(private_, site.Root + "unseen", "unseen");
            Press(private_, PhysicalKey.H, RawInputModifiers.Control);
            var entries = Part<ListBox>(Part<HistoryView>(private_, "History"), "Entries");
            await Until(() => entries.ItemCount == 1, "only the bookmark");
            Assert.Equal(site.Root + "kept", ((HistoryRow)entries.Items[0]!).Url);
        }
        finally { private_.Close(); }
    }
}
