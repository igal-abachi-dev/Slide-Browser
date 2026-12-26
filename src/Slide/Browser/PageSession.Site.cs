using System.Text.Json;

namespace Slide.Browser.Browser;

/// <summary>What the site of the page has stored, and forgetting it.</summary>
public sealed partial class PageSession
{
    public async Task<int> CookieCountAsync() => (await SiteCookiesAsync().ConfigureAwait(false)).GetArrayLength();

    private async Task<JsonElement> SiteCookiesAsync()
    {
        var url = Url;
        return (await _cdp.SendAsync("Network.getCookies", p =>
        {
            p.WriteStartArray("urls");
            p.WriteStringValue(url);
            p.WriteEndArray();
        }, Session).ConfigureAwait(false)).GetProperty("cookies");
    }

    /// <summary>Removes the site's cookies and stored data, then loads the page again.</summary>
    public async Task ForgetSiteAsync()
    {
        foreach (var cookie in (await SiteCookiesAsync().ConfigureAwait(false)).EnumerateArray())
        {
            await _cdp.SendAsync("Network.deleteCookies", p =>
            {
                p.WriteString("name", cookie.GetProperty("name").GetString());
                p.WriteString("domain", cookie.GetProperty("domain").GetString());
                p.WriteString("path", cookie.GetProperty("path").GetString());
            }, Session).ConfigureAwait(false);
        }
        await EvaluateAsync(Scripts.ForgetStorage, ownWorld: true).ConfigureAwait(false);
        await ReloadAsync().ConfigureAwait(false);
    }
}
