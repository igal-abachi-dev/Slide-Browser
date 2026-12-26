using System.Globalization;

namespace Slide.Browser.Browser;

/// <summary>Where the page is scrolled to, and how much there is, in its own pixels.</summary>
public readonly record struct ScrollState(double Top, double View, double Content);

public sealed partial class PageSession
{
    public async Task<ScrollState> ScrollStateAsync()
    {
        var metrics = await _cdp.SendAsync("Page.getLayoutMetrics", session: Session).ConfigureAwait(false);
        var view = metrics.GetProperty("cssLayoutViewport");
        return new ScrollState(view.GetProperty("pageY").GetDouble(), view.GetProperty("clientHeight").GetDouble(),
            metrics.GetProperty("contentSize").GetProperty("height").GetDouble());
    }

    public Task ScrollToAsync(double top) => EvaluateAsync(
        string.Create(CultureInfo.InvariantCulture, $"scrollTo({{ top: {top:F0}, behavior: 'instant' }})"), ownWorld: true);
}
