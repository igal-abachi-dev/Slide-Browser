using System.Buffers;
using System.Buffers.Text;
using System.Text.Json;

namespace Slide.Browser.Engine;

/// <summary>An event the engine sent. <see cref="Session"/> is null for browser-wide events.</summary>
public readonly record struct CdpEvent(string Method, string? Session, JsonElement Params);

/// <summary>One screencast picture, already out of base64. The buffer is pooled: call Dispose.</summary>
public sealed class ScreencastFrame : IDisposable
{
    private byte[]? _buffer;
    private readonly int _length;

    internal ScreencastFrame(string? session, int ack, byte[] buffer, int length)
    {
        (Session, Ack, _buffer, _length) = (session, ack, buffer, length);
    }

    public string? Session { get; }
    /// <summary>What <c>Page.screencastFrameAck</c> takes.</summary>
    public int Ack { get; }
    public ReadOnlyMemory<byte> Image => _buffer.AsMemory(0, _length);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _buffer, null) is { } buffer) ArrayPool<byte>.Shared.Return(buffer);
    }
}

/// <summary>Reads one message from the engine without turning a picture into a string.</summary>
internal readonly ref struct CdpMessage
{
    public int? Id { get; private init; }
    public string? Method { get; private init; }
    public string? Session { get; private init; }
    public ReadOnlySpan<byte> Params { get; private init; }
    public ReadOnlySpan<byte> Result { get; private init; }
    public ReadOnlySpan<byte> Error { get; private init; }

    public static CdpMessage Read(ReadOnlySpan<byte> json)
    {
        int? id = null;
        string? method = null, session = null;
        ReadOnlySpan<byte> parameters = default, result = default, error = default;
        var reader = new Utf8JsonReader(json);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) throw new JsonException("not an object");
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            if (reader.ValueTextEquals("id"u8)) { reader.Read(); id = reader.GetInt32(); }
            else if (reader.ValueTextEquals("method"u8)) { reader.Read(); method = reader.GetString(); }
            else if (reader.ValueTextEquals("sessionId"u8)) { reader.Read(); session = reader.GetString(); }
            else if (reader.ValueTextEquals("params"u8)) parameters = Value(ref reader, json);
            else if (reader.ValueTextEquals("result"u8)) result = Value(ref reader, json);
            else if (reader.ValueTextEquals("error"u8)) error = Value(ref reader, json);
            else reader.Skip();
        }
        return new CdpMessage { Id = id, Method = method, Session = session, Params = parameters, Result = result, Error = error };
    }

    private static ReadOnlySpan<byte> Value(scoped ref Utf8JsonReader reader, ReadOnlySpan<byte> json)
    {
        reader.Read();
        var start = (int)reader.TokenStartIndex;
        reader.Skip();
        return json[start..(int)reader.BytesConsumed];
    }

    /// <summary>A copy that outlives the receive buffer.</summary>
    public static JsonElement Element(ReadOnlySpan<byte> json)
    {
        if (json.IsEmpty) return default;
        var reader = new Utf8JsonReader(json);
        return JsonElement.ParseValue(ref reader);
    }

    /// <summary>The fast path for <c>Page.screencastFrame</c>: base64 straight from the receive buffer.</summary>
    public ScreencastFrame? Frame()
    {
        byte[]? image = null;
        var length = 0;
        var ack = 0;
        var reader = new Utf8JsonReader(Params);
        reader.Read();
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            if (reader.ValueTextEquals("sessionId"u8)) { reader.Read(); ack = reader.GetInt32(); }
            else if (reader.ValueTextEquals("data"u8))
            {
                reader.Read();
                if (image is not null) ArrayPool<byte>.Shared.Return(image);
                image = Decode(ref reader, out length);
            }
            else reader.Skip();
        }
        return image is null ? null : new ScreencastFrame(Session, ack, image, length);
    }

    private static byte[]? Decode(ref Utf8JsonReader reader, out int length)
    {
        // Base64 needs no escaping, but a writer may still escape '/'.
        if (reader.ValueIsEscaped)
        {
            var bytes = reader.GetBytesFromBase64();
            var copy = ArrayPool<byte>.Shared.Rent(bytes.Length);
            bytes.CopyTo(copy, 0);
            length = bytes.Length;
            return copy;
        }
        var buffer = ArrayPool<byte>.Shared.Rent(Base64.GetMaxDecodedFromUtf8Length(reader.ValueSpan.Length));
        if (Base64.DecodeFromUtf8(reader.ValueSpan, buffer, out _, out length) == OperationStatus.Done) return buffer;
        ArrayPool<byte>.Shared.Return(buffer);
        return null;
    }
}
