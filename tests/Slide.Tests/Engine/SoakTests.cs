using System.Diagnostics;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Slide.Browser.Engine;
using Slide.Browser.UI;
using Slide.Browser.View;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>
/// A short day's work on repeat: open, read, scroll, type, go back, suspend, return, close.
/// Runs only when SLIDE_SOAK_MINUTES is set. Fails on a cracked or stuck slide, or on growth that lasts.
/// </summary>
public class SoakTests
{
    private const int Slides = 8;

    private static readonly string[] Real =
    [
        "https://en.wikipedia.org/wiki/Web_browser",
        "https://news.ycombinator.com/",
        "https://developer.mozilla.org/en-US/docs/Web/API",
    ];

    private static TestSite? _site;

    private sealed record Sample(double Minute, int Rounds, int Engines, long EngineMb, long SlideMb, int Handles);

    [AvaloniaFact(Timeout = 4 * 60 * 60 * 1000)]
    public async Task Survives_repeated_tab_work_without_growing()
    {
        var minutes = double.TryParse(Environment.GetEnvironmentVariable("SLIDE_SOAK_MINUTES"), out var m) ? m : 0;
        Assert.SkipWhen(minutes <= 0, "Set SLIDE_SOAK_MINUTES to run it.");
        using var site = new TestSite();
        _site = site;
        var window = await Open(profile: Directory.CreateTempSubdirectory("slide-soak").FullName);
        var samples = new List<Sample>();
        var log = TestContext.Current.TestOutputHelper!;
        var report = Environment.GetEnvironmentVariable("SLIDE_SOAK_LOG");
        try
        {
            var tabs = window.Slides!;
            var clock = Stopwatch.StartNew();
            for (var round = 1; clock.Elapsed.TotalMinutes < minutes; round++)
            {
                // Fill up with slides: mostly our own pages, one real one each round.
                await Visit(window, tabs.Active!, Real[round % Real.Length]);
                for (var i = 1; i < Slides; i++)
                    await Visit(window, tabs.Open(), site.Root + (i == 1 ? "form" : $"page{round}-{i}"));

                foreach (var tab in tabs.All.ToArray())
                {
                    tabs.Select(tab);
                    await Ready(window, tab.Url);
                    for (var i = 0; i < 5; i++) window.MouseWheel(new(500, 400), new(0, -2), RawInputModifiers.None);
                    await Task.Delay(150, Cancel);
                    LivePageTests.Capture(window).Dispose(); // Draws the window, as a screen would.
                }

                tabs.Select(tabs.All[1]); // The form.
                await Ready(window, tabs.All[1].Url);
                await window.Current!.EvaluateAsync("document.querySelector('input').focus(), 1");
                Part<Viewport>(window, "Page").Focus();
                window.KeyTextInput($"round {round}");

                tabs.Select(tabs.All[2]);
                await Visit(window, tabs.Active!, site.Root + "onwards");
                Press(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
                await Ready(window, site.Root + $"page{round}-2");
                Press(window, PhysicalKey.R, RawInputModifiers.Control);
                await Ready(window, site.Root + $"page{round}-2");

                // What an idle half hour does, then coming back to two of the slides.
                await window.SuspendIdleAsync(TimeSpan.Zero);
                foreach (var back in new[] { 4, 5 })
                {
                    tabs.Select(tabs.All[back]);
                    await Ready(window, tabs.Active!.Url);
                }

                while (tabs.All.Count > 1) tabs.Close(tabs.All[^1]);
                tabs.Select(tabs.All[0]);
                await Ready(window, tabs.Active!.Url);
                await Task.Delay(1500, Cancel); // Closed pages' processes leave.

                var sample = Measure(window, clock.Elapsed.TotalMinutes, round);
                samples.Add(sample);
                var line = $"{sample.Minute,6:F1} min  round {round,3}  engine {sample.Engines} processes {sample.EngineMb} MB  "
                    + $"app and tests {sample.SlideMb} MB  {sample.Handles} handles";
                log.WriteLine(line);
                line += $"  {site.Dropped} dropped";
                if (report is not null) await File.AppendAllTextAsync(report, line + "\n", Cancel);
            }

            // The first rounds fill caches and pools; after that the numbers must stay where they are.
            Assert.True(samples.Count >= 6, $"only {samples.Count} rounds: run it longer");
            var early = samples.Skip(2).Take(3).ToList();
            var late = samples.TakeLast(3).ToList();
            void Steady(string what, Func<Sample, double> of, double room)
            {
                var (from, to) = (early.Average(of), late.Average(of));
                Assert.True(to <= from + room, $"{what} grew from {from:F0} to {to:F0} over {samples.Count} rounds");
            }
            Steady("engine processes", s => s.Engines, 1);
            Steady("engine MB", s => s.EngineMb, 150);
            Steady("app MB", s => s.SlideMb, 200);
            Steady("handles", s => s.Handles, 300);
        }
        finally { window.Close(); }
    }

    private static void Press(MainWindow window, PhysicalKey key, RawInputModifiers modifiers)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
    }

    private static async Task Visit(MainWindow window, Slide.Browser.Browser.PageTab tab, string address)
    {
        await window.Slides!.NavigateAsync(tab, address);
        await Ready(window, address);
    }

    // A slide that does not get here within half a minute is stuck; one that cracked is a failure.
    private static async Task Ready(MainWindow window, string address)
    {
        var clock = Stopwatch.StartNew();
        while (window.Current is not { IsLoading: false, Url.Length: > 0 } page || !Same(page.Url, address))
        {
            if (clock.Elapsed.TotalSeconds > 30)
            {
                // What the document itself says, to tell a stuck page from a missed event.
                var said = window.Current is null ? "no page" : await Ask(window.Current);
                Assert.Fail($"stuck: {address}; shows {window.Current?.Url}, loading {window.Current?.IsLoading}, "
                    + $"error '{window.Current?.Error}', has content {window.Current?.HasContent}, the document says {said}, "
                    + $"the server was asked for form {_site!.TimesAsked("form")} times, "
                    + $"{_site!.Dropped} answers dropped, engine said: {Complaints(window)}");
            }
            await Task.Delay(30, Cancel);
        }
        Assert.True(string.IsNullOrEmpty(window.Current.Error), $"{address}: {window.Current.Error}");
    }

    private static string Complaints(MainWindow window) =>
        window.EngineSession?.Complaints is { Length: > 0 } text ? text[^Math.Min(text.Length, 600)..] : "nothing";

    private static async Task<string> Ask(Slide.Browser.Browser.PageSession page)
    {
        try
        {
            var reply = await page.EvaluateAsync("document.readyState + ' ' + location.href + ' ' + document.title");
            return reply.ToString();
        }
        catch (CdpException e) { return e.Message; }
    }

    private static bool Same(string shown, string asked) => shown.TrimEnd('/') == asked.TrimEnd('/');

    private static Sample Measure(MainWindow window, double minute, int round)
    {
        var engine = EngineHost.Find()!;
        long engineBytes = 0;
        var engines = 0;
        foreach (var process in EngineTree.Of(window.EngineProcess!.Value, engine))
        {
            using (process)
            {
                engines++;
                engineBytes += process.PrivateMemorySize64;
            }
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using var self = Process.GetCurrentProcess();
        return new(minute, round, engines, engineBytes >> 20, self.PrivateMemorySize64 >> 20, self.HandleCount);
    }
}
