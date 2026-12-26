using System.Runtime.InteropServices;
using System.Security.Principal;
using Slide.Browser.Browser;
using Slide.Browser.Engine;
using Xunit;

namespace Slide.Browser.Tests.Engine;

/// <summary>What a page can reach, and how its address is fetched. These use real sites.</summary>
public class SecurityTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact(Timeout = 120_000)]
    public async Task The_processes_that_run_pages_cannot_touch_the_users_files()
    {
        var path = EngineHost.Find();
        Assert.SkipWhen(path is null || !OperatingSystem.IsWindows(), "Needs the engine, on Windows.");
        var secret = Path.Combine(Directory.CreateTempSubdirectory("slide-secret").FullName, "secret.txt");
        File.WriteAllText(secret, "SECRET-4417");
        await using var session = await BrowserSession.StartAsync(Cancel);
        var page = await session.OpenPageAsync();

        // The engine is started allowed to read local files; the page's process is not able to.
        await page.NavigateAsync(new Uri(secret).AbsoluteUri);
        await Task.Delay(1000, Cancel);
        var text = (await page.EvaluateAsync("document.body ? document.body.innerText : ''")).GetString();
        Assert.DoesNotContain("SECRET-4417", text);

        var tree = EngineTree.Of(session.ProcessId!.Value, path!);
        var pages = tree.Where(p => p.Id != session.ProcessId).ToList();
        Assert.NotEmpty(pages);
        foreach (var process in pages)
        {
            Assert.Equal((true, "S-1-16-4096"), Token(process.Handle));
            Assert.True(Forbidden(process.Handle, 2 /* dynamic code */), "may make executable code");
            Assert.True(Forbidden(process.Handle, 13 /* child processes */), "may start programs");
        }
        tree.ForEach(p => p.Dispose());
    }

    [Fact(Timeout = 180_000)]
    public async Task Plain_addresses_are_tried_over_https_and_never_silently_without()
    {
        Assert.SkipWhen(EngineHost.Find() is null, "Needs the engine.");
        await using var session = await BrowserSession.StartAsync(Cancel);
        var page = await session.OpenPageAsync();

        await page.NavigateAsync("http://example.com/?utm_source=mail&x=1");
        await Until(() => page is { IsLoading: false, Url: "https://example.com/?x=1" }, () => page.Url);
        Assert.Null(page.Insecure);
        Assert.True((await page.EvaluateAsync("navigator.globalPrivacyControl")).GetBoolean());

        // A link from a page is treated the same way as a typed address.
        await page.EvaluateAsync("location.href = 'http://example.org/?fbclid=z'");
        await Until(() => page is { IsLoading: false, Url: "https://example.org/" }, () => page.Url);

        // This host only serves plain HTTP: its HTTPS side sends the visitor back.
        await page.NavigateAsync("http://http.badssl.com/");
        await Until(() => page.Insecure is not null, () => $"{page.Url} {page.Error}");
        Assert.Equal("http://http.badssl.com/", page.Insecure);
        await page.ContinuePlainAsync();
        await Until(() => page is { IsLoading: false, Url: "http://http.badssl.com/", Insecure: null }, () => page.Url);
    }

    [Fact(Timeout = 120_000)]
    public async Task A_secure_page_fetches_nothing_in_the_clear()
    {
        Assert.SkipWhen(EngineHost.Find() is null, "Needs the engine.");
        await using var session = await BrowserSession.StartAsync(Cancel);
        var page = await session.OpenPageAsync();
        await page.NavigateAsync("https://example.com/");
        await Until(() => page is { IsLoading: false, HasContent: true }, () => page.Url);
        // This host only serves plain HTTP, so a request that is sent securely cannot succeed.
        var came = await page.EvaluateAsync("""
            Promise.all(["http://http.badssl.com/", "https://example.org/"].map(url =>
              fetch(url, { mode: 'no-cors', cache: 'no-store' }).then(() => 'fetched', () => 'refused'))).then(all => all.join(' '))
            """);
        Assert.Equal("refused fetched", came.GetString());
    }

    [Theory(Timeout = 180_000)]
    [InlineData(true, "{}")]
    [InlineData(false, "{\"slide\":\"1\"}")]
    public async Task Another_sites_cookies_stay_out_unless_allowed(bool block, string kept)
    {
        Assert.SkipWhen(EngineHost.Find() is null, "Needs the engine.");
        await using var session = await BrowserSession.StartAsync(Cancel, block);
        var page = await session.OpenPageAsync();
        await page.NavigateAsync("https://example.com/");
        await Until(() => page is { IsLoading: false, HasContent: true }, () => page.Url);
        var seen = await page.EvaluateAsync("""
            fetch('https://httpbin.org/response-headers?Set-Cookie=slide%3D1%3B%20SameSite%3DNone%3B%20Secure%3B%20Path%3D%2F', { credentials: 'include' })
              .then(() => fetch('https://httpbin.org/cookies', { credentials: 'include' }))
              .then(r => r.json()).then(j => JSON.stringify(j.cookies))
            """);
        Assert.Equal(kept, seen.GetString());
    }

    private static async Task Until(Func<bool> done, Func<string> instead)
    {
        for (var i = 0; i < 1200 && !done(); i++) await Task.Delay(50, Cancel);
        Assert.True(done(), instead());
    }

    [DllImport("kernel32")]
    private static extern bool GetProcessMitigationPolicy(nint process, int policy, out uint flags, nint size);

    /// <summary>The first flag of these policies is the one that forbids.</summary>
    private static bool Forbidden(nint process, int policy) =>
        GetProcessMitigationPolicy(process, policy, out var flags, sizeof(uint)) && (flags & 1) != 0;

    [DllImport("advapi32")]
    private static extern bool OpenProcessToken(nint process, uint access, out nint token);

    [DllImport("advapi32")]
    private static extern bool IsTokenRestricted(nint token);

    [DllImport("advapi32")]
    private static extern bool GetTokenInformation(nint token, int kind, nint into, int size, out int used);

    [DllImport("kernel32")]
    private static extern bool CloseHandle(nint handle);

    private static (bool Restricted, string Integrity) Token(nint process)
    {
        Assert.True(OpenProcessToken(process, 8 /* TOKEN_QUERY */, out var token));
        var buffer = Marshal.AllocHGlobal(256);
        try
        {
            Assert.True(GetTokenInformation(token, 25 /* TokenIntegrityLevel */, buffer, 256, out _));
#pragma warning disable CA1416 // Skipped above anywhere but Windows.
            return (IsTokenRestricted(token), new SecurityIdentifier(Marshal.ReadIntPtr(buffer)).Value);
#pragma warning restore CA1416
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
            CloseHandle(token);
        }
    }
}
