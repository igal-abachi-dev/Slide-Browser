using System.Buffers;
using System.Threading.Channels;
using Slide.Browser.Engine;
using SkiaSharp;

namespace Slide.Browser.View;

/// <summary>
/// Decodes screencast pictures off the UI thread into reused bitmaps. Each is acknowledged once it
/// is decoded or dropped, so the engine sends no faster than we can show.
/// </summary>
internal sealed class FramePump : IAsyncDisposable
{
    private readonly FrameBuffers _buffers = new();
    private readonly SKBitmap?[] _bitmaps = new SKBitmap?[FrameBuffers.Count];
    private readonly Channel<(ScreencastFrame Frame, Action Ack)> _waiting;
    private readonly Task _decoding;
    private readonly Lock _keeping = new();
    private ScreencastFrame? _last;

    public FramePump()
    {
        _waiting = Channel.CreateBounded<(ScreencastFrame Frame, Action Ack)>(
            new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
            dropped => Finish(dropped.Frame, dropped.Ack));
        _decoding = Task.Run(DecodeAsync);
    }

    /// <summary>A new picture can be drawn. Raised on the decoding task.</summary>
    public event Action? Ready;

    public void Post(ScreencastFrame frame, Action ack)
    {
        if (!_waiting.Writer.TryWrite((frame, ack))) Finish(frame, ack);
    }

    /// <summary>A kept picture of a page, to show while its live ones are on the way.</summary>
    public void Post(string session, ReadOnlySpan<byte> image)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(image.Length);
        image.CopyTo(buffer);
        Post(new ScreencastFrame(session, 0, buffer, image.Length), static () => { });
    }

    /// <summary>A copy of the newest picture, if it is one of this page's.</summary>
    public byte[]? LastImage(string session)
    {
        lock (_keeping) return _last is { } last && last.Session == session ? last.Image.ToArray() : null;
    }

    /// <summary>The picture to draw now. Call only on the render thread.</summary>
    public SKBitmap? Show()
    {
        var index = _buffers.Show();
        return index < 0 ? null : _bitmaps[index];
    }

    private async Task DecodeAsync()
    {
        await foreach (var (frame, ack) in _waiting.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            var index = _buffers.Writable();
            var decoded = Decode(frame.Image.Span, ref _bitmaps[index]);
            ack();
            if (!decoded)
            {
                frame.Dispose();
                continue;
            }
            // Kept, still compressed: it is what a tab shows when you come back to it.
            lock (_keeping)
            {
                _last?.Dispose();
                _last = frame;
            }
            _buffers.Publish(index);
            Ready?.Invoke();
        }
    }

    private static void Finish(ScreencastFrame frame, Action ack)
    {
        frame.Dispose();
        ack();
    }

    /// <summary>Into <paramref name="bitmap"/>, which is made again only when the size changes.</summary>
    internal static bool Decode(ReadOnlySpan<byte> image, ref SKBitmap? bitmap)
    {
        using var data = SKData.CreateCopy(image);
        using var codec = SKCodec.Create(data);
        // No screen is this large. A damaged picture must not take the decoder down with it.
        if (codec is null || codec.Info.Width is <= 0 or > 16384 || codec.Info.Height is <= 0 or > 16384
            || (long)codec.Info.Width * codec.Info.Height > 64_000_000) return false;
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        if (bitmap is null || bitmap.Width != info.Width || bitmap.Height != info.Height)
        {
            bitmap?.Dispose();
            bitmap = new SKBitmap(info);
        }
        var result = codec.GetPixels(info, bitmap.GetPixels());
        bitmap.NotifyPixelsChanged();
        return result is SKCodecResult.Success or SKCodecResult.IncompleteInput;
    }

    public async ValueTask DisposeAsync()
    {
        _waiting.Writer.TryComplete();
        await _decoding.ConfigureAwait(false);
        // The bitmaps are left to the finalizer: the render thread may still be drawing one.
    }
}
