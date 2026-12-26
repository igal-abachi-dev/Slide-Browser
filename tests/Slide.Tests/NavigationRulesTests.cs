using Slide.Browser.Browser;
using Xunit;

namespace Slide.Browser.Tests;

public class NavigationRulesTests
{
    [Theory]
    [InlineData("https://a.example/p?utm_source=x&utm_medium=y", "https://a.example/p")]
    [InlineData("https://a.example/p?id=7&fbclid=abc&page=2#part", "https://a.example/p?id=7&page=2#part")]
    [InlineData("https://a.example/p?gclid=1", "https://a.example/p")]
    [InlineData("https://a.example/p?q=utm_source%3Dx", "https://a.example/p?q=utm_source%3Dx")]
    [InlineData("https://a.example/p#?utm_source=x", "https://a.example/p#?utm_source=x")]
    [InlineData("https://a.example/p?myfbclid=1&b=%26", "https://a.example/p?myfbclid=1&b=%26")]
    public void Only_tracking_parameters_are_removed(string from, string to) => Assert.Equal(to, NavigationRules.Cleaned(from));

    [Theory]
    [InlineData("http://example.com/a?b=1#c", "https://example.com/a?b=1#c")]
    [InlineData("http://example.com:80/", "https://example.com/")]
    [InlineData("https://example.com/", null)]
    [InlineData("http://localhost/", null)]
    [InlineData("http://127.0.0.1/", null)]
    [InlineData("http://192.168.1.10/admin", null)]
    [InlineData("http://[::1]/", null)]
    [InlineData("http://printer/", null)]
    [InlineData("http://books.office.local/", null)]
    [InlineData("http://erp.corp/", null)]
    [InlineData("http://example.com:8080/", null)]
    [InlineData("about:blank", null)]
    public void Public_plain_addresses_are_tried_securely(string from, string? to) =>
        Assert.Equal(to, NavigationRules.Secured(from));

    [Fact]
    public void A_file_still_open_elsewhere_is_uploaded_from_a_copy()
    {
        var folder = Directory.CreateTempSubdirectory("slide-up").FullName;
        var sheet = Path.Combine(folder, "books.csv");
        File.WriteAllText(sheet, "total,7");
        using var uploads = new Uploads(Path.Combine(folder, "staged"));
        using var held = new FileStream(sheet, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        var copy = Assert.Single(uploads.Stage([sheet]));
        Assert.Equal("books.csv", Path.GetFileName(copy));
        Assert.Equal("total,7", File.ReadAllText(copy));
    }
}
