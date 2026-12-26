using Slide.Browser.Engine;

namespace Slide.Browser.Browser;

/// <summary>Keeps the engine's list of refused addresses in step with where the page is.</summary>
public sealed partial class PageSession
{
    private AdBlock _ads = AdBlock.Off;
    private bool _blocking;

    public Task UseAsync(AdBlock ads)
    {
        _ads = ads;
        return BlockAsync(Url);
    }

    private async Task BlockAsync(string url)
    {
        var wanted = _ads.Applies(url);
        if (wanted == _blocking) return;
        _blocking = wanted;
        try
        {
            await _cdp.SendAsync("Network.setBlockedURLs", p =>
            {
                p.WriteStartArray("urls");
                if (wanted)
                    foreach (var pattern in AdBlock.Patterns) p.WriteStringValue(pattern);
                p.WriteEndArray();
            }, Session).ConfigureAwait(false);
        }
        catch (CdpException) { _blocking = !wanted; } // Tried again at the next address.
    }
}
