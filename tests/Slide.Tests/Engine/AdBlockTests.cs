using Avalonia.Headless.XUnit;
using Slide.Browser.Browser;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>Ads and trackers are not fetched, until the site or the setting says otherwise.</summary>
public class AdBlockTests
{
    [Fact]
    public void A_site_is_blocked_on_unless_excused_or_turned_off()
    {
        var ads = new AdBlock(true, ["excused.example"]);
        Assert.True(ads.Applies("https://news.example/story"));
        Assert.True(ads.Applies("about:blank"));
        Assert.False(ads.Applies("https://excused.example/page"));
        Assert.False(AdBlock.Off.Applies("https://news.example/story"));
        Assert.Contains("*://*.doubleclick.net/*", AdBlock.Patterns);
        Assert.Contains("*://doubleclick.net/*", AdBlock.Patterns);
    }

    // Asks a real tracker's address, so it needs the network, as the real-page tests do.
    [AvaloniaFact(Timeout = 120_000)]
    public async Task A_tracker_is_not_fetched_until_the_site_is_excused()
    {
        using var site = new TestSite();
        var window = await Open(profile: Directory.CreateTempSubdirectory("slide-ads").FullName);
        try
        {
            var tab = window.Slides!.Active!;
            await window.Slides.NavigateAsync(tab, site.Root + "page");
            await Page(window, "document.title", "page");
            Assert.Equal("refused", await Tracker(window));

            await Switch(window, block: false);
            Assert.Equal("fetched", await Tracker(window));

            await Switch(window, block: true);
            Assert.Equal("refused", await Tracker(window));

            // Another tab starts out blocking, and says why an ad server's own address does not open.
            var other = window.Slides.Open();
            await window.Slides.NavigateAsync(other, "http://doubleclick.net/");
            await Until(() => other.Error == "net::ERR_BLOCKED_BY_CLIENT", "the ad address was opened");
        }
        finally { window.Close(); }
    }

    private static async Task<string?> Tracker(MainWindow window) => (await window.Current!.EvaluateAsync(Ask)).GetString();

    /// <summary>The site's switch, and the reload it starts.</summary>
    private static async Task Switch(MainWindow window, bool block)
    {
        await window.Current!.EvaluateAsync("window.before = 1");
        await window.BlockHereAsync(block);
        await Page(window, "typeof window.before + ' ' + document.readyState", "undefined complete");
    }

    /// <summary>Tries to load a tracker's script and says what came of it.</summary>
    private const string Ask = """
        new Promise(done => {
          const s = document.createElement('script');
          s.src = 'https://www.google-analytics.com/analytics.js?' + Math.random();
          s.onload = () => done('fetched');
          s.onerror = () => done('refused');
          document.head.append(s);
        })
        """;
}
