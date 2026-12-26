using Avalonia.Platform.Storage;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>What the page asks of the window: pickers, files, the link under the pointer.</summary>
public sealed partial class MainWindow
{
    /// <summary>Asks the user for files; more than one if the flag says so. Replaced in tests.</summary>
    public Func<bool, Task<IReadOnlyList<string>>>? PickFiles { get; set; }

    private void WirePage()
    {
        Toolbar.SiteOpened += () => Run(ShowSiteAsync());
        Toolbar.ForgetSiteClicked += () => OnPage(p => p.ForgetSiteAsync());
        Toolbar.About.BlockingChosen += block => Run(BlockHereAsync(block));
        Page.PickRequested += picker => Picking.Open(Page, picker, Page.Zoom);
        Picking.Chosen += index => Page.Input?.Choose(index);
        Picking.Entered += value => Page.Input?.SetValue(value);
        Picking.Closed += (_, _) => Page.Focus();
        Page.LinkHovered += link =>
        {
            LinkText.Text = link;
            LinkBox.IsVisible = link.Length > 0;
        };
    }

    /// <summary>Which hosts history has seen over HTTPS; null while that is being looked up.</summary>
    private readonly Dictionary<string, bool?> _secureBefore = new(StringComparer.OrdinalIgnoreCase);

    private string Unsafe(string address)
    {
        var host = new Uri(address).Host;
        if (!_secureBefore.TryGetValue(host, out var before)) Run(LookUpAsync(host));
        return $"Slide could not open {host} over HTTPS.\nWithout it, others on the network can read or change what you see and type."
            + (before == true ? "\nThis site used HTTPS before, so someone may be interfering." : "");
    }

    private async Task LookUpAsync(string host)
    {
        _secureBefore[host] = null;
        if (Profile?.Store is not { } store) return;
        var found = await store.HistoryAsync($"https://{host}/", limit: 1);
        _secureBefore[host] = found.Count > 0;
        if (found.Count > 0) Render();
    }

    private async Task ShowSiteAsync()
    {
        if (Current is not { } page) return;
        var ads = Ads;
        Toolbar.About.ShowBlocking(offered: ads.On, here: ads.Applies(page.Url));
        Toolbar.About.ShowCookies(await page.CookieCountAsync());
    }

    private async Task ChooseFilesAsync(PageSession page, long node, bool many)
    {
        var files = await (PickFiles ?? AskForFiles)(many);
        // Nothing is sent unless something was picked.
        if (files.Count == 0) return;
        try { await page.SetFilesAsync(node, files); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say($"That file could not be read.\n{e.Message}", warning: true); }
    }

    private async Task<IReadOnlyList<string>> AskForFiles(bool many)
    {
        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = many });
        return [.. picked.Select(f => f.TryGetLocalPath()).OfType<string>()];
    }
}
