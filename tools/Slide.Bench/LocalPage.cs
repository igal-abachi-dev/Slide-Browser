using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Slide.Bench;

/// <summary>A long page of text and boxes, the same every time.</summary>
internal sealed class LocalPage : IDisposable
{
    private readonly HttpListener _listener = new();

    public LocalPage()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        Address = $"http://127.0.0.1:{port}/";
        _listener.Prefixes.Add(Address);
        _listener.Start();
        _ = ServeAsync();
    }

    public string Address { get; }

    private static string Html()
    {
        var page = new StringBuilder("<!doctype html><title>Bench</title><body style='font:16px sans-serif;margin:24px 80px'>");
        for (var i = 0; i < 400; i++)
        {
            page.Append($"<h3 style='color:hsl({i * 37 % 360} 60% 35%)'>Section {i}</h3><p>");
            page.Append(string.Concat(Enumerable.Repeat("The quick brown fox jumps over the lazy dog. ", 6)));
            page.Append($"</p><div style='height:24px;border-radius:6px;background:hsl({i * 37 % 360} 70% 80%)'></div>");
        }
        return page.ToString();
    }

    private async Task ServeAsync()
    {
        var body = Encoding.UTF8.GetBytes(Html());
        try
        {
            while (_listener.IsListening)
            {
                var context = await _listener.GetContextAsync();
                context.Response.ContentType = "text/html; charset=utf-8";
                await context.Response.OutputStream.WriteAsync(body);
                context.Response.Close();
            }
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
        {
            // Measuring is over.
        }
    }

    public void Dispose() => _listener.Abort();
}
