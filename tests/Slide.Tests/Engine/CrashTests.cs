using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Slide.Browser.Engine;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>A page that breaks, takes too much, or an engine that stops.</summary>
public class CrashTests
{
    private static async Task Loaded(MainWindow window, string title) =>
        await Until(() => window.Current is { IsLoading: false } page && page.Title == title, $"'{title}' loads");

    private static async Task<Control> Cracked(MainWindow window)
    {
        var retry = Part<Button>(window, "Retry");
        await Until(() => retry.IsVisible, "the crash page shows");
        Assert.Contains("cracked", Part<TextBlock>(window, "NoticeText").Text);
        return retry;
    }

    [AvaloniaFact]
    public async Task A_crashed_page_loads_again_and_a_stopped_engine_is_started_again()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Form(window, site);
            window.Slides!.Open(site.Root + "two");
            await Loaded(window, "two");

            _ = window.Current!.CrashAsync().ContinueWith(t => t.Exception, Cancel); // It never answers well.
            Click(window, await Cracked(window));
            await Loaded(window, "two");
            Assert.False(Part<Button>(window, "Retry").IsVisible);
            Assert.Equal(2, window.Slides.All.Count);

            var engine = window.EngineProcess!.Value;
            Process.GetProcessById(engine).Kill();
            await Until(() => window.EngineProcess is { } now && now != engine, "another engine");
            await Loaded(window, "two");
            window.Slides.Select(window.Slides.All[0]);
            await Loaded(window, "form");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task What_was_typed_can_be_put_back_after_a_crash_and_secrets_are_never_kept()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Form(window, site);
            await window.Current!.EvaluateAsync(
                "b.type = 'password'; document.body.insertAdjacentHTML('beforeend', '<textarea id=notes></textarea><input id=card_number>'); 1");
            Click(window, 100, 34);
            window.KeyTextInput("invoice 42");
            Click(window, 100, 74);
            window.KeyTextInput("hunter2");
            await window.Current.EvaluateAsync("card_number.value = '4111111111111111'; 1");
            var tab = window.Slides!.Active!;
            await Until(() => tab.Typed is { } kept && kept.Fields.Contains("invoice 42", StringComparison.Ordinal), "kept");
            Assert.DoesNotContain("hunter2", tab.Typed!.Value.Fields);
            Assert.DoesNotContain("4111", tab.Typed!.Value.Fields);

            _ = window.Current!.CrashAsync().ContinueWith(t => t.Exception, Cancel);
            Click(window, await Cracked(window));
            await Loaded(window, "form");
            var restore = Part<Button>(Part<AddressBar>(window, "Toolbar"), "Restore");
            await Until(() => restore.IsVisible, "offered");
            await LiveWindow.Page(window, "a.value", "");
            Click(window, restore);
            await LiveWindow.Page(window, "a.value", "invoice 42");
            Assert.False(restore.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_page_that_takes_too_much_memory_ends_alone()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The cap is a Windows job limit.");
        using var site = new TestSite();
        Environment.SetEnvironmentVariable("SLIDE_PAGE_MEMORY_MB", "600");
        MainWindow window;
        try { window = await Open(); }
        finally { Environment.SetEnvironmentVariable("SLIDE_PAGE_MEMORY_MB", null); }
        try
        {
            await Form(window, site);
            window.Slides!.Open(site.Root + "two");
            await Loaded(window, "two");
            var engine = window.EngineProcess;

            _ = window.Current!.EvaluateAsync(
                "globalThis.hoard = []; const more = () => { hoard.push(new Uint8Array(64 << 20).fill(1)); setTimeout(more, 0) }; more(); 1")
                .ContinueWith(t => t.Exception, Cancel);
            await Cracked(window);
            Assert.Equal(engine, window.EngineProcess); // Only the page went.
            window.Slides.Select(window.Slides.All[0]);
            await Loaded(window, "form");
        }
        finally { window.Close(); }
    }
}
