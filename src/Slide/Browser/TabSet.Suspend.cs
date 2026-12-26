using Slide.Browser.Engine;

namespace Slide.Browser.Browser;

/// <summary>Giving back the pages of tabs left alone, keeping what is needed to load them again.</summary>
public sealed partial class TabSet
{
    /// <summary>
    /// Closes a background tab's page, keeping its address, scroll position and picture; it loads again
    /// when shown. Not if anything would be lost.
    /// </summary>
    public async Task SuspendAsync(PageTab tab)
    {
        if (Suspendable(tab) is not { } page) return;
        try
        {
            if (await page.HasChangedFieldsAsync()) return;
            var top = (await page.ScrollStateAsync()).Top;
            if (Suspendable(tab) != page) return; // It was visited, or typed into, meanwhile.
            (tab.Suspending, tab.ScrollTop) = (true, top);
            // Asked rather than shut, so that a page that would warn about leaving can.
            await page.RequestCloseAsync();
        }
        catch (CdpException) { } // It is going away by itself, or the engine has.
    }

    /// <summary>The page being suspended has asked to stay, and is left alone from now on.</summary>
    public bool Stays(PageTab tab)
    {
        if (!tab.Suspending || tab.Page is not { } page) return false;
        tab.Suspending = false;
        page.AsksBeforeLeaving = true;
        return true;
    }

    private PageSession? Suspendable(PageTab tab) =>
        tab != Active && tab is { ClosingFrom: null, Dialog: null, Page: { IsLoading: false, Error: null } page }
        && !page.HoldsWork && !page.AsksBeforeLeaving && _tabs.Contains(tab)
        && page.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase)
        // A window a script opened and the one that opened it may be talking to each other.
        && !(tab.Scripted && tab.Opener is { Page: not null } from && _tabs.Contains(from))
        && !_tabs.Any(t => t.Scripted && t.Opener == tab && t.Page is not null)
            ? page
            : null;

    private void Suspended(PageTab tab)
    {
        Unload(tab);
        tab.Suspended = true;
        if (Active == tab)
        {
            // It was asked for again while it was going.
            Active = null;
            Select(tab);
        }
        else Changed?.Invoke();
    }

    /// <summary>Puts a tab that was suspended back where it was scrolled to.</summary>
    private static void Return(PageTab tab, PageSession page)
    {
        var top = tab.ScrollTop;
        (tab.Suspended, tab.ScrollTop) = (false, 0);
        if (top <= 0) return;
        void Scroll()
        {
            page.Arrived -= Scroll;
            _ = Quietly(page.ScrollToAsync(top));
        }
        page.Arrived += Scroll;
    }
}
