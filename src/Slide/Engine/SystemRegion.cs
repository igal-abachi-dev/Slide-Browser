using System.Globalization;

namespace Slide.Browser.Engine;

/// <summary>
/// This PC's time zone and language, as .NET knows them. The engine starts every page in UTC and
/// US English, so each tab is told.
/// </summary>
public sealed record SystemRegion(string? TimeZone, string Language, string AcceptLanguage)
{
    public static SystemRegion Current => From(TimeZoneInfo.Local, CultureInfo.CurrentUICulture);

    public static SystemRegion From(TimeZoneInfo zone, CultureInfo culture)
    {
        var language = culture.Name.Length > 0 ? culture.Name : "en-US";
        // As Chrome writes it: the language, its base, then English, each a little less wanted.
        string[] wanted = [language, language.Split('-')[0], "en-US", "en"];
        if (language.StartsWith("en", StringComparison.OrdinalIgnoreCase)) wanted = wanted[..2];
        var accept = wanted.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select((tag, i) => i == 0 ? tag : string.Create(CultureInfo.InvariantCulture, $"{tag};q={1 - i * 0.1:0.0}"));
        return new(IanaId(zone), language, string.Join(',', accept));
    }

    /// <summary>Windows names its zones its own way; the web uses IANA names.</summary>
    private static string? IanaId(TimeZoneInfo zone) =>
        zone.HasIanaId ? zone.Id
        : TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) ? iana
        : null;

    /// <param name="userAgent">The engine's own, which the language override has to repeat.</param>
    public async Task ApplyAsync(CdpConnection cdp, string session, string userAgent)
    {
        await cdp.SendAsync("Emulation.setLocaleOverride", p => p.WriteString("locale", Language), session)
            .ConfigureAwait(false);
        await cdp.SendAsync("Emulation.setUserAgentOverride", p =>
        {
            p.WriteString("userAgent", userAgent);
            p.WriteString("acceptLanguage", AcceptLanguage);
        }, session).ConfigureAwait(false);
        if (TimeZone is null) return;
        try
        {
            await cdp.SendAsync("Emulation.setTimezoneOverride", p => p.WriteString("timezoneId", TimeZone), session)
                .ConfigureAwait(false);
        }
        catch (CdpException)
        {
            // An engine without zone data keeps UTC. The page still works.
        }
    }
}
