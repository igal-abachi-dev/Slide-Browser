using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Slide.Browser.Browser;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

public class HeavyPageTests
{
    // Upstream stopped a page at 768 MB and, from then on, ran none of its scripts. The patched engine
    // allows 2 GB: large news and office pages pass 768 MB while loading.
    [AvaloniaFact]
    public async Task A_page_holding_a_gigabyte_keeps_its_scripts()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            var tabs = window.Slides!;
            await tabs.NavigateAsync(tabs.Active!, site.Root + "heavy");
            await Until(() => window.Current is { IsLoading: false, Title: "heavy" }, "loaded");

            // The page fills 1 GB with byte arrays from its own timer and goes on working: that is when
            // the engine weighs it. 64 arrays of 16 MB each, filled so that the memory is really used.
            await window.Current!.EvaluateAsync(
                """
                (() => {
                  window.kept = [];
                  window.steps = 0;
                  const grow = () => {
                    kept.push(new Uint8Array(16 * 1024 * 1024).fill(1));
                    // Small objects too, as any page makes while it runs.
                    kept.push(Array.from({ length: 2000 }, (_, i) => ({ i, name: 'row ' + i })));
                    if (++steps < 64) setTimeout(grow, 0); else window.done = 'yes';
                  };
                  setTimeout(grow, 0);
                  return 1;
                })()
                """);
            for (var i = 0; i < 600; i++)
            {
                if ((await window.Current.EvaluateAsync("String(window.done)")).GetString() == "yes") break;
                await Task.Delay(50, Cancel);
            }
            await Page(window, "window.done + ' after ' + window.steps", "yes after 64");
            await window.Current.EvaluateAsync("setTimeout(() => window.later = 'ran', 50), 1");
            await Page(window, "window.later", "ran");

            // The heavy slide is marked and says why; a light one beside it is not.
            var heavy = tabs.Active!;
            var light = tabs.Open(site.Root + "light", activate: false);
            await light.Loaded;
            // The window's own timer may be weighing at this moment, and then a second call does nothing.
            for (var i = 0; i < 100 && (heavy.MemoryMb < TabView.VeryHeavyMb || light.MemoryMb == 0); i++)
            {
                await window.WeighAsync();
                await Task.Delay(50, Cancel);
            }
            Assert.True(heavy.MemoryMb >= TabView.VeryHeavyMb, $"heavy: {heavy.MemoryMb} MB");
            Assert.InRange(light.MemoryMb, 1, TabView.HeavyMb - 1);

            Border Drawn(PageTab tab) => window.GetVisualDescendants().OfType<Border>()
                .Single(b => b.Classes.Contains("tab") && ((TabView)b.DataContext!).Id == tab.Id);
            await Until(() => Drawn(heavy).Classes.Contains("veryheavy"), "marked");
            Assert.DoesNotContain("heavy", Drawn(light).Classes);
            Assert.Contains("Close it to free memory", (string)ToolTip.GetTip(Drawn(heavy))!);
            Assert.DoesNotContain("Close it", (string)ToolTip.GetTip(Drawn(light))!);

            var folder = Environment.GetEnvironmentVariable("SLIDE_SCREENS");
            if (!string.IsNullOrEmpty(folder))
            {
                await Task.Delay(300, Cancel);
                using var picture = LivePageTests.Capture(window);
                using var data = picture.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                Directory.CreateDirectory(folder);
                await File.WriteAllBytesAsync(Path.Combine(folder, "heavy-tab.png"), data.ToArray(), Cancel);
            }
        }
        finally { window.Close(); }
    }
}
