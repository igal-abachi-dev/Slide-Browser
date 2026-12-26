using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace Slide.Browser.View;

/// <summary>
/// Draws the newest picture, one of its pixels to one of the screen's. The picture is taken here, on
/// the render thread, so the one being drawn is never being written.
/// </summary>
internal sealed class FrameDrawOp(FramePump pump, Rect bounds, double scale, Action drawn) : ICustomDrawOperation
{
    public Rect Bounds => bounds;

    public void Render(ImmediateDrawingContext context)
    {
        if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } skia) return;
        if (pump.Show() is not { } bitmap) return;
        using var lease = skia.Lease();
        using var pixels = bitmap.PeekPixels();
        using var image = SKImage.FromPixels(pixels);
        var where = Place(bitmap.Width, bitmap.Height, bounds.Size, scale);
        lease.SkCanvas.DrawImage(image, new SKRect(0, 0, (float)where.Width, (float)where.Height),
            new SKSamplingOptions(SKFilterMode.Linear));
        drawn();
    }

    /// <summary>
    /// At its own size when it matches the view, give or take rounding, which keeps text sharp.
    /// Otherwise, while a resize is under way, stretched to the view.
    /// </summary>
    internal static Size Place(int width, int height, Size view, double scale) =>
        Math.Abs(width - view.Width * scale) <= scale && Math.Abs(height - view.Height * scale) <= scale
            ? new Size(width / scale, height / scale)
            : view;

    public bool HitTest(Point p) => bounds.Contains(p);
    public bool Equals(ICustomDrawOperation? other) => false;
    public void Dispose() { }
}
