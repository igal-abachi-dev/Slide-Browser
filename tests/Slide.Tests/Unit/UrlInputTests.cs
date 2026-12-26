using Slide.Browser.Browser;
using Xunit;

namespace Slide.Browser.Tests.Unit;

public class UrlInputTests
{
    [Theory]
    [InlineData("https://example.com/a?b=c", "https://example.com/a?b=c")]
    [InlineData("HTTP://Example.com", "HTTP://Example.com")]
    [InlineData("about:blank", "about:blank")]
    [InlineData("data:text/plain,hi", "data:text/plain,hi")]
    [InlineData("  example.com  ", "https://example.com")]
    [InlineData("example.com/path#part", "https://example.com/path#part")]
    [InlineData("example.com:8443", "https://example.com:8443")]
    [InlineData("sub.example.co.uk", "https://sub.example.co.uk")]
    [InlineData("אתר.ישראל", "https://אתר.ישראל")]
    [InlineData("localhost", "http://localhost")]
    [InlineData("localhost:3000/x", "http://localhost:3000/x")]
    [InlineData("127.0.0.1", "http://127.0.0.1")]
    [InlineData("192.168.1.10:8080", "http://192.168.1.10:8080")]
    [InlineData("[::1]:5000", "http://[::1]:5000")]
    [InlineData("nas:5001", "http://nas:5001")]
    public void Addresses(string typed, string url) => Assert.Equal(url, UrlInput.ToUrl(typed));

    [Theory]
    [InlineData("cats")]
    [InlineData("what is .net")]
    [InlineData(".net")]
    [InlineData("1.5")]
    [InlineData("3.14.15")]
    [InlineData("define:slide")]
    [InlineData("site:example.com slides")]
    [InlineData("12:30")]
    [InlineData("a/b")]
    public void Searches(string typed) =>
        Assert.Equal(UrlInput.SearchPrefix + Uri.EscapeDataString(typed), UrlInput.ToUrl(typed));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("javascript:alert(1)")]
    [InlineData("JavaScript:void(0)")]
    [InlineData("file:///C:/Windows/win.ini")]
    public void Refused(string typed) => Assert.Null(UrlInput.ToUrl(typed));
}
