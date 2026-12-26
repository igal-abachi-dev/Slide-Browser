namespace Slide.Browser.Browser;

/// <summary>The page's size, and the stream of its pictures.</summary>
public sealed partial class PageSession
{
    private double _pixels;
    private int _gap;
    private bool _casting;

    /// <summary>The page's size in device-independent pixels, and how many device pixels each takes.</summary>
    public async Task SetViewportAsync(int width, int height, double scale)
    {
        _pixels = width * scale * height * scale;
        await _cdp.SendAsync("Emulation.setDeviceMetricsOverride", p =>
        {
            p.WriteNumber("width", width);
            p.WriteNumber("height", height);
            p.WriteNumber("deviceScaleFactor", scale);
            p.WriteBoolean("mobile", false);
        }, Session).ConfigureAwait(false);
        if (_casting && GapFor(_pixels) != _gap)
        {
            await StopScreencastAsync().ConfigureAwait(false);
            await StartScreencastAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The shortest time between pictures, in ms. Large pictures sent in quick succession hold up the
    /// page's own requests in this engine (measured: 8 times slower at 4K with 4 ms, and a load that never
    /// finished), so the bigger the picture the longer the gap. Small ones can come as fast as drawn.
    /// </summary>
    internal static int GapFor(double pixels) => pixels <= 2_500_000 ? 4 : pixels <= 5_000_000 ? 12 : 16;

    public Task StartScreencastAsync()
    {
        _casting = true;
        _gap = GapFor(_pixels);
        return _cdp.SendAsync("Page.startScreencast", p =>
        {
            // PNG decodes several times faster than JPEG here and keeps text sharp.
            p.WriteString("format", "png");
            p.WriteNumber("maxFramesInFlight", 2);
            p.WriteNumber("minFrameInterval", _gap);
        }, Session);
    }

    public Task StopScreencastAsync()
    {
        _casting = false;
        return _cdp.SendAsync("Page.stopScreencast", session: Session);
    }
}
