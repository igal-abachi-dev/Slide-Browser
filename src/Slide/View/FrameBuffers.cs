namespace Slide.Browser.View;

/// <summary>
/// Which of three pictures may be written, and which is on screen. A newer picture replaces one not
/// yet shown, so nothing queues up, and the one being drawn is never written.
/// </summary>
internal sealed class FrameBuffers
{
    public const int Count = 3;

    private readonly Lock _lock = new();
    private int _ready = -1;
    private int _shown = -1;

    /// <summary>A buffer to decode into. One writer only.</summary>
    public int Writable()
    {
        lock (_lock)
        {
            var i = 0;
            while (i == _ready || i == _shown) i++;
            return i;
        }
    }

    public void Publish(int written)
    {
        lock (_lock) _ready = written;
    }

    /// <summary>Takes the newest picture, if any, and returns what to draw, or -1. Render thread only.</summary>
    public int Show()
    {
        lock (_lock)
        {
            if (_ready >= 0) (_shown, _ready) = (_ready, -1);
            return _shown;
        }
    }
}
