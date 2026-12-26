using System.Globalization;
using Slide.Browser.Engine;
using Xunit;

namespace Slide.Browser.Tests.Engine;

public class SystemRegionTests
{
    [Theory]
    [InlineData("en-US", "en-US,en;q=0.9")]
    [InlineData("he-IL", "he-IL,he;q=0.9,en-US;q=0.8,en;q=0.7")]
    [InlineData("fr", "fr,en-US;q=0.9,en;q=0.8")]
    [InlineData("", "en-US,en;q=0.9")]
    public void Lists_the_languages_wanted(string culture, string header) =>
        Assert.Equal(header, SystemRegion.From(TimeZoneInfo.Utc, CultureInfo.GetCultureInfo(culture)).AcceptLanguage);

    [Theory]
    [InlineData("Tokyo Standard Time", "Asia/Tokyo")]
    [InlineData("Israel Standard Time", "Asia/Jerusalem")]
    public void Zones_get_their_web_names(string windows, string iana)
    {
        Assert.SkipUnless(TimeZoneInfo.TryFindSystemTimeZoneById(windows, out var zone), "No such zone here.");

        var name = SystemRegion.From(zone, CultureInfo.InvariantCulture).TimeZone;

        // .NET keeps the id it was asked for, and converts it here.
        Assert.Equal(iana, name);
    }
}
