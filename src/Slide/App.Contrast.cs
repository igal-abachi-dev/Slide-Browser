using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;

namespace Slide.Browser;

/// <summary>Windows high contrast: what was quiet becomes plain.</summary>
public sealed partial class App
{
    private void FollowContrast()
    {
        if (PlatformSettings is not { } platform) return;
        void Apply() => ApplyContrast(platform.GetColorValues().ContrastPreference == ColorContrastPreference.High);
        platform.ColorValuesChanged += (_, _) => Apply();
        ActualThemeVariantChanged += (_, _) => Apply();
        Apply();
    }

    /// <summary>Muted words take the text's colour, and faint edges the muted one.</summary>
    internal void ApplyContrast(bool high)
    {
        foreach (var key in (string[])["MutedBrush", "EdgeBrush", "FaintEdgeBrush"]) Resources.Remove(key);
        if (!high) return;
        if (!TryGetResource("TextBrush", ActualThemeVariant, out var text)
            || !TryGetResource("MutedBrush", ActualThemeVariant, out var muted)) return;
        Resources["MutedBrush"] = text;
        Resources["EdgeBrush"] = Resources["FaintEdgeBrush"] = muted;
    }
}
