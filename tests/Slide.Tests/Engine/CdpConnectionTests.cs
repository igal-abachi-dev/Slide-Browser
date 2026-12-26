using Slide.Browser.Engine;
using Xunit;

namespace Slide.Browser.Tests.Engine;

public class CdpConnectionTests
{
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(10);
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<CdpConnection> Connect(FakeEngine engine, string? token = null)
    {
        var connection = await CdpConnection.ConnectAsync(engine.Address, token, Cancel);
        connection.Start();
        return connection;
    }

    [Fact]
    public async Task Sends_the_token_and_matches_answers_by_id()
    {
        using var engine = new FakeEngine();
        await using var cdp = await Connect(engine, "secret");

        var first = cdp.SendAsync("A.first");
        var second = cdp.SendAsync("A.second", p => p.WriteNumber("n", 2), session: "S1");
        var one = await engine.ReceiveAsync();
        var two = await engine.ReceiveAsync();
        await engine.SendAsync($$$"""{"id":{{{two.GetProperty("id").GetInt32()}}},"result":{"v":"second"}}""");
        await engine.SendAsync($$$"""{"id":{{{one.GetProperty("id").GetInt32()}}},"result":{"v":"first"}}""");

        Assert.Equal("first", (await first).GetProperty("v").GetString());
        Assert.Equal("second", (await second).GetProperty("v").GetString());
        Assert.Equal(2, two.GetProperty("params").GetProperty("n").GetInt32());
        Assert.Equal("S1", two.GetProperty("sessionId").GetString());
        Assert.Contains("Authorization: Bearer secret", engine.Request);
    }

    [Fact]
    public async Task An_error_answer_fails_that_command()
    {
        using var engine = new FakeEngine();
        await using var cdp = await Connect(engine);

        var call = cdp.SendAsync("A.bad");
        var id = (await engine.ReceiveAsync()).GetProperty("id").GetInt32();
        await engine.SendAsync($$$"""{"id":{{{id}}},"error":{"code":-32000,"message":"no such thing"}}""");

        Assert.Equal("no such thing", (await Assert.ThrowsAsync<CdpException>(() => call)).Message);
    }

    [Fact]
    public async Task A_command_with_no_answer_times_out()
    {
        using var engine = new FakeEngine();
        await using var cdp = await Connect(engine);

        var call = cdp.SendAsync("A.silent", timeout: TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAsync<CdpException>(() => call);
    }

    [Fact]
    public async Task Closing_fails_what_is_still_waiting()
    {
        using var engine = new FakeEngine();
        await using var cdp = await Connect(engine);
        var closed = new TaskCompletionSource();
        cdp.Closed += closed.SetResult;

        var call = cdp.SendAsync("A.waiting");
        await engine.ReceiveAsync();
        await engine.CloseAsync();

        await Assert.ThrowsAsync<CdpException>(() => call);
        await closed.Task.WaitAsync(Soon, Cancel);
        await Assert.ThrowsAsync<CdpException>(() => cdp.SendAsync("A.late"));
    }

    [Fact]
    public async Task Events_carry_their_session_even_when_split_into_pieces()
    {
        using var engine = new FakeEngine();
        await using var cdp = await Connect(engine);
        var seen = new TaskCompletionSource<CdpEvent>();
        cdp.Event += seen.SetResult;
        var title = new string('x', 200_000);

        await engine.SendAsync($$"""{"method":"Page.titled","params":{"title":"{{title}}"},"sessionId":"S2"}""", pieces: 7);
        var e = await seen.Task.WaitAsync(Soon, Cancel);

        Assert.Equal("Page.titled", e.Method);
        Assert.Equal("S2", e.Session);
        Assert.Equal(title, e.Params.GetProperty("title").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_screencast_picture_arrives_decoded(bool escaped)
    {
        using var engine = new FakeEngine();
        await using var cdp = await Connect(engine);
        var seen = new TaskCompletionSource<ScreencastFrame>();
        cdp.Frame += seen.SetResult;
        byte[] picture = [0x89, 0x50, 0x4E, 0x47, 0xFF, 0xFF, 0xFF, 1, 2];
        var data = Convert.ToBase64String(picture);
        if (escaped) data = data.Replace("/", "\\/");

        await engine.SendAsync($$"""
            {"method":"Page.screencastFrame","params":{"data":"{{data}}","metadata":{"deviceWidth":10},"sessionId":7},"sessionId":"S3"}
            """);
        using var frame = await seen.Task.WaitAsync(Soon, Cancel);

        Assert.Equal(picture, frame.Image.ToArray());
        Assert.Equal(7, frame.Ack);
        Assert.Equal("S3", frame.Session);
    }
}
