using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using SkiaSharp;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>Several slides at once, on the real engine.</summary>
public class TabTests
{
    private static string Names(MainWindow window) => string.Join(' ', window.Slides!.All.Select(t => t.Name));
    private static string Address(MainWindow window) => Part<TextBox>(Part<AddressBar>(window, "Toolbar"), "Address").Text ?? "";
    private static void Ctrl(MainWindow window, PhysicalKey key) => Press(window, key, RawInputModifiers.Control);

    /// <summary>The tab's control in the strip, left to right.</summary>
    private static List<Border> Strip(MainWindow window)
    {
        window.UpdateLayout();
        return [.. window.GetVisualDescendants().OfType<Border>()
            .Where(b => b.Classes.Contains("tab") && !b.Classes.Contains("leaving"))
            .OrderBy(b => b.TranslatePoint(default, window)!.Value.X)];
    }

    private static async Task Loaded(MainWindow window, string name)
    {
        for (var i = 0; i < 250 && !(window.Title == $"{name} - Slide" && window.Current is { IsLoading: false }); i++) await Task.Delay(20, Cancel);
        Assert.True(window.Title == $"{name} - Slide" && window.Current is { IsLoading: false },
            $"wanted {name}; title {window.Title}; tabs {Names(window)}; url {window.Current?.Url}; loading {window.Current?.IsLoading}; error {window.Slides!.Active?.Error}");
    }

    [AvaloniaFact]
    public async Task Tabs_open_switch_close_and_come_back_by_keyboard()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Go(window, site.Root + "one");
            await Loaded(window, "one");
            var first = window.Current!;

            Ctrl(window, PhysicalKey.T);
            await Until(() => window.Current is not null && window.Current != first, "a second page");
            Assert.Equal("", Address(window));
            Assert.True(Part<TextBox>(Part<AddressBar>(window, "Toolbar"), "Address").IsFocused);
            await Go(window, site.Root + "two");
            await Loaded(window, "two");

            // The first page changes while it is off the stage, and is not streaming.
            await first.EvaluateAsync("document.body.style.background = '#2d6a9f'");
            Ctrl(window, PhysicalKey.Digit1);
            Assert.Equal(site.Root + "one", Address(window));
            await Loaded(window, "one");
            await Until(() =>
            {
                using var shown = LivePageTests.Capture(window);
                return shown.GetPixel(shown.Width / 2, shown.Height * 3 / 4) == new SKColor(0x2d, 0x6a, 0x9f);
            }, "the live page after switching");
            Ctrl(window, PhysicalKey.Tab);
            await Loaded(window, "two");
            Press(window, PhysicalKey.Tab, RawInputModifiers.Control | RawInputModifiers.Shift);
            await Loaded(window, "one");

            Ctrl(window, PhysicalKey.W);
            await Loaded(window, "two");
            Assert.Equal("two", Names(window));
            Press(window, PhysicalKey.T, RawInputModifiers.Control | RawInputModifiers.Shift);
            await Loaded(window, "one");
            Assert.Equal("one two", Names(window));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Tabs_are_chosen_closed_and_reordered_with_the_mouse()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Go(window, site.Root + "one");
            await Loaded(window, "one");
            foreach (var name in new[] { "two", "three" })
            {
                Click(window, Part<Button>(Part<TabStrip>(window, "Tabs"), "Add"));
                await window.Slides!.Active!.Loaded;
                await Go(window, site.Root + name);
                await Loaded(window, name);
            }

            Point Middle(int tab) =>
                Strip(window)[tab].TranslatePoint(new Point(60, Strip(window)[tab].Bounds.Height / 2), window)!.Value;
            var at = Middle(0);
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            await Loaded(window, "one");

            window.MouseDown(at, MouseButton.Left);
            var right = Middle(2) + new Vector(80, 0); // Past the last tab's middle.
            window.MouseMove(right, RawInputModifiers.LeftMouseButton);
            window.MouseUp(right, MouseButton.Left);
            await Until(() => Names(window) == "two three one", Names(window));

            at = Middle(0);
            window.MouseDown(at, MouseButton.Middle);
            window.MouseUp(at, MouseButton.Middle);
            await Until(() => Names(window) == "three one", Names(window));
            // The closed one fades out first; click once the others have moved into place.
            await Until(() => window.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("tab")) == 2, "faded");
            Click(window, Strip(window)[0].GetVisualDescendants().OfType<Button>().Single());
            await Until(() => Names(window) == "one", Names(window));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Windows_a_page_opens_become_tabs_beside_it_and_close_themselves()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Go(window, site.Root + "opener");
            await Loaded(window, "opener");
            Ctrl(window, PhysicalKey.T);
            await window.Slides!.Active!.Loaded;
            Ctrl(window, PhysicalKey.Digit1);
            await Loaded(window, "opener");

            foreach (var y in new[] { 34, 74 })
            {
                LiveWindow.Click(window, 100, y);
                await Loaded(window, "child");
                Assert.Equal("opener child New slide", Names(window));
                Ctrl(window, PhysicalKey.W);
                await Loaded(window, "opener");
            }

            LiveWindow.Click(window, 100, 74);
            await Loaded(window, "child");
            // A script may close a window it opened.
            await window.Current!.EvaluateAsync("setTimeout(() => window.close(), 0)");
            await Until(() => Names(window) == "opener New slide", Names(window));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Many_tabs_share_the_strip_and_closing_the_last_closes_the_window()
    {
        using var site = new TestSite();
        var window = await Open();
        var closed = false;
        window.Closed += (_, _) => closed = true;
        try
        {
            for (var i = 0; i < 9; i++) Ctrl(window, PhysicalKey.T);
            await Until(() => window.Slides!.All.All(t => t.Page is not null), "ten pages");
            await Until(() => Strip(window).Count == 10, "ten tabs");
            var widths = Strip(window).Select(t => t.Bounds.Width).Distinct().ToList();
            Assert.Single(widths);
            Assert.InRange(widths[0], 72, 120);
            // All of them are within the window, beside the new-tab button.
            var add = Part<Button>(Part<TabStrip>(window, "Tabs"), "Add");
            Assert.True(add.TranslatePoint(new Point(add.Bounds.Width, 0), window)!.Value.X < window.Bounds.Width - 100);

            for (var i = 0; i < 9; i++) Ctrl(window, PhysicalKey.W);
            window.KeyPressQwerty(PhysicalKey.W, RawInputModifiers.Control); // No window left for the release.
            await Until(() => closed, "the window closes with its last tab");
        }
        finally { if (!closed) window.Close(); }
    }
}
