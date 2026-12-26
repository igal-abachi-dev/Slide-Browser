using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Slide.Browser.Data;
using Slide.Browser.Engine;
using Slide.Browser.UI;
using Slide.Browser.View;
using Xunit;

namespace Slide.Browser.Tests.Engine;

/// <summary>The real window on the real engine, without a screen, and ways to use it as a person would.</summary>
internal static class LiveWindow
{
    public static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public static async Task<MainWindow> Open(double scale = 1, string? profile = null,
        Func<Uri, CancellationToken, Task<string>>? suggest = null, string? downloads = null,
        Action<string>? reveal = null)
    {
        Assert.SkipWhen(EngineHost.Find() is null, "No engine: run scripts/build-engine.ps1.");
        var window = new MainWindow
        {
            Reveal = reveal ?? (_ => { }),
            // Tests never write into the user's own Downloads folder.
            DownloadFolder = downloads ?? Path.Combine(Path.GetTempPath(), "slide-test-downloads"),
            Profile = profile is null ? null : Profile.Open(profile),
            // Tests never send what they type to a real search engine.
            FetchSuggestions = suggest ?? ((_, _) => Task.FromResult("[\"\",[]]")),
        };
        window.Show();
        window.SetRenderScaling(scale);
        await window.ConnectAsync();
        Assert.NotNull(window.Current);
        return window;
    }

    /// <summary>Presses a row's button, found by its tag.</summary>
    public static void Push(MainWindow window, Control within, string tag)
    {
        window.UpdateLayout();
        var button = within.GetVisualDescendants().OfType<Button>().First(b => b.Tag as string == tag && b.IsEffectivelyVisible);
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent, button));
    }

    public static async Task Until(Func<bool> true_, string what)
    {
        for (var i = 0; i < 500 && !true_(); i++) await Task.Delay(20, Cancel);
        Assert.True(true_(), what);
    }

    /// <summary>Waits for a script in the page to give a value, and returns what it gave last.</summary>
    public static async Task Page(MainWindow window, string expression, string expected)
    {
        var got = "";
        for (var i = 0; i < 250 && got != expected; i++)
        {
            await Task.Delay(20, Cancel);
            got = (await window.Current!.EvaluateAsync($"String({expression})")).GetString()!;
        }
        Assert.Equal(expected, got);
    }

    public static T Part<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    public static async Task Go(MainWindow window, string address)
    {
        var bar = Part<AddressBar>(window, "Toolbar");
        bar.Edit();
        window.KeyTextInput(address);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Task.Yield();
    }

    /// <summary>Loads <c>/form</c> and waits until it can be used.</summary>
    public static async Task<Viewport> Form(MainWindow window, TestSite site)
    {
        await Go(window, site.Root + "form");
        await Until(() => window.Current is { Title: "form", IsLoading: false }, "form");
        await Page(window, "typeof seen", "object");
        return Part<Viewport>(window, "Page");
    }

    /// <summary>A point of the page, in the window.</summary>
    public static Point At(MainWindow window, double x, double y) =>
        Part<Viewport>(window, "Page").TranslatePoint(new Point(x, y), window)!.Value;

    public static void Click(MainWindow window, double x, double y, MouseButton button = MouseButton.Left)
    {
        var at = At(window, x, y);
        window.MouseDown(at, button);
        window.MouseUp(at, button);
    }

    public static void Click(MainWindow window, Control control)
    {
        window.UpdateLayout(); // One just shown has no place yet.
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
    }

    public static void Press(MainWindow window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
    }

    /// <summary>A character as the keyboard sends it: the key going down, its text, the key coming up.</summary>
    public static void Type(MainWindow window, string text)
    {
        foreach (var c in text)
        {
            var key = c == ' ' ? PhysicalKey.Space : char.IsAsciiLetter(c) ? Enum.Parse<PhysicalKey>(char.ToUpperInvariant(c).ToString()) : PhysicalKey.None;
            var shift = char.IsUpper(c) ? RawInputModifiers.Shift : RawInputModifiers.None;
            if (key != PhysicalKey.None) window.KeyPressQwerty(key, shift);
            window.KeyTextInput(c.ToString());
            if (key != PhysicalKey.None) window.KeyReleaseQwerty(key, shift);
        }
    }
}
