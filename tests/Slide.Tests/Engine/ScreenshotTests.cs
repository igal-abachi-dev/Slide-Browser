using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using SkiaSharp;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>
/// Pictures of the main views at 100, 150 and 200 percent in both themes, for a person to look through.
/// Written only when SLIDE_SCREENS names a folder.
/// </summary>
public class ScreenshotTests
{
    [AvaloniaFact]
    public async Task Draws_the_views_for_review()
    {
        var folder = Environment.GetEnvironmentVariable("SLIDE_SCREENS");
        Assert.SkipWhen(string.IsNullOrEmpty(folder), "Set SLIDE_SCREENS to a folder to get the pictures.");
        Directory.CreateDirectory(folder!);
        using var site = new TestSite();
        foreach (var scale in new[] { 1.0, 1.5, 2.0 })
            foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                var window = await Open(scale, profile: Directory.CreateTempSubdirectory("slide-screens").FullName);
                try
                {
                    window.RequestedThemeVariant = theme;
                    async Task Shot(string name)
                    {
                        await Task.Delay(350, Cancel); // Let fades finish.
                        using var picture = LivePageTests.Capture(window);
                        using var data = picture.Encode(SKEncodedImageFormat.Png, 100);
                        await File.WriteAllBytesAsync(
                            Path.Combine(folder!, $"{name}-{theme}-{scale * 100:F0}.png"), data.ToArray(), Cancel);
                    }

                    await Shot("new-slide");
                    await Form(window, site);
                    window.Slides!.Open(site.Root + "a-second-slide-with-a-long-name", activate: false);
                    await Shot("page");
                    Press(window, PhysicalKey.H, RawInputModifiers.Control);
                    await Shot("history");
                    Press(window, PhysicalKey.Escape);
                    Press(window, PhysicalKey.Comma, RawInputModifiers.Control);
                    await Shot("settings");
                    Press(window, PhysicalKey.Escape);
                    Part<AddressBar>(window, "Toolbar").Edit();
                    Avalonia.Headless.HeadlessWindowExtensions.KeyTextInput(window, "127");
                    await Shot("suggestions");
                }
                finally { window.Close(); }
            }
    }
}
