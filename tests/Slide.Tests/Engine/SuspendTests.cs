using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>Tabs left alone give back their pages, but never one with something to lose.</summary>
public class SuspendTests
{
    private static async Task Loaded(MainWindow window, string title) =>
        await Until(() => window.Current is { IsLoading: false } page && page.Title == title, $"'{title}' loads");

    [AvaloniaFact]
    public async Task An_unused_tab_gives_back_its_page_and_comes_back_where_it_was()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Form(window, site);
            var tabs = window.Slides!;
            var first = tabs.Active!;
            await window.Current!.EvaluateAsync("scrollTo(0, 900); 1");
            tabs.Open(site.Root + "two");
            await Loaded(window, "two");

            await window.SuspendIdleAsync(TimeSpan.Zero);
            await Until(() => first.Suspended, "suspended");
            Assert.Null(first.Page);
            Assert.Equal((2, "form", site.Root + "form"), (tabs.All.Count, first.Name, first.Url));

            tabs.Select(first);
            await Loaded(window, "form");
            Assert.False(first.Suspended);
            await LiveWindow.Page(window, "scrollY", "900");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_tab_with_anything_to_lose_is_left_alone()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            var tabs = window.Slides!;
            await Form(window, site); // Typed into.
            var typed = tabs.Active!;
            Click(window, 100, 34);
            window.KeyTextInput("x");
            await LiveWindow.Page(window, "a.value", "x");

            tabs.Open(site.Root + "form"); // Changed by the page's own script, or a pointer.
            await Loaded(window, "form");
            var changed = tabs.Active!;
            await window.Current!.EvaluateAsync("s.value = 'two'; 1");

            tabs.Open(site.Root + "asks"); // Says it would warn about leaving.
            await Loaded(window, "asks");
            var asking = tabs.Active!;
            await window.Current!.EvaluateAsync("addEventListener('beforeunload', e => e.preventDefault()); 1");
            Click(window, 100, 34); // Its alert, so that it has been acted on.
            await Until(() => asking.Dialog is not null, "alert");
            await window.Current!.AnswerDialogAsync(true);
            asking.Dialog = null;

            tabs.Open(site.Root + "plain");
            await Loaded(window, "plain");
            var plain = tabs.Active!;
            tabs.Open(site.Root + "front");
            await Loaded(window, "front");

            await window.SuspendIdleAsync(TimeSpan.Zero);
            await Until(() => plain.Suspended && asking.Page!.AsksBeforeLeaving, "one goes, one asks to stay");
            Assert.False(typed.Suspended || changed.Suspended || asking.Suspended);
            Assert.NotNull(typed.Page);
            Assert.NotNull(changed.Page);
            Assert.False(Part<PageQuestion>(window, "Question").IsVisible);
            Assert.Null(asking.Dialog);
        }
        finally { window.Close(); }
    }
}
