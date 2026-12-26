using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>Every item of the right-click menu and the browser menu does what it says.</summary>
public class MenuTests
{
    private static async Task<List<MenuItem>> RightClick(MainWindow window, double x, double y)
    {
        window.PageMenu?.Hide();
        Click(window, x, y, MouseButton.Right);
        await Until(() => window.PageMenu is not null, "a menu opens");
        return [.. window.PageMenu!.ItemsSource!.OfType<MenuItem>()];
    }

    private static void Pick(List<MenuItem> items, string header) =>
        items.Single(i => ((string)i.Header!).StartsWith(header, StringComparison.Ordinal))
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

    private static string Headers(List<MenuItem> items) => string.Join('|', items.Select(i => (string)i.Header!));

    private static async Task<string?> Clipboard(MainWindow window) => await window.Clipboard!.TryGetTextAsync();

    [AvaloniaFact]
    public async Task A_right_click_offers_what_fits_and_each_item_works()
    {
        using var site = new TestSite();
        var folder = Directory.CreateTempSubdirectory("slide-menu-").FullName;
        var window = await Open(downloads: folder);
        try
        {
            await Form(window, site);
            Assert.Equal("Back|Forward|Reload|Select all|Save as PDF…|View source", Headers(await RightClick(window, 500, 600)));

            var link = await RightClick(window, 40, 228);
            Assert.StartsWith("Open link in new slide|Copy link address|", Headers(link));
            Pick(link, "Copy link address");
            await Task.Delay(100, Cancel);
            Assert.Equal(site.Root + "linked", await Clipboard(window));
            Pick(link, "Open link in new slide");
            await Until(() => window.Slides!.All.Count == 2 && window.Slides.All[1].Name == "linked", "opened beside, behind");
            Assert.Same(window.Slides!.All[0], window.Slides.Active);
            window.PageMenu!.Hide();
            Pick(await RightClick(window, 40, 228), "Download link");
            await Until(() => Directory.GetFiles(folder, "linked*").Length == 1, "the link is saved");

            // In a field: cut, copy and paste through the system clipboard.
            window.PageMenu!.Hide();
            Click(window, 100, 34);
            window.KeyTextInput("invoice");
            await LiveWindow.Page(window, "a.value", "invoice");
            var field = await RightClick(window, 100, 34);
            Assert.StartsWith("Cut|Copy|Paste|", Headers(field));
            Assert.False(field[0].IsEnabled); // Nothing is selected yet.
            Pick(field, "Select all") ;
            await LiveWindow.Page(window, "a.value.substring(a.selectionStart, a.selectionEnd)", "invoice");
            Pick(await RightClick(window, 100, 34), "Cut");
            await LiveWindow.Page(window, "a.value", "");
            await Task.Delay(200, Cancel);
            Assert.Equal("invoice", await Clipboard(window));
            Pick(await RightClick(window, 100, 34), "Paste");
            await LiveWindow.Page(window, "a.value", "invoice");

            // Words on the page: copy them, or search for them.
            await window.Current!.EvaluateAsync("getSelection().selectAllChildren(document.querySelector('p')); 1");
            var words = await RightClick(window, 40, 268);
            Assert.StartsWith("Copy|Search for “alpha beta gamma delta”|", Headers(words));
            Pick(words, "Search for");
            await Until(() => window.Slides!.Active!.Url.Contains("q=alpha%20beta", StringComparison.Ordinal), "a search opens");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_picture_and_page_items_of_the_right_click_work()
    {
        using var site = new TestSite();
        var folder = Directory.CreateTempSubdirectory("slide-menu-").FullName;
        var window = await Open(downloads: folder);
        var saved = Path.Combine(folder, "page.pdf");
        window.PickSavePath = _ => Task.FromResult<string?>(saved);
        try
        {
            var tabs = window.Slides!;
            async Task Shows(string title) =>
                await Until(() => window.Current is { IsLoading: false } page && page.Title == title, title);
            await tabs.NavigateAsync(tabs.Active!, site.Root + "first");
            await Shows("first");
            await tabs.NavigateAsync(tabs.Active!, site.Root + "picture");
            await Shows("picture");

            var image = await RightClick(window, 50, 50);
            Assert.StartsWith("Open image in new slide|Copy image address|Save image|", Headers(image));
            Pick(image, "Copy image address");
            await Task.Delay(100, Cancel);
            Assert.Equal(site.Root + "dot.png", await Clipboard(window));
            Pick(image, "Save image");
            await Until(() => Directory.GetFiles(folder, "dot*").Length == 1, "the picture is saved");
            Pick(image, "Open image in new slide");
            await Until(() => tabs.All.Count == 2 && tabs.All[1].Url == site.Root + "dot.png", "opened beside");

            Pick(await RightClick(window, 500, 500), "Back");
            await Shows("first");
            Pick(await RightClick(window, 500, 500), "Forward");
            await Shows("picture");
            var asked = site.TimesAsked("picture");
            Pick(await RightClick(window, 500, 500), "Reload");
            await Until(() => site.TimesAsked("picture") > asked, "reloaded");
            await Shows("picture");
            Pick(await RightClick(window, 500, 500), "Save as PDF");
            await Until(() => File.Exists(saved), "a PDF");
            Pick(await RightClick(window, 500, 500), "View source");
            await Until(() => Part<Slide.Browser.UI.SourceView>(window, "Source").IsVisible, "the source");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Zoom_is_kept_for_each_site_and_menu_items_act()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Form(window, site);
            var width = (await window.Current!.EvaluateAsync("innerWidth")).GetInt32();
            Press(window, PhysicalKey.Equal, RawInputModifiers.Control);
            Press(window, PhysicalKey.Equal, RawInputModifiers.Control);
            await LiveWindow.Page(window, $"Math.abs(innerWidth - {width / 1.25}) <= 1", "true");

            await Go(window, "about:blank");
            await Until(() => window.Current is { Url: "about:blank" }, "elsewhere");
            await LiveWindow.Page(window, $"Math.abs(innerWidth - {width}) <= 1", "true");
            await Go(window, site.Root + "form");
            await Until(() => window.Current is { Title: "form", IsLoading: false }, "back");
            await LiveWindow.Page(window, $"Math.abs(innerWidth - {width / 1.25}) <= 1", "true");
            Press(window, PhysicalKey.Digit0, RawInputModifiers.Control);
            await LiveWindow.Page(window, $"Math.abs(innerWidth - {width}) <= 1", "true");

            var menu = (MenuFlyout)Part<Button>(Part<AddressBar>(window, "Toolbar"), "Menu").Flyout!;
            MenuItem Item(string tag) => menu.Items.OfType<MenuItem>().SelectMany(i => i.Items.OfType<MenuItem>().Prepend(i))
                .Single(i => i.Tag as string == tag);
            Item("new").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(2, window.Slides!.All.Count);
            Press(window, PhysicalKey.W, RawInputModifiers.Control);
            await Until(() => window.Slides.All.Count == 1, "closed");
            Item("reopen").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Single(window.Slides.All); // A blank slide is not remembered.
            Item("zoom-in").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await LiveWindow.Page(window, $"innerWidth < {width}", "true");
        }
        finally { window.Close(); }
    }
}
