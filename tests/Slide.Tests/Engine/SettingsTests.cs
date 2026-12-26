using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Slide.Browser.Browser;
using Slide.Browser.Data;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>The settings page: each choice acts at once and is there next time.</summary>
public class SettingsTests
{
    [AvaloniaFact]
    public async Task Choices_act_at_once_are_kept_and_forgetting_deletes_what_was_stored()
    {
        using var site = new TestSite();
        var profile = Directory.CreateTempSubdirectory("slide-profile-").FullName;
        var window = await Open(profile: profile);
        try
        {
            await Form(window, site);
            var store = window.Profile!.Store!;
            await store.SetBookmarkAsync(site.Root + "kept", "Kept", true);
            await Until(() => store.HistoryAsync("", 10).Result.Count >= 2, "the visit is remembered");

            Press(window, PhysicalKey.Comma, RawInputModifiers.Control);
            var view = Part<SettingsView>(window, "SettingsPage");
            Assert.True(view.IsVisible);
            Part<ComboBox>(view, "ThemeBox").SelectedIndex = (int)ThemeChoice.Light;
            Assert.Equal(ThemeVariant.Light, window.ActualThemeVariant);
            Part<ComboBox>(view, "EngineBox").SelectedIndex = 1;
            Part<CheckBox>(view, "Suggest").IsChecked = false;
            Part<CheckBox>(view, "Remember").IsChecked = false;
            await Until(() => store.HistoryAsync("", 10).Result is [{ Bookmarked: true }], "history goes, the bookmark stays");
            Assert.Empty(await store.LoadTabsAsync());
            Press(window, PhysicalKey.Escape);
            Assert.False(view.IsVisible);

            // Nothing is recorded now.
            await window.Slides!.NavigateAsync(window.Slides.Active!, site.Root + "unseen");
            await Until(() => window.Current!.Title == "unseen" && !window.Current.IsLoading, "loads");
            await Task.Delay(800, Cancel);
            Assert.Single(await store.HistoryAsync("", 10));
            window.Close();

            window = await Open(profile: profile);
            var settings = window.Profile!.Settings;
            Assert.Equal((ThemeChoice.Light, "https://www.google.com/search?q=", false, false),
                (settings.Theme, settings.SearchPrefix, settings.SearchSuggestions, settings.Remember));
            Assert.Equal(ThemeVariant.Light, window.ActualThemeVariant);
            Assert.Single(window.Slides!.All); // The new slide page: nothing was put back.
        }
        finally { window.Close(); }
    }
}
