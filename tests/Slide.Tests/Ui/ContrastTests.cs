using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Xunit;

namespace Slide.Tests.Ui;

/// <summary>WCAG contrast of the palette, in both themes.</summary>
public sealed class ContrastTests
{
    [AvaloniaTheory]
    [InlineData("TextBrush", "WindowBrush", 4.5)]
    [InlineData("TextBrush", "SurfaceBrush", 4.5)]
    [InlineData("MutedBrush", "WindowBrush", 4.5)]
    [InlineData("MutedBrush", "SurfaceBrush", 4.5)]
    // The live drop is a mark, not text: 3:1.
    [InlineData("LiveBrush", "WindowBrush", 3)]
    [InlineData("LiveBrush", "SurfaceBrush", 3)]
    [InlineData("WarnBrush", "WindowBrush", 4.5)]
    [InlineData("WarnBrush", "SurfaceBrush", 4.5)]
    [InlineData("WarnBrush", "WarnFillBrush", 4.5)]
    public void Reads_well_in_both_themes(string foreground, string background, double least)
    {
        foreach (var theme in (ThemeVariant[])[ThemeVariant.Light, ThemeVariant.Dark])
        {
            var ratio = Ratio(Find(foreground, theme), Find(background, theme));

            Assert.True(ratio >= least, $"{theme}: {foreground} on {background} is {ratio:0.00}:1, needs {least}:1");
        }
    }

    [AvaloniaFact]
    public void High_contrast_makes_muted_words_plain_and_is_undone()
    {
        var app = (Slide.Browser.App)Application.Current!;
        var theme = app.ActualThemeVariant;
        var muted = Find("MutedBrush", theme);
        try
        {
            app.ApplyContrast(true);
            Assert.Equal(Find("TextBrush", theme), Find("MutedBrush", theme));
            Assert.Equal(muted, Find("EdgeBrush", theme));
        }
        finally { app.ApplyContrast(false); }
        Assert.Equal(muted, Find("MutedBrush", theme));
    }

    private static Color Find(string key, ThemeVariant theme)
    {
        Assert.True(Application.Current!.TryGetResource(key, theme, out var brush), key);
        return Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;
    }

    private static double Ratio(Color a, Color b)
    {
        var (high, low) = (Math.Max(Light(a), Light(b)), Math.Min(Light(a), Light(b)));
        return (high + 0.05) / (low + 0.05);
    }

    private static double Light(Color color)
    {
        static double Linear(byte channel)
        {
            var c = channel / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }
}
