using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Slide.Browser.Browser;
using Slide.Browser.Engine;

namespace Slide.Browser.View;

/// <summary>
/// A thin bar at the page's right edge: the engine draws none. It asks where the page is after new
/// pictures, and only its thumb takes the pointer, so the page under the rest of it stays usable.
/// </summary>
public sealed class PageScrollBar : Control
{
    private const double Thin = 6, Wide = 10, Edge = 2, Shortest = 32;
    private static readonly IBrush Resting = new SolidColorBrush(Color.FromArgb(0x90, 0x80, 0x84, 0x8C));
    private static readonly IBrush Held = new SolidColorBrush(Color.FromArgb(0xD0, 0x80, 0x84, 0x8C));
    private readonly DispatcherTimer _soon = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private PageSession? _page;
    private ScrollState _state;
    private double? _grabbed, _wanted;
    private bool _over, _scrolling;
    private int _pending;

    public PageScrollBar()
    {
        Width = Wide + 2 * Edge;
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
        Cursor = new Cursor(StandardCursorType.Arrow);
        _soon.Tick += async (_, _) =>
        {
            _soon.Stop();
            Volatile.Write(ref _pending, 0);
            await ReadAsync();
        };
    }

    /// <summary>The thumb, or empty when the page fits.</summary>
    public Rect Thumb
    {
        get
        {
            var (top, view, content) = _state;
            var track = Bounds.Height - 2 * Edge;
            if (content <= view + 1 || view <= 0 || track <= Shortest) return default;
            var height = Math.Max(Shortest, track * view / content);
            var y = Edge + (track - height) * Math.Clamp(top / (content - view), 0, 1);
            var width = _over || _grabbed is not null ? Wide : Thin;
            return new Rect(Bounds.Width - Edge - width, y, width, height);
        }
    }

    /// <summary>Another page is on the stage, or none.</summary>
    public void Show(PageSession? page)
    {
        if (page == _page) return;
        (_page, _state, _grabbed, _wanted) = (page, default, null, null);
        InvalidateVisual();
        Refresh();
    }

    /// <summary>The page may have moved. Safe from any thread, and cheap however often it is called.</summary>
    public void Refresh()
    {
        if (Interlocked.Exchange(ref _pending, 1) == 0) Dispatcher.UIThread.Post(_soon.Start);
    }

    private async Task ReadAsync()
    {
        if (_page is not { } page) return;
        try
        {
            var state = await page.ScrollStateAsync();
            if (page != _page || _grabbed is not null || state == _state) return;
            _state = state;
            InvalidateVisual();
        }
        catch (CdpException) { } // The page is going away.
    }

    public override void Render(DrawingContext context)
    {
        var thumb = Thumb;
        if (thumb != default)
            context.DrawRectangle(_over || _grabbed is not null ? Held : Resting, null, thumb, thumb.Width / 2, thumb.Width / 2);
    }

    protected override void OnPointerEntered(PointerEventArgs e) => Hover(true);
    protected override void OnPointerExited(PointerEventArgs e) => Hover(false);

    private void Hover(bool over)
    {
        _over = over;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var at = e.GetPosition(this);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Thumb == default) return;
        _grabbed = at.Y - Thumb.Y;
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_grabbed is not { } held) return;
        var room = Bounds.Height - 2 * Edge - Thumb.Height;
        if (room <= 0) return;
        var top = Math.Clamp((e.GetPosition(this).Y - held - Edge) / room, 0, 1) * (_state.Content - _state.View);
        _state = _state with { Top = top };
        InvalidateVisual();
        _wanted = top;
        _ = ScrollAsync();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        _grabbed = null;
        e.Pointer.Capture(null);
        InvalidateVisual();
        Refresh();
    }

    /// <summary>One request at a time, always for the newest position.</summary>
    private async Task ScrollAsync()
    {
        if (_scrolling) return;
        _scrolling = true;
        while (_wanted is { } top && _page is { } page)
        {
            _wanted = null;
            try { await page.ScrollToAsync(top); }
            catch (CdpException) { }
        }
        _scrolling = false;
    }
}
