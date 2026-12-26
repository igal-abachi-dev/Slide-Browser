using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Slide.Browser.Browser;
using Slide.Browser.Engine;

namespace Slide.Browser.View;

/// <summary>The live page: draws its screencast and keeps the engine's viewport the same size.</summary>
public sealed partial class Viewport : Control
{
    private readonly FramePump _pump = new();
    private readonly DispatcherTimer _resizing = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private PageSession? _page;
    private (int Width, int Height, double Scale) _sent;
    private int _invalidating;
    private int _drawn;

    public Viewport()
    {
        Focusable = true;
        ClipToBounds = true;
        InitializeInput();
        _resizing.Tick += (_, _) => { _resizing.Stop(); _ = ResizeAsync(); };
        _pump.Ready += () =>
        {
            // One pending invalidation is enough however fast pictures arrive.
            if (Interlocked.Exchange(ref _invalidating, 1) != 0) return;
            Dispatcher.UIThread.Post(() =>
            {
                Volatile.Write(ref _invalidating, 0);
                InvalidateVisual();
            }, DispatcherPriority.Render);
        };
    }

    /// <summary>How many times a picture has been drawn, for measuring.</summary>
    public int FramesDrawn => Volatile.Read(ref _drawn);

    /// <summary>A picture was drawn. Raised on the render thread.</summary>
    public event Action? Drawn;

    private double Scale => TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;

    private double _zoom = 1;

    /// <summary>How much the page is enlarged. Its own pixels are this much bigger than ours.</summary>
    public double Zoom
    {
        get => _zoom;
        set
        {
            _zoom = value;
            _ = ResizeAsync();
        }
    }

    /// <summary>
    /// Shows <paramref name="page"/>: its kept picture at once, then live. Whatever was shown before
    /// stops streaming, so only the page on the stage costs anything.
    /// </summary>
    public async Task ShowAsync(PageSession page, ReadOnlyMemory<byte> picture = default)
    {
        if (page == _page) return;
        Leave();
        _page = page;
        if (!picture.IsEmpty) _pump.Post(page.Session, picture.Span);
        Attach(page);
        InvalidateVisual();
        await ResizeAsync();
        // Another tab may have been chosen while the engine was asked.
        if (page == _page) await Quietly(page.StartScreencastAsync());
    }

    /// <summary>Shows nothing, and streams nothing.</summary>
    public void Clear()
    {
        Leave();
        InvalidateVisual();
    }

    /// <summary>The newest picture of <paramref name="page"/> still held, compressed.</summary>
    public byte[]? PictureOf(PageSession page) => _pump.LastImage(page.Session);

    private void Leave()
    {
        if (_page is { } old) _ = Quietly(old.StopScreencastAsync());
        _page = null;
        _sent = default;
        _input = null;
        Cursor = Avalonia.Input.Cursor.Default;
        SetLink("");
    }

    public void Receive(PageSession page, ScreencastFrame frame)
    {
        if (page != _page) { frame.Dispose(); return; }
        var ack = frame.Ack;
        _pump.Post(frame, () => _ = Quietly(page.AckFrameAsync(ack)));
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        // The old picture is stretched at once; the engine is asked when the dragging pauses.
        _resizing.Stop();
        _resizing.Start();
        InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is { } top) top.ScalingChanged += ScalingChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } top) top.ScalingChanged -= ScalingChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void ScalingChanged(object? sender, EventArgs e) => _ = ResizeAsync();

    private async Task ResizeAsync()
    {
        // Rounded up: the picture then covers the view, and what sticks out is clipped.
        var size = ((int)Math.Ceiling(Bounds.Width / Zoom - 0.01), (int)Math.Ceiling(Bounds.Height / Zoom - 0.01),
            Scale: Scale * Zoom);
        if (_page is not { } page || size.Item1 < 1 || size.Item2 < 1 || size == _sent) return;
        _sent = size;
        await Quietly(page.SetViewportAsync(size.Item1, size.Item2, size.Scale));
    }

    private static async Task Quietly(Task command)
    {
        try { await command.ConfigureAwait(false); }
        catch (CdpException) { } // A closing page or engine is reported elsewhere.
    }

    public override void Render(DrawingContext context)
    {
        // Transparent, but there: it receives the pointer.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (_page is not null)
            context.Custom(new FrameDrawOp(_pump, new Rect(Bounds.Size), Scale, Count));
    }

    private void Count()
    {
        Interlocked.Increment(ref _drawn);
        Drawn?.Invoke();
    }
}
