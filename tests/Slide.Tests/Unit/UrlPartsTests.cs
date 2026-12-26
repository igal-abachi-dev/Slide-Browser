using Slide.Browser.Browser;
using Xunit;

namespace Slide.Tests.Unit;

public sealed class UrlPartsTests
{
    [Theory]
    [InlineData("https://example.com/a?b#c", "https://", "example.com", "/a?b#c")]
    [InlineData("http://127.0.0.1:8080", "http://", "127.0.0.1:8080", "")]
    [InlineData("https://bank.com@evil.example/login", "https://", "evil.example", "/login")]
    [InlineData("https://evil.example/?next=@bank.com", "https://", "evil.example", "/?next=@bank.com")]
    [InlineData("about:blank", "", "about:blank", "")]
    public void Finds_the_host_really_visited(string url, string before, string host, string after) =>
        Assert.Equal((before, host, after), UrlParts.Split(url));

    [Fact]
    public void A_very_long_host_keeps_its_owner_in_sight()
    {
        var (_, host, _) = UrlParts.Split("https://bank.com." + new string('a', 60) + ".evil.example/");

        Assert.StartsWith("…", host);
        Assert.EndsWith(".evil.example", host);
    }
}
