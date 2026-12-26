using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;

namespace Slide.Browser.View;

/// <summary>
/// Draws nothing, and says once on stderr whether Avalonia draws on the GPU. It can fall back to the
/// CPU without a word, which would ruin scrolling at 4K.
/// </summary>
public sealed class GraphicsProbe : Control
{
    private int _reported;

    public override void Render(DrawingContext context) => context.Custom(new Probe(this, new Rect(Bounds.Size)));

    private void Report(bool gpu)
    {
        if (Interlocked.Exchange(ref _reported, 1) != 0) return;
        Console.Error.WriteLine(gpu ? "graphics: GPU" : "graphics: software (CPU). Scrolling will be slow.");
    }

    private sealed class Probe(GraphicsProbe owner, Rect bounds) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } skia) return;
            using var lease = skia.Lease();
            owner.Report(lease.GrContext is not null);
        }

        public bool HitTest(Point p) => false;
        public bool Equals(ICustomDrawOperation? other) => false;
        public void Dispose() { }
    }
}
