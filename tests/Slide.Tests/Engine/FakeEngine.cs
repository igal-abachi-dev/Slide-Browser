using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Slide.Browser.Tests.Engine;

/// <summary>The server end of one DevTools WebSocket, scripted by a test.</summary>
internal sealed class FakeEngine : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Task<WebSocket> _socket;

    public FakeEngine()
    {
        _listener.Start();
        _socket = AcceptAsync();
    }

    public Uri Address => new($"ws://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/devtools/browser/test");

    /// <summary>The request the client opened the socket with.</summary>
    public string Request { get; private set; } = "";

    private async Task<WebSocket> AcceptAsync()
    {
        var stream = (await _listener.AcceptTcpClientAsync()).GetStream();
        var request = new StringBuilder();
        var one = new byte[1];
        while (!request.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            await stream.ReadExactlyAsync(one);
            request.Append((char)one[0]);
        }
        Request = request.ToString();
        var key = Request.Split("\r\n").First(line => line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))
            .Split(':', 2)[1].Trim();
        // The WebSocket handshake mandates SHA-1.
        var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"));
        return WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true });
    }

    public async Task<JsonElement> ReceiveAsync()
    {
        var socket = await _socket;
        var buffer = new byte[64 * 1024];
        var received = await socket.ReceiveAsync(buffer.AsMemory(), CancellationToken.None);
        using var document = JsonDocument.Parse(buffer.AsMemory(0, received.Count));
        return document.RootElement.Clone();
    }

    /// <summary>Sends one message, in pieces if asked, as a large one would arrive.</summary>
    public async Task SendAsync(string json, int pieces = 1)
    {
        var socket = await _socket;
        var bytes = Encoding.UTF8.GetBytes(json);
        var size = bytes.Length / pieces;
        for (var i = 0; i < pieces; i++)
        {
            var last = i == pieces - 1;
            var part = bytes.AsMemory(i * size, last ? bytes.Length - i * size : size);
            await socket.SendAsync(part, WebSocketMessageType.Text, last, CancellationToken.None);
        }
    }

    public async Task CloseAsync() =>
        await (await _socket).CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);

    public void Dispose()
    {
        if (_socket.IsCompletedSuccessfully) _socket.Result.Dispose();
        _listener.Dispose();
    }
}
