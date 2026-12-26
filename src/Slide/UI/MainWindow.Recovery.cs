using Avalonia.Threading;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>
/// Keeps what was typed, so that a crashed page or a stopped engine does not lose it. In memory only:
/// nothing typed is written to disk.
/// </summary>
public sealed partial class MainWindow
{
    private void WireRecovery()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => Run(KeepTypedAsync());
        Opened += (_, _) => timer.Start();
        Closed += (_, _) => timer.Stop();
        Toolbar.RestoreClicked += () => Run(PutBackAsync());
    }

    private async Task KeepTypedAsync()
    {
        if (_tabs?.Active is not { Page: { TypedSince: true } page } tab) return;
        page.TypedSince = false;
        var at = page.Url;
        var fields = await page.TypedAsync();
        if (tab.Page == page && page.Url == at) tab.Typed = fields is null ? null : (at, fields);
    }

    private async Task PutBackAsync()
    {
        if (_tabs?.Active is not { Page: { HasContent: true, IsLoading: false } page, Lost: { } lost } tab
            || lost.Url != page.Url) return;
        // The fields may not be there yet, on a page that builds itself: then the offer stands.
        if (await page.RestoreTypedAsync(lost.Fields) > 0) (tab.Typed, tab.Lost) = (lost, null);
        Render();
        Page.Focus();
    }
}
