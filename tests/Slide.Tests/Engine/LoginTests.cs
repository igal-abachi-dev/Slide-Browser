using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>"Keep me logged in", and what a site has stored.</summary>
public class LoginTests
{
    private static async Task<MainWindow> At(string profile, TestSite site)
    {
        var window = await Open(profile: profile);
        await window.Slides!.NavigateAsync(window.Slides.Active!, site.Root + "account");
        await Until(() => window.Current is { IsLoading: false } page && page.Title == "account", "the page loads");
        return window;
    }

    private static async Task Closed(MainWindow window)
    {
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Close();
        await Until(() => closed, "the window closes");
    }

    [AvaloniaFact]
    public async Task The_welcome_shows_until_the_first_page_and_a_crash_is_noted_without_addresses()
    {
        using var site = new TestSite();
        var folder = Directory.CreateTempSubdirectory("slide-first").FullName;
        var window = await Open(profile: folder);
        var welcome = Part<TextBlock>(Part<NewSlide>(window, "Blank"), "Welcome");
        Assert.True(welcome.IsVisible);
        await window.Slides!.NavigateAsync(window.Slides.Active!, site.Root + "private-page");
        await Until(() => window.Current is { IsLoading: false } page && page.Title == "private-page", "the page loads");
        await Until(() => window.Profile!.Settings.Welcomed, "welcomed");
        Assert.False(welcome.IsVisible);

        _ = window.Current!.CrashAsync().ContinueWith(t => t.Exception, Cancel);
        var log = Path.Combine(folder, "crash.log");
        await Until(() => File.Exists(log), "noted");
        Browser.CrashLog.Write(folder, "failed at https://example.com/secret?q=1 now");
        var noted = await File.ReadAllTextAsync(log, Cancel);
        Assert.Contains("A page stopped.", noted);
        Assert.Contains("failed at <address> now", noted);
        Assert.DoesNotContain("private-page", noted);
        await Closed(window);
    }

    [AvaloniaFact]
    public async Task A_site_stays_logged_in_only_when_asked_and_the_file_cannot_be_read()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Uses Windows data protection.");
        using var site = new TestSite();
        var folder = Directory.CreateTempSubdirectory("slide-logins").FullName;
        var jar = Path.Combine(folder, "cookies.bin");
        const string Login = "document.cookie = 'sid=secret-7741'; 1";

        var window = await At(folder, site);
        await window.Current!.EvaluateAsync(Login);
        await Closed(window);
        Assert.False(File.Exists(jar)); // Off unless asked for.

        window = await At(folder, site);
        await LiveWindow.Page(window, "document.cookie", "");
        window.Profile!.Update(window.Profile.Settings with { KeepLoggedIn = true });
        await window.Current!.EvaluateAsync(Login);
        await Closed(window);
        var kept = System.Text.Encoding.Latin1.GetString(await File.ReadAllBytesAsync(jar, Cancel));
        Assert.DoesNotContain("secret-7741", kept);
        Assert.DoesNotContain("sid", kept);

        window = await At(folder, site);
        await LiveWindow.Page(window, "document.cookie", "sid=secret-7741");

        // A stopped engine takes its cookies with it; the next one is given them back.
        await Until(() => File.Exists(jar), "kept");
        var engine = window.EngineProcess!.Value;
        System.Diagnostics.Process.GetProcessById(engine).Kill();
        await Until(() => window.EngineProcess is { } now && now != engine, "another engine");
        await Until(() => window.Current is { IsLoading: false } page && page.Title == "account", "back again");
        await LiveWindow.Page(window, "document.cookie", "sid=secret-7741");
        await window.Current!.EvaluateAsync("localStorage.setItem('k', 'v'); 1");
        Assert.Equal(1, await window.Current.CookieCountAsync());
        // The same through the site button, as a user does it.
        var bar = Part<AddressBar>(window, "Toolbar");
        var button = Part<Button>(bar, "Site");
        button.Flyout!.ShowAt(button);
        await Until(() => bar.About.FindControl<TextBlock>("Cookies")!.Text == "1 cookie", "the count shows");
        Assert.Contains("Not encrypted", bar.About.FindControl<TextBlock>("Connection")!.Text);
        var asked = site.TimesAsked("account");
        bar.About.FindControl<Button>("Forget")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Until(() => site.TimesAsked("account") > asked, "asked again");
        await Until(() => window.Current is { IsLoading: false }, "reloaded");
        await LiveWindow.Page(window, "document.cookie + '/' + localStorage.getItem('k')", "/null");
        Assert.Equal(0, await window.Current.CookieCountAsync());

        var settings = Part<SettingsView>(window, "SettingsPage");
        settings.Open(window.Profile!.Settings);
        Part<CheckBox>(settings, "Logins").IsChecked = false;
        Assert.False(File.Exists(jar));
        await Closed(window);
    }
}
