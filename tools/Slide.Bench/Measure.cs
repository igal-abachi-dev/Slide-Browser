using System.Diagnostics;
using System.Runtime.InteropServices;
using Slide.Browser.Browser;
using Slide.Browser.View;

namespace Slide.Bench;

/// <summary>Scrolls a page as a mouse wheel would and times every picture drawn.</summary>
internal static class Measure
{
    private const int WheelHertz = 125;

    public static async Task<string> RunAsync(PageSession page, Viewport view, Options options)
    {
        var times = new List<long>(options.Seconds * 500);
        var clock = Stopwatch.StartNew();
        void Drawn()
        {
            lock (times) times.Add(clock.ElapsedTicks);
        }

        view.Drawn += Drawn;
        await Task.Run(() => Scroll(page, options));
        view.Drawn -= Drawn;

        long[] drawn;
        lock (times) drawn = [.. times];
        if (drawn.Length < 2) return "no pictures were drawn";
        var gaps = drawn.Zip(drawn.Skip(1), (a, b) => (b - a) * 1000.0 / Stopwatch.Frequency).Order().ToArray();
        return $"""
            fps          {(drawn.Length - 1) / ((drawn[^1] - drawn[0]) / (double)Stopwatch.Frequency):F1}
            frame time   p50 {gaps[gaps.Length / 2]:F1} ms, p95 {gaps[gaps.Length * 95 / 100]:F1} ms
            memory       {Memory()}
            """;
    }

    /// <summary>The whole page changes colour at each click, and is otherwise still.</summary>
    public const string ClickPage = "data:text/html,<body style='margin:0;height:100vh' onmousedown='this.style.background=this.style.background?%22%22:%22teal%22'>"
        + "<h1>Click</h1><p>Some text, so the picture is not a single colour.</p>";

    public static async Task<string> ClicksAsync(PageSession page, Viewport view, Options options)
    {
        var times = new List<double>(options.Clicks);
        for (var i = 0; i < options.Clicks; i++)
        {
            await Task.Delay(150); // Everything from the last one has been drawn.
            var drawn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Drawn() => drawn.TrySetResult();
            view.Drawn += Drawn;
            var clock = Stopwatch.StartNew();
            var down = page.MouseAsync("mousePressed", options.Width / 2.0, options.Height / 2.0, "left", 1, 1);
            var up = page.MouseAsync("mouseReleased", options.Width / 2.0, options.Height / 2.0, "left", 0, 1);
            await drawn.Task.WaitAsync(TimeSpan.FromSeconds(5));
            times.Add(clock.Elapsed.TotalMilliseconds);
            view.Drawn -= Drawn;
            await Task.WhenAll(down, up);
        }
        times.Sort();
        return $"click        to changed picture p50 {times[times.Count / 2]:F1} ms, p95 {times[times.Count * 95 / 100]:F1} ms, {times.Count} clicks";
    }

    private static void Scroll(PageSession page, Options options)
    {
        // Windows otherwise sleeps in steps of 15.6 ms.
        if (OperatingSystem.IsWindows()) _ = TimeBeginPeriod(1);
        var clock = Stopwatch.StartNew();
        for (var n = 0; clock.Elapsed.TotalSeconds < options.Seconds; n++)
        {
            var wait = n * 1000.0 / WheelHertz - clock.Elapsed.TotalMilliseconds;
            if (wait >= 1) Thread.Sleep((int)wait);
            // Down for two seconds, then back up, so the page never stops at an end.
            var direction = (int)(clock.Elapsed.TotalSeconds / 2) % 2 == 0 ? 1 : -1;
            _ = page.WheelAsync(options.Width / 2.0, options.Height / 2.0, 0, direction * 20)
                .ContinueWith(t => t.Exception, TaskScheduler.Default);
        }
        if (OperatingSystem.IsWindows()) _ = TimeEndPeriod(1);
    }

    /// <summary>This program and the engines it runs.</summary>
    private static string Memory()
    {
        using var self = Process.GetCurrentProcess();
        var engines = Process.GetProcessesByName("blood-browser")
            .Where(p => Started(p) >= self.StartTime).ToArray();
        var total = self.WorkingSet64 + engines.Sum(p => p.WorkingSet64);
        foreach (var engine in engines) engine.Dispose();
        return $"{total / 1_000_000} MB in {engines.Length + 1} processes";
    }

    private static DateTime Started(Process process)
    {
        try { return process.StartTime; }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return DateTime.MinValue; // Gone, or not ours to ask.
        }
    }

    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    private static extern uint TimeBeginPeriod(uint milliseconds);

    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    private static extern uint TimeEndPeriod(uint milliseconds);
}
