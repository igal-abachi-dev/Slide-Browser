using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Slide.Browser.Tests.Engine;

/// <summary>
/// A tiny local web site. <c>/slow</c> never answers, <c>/paint</c> has fine text on a colored
/// ground, and any other path is a page named after it.
/// </summary>
internal sealed class TestSite : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly ConcurrentDictionary<string, int> _asked = new();

    public TestSite()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        Root = $"http://127.0.0.1:{port}/";
        _listener.Prefixes.Add(Root);
        _listener.Start();
        _ = ServeAsync();
    }

    public string Root { get; }

    public int TimesAsked(string name) => _asked.GetValueOrDefault(name);

    /// <summary>Answers that found nobody listening any more.</summary>
    public int Dropped { get; private set; }

    private static readonly string Paint = "<body style='margin:0;background:#2d6a9f;color:#fff'>" +
        string.Concat(Enumerable.Range(9, 8).Select(size =>
            $"<div style='font:{size}px sans-serif'>Illegible iiii llll WWW 0123456789 שלום {size}px</div>"));

    /// <summary>Reads its cookies as it is left, which once lost the next page's body in the engine.</summary>
    private const string Leaver = "<script>addEventListener('pagehide', () => document.cookie)</script><p>leaver</p>";

    /// <summary>A link and a button that open windows, and one that closes its own.</summary>
    private const string Opener = """
        <style>body{margin:0}a,button{position:absolute;left:20px;width:240px;height:28px}</style>
        <a href="/child" target="_blank" style="top:20px">A new window</a>
        <button style="top:60px" onclick="window.open('/child')">window.open</button>
        <button style="top:100px" onclick="window.close()">close</button>
        """;

    /// <summary>Opens windows nobody asked for: on load, later, and four for one click.</summary>
    private const string Unasked = """
        <body style="margin:0"><button style="position:absolute;left:20px;top:20px;width:240px;height:28px"
          onclick="for (let i = 0; i < 4; i++) window.open('/offer' + i)">go</button>
        <script>window.open('/pop-under'); setTimeout(() => window.open('/later'), 200)</script>
        """;

    /// <summary>Asks the three questions, and objects to being left once something is typed.</summary>
    private const string Asks = """
        <style>body{margin:0}button,input{position:absolute;left:20px;width:240px;height:28px;box-sizing:border-box}</style>
        <button style="top:20px" onclick="window.said = alert('Saved.') ?? 'closed'">alert</button>
        <button style="top:60px" onclick="window.said = String(confirm('Delete it?'))">confirm</button>
        <button style="top:100px" onclick="window.said = String(prompt('Name?', 'draft'))">prompt</button>
        <input id=f style="top:140px">
        <script>addEventListener('beforeunload', e => { if (f.value) e.preventDefault(); })</script>
        """;

    /// <summary>Fields at known places, so tests can click them.</summary>
    private const string Form = """
        <style>body{margin:0;font:16px sans-serif}input,select,button,a,p{position:absolute;left:20px;width:240px;height:28px;margin:0;box-sizing:border-box}</style>
        <form action="/sent"><input id=a name=a style="top:20px"><input id=b style="top:60px">
        <select id=s style="top:100px"><option>one</option><option>two</option><option>three</option></select>
        <input id=f type=file multiple style="top:140px"><input id=d type=date style="top:180px"></form>
        <a href="/linked" style="top:220px">A link</a><p style="top:260px">alpha beta gamma delta</p>
        <button style="top:300px" onclick="navigator.clipboard.writeText('from the button')">Copy</button>
        <div style="height:3000px"></div>
        <script>window.seen=[];for(const t of ['keydown','keypress','input','paste','dblclick'])
          addEventListener(t,e=>seen.push(t+(e.clipboardData?':'+e.clipboardData.getData('text'):'')),true)</script>
        """;

    private static readonly byte[] Dot = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return; // The test is over.
            }
            try { await AnswerAsync(context); }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException or IOException)
            {
                // A page closed or reloaded before its answer arrived. The site goes on serving the others.
                Dropped++;
            }
        }
    }

    private async Task AnswerAsync(HttpListenerContext context)
    {
        var name = context.Request.Url!.AbsolutePath.Trim('/');
        _asked.AddOrUpdate(name, 1, (_, n) => n + 1);
        if (name == "slow") return;
        if (name == "drip")
        {
            // A download that says it is large, sends a little, and then nothing more.
            context.Response.ContentType = "application/octet-stream";
            context.Response.Headers["Content-Disposition"] = "attachment; filename=big.bin";
            context.Response.ContentLength64 = 8 << 20;
            await context.Response.OutputStream.WriteAsync(new byte[1 << 16]);
            await context.Response.OutputStream.FlushAsync();
            return;
        }
        if (name == "dot.png")
        {
            context.Response.ContentType = "image/png";
            await context.Response.OutputStream.WriteAsync(Dot);
            context.Response.Close();
            return;
        }
        if (name.StartsWith("file/", StringComparison.Ordinal))
        {
            // A download, under whatever name the address gives.
            context.Response.ContentType = "application/octet-stream";
            context.Response.Headers["Content-Disposition"] = $"attachment; filename*=UTF-8''{name[5..]}";
            await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("contents of " + Uri.UnescapeDataString(name[5..])));
            context.Response.Close();
            return;
        }
        var content = name switch { "paint" => Paint, "form" => Form, "unasked" => Unasked, "asks" => Asks, "opener" => Opener, "leaver" => Leaver, "picture" => "<img src=/dot.png width=200 height=100 style='position:absolute;left:0;top:0'>", "long" => "<p>word</p>" + string.Concat(Enumerable.Repeat("<p>some words</p>", 6000)) + "<p id=end>end</p>", _ => $"<p>{name}</p>" };
        var body = Encoding.UTF8.GetBytes($"<!doctype html><title>{name}</title>{content}");
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers["Cache-Control"] = "no-store";
        await context.Response.OutputStream.WriteAsync(body);
        context.Response.Close();
    }

    public void Dispose() => _listener.Abort();
}
