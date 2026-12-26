using Slide.Browser.Browser;
using Slide.Browser.Engine;
using Xunit;

namespace Slide.Browser.Tests.Engine;

/// <summary>Navigation through the real engine. Skipped until it is built.</summary>
public class BrowserSessionTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task Until(Func<bool> true_, string what)
    {
        for (var i = 0; i < 500 && !true_(); i++) await Task.Delay(20, Cancel);
        Assert.True(true_(), what);
    }

    [Fact]
    public async Task Navigates_goes_back_and_forward_reloads_and_stops()
    {
        Assert.SkipWhen(EngineHost.Find() is null, "No engine: run scripts/build-engine.ps1.");
        using var site = new TestSite();
        await using var session = await BrowserSession.StartAsync(Cancel);
        var pictures = 0;
        session.Frame += (page, frame) =>
        {
            Interlocked.Increment(ref pictures);
            _ = page.AckFrameAsync(frame.Ack);
            frame.Dispose();
        };
        var page = await session.OpenPageAsync();
        await page.SetViewportAsync(400, 300, 1.5);
        await page.StartScreencastAsync();

        await page.NavigateAsync(site.Root + "one");
        await Until(() => page is { Title: "one", IsLoading: false }, "first page");
        await page.NavigateAsync(site.Root + "two");
        await Until(() => page is { Title: "two", CanGoBack: true, CanGoForward: false }, "second page");

        await page.BackAsync();
        await Until(() => page is { Title: "one", CanGoForward: true }, "back");
        Assert.Equal(site.Root + "one", page.Url);
        await page.ForwardAsync();
        await Until(() => page is { Title: "two", CanGoForward: false }, "forward");

        var asked = site.TimesAsked("two");
        await page.ReloadAsync();
        await Until(() => site.TimesAsked("two") > asked && !page.IsLoading, "reload");

        var stuck = page.NavigateAsync(site.Root + "slow");
        await Until(() => site.TimesAsked("slow") > 0, "slow page asked for");
        await page.StopAsync();
        await Until(() => !page.IsLoading, "stop");

        await page.NavigateAsync(site.Root + "three");
        await Until(() => page is { Title: "three", IsLoading: false }, "after stop");
        Assert.True(pictures > 0, "no screencast pictures");
        _ = stuck.ContinueWith(t => t.Exception, TaskScheduler.Default);
    }
}
