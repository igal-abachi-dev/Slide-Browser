using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using SkiaSharp;
using Slide.Browser.Engine;
using Slide.Browser.UI;
using Slide.Browser.View;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>
/// The real window on the real engine, drawn by Skia without a screen. Skipped until the engine is built.
/// </summary>
public class LivePageTests
{
    private static CancellationToken Cancel => LiveWindow.Cancel;

    private static Task Type(MainWindow window, string address) => Go(window, address);

    internal static SKBitmap Capture(MainWindow window)
    {
        using var stream = new MemoryStream();
        window.CaptureRenderedFrame()!.Save(stream, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        return SKBitmap.Decode(stream.ToArray());
    }

    /// <summary>The share of the viewport's pixels that are not the engine's own.</summary>
    internal static async Task<double> Differs(MainWindow window, double scale)
    {
        using var engine = SKBitmap.Decode(await window.Current!.ScreenshotAsync());
        // The scroll bar is ours, laid over the page: it is not part of what is compared.
        var bar = Part<PageScrollBar>(window, "Scroll");
        bar.Opacity = 0;
        using var shown = Capture(window);
        bar.Opacity = 1;
        var view = Part<Viewport>(window, "Page");
        var at = view.TranslatePoint(default, window)!.Value * scale;
        // On a whole device pixel, or nothing could be sharp.
        Assert.Equal(Math.Round(at.X), at.X, 0.01);
        Assert.Equal(Math.Round(at.Y), at.Y, 0.01);
        var width = (int)Math.Min(engine.Width, view.Bounds.Width * scale);
        var height = (int)Math.Min(engine.Height, view.Bounds.Height * scale);
        // Rounding may leave the two a pixel apart, never more than a device-independent pixel.
        Assert.InRange(view.Bounds.Width * scale - width, -0.5, 0.5);
        Assert.InRange(view.Bounds.Height * scale - height, -0.5, 0.5);
        var different = 0;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                if (engine.GetPixel(x, y) != shown.GetPixel((int)Math.Round(at.X) + x, (int)Math.Round(at.Y) + y))
                    different++;
        return (double)different / (width * height);
    }

    private static async Task BecomesSharp(MainWindow window, double scale, string when)
    {
        var differs = 1.0;
        for (var i = 0; i < 50 && differs > 0; i++)
        {
            await Task.Delay(100, Cancel);
            differs = await Differs(window, scale);
        }
        Assert.True(differs == 0, $"{when} at {scale:P0}: {differs:P3} of pixels differ from the engine's");
    }

    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public async Task The_page_is_drawn_pixel_for_pixel_and_survives_a_resize(double scale)
    {
        using var site = new TestSite();
        var window = await Open(scale);
        try
        {
            await Type(window, site.Root + "paint");
            await Until(() => window.Current is { Title: "paint", IsLoading: false }, "page");
            await BecomesSharp(window, scale, "first");

            window.Width = 901;
            window.Height = 603;
            // At once, before the engine has been asked: the old picture, stretched, not a blank.
            using (var during = Capture(window))
                Assert.Equal(new SKColor(0x2d, 0x6a, 0x9f), during.GetPixel(during.Width / 2, during.Height * 3 / 4));
            await BecomesSharp(window, scale, "after a resize");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_still_page_is_not_redrawn()
    {
        using var site = new TestSite();
        var window = await Open(1);
        try
        {
            await Type(window, site.Root + "paint");
            await Until(() => window.Current is { Title: "paint", IsLoading: false }, "page");
            await BecomesSharp(window, 1, "first");
            var view = Part<Viewport>(window, "Page");
            var drawn = view.FramesDrawn;
            Assert.True(drawn > 0);
            for (var i = 0; i < 100; i++)
            {
                await Task.Delay(20, Cancel);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            }
            Assert.Equal(drawn, view.FramesDrawn);
        }
        finally { window.Close(); }
    }

    /// <summary>
    /// Real, busy pages in a 4K-sized window. Loading once never finished here, because large pictures
    /// held up the page's own requests. Needs the internet; skipped without it.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("https://github.com/igal-abachi-dev", "igal-abachi-dev")]
    [InlineData("https://en.wikipedia.org/wiki/Web_browser", "Web browser")]
    public async Task A_real_page_loads_scrolls_and_is_sharp(string address, string titled)
    {
        var window = await Open(2);
        try
        {
            window.Width = 1920;
            window.Height = 1080;
            var view = Part<Viewport>(window, "Page");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await Type(window, address);
            var page = window.Current!;
            while (clock.Elapsed < TimeSpan.FromSeconds(20) && (page.IsLoading || !page.HasContent || page.Title.Length == 0))
                await Task.Delay(50, Cancel);
            Assert.SkipWhen(page.Error is not null, $"No network: {page.Error}");
            Assert.False(page.IsLoading, $"still loading after {clock.Elapsed.TotalSeconds:F0} s");
            await Until(() => window.Title?.Contains(titled) == true, $"the window is still called {window.Title}");
            Assert.False(Part<Border>(window, "Waiting").IsVisible);

            // Some pages build the rest of themselves after the load event.
            var room = 0.0;
            for (var i = 0; i < 200 && room <= 0; i++)
            {
                await Task.Delay(50, Cancel);
                room = (await page.EvaluateAsync("document.documentElement.scrollHeight - innerHeight")).GetDouble();
            }
            Assert.True(room > 0, "the page has nothing to scroll");

            // As far as asked, or to the end of a shorter page.
            window.MouseWheel(LiveWindow.At(window, 600, 400), new Vector(0, -5));
            await LiveWindow.Page(window, $"scrollY >= {Math.Floor(Math.Min(room, 400))}", "true");
            // The page's own requests keep being answered while its pictures are streamed.
            clock.Restart();
            var status = await page.EvaluateAsync("fetch(location.href, { cache: 'no-store' }).then(r => r.status)");
            Assert.Equal(200, status.GetInt32());
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(8), $"a request took {clock.Elapsed.TotalSeconds:F1} s");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Leaving_a_page_that_reads_cookies_does_not_blank_the_next_one()
    {
        using var site = new TestSite();
        var window = await Open(1);
        try
        {
            for (var i = 0; i < 3; i++)
            {
                await Type(window, site.Root + "leaver");
                await Until(() => window.Current is { Title: "leaver", IsLoading: false }, "the page that will be left");
                await Type(window, site.Root + "long");
                await LiveWindow.Page(window, "document.getElementById('end') !== null && document.readyState", "complete");
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task After_a_burst_of_scrolling_the_picture_is_where_the_page_ended_up()
    {
        using var site = new TestSite();
        var window = await Open(1);
        try
        {
            await Form(window, site);
            // Faster than pictures can follow: many are dropped, the last one must not be.
            for (var i = 0; i < 30; i++) window.MouseWheel(LiveWindow.At(window, 400, 300), new Vector(0, i < 20 ? -1 : 1));
            await LiveWindow.Page(window, "scrollY", "1000");
            await BecomesSharp(window, 1, "after scrolling");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_address_bar_and_its_buttons_drive_the_page()
    {
        using var site = new TestSite();
        var window = await Open(1);
        try
        {
            var bar = Part<AddressBar>(window, "Toolbar");
            var back = Part<Button>(bar, "Back");
            var forward = Part<Button>(bar, "Forward");
            var reload = Part<Button>(bar, "Reload");

            await Type(window, site.Root + "one");
            await Until(() => window.Title == "one - Slide", "first page");
            await Type(window, site.Root + "two");
            await Until(() => window.Title == "two - Slide" && back.IsEnabled, "second page");

            Click(window, back);
            await Until(() => window.Title == "one - Slide" && forward.IsEnabled, "back");
            Assert.Equal(site.Root + "one", Part<TextBox>(bar, "Address").Text);
            Click(window, forward);
            await Until(() => window.Title == "two - Slide" && !forward.IsEnabled, "forward");

            var asked = site.TimesAsked("two");
            Click(window, reload);
            await Until(() => site.TimesAsked("two") > asked && window.Current is { IsLoading: false }, "reload");

            await Type(window, site.Root + "slow");
            await Until(() => ToolTip.GetTip(reload) is "Stop (Esc)", "loading");
            Click(window, reload);
            await Until(() => ToolTip.GetTip(reload) is "Reload (Ctrl+R)", "stopped");
        }
        finally { window.Close(); }
    }
}
