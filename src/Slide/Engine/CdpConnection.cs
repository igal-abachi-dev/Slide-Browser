using System.Buffers;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;

namespace Slide.Browser.Engine;

public sealed class CdpException(string message) : Exception(message);

/// <summary>
/// One WebSocket to the engine, shared by every tab. Commands are matched to answers by id.
/// Events are raised on the receiving task, so handlers must be quick and move UI work elsewhere.
/// </summary>
public sealed class CdpConnection : IAsyncDisposable
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    private readonly ClientWebSocket _socket;
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> _pending = new();
    private readonly SemaphoreSlim _sending = new(1, 1);
    private readonly CancellationTokenSource _closing = new();
    private Task _receiving = Task.CompletedTask;
    private int _lastId;
    private volatile bool _closed;

    private CdpConnection(ClientWebSocket socket) => _socket = socket;

    public event Action<CdpEvent>? Event;
    /// <summary>The handler owns the frame and must dispose it.</summary>
    public event Action<ScreencastFrame>? Frame;
    public event Action? Closed;

    public static async Task<CdpConnection> ConnectAsync(Uri address, string? token, CancellationToken cancel = default)
    {
        var socket = new ClientWebSocket();
        if (token is not null) socket.Options.SetRequestHeader("Authorization", "Bearer " + token);
        try { await socket.ConnectAsync(address, cancel).ConfigureAwait(false); }
        catch { socket.Dispose(); throw; }
        return new CdpConnection(socket);
    }

    /// <summary>Starts reading. Call once, after the event handlers are attached.</summary>
    public void Start() => _receiving = Task.Run(ReceiveAsync);

    public async Task<JsonElement> SendAsync(
        string method, Action<Utf8JsonWriter>? parameters = null, string? session = null, TimeSpan? timeout = null)
    {
        var id = Interlocked.Increment(ref _lastId);
        var answer = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = answer;
        try
        {
            if (_closed) throw new CdpException("The engine connection is closed.");
            var message = Write(id, method, parameters, session);
            await _sending.WaitAsync(_closing.Token).ConfigureAwait(false);
            try { await _socket.SendAsync(message, WebSocketMessageType.Text, true, _closing.Token).ConfigureAwait(false); }
            finally { _sending.Release(); }
            return await answer.Task.WaitAsync(timeout ?? DefaultTimeout).ConfigureAwait(false);
        }
        catch (TimeoutException) { throw new CdpException($"{method} got no answer."); }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
            throw new CdpException("The engine connection is closed.");
        }
        finally { _pending.TryRemove(id, out _); }
    }

    private static ReadOnlyMemory<byte> Write(int id, string method, Action<Utf8JsonWriter>? parameters, string? session)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteNumber("id"u8, id);
            json.WriteString("method"u8, method);
            if (parameters is not null)
            {
                json.WriteStartObject("params"u8);
                parameters(json);
                json.WriteEndObject();
            }
            if (session is not null) json.WriteString("sessionId"u8, session);
            json.WriteEndObject();
        }
        return buffer.WrittenMemory;
    }

    private async Task ReceiveAsync()
    {
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        var length = 0;
        try
        {
            while (!_closing.IsCancellationRequested)
            {
                if (length == buffer.Length) buffer = Grow(buffer, length);
                var part = await _socket.ReceiveAsync(buffer.AsMemory(length), _closing.Token).ConfigureAwait(false);
                if (part.MessageType == WebSocketMessageType.Close) break;
                length += part.Count;
                if (!part.EndOfMessage) continue;
                try { Dispatch(buffer.AsSpan(0, length)); }
                // One message we cannot read or handle is dropped. A page's title or text is inside many of
                // them, so it must not be able to end the connection for every tab.
                catch (Exception e) when (IsUnreadable(e)) { }
                length = 0;
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException)
        {
            // The connection is gone.
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            Fail();
        }
    }

    /// <summary>What a malformed message, or one of an unexpected shape, can raise.</summary>
    internal static bool IsUnreadable(Exception e) =>
        e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException or ArgumentException;

    private static byte[] Grow(byte[] buffer, int length)
    {
        var larger = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
        buffer.AsSpan(0, length).CopyTo(larger);
        ArrayPool<byte>.Shared.Return(buffer);
        return larger;
    }

    private void Dispatch(ReadOnlySpan<byte> json)
    {
        var message = CdpMessage.Read(json);
        if (message.Id is { } id)
        {
            if (!_pending.TryRemove(id, out var answer)) return;
            try
            {
                if (message.Error.IsEmpty) answer.TrySetResult(CdpMessage.Element(message.Result));
                else answer.TrySetException(new CdpException(ErrorText(CdpMessage.Element(message.Error))));
            }
            // Whoever waits for this answer is told, instead of waiting for ever.
            catch (Exception e) when (IsUnreadable(e)) { answer.TrySetException(new CdpException("The engine's answer could not be read.")); }
        }
        else if (message.Method == "Page.screencastFrame")
        {
            var frame = message.Frame();
            if (frame is null) return;
            if (Frame is { } handler) handler(frame);
            else frame.Dispose();
        }
        else if (message.Method is { } method)
        {
            Event?.Invoke(new CdpEvent(method, message.Session, CdpMessage.Element(message.Params)));
        }
    }

    private static string ErrorText(JsonElement error) =>
        error.TryGetProperty("message"u8, out var text) ? text.GetString() ?? "unknown error" : "unknown error";

    private void Fail()
    {
        if (_closed) return;
        _closed = true;
        foreach (var id in _pending.Keys)
        {
            if (_pending.TryRemove(id, out var answer))
                answer.TrySetException(new CdpException("The engine connection is closed."));
        }
        Closed?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        await _closing.CancelAsync().ConfigureAwait(false);
        await _receiving.ConfigureAwait(false);
        Fail();
        _socket.Dispose();
    }
}
