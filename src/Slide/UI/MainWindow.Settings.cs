using Avalonia.Styling;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>The settings page and what its choices do.</summary>
public sealed partial class MainWindow
{
    private void WireSettings()
    {
        SettingsPage.Changed += next =>
        {
            if (Profile is not { } profile) return;
            var (kept, logins) = (profile.Settings.Remember, profile.Settings.KeepLoggedIn);
            var blocked = profile.Settings.BlockAds;
            profile.Update(next);
            ApplyTheme(next.Theme);
            if (blocked != next.BlockAds && _session is { } engine) Run(engine.UseAsync(Ads));
            if (kept && !next.Remember) _ = _memory?.ForgetAllAsync();
            else if (!kept && next.Remember) _memory?.Changed();
            if (logins && !next.KeepLoggedIn) ForgetLogins();
            else if (!logins && next.KeepLoggedIn) Run(SaveLoginsAsync());
        };
        SettingsPage.Closed += () => Page.Focus();
    }

    private AdBlock Ads
    {
        get
        {
            var settings = Profile?.Settings ?? new Settings();
            return new(settings.BlockAds, settings.AdsAllowedOn);
        }
    }

    /// <summary>The site button's switch: excuses this site from blocking, or stops excusing it, and reloads.</summary>
    internal async Task BlockHereAsync(bool block)
    {
        if (Profile is not { } profile || Current is not { } page || AdBlock.HostOf(page.Url) is not { } host) return;
        var others = profile.Settings.AdsAllowedOn.Where(h => h != host);
        profile.Update(profile.Settings with { AdsAllowedOn = [.. others, .. block ? Array.Empty<string>() : [host]] });
        if (_session is { } engine) await engine.UseAsync(Ads);
        await page.ReloadAsync();
    }

    private void ApplyTheme(ThemeChoice theme) => RequestedThemeVariant = theme switch
    {
        ThemeChoice.Light => ThemeVariant.Light,
        ThemeChoice.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };

    private void OpenSettings()
    {
        if (Profile is not { } profile) return;
        CloseViews();
        SettingsPage.Open(profile.Settings);
    }

    /// <summary>One full page over the web page at a time.</summary>
    private void CloseViews()
    {
        Finder.Close();
        History.Close();
        Source.Close();
        Downloaded.Close();
        SettingsPage.Close();
    }
}
