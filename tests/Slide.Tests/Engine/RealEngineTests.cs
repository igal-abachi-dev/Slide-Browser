using Slide.Browser.Engine;
using Xunit;

namespace Slide.Browser.Tests.Engine;

/// <summary>Against the built engine. Skipped until <c>scripts/build-engine.ps1</c> has run.</summary>
public class RealEngineTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Starts_runs_a_page_and_leaves_nothing_behind()
    {
        var path = EngineHost.Find();
        Assert.SkipWhen(path is null, "No engine: run scripts/build-engine.ps1.");
        int started;

        using (var engine = await EngineHost.StartAsync(path, Cancel))
        {
            started = engine.ProcessId;
            await using var cdp = await CdpConnection.ConnectAsync(engine.Address, engine.Token, Cancel);
            cdp.Start();
            var target = await cdp.SendAsync("Target.createTarget", p => p.WriteString("url", "about:blank"));
            var attached = await cdp.SendAsync("Target.attachToTarget", p =>
            {
                p.WriteString("targetId", target.GetProperty("targetId").GetString());
                p.WriteBoolean("flatten", true);
            });
            var session = attached.GetProperty("sessionId").GetString();
            var answer = await Evaluate(cdp, session, "6 * 7");
            Assert.Equal(42, answer.GetInt32());

            // The page is told this PC's language and time zone, summer time included.
            var region = SystemRegion.Current;
            var version = await cdp.SendAsync("Browser.getVersion");
            await region.ApplyAsync(cdp, session!, version.GetProperty("userAgent").GetString()!);
            Assert.Equal(region.Language, (await Evaluate(cdp, session, "navigator.language")).GetString());
            foreach (var month in (int[])[1, 7])
            {
                var here = TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, month, 15, 12, 0, 0, DateTimeKind.Utc));
                var there = await Evaluate(cdp, session, $"new Date(Date.UTC(2026, {month - 1}, 15, 12)).getTimezoneOffset()");
                Assert.Equal(-here.TotalMinutes, there.GetInt32());
            }
        }

        await Task.Delay(500, Cancel);
        // Only what this test started: the user may have Slide open.
        Assert.Empty(EngineTree.Of(started, path));
    }

    private static async Task<System.Text.Json.JsonElement> Evaluate(CdpConnection cdp, string? session, string expression)
    {
        var answer = await cdp.SendAsync("Runtime.evaluate", p => p.WriteString("expression", expression), session);
        return answer.GetProperty("result").GetProperty("value");
    }
}
