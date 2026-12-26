namespace Slide.Browser.Browser;

/// <summary>
/// Whether the user has just acted on the page. A new window needs that, and each act buys one: the
/// engine itself lets any script open any number.
/// </summary>
public sealed partial class PageSession
{
    private const long ActivationLasts = 5000; // As other browsers have it.

    private long? _acted;

    private void Acted() => _acted = Environment.TickCount64;

    /// <summary>Spends the last click or key press, if it was recent enough.</summary>
    public bool TakeActivation()
    {
        var fresh = _acted is { } at && Environment.TickCount64 - at <= ActivationLasts;
        _acted = null;
        return fresh;
    }
}
