using Avalonia.Controls;
using Avalonia.Threading;
using Slide.Browser.Browser;
using Slide.Browser.Data;
using Slide.Browser.Engine;

namespace Slide.Browser.UI;

/// <summary>"Keep me logged in": the cookies are kept, encrypted, and handed back to the next engine.</summary>
public sealed partial class MainWindow
{
    private string? _savedCookies;
    /// <summary>The engine would not take them back: what is on disk is not to be written over.</summary>
    private bool _cookiesRefused;
    private bool _closingSaved;

    private bool KeepsLogins => CookieVault.Available && Profile is { OwnsTabs: true, Settings.KeepLoggedIn: true };
    private string CookieFile => Path.Combine(Profile!.Folder, "cookies.bin");

    private void WireLogins()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        timer.Tick += (_, _) => Run(SaveLoginsAsync());
        Opened += (_, _) => timer.Start();
        Closed += (_, _) => timer.Stop();
        Closing += (_, e) =>
        {
            // Once more before going, unless Windows is in a hurry.
            if (_closingSaved || !KeepsLogins || _session is null || e.CloseReason == WindowCloseReason.OSShutdown) return;
            e.Cancel = _closingSaved = true;
            Run(SaveAndCloseAsync());
        };
    }

    private async Task SaveAndCloseAsync()
    {
        try { await SaveLoginsAsync().WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (Exception e) when (e is TimeoutException || IsEngineFailure(e)) { }
        Close();
    }

    private async Task SaveLoginsAsync()
    {
        if (!KeepsLogins || _cookiesRefused || _session is not { } session) return;
        var cookies = await session.CookiesAsync();
        // The setting may have been turned off, or the engine replaced, while we waited.
        if (cookies == _savedCookies || !KeepsLogins || session != _session) return;
        CookieVault.Save(CookieFile, cookies);
        _savedCookies = cookies;
    }

    private async Task PutBackLoginsAsync(BrowserSession session)
    {
        if (Profile is not { } profile) return;
        if (!profile.Settings.KeepLoggedIn) CookieVault.Delete(CookieFile);
        if (!KeepsLogins || CookieVault.Load(CookieFile) is not { } cookies) return;
        try
        {
            await session.SetCookiesAsync(cookies);
            _cookiesRefused = false;
        }
        catch (CdpException) { _cookiesRefused = true; }
    }

    private void ForgetLogins()
    {
        if (Profile is null) return;
        CookieVault.Delete(CookieFile);
        (_savedCookies, _cookiesRefused) = (null, false);
    }
}
