namespace Slide.Browser.Browser;

public sealed partial class BrowserSession
{
    /// <summary>Every cookie the engine holds, as the JSON array it can be given back.</summary>
    public async Task<string> CookiesAsync() =>
        (await _cdp.SendAsync("Storage.getCookies").ConfigureAwait(false)).GetProperty("cookies").GetRawText();

    public Task SetCookiesAsync(string cookies) =>
        _cdp.SendAsync("Storage.setCookies", p =>
        {
            p.WritePropertyName("cookies");
            p.WriteRawValue(cookies);
        });
}
