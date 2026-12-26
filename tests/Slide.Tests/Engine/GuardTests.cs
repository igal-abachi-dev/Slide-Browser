using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>What keeps a page from getting in the user's way, or losing their work.</summary>
public class GuardTests
{
    private static async Task Loaded(MainWindow window, string name) =>
        await Until(() => window.Title == $"{name} - Slide" && window.Current is { IsLoading: false },
            $"wanted {name}, have {window.Title}");

    private static int Tabs(MainWindow window) => window.Slides!.All.Count;

    [AvaloniaFact]
    public async Task A_window_nobody_asked_for_is_blocked_and_one_click_buys_one()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Go(window, site.Root + "unasked");
            await Loaded(window, "unasked");
            var bar = Part<AddressBar>(window, "Toolbar");
            var blocked = Part<Button>(bar, "Blocked");
            var tab = window.Slides!.Active!;
            await Until(() => tab.Blocked.Count == 2 && blocked.IsVisible, "both unasked windows are blocked");
            Assert.Equal(1, Tabs(window));

            LiveWindow.Click(window, 100, 34);
            await Until(() => Tabs(window) == 2 && tab.Blocked.Count == 5, $"one tab, three more blocked: {tabs()}");
            await Loaded(window, "offer0");

            // What was blocked can still be opened, by choice.
            Press(window, PhysicalKey.Digit1, RawInputModifiers.Control);
            await Until(() => blocked.IsVisible, "the offer is still there");
            var offered = tab.Blocked[^1];
            LiveWindow.Click(window, blocked);
            await Until(() => Tabs(window) == 3, "opened from the address bar");
            var opened = window.Slides!.Active!;
            await Until(() => opened.Url == offered && opened is { Page: not null, IsLoading: false }, $"{offered} loads");
            Assert.DoesNotContain(offered, tab.Blocked);

            string tabs() => string.Join(' ', window.Slides!.All.Select(t => t.Name)) + " / " + tab.Blocked.Count;
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Alert_confirm_and_prompt_are_asked_and_answered()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Go(window, site.Root + "asks");
            await Loaded(window, "asks");
            var question = Part<PageQuestion>(window, "Question");

            LiveWindow.Click(window, 100, 34);
            await Until(() => question.IsVisible, "alert");
            Assert.Equal("Saved.", Part<TextBlock>(question, "Message").Text);
            Assert.Equal("127.0.0.1 says", Part<TextBlock>(question, "Who").Text);
            Assert.False(Part<Button>(question, "No").IsVisible);
            Press(window, PhysicalKey.Enter);
            await Page(window, "window.said", "closed");

            LiveWindow.Click(window, 100, 74);
            await Until(() => question.IsVisible, "confirm");
            Press(window, PhysicalKey.Escape);
            await Page(window, "window.said", "false");

            LiveWindow.Click(window, 100, 114);
            await Until(() => question.IsVisible, "prompt");
            var reply = Part<TextBox>(question, "Reply");
            Assert.Equal("draft", reply.Text);
            reply.Text = "final";
            Press(window, PhysicalKey.Enter);
            await Page(window, "window.said", "final");
            Assert.False(question.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Closing_a_slide_with_unsaved_work_asks_first()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Go(window, site.Root + "asks");
            await Loaded(window, "asks");
            var first = window.Slides!.Active!;
            Press(window, PhysicalKey.T, RawInputModifiers.Control);
            await window.Slides.Active!.Loaded;
            Press(window, PhysicalKey.Digit1, RawInputModifiers.Control);
            await Loaded(window, "asks");
            LiveWindow.Click(window, 100, 154);
            LiveWindow.Type(window, "invoice");
            await Page(window, "f.value", "invoice");
            var question = Part<PageQuestion>(window, "Question");

            Press(window, PhysicalKey.W, RawInputModifiers.Control);
            await Until(() => question.IsVisible && window.Slides.Active == first, "it comes back and asks");
            Assert.Equal(2, Tabs(window));
            LiveWindow.Click(window, Part<Button>(question, "No")); // Stay.
            await Page(window, "f.value", "invoice");

            Press(window, PhysicalKey.W, RawInputModifiers.Control);
            await Until(() => question.IsVisible, "asked again");
            LiveWindow.Click(window, Part<Button>(question, "Yes")); // Leave.
            await Until(() => Tabs(window) == 1 && window.Slides.Active != first, "and it is closed");
        }
        finally { window.Close(); }
    }
}
