using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>Every shortcut in the plan and every item of the browser menu does what it says.</summary>
public class ShortcutTests
{
    private static async Task Loaded(MainWindow window, string title) =>
        await Until(() => window.Current is { IsLoading: false } page && page.Title == title, $"'{title}' loads");

    private static async Task<MainWindow> Two(TestSite site, string folder)
    {
        var window = await Open(profile: folder);
        await window.Slides!.NavigateAsync(window.Slides.Active!, site.Root + "one");
        await Loaded(window, "one");
        await window.Slides.NavigateAsync(window.Slides.Active!, site.Root + "two");
        await Loaded(window, "two");
        return window;
    }

    [AvaloniaFact]
    public async Task Tab_and_navigation_shortcuts()
    {
        const RawInputModifiers Ctrl = RawInputModifiers.Control, Shift = RawInputModifiers.Shift, Alt = RawInputModifiers.Alt;
        using var site = new TestSite();
        var window = await Two(site, Directory.CreateTempSubdirectory("slide-keys").FullName);
        try
        {
            var tabs = window.Slides!;
            var address = Part<TextBox>(Part<AddressBar>(window, "Toolbar"), "Address");

            Press(window, PhysicalKey.ArrowLeft, Alt);
            await Loaded(window, "one");
            Press(window, PhysicalKey.ArrowRight, Alt);
            await Loaded(window, "two");

            foreach (var (key, modifiers) in new[] { (PhysicalKey.R, Ctrl), (PhysicalKey.F5, RawInputModifiers.None) })
            {
                var asked = site.TimesAsked("two");
                Press(window, key, modifiers);
                await Until(() => site.TimesAsked("two") > asked, $"{key} reloads");
                await Loaded(window, "two");
            }

            foreach (var (key, modifiers) in new[] { (PhysicalKey.L, Ctrl), (PhysicalKey.F6, RawInputModifiers.None) })
            {
                Part<Slide.Browser.View.Viewport>(window, "Page").Focus();
                Press(window, key, modifiers);
                Assert.True(address.IsFocused, $"{key} goes to the address");
            }

            Part<Slide.Browser.View.Viewport>(window, "Page").Focus();
            _ = tabs.NavigateAsync(tabs.Active!, site.Root + "slow"); // It never answers, so is not awaited.
            await Until(() => tabs.Active!.IsLoading, "loading");
            Press(window, PhysicalKey.Escape);
            await Until(() => !tabs.Active!.IsLoading, "Escape stops");

            var first = tabs.Active!;
            Press(window, PhysicalKey.T, Ctrl);
            Assert.Equal(2, tabs.All.Count);
            var second = tabs.Active!;
            Press(window, PhysicalKey.Tab, Ctrl);
            Assert.Same(first, tabs.Active);
            Press(window, PhysicalKey.Tab, Ctrl | Shift);
            Assert.Same(second, tabs.Active);
            Press(window, PhysicalKey.Digit1, Ctrl);
            Assert.Same(first, tabs.Active);
            Press(window, PhysicalKey.Digit9, Ctrl);
            Assert.Same(second, tabs.Active);
            await tabs.NavigateAsync(second, site.Root + "three");
            await Loaded(window, "three");
            Press(window, PhysicalKey.W, Ctrl);
            await Until(() => tabs.All.Count == 1, "closed");
            Press(window, PhysicalKey.T, Ctrl | Shift);
            await Loaded(window, "three");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Views_zoom_and_bookmark_shortcuts_and_every_menu_item()
    {
        const RawInputModifiers Ctrl = RawInputModifiers.Control;
        using var site = new TestSite();
        var folder = Directory.CreateTempSubdirectory("slide-menu").FullName;
        var window = await Two(site, folder);
        var saved = new List<string>();
        window.PickSavePath = name =>
        {
            saved.Add(Path.Combine(folder, name));
            return Task.FromResult<string?>(saved[^1]);
        };
        try
        {
            var bar = Part<AddressBar>(window, "Toolbar");
            var menu = Part<Button>(bar, "Menu");
            var history = Part<HistoryView>(window, "History");
            var finder = Part<FindBar>(window, "Finder");
            var source = Part<SourceView>(window, "Source");
            var downloads = Part<DownloadsView>(window, "Downloaded");
            var settings = Part<SettingsView>(window, "SettingsPage");
            void Choose(string tag)
            {
                var all = ((MenuFlyout)menu.Flyout!).Items.OfType<MenuItem>()
                    .SelectMany(i => i.Items.OfType<MenuItem>().Prepend(i));
                all.Single(i => i.Tag as string == tag)
                    .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            }

            // Each view opens by its key and by its menu item.
            foreach (var (view, key, tag) in new (Control, PhysicalKey, string)[]
                     {
                         (history, PhysicalKey.H, "history"), (finder, PhysicalKey.F, "find"), (source, PhysicalKey.U, "source"),
                         (downloads, PhysicalKey.J, "downloads"), (settings, PhysicalKey.Comma, "settings"),
                     })
            {
                foreach (var open in new Action[] { () => Press(window, key, Ctrl), () => Choose(tag) })
                {
                    Part<Slide.Browser.View.Viewport>(window, "Page").Focus();
                    open();
                    await Until(() => view.IsVisible, $"{tag} opens");
                    Press(window, PhysicalKey.Escape);
                    await Until(() => !view.IsVisible, $"{tag} closes");
                }
            }
            Part<Slide.Browser.View.Viewport>(window, "Page").Focus();
            Press(window, PhysicalKey.O, Ctrl | RawInputModifiers.Shift);
            await Until(() => history.IsVisible, "bookmarks open");
            Press(window, PhysicalKey.Escape);
            Choose("bookmarks");
            await Until(() => history.IsVisible, "bookmarks open from the menu");
            Press(window, PhysicalKey.Escape);

            Part<Slide.Browser.View.Viewport>(window, "Page").Focus();
            Press(window, PhysicalKey.D, Ctrl);
            await Until(() => Part<Button>(bar, "Star").FindDescendantOfType<Avalonia.Controls.Shapes.Path>()!.Classes.Contains("on"), "bookmarked");

            var page = Part<Slide.Browser.View.Viewport>(window, "Page");
            Press(window, PhysicalKey.Equal, Ctrl);
            Assert.True(page.Zoom > 1);
            Press(window, PhysicalKey.Digit0, Ctrl);
            Assert.Equal(1, page.Zoom);
            Press(window, PhysicalKey.Minus, Ctrl);
            Assert.True(page.Zoom < 1);
            Choose("zoom-reset");
            Choose("zoom-in");
            Assert.True(page.Zoom > 1);
            Choose("zoom-out");
            Assert.Equal(1, page.Zoom);

            Press(window, PhysicalKey.P, Ctrl);
            await Until(() => saved.Count == 1 && File.Exists(saved[0]), "a PDF by key");
            Choose("pdf");
            await Until(() => saved.Count == 2, "a PDF by menu");

            Choose("new");
            Assert.Equal(2, window.Slides!.All.Count);
            Press(window, PhysicalKey.W, Ctrl);
            Choose("reopen"); // A blank slide is not worth reopening, so this changes nothing.
            Assert.Single(window.Slides.All);

            Press(window, PhysicalKey.F, RawInputModifiers.Alt);
            await Until(() => menu.Flyout!.IsOpen, "Alt+F opens the menu");
        }
        finally { window.Close(); }
    }
}
