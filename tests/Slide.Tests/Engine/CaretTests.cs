using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using SkiaSharp;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>The text cursor and highlights must be on the screen, not only in the page's state.</summary>
public class CaretTests
{
    /// <summary>The pixels of a page rectangle that are in the given mood, on screen now.</summary>
    private static int Count(Slide.Browser.UI.MainWindow window, SKRectI area, Func<SKColor, bool> like)
    {
        using var shown = LivePageTests.Capture(window);
        var view = Part<Slide.Browser.View.Viewport>(window, "Page");
        var at = view.TranslatePoint(default, window)!.Value;
        var found = 0;
        for (var y = area.Top; y < area.Bottom; y++)
            for (var x = area.Left; x < area.Right; x++)
                if (like(shown.GetPixel((int)at.X + x, (int)at.Y + y))) found++;
        return found;
    }

    private static bool Ink(SKColor c) => c.Red + c.Green + c.Blue < 250;
    private static bool Blue(SKColor c) => c.Blue > c.Red + 50;

    [AvaloniaFact]
    public async Task A_cursor_shows_in_a_field_and_follows_the_keys_and_long_text_stays_in_view()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Form(window, site);
            var field = new SKRectI(23, 23, 255, 45); // Inside the first field's border.
            Assert.Equal(0, Count(window, field, Ink));
            Click(window, 100, 34);
            await Until(() => Count(window, field, Ink) >= 8, "a cursor in the empty field");

            window.KeyTextInput("iiii");
            await LiveWindow.Page(window, "a.value", "iiii");
            var right = new SKRectI(34, 23, 60, 45);
            await Until(() => Count(window, right, Ink) > 0, "the cursor after the text");
            var typed = Count(window, field, Ink);
            Press(window, PhysicalKey.Home);
            // Only the cursor moved: nothing in the document did.
            await Until(() => Count(window, new SKRectI(23, 23, 26, 45), Ink) >= 8, "the cursor at the start");
            Assert.InRange(Count(window, field, Ink), typed - 12, typed + 12);

            Press(window, PhysicalKey.End);
            window.KeyTextInput(new string('x', 60) + "|||");
            var edge = new SKRectI(225, 23, 255, 45);
            await Until(() => Count(window, edge, Ink) > 20, "the end of a long value is in view");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Highlighted_text_and_found_text_are_painted()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Form(window, site);
            var paragraph = new SKRectI(20, 262, 260, 286);
            Assert.Equal(0, Count(window, paragraph, Blue));
            window.MouseDown(LiveWindow.At(window, 22, 268), MouseButton.Left);
            window.MouseMove(LiveWindow.At(window, 150, 268), RawInputModifiers.LeftMouseButton);
            window.MouseUp(LiveWindow.At(window, 150, 268), MouseButton.Left);
            await Until(() => Count(window, paragraph, Blue) > 500, "the dragged text is highlighted");
            Click(window, 500, 500);
            await Until(() => Count(window, paragraph, Blue) == 0, "and not after clicking away");

            Press(window, PhysicalKey.F, RawInputModifiers.Control);
            window.KeyTextInput("gamma");
            await Until(() => Count(window, paragraph, Blue) > 100, "the found word is highlighted");

            // In a field too: select all of it.
            Press(window, PhysicalKey.Escape);
            var field = new SKRectI(23, 23, 255, 45);
            Click(window, 100, 34);
            window.KeyTextInput("invoice");
            Press(window, PhysicalKey.A, RawInputModifiers.Control);
            await Until(() => Count(window, field, c => c.Blue > c.Red + 20) > 200, "the field's selection");
        }
        finally { window.Close(); }
    }
}
