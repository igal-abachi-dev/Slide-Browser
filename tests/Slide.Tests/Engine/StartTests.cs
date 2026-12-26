using Avalonia.Headless.XUnit;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

public class StartTests
{
    [Fact]
    public void Only_web_addresses_are_taken_from_the_command_line() => Assert.Equal(
        ["https://example.com/a", "http://127.0.0.1:1/"],
        Slide.Browser.App.Addresses(
        [
            "https://example.com/a", "--flag", "javascript:alert(1)", @"C:\file.html", "file:///c:/x",
            "example.com", "", "http://127.0.0.1:1/",
        ]));

    [AvaloniaFact]
    public async Task Addresses_given_at_start_open_in_tabs_the_first_in_front()
    {
        using var site = new TestSite();
        Assert.SkipWhen(Slide.Browser.Engine.EngineHost.Find() is null, "No engine: run scripts/build-engine.ps1.");
        var window = new MainWindow { StartAddresses = [site.Root + "one", site.Root + "two"] };
        window.Show();
        try
        {
            await window.ConnectAsync();
            var tabs = window.Slides!;

            Assert.Equal(2, tabs.All.Count);
            Assert.Same(tabs.All[0], tabs.Active);
            await Until(() => window.Current?.Title == "one", $"the first: {window.Current?.Title}");
            tabs.Select(tabs.All[1]);
            await Until(() => window.Current?.Title == "two", $"the second: {window.Current?.Title}");
        }
        finally { window.Close(); }
    }
}
