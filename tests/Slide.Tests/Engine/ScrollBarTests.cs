using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Slide.Browser.View;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>The bar the engine does not draw: there when the page is long, and only its thumb in the way.</summary>
public class ScrollBarTests
{
    private static Point At(Avalonia.Controls.Control control, Avalonia.Controls.Window window, double x, double y) =>
        control.TranslatePoint(new Point(x, y), window)!.Value;

    [AvaloniaFact]
    public async Task The_thumb_follows_the_page_and_dragging_it_scrolls()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Form(window, site); // 3000 pixels tall.
            var bar = Part<PageScrollBar>(window, "Scroll");
            await Until(() => bar.Thumb != default, "a long page has a thumb");
            var (top, height) = (bar.Thumb.Y, bar.Thumb.Height);
            Assert.InRange(top, 0, 3);
            Assert.InRange(height, 32, bar.Bounds.Height / 2);

            window.MouseWheel(LiveWindow.At(window, 400, 300), new Vector(0, -5));
            await LiveWindow.Page(window, "scrollY", "500");
            await Until(() => bar.Thumb.Y > top + 20, "the thumb follows the wheel");

            var thumb = bar.Thumb;
            window.MouseDown(At(bar, window, thumb.Center.X, thumb.Center.Y), MouseButton.Left);
            window.MouseMove(At(bar, window, thumb.Center.X, bar.Bounds.Height + 200), RawInputModifiers.LeftMouseButton);
            window.MouseUp(At(bar, window, thumb.Center.X, bar.Bounds.Height - 1), MouseButton.Left);
            await LiveWindow.Page(window, "Math.round(scrollY) === document.documentElement.scrollHeight - innerHeight", "true");

            // Under the bar, away from the thumb, the page still gets the pointer.
            await window.Current!.EvaluateAsync("scrollTo(0, 0); addEventListener('mousedown', e => window.hit = e.clientX > innerWidth - 14); 1");
            await Until(() => bar.Thumb.Y < 3, "back at the top");
            var edge = At(bar, window, bar.Bounds.Width - 4, bar.Bounds.Height - 40);
            window.MouseDown(edge, MouseButton.Left);
            window.MouseUp(edge, MouseButton.Left);
            await LiveWindow.Page(window, "window.hit", "true");

            await Go(window, site.Root + "short");
            await Until(() => window.Title == "short - Slide" && bar.Thumb == default, "a short page has none");
        }
        finally { window.Close(); }
    }
}
