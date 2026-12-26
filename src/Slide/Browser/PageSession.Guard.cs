using System.Collections.Concurrent;
using System.Text.Json;
using Slide.Browser.Engine;

namespace Slide.Browser.Browser;

/// <summary>
/// HTTPS first, no tracking parameters, and "do not sell or share". Only documents whose address
/// calls for it wait on us; everything else the engine fetches as it would.
/// </summary>
public sealed partial class PageSession
{
    private const int UpgradesPerNavigation = 4;

    /// <summary>The plain address being tried over HTTPS, and whether anything has answered.</summary>
    private string? _upgraded;
    private bool _answered;
    private int _upgrades;

    /// <summary>Hosts the user agreed to open without HTTPS, for as long as the engine runs.</summary>
    internal ConcurrentDictionary<string, bool> PlainHosts { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    internal Uploads? Uploads { get; set; }

    /// <summary>A plain address that could not be reached over HTTPS, waiting for the user's word.</summary>
    public string? Insecure { get; private set; }

    private static async Task GuardAsync(CdpConnection cdp, string session)
    {
        await cdp.SendAsync("Fetch.enable", p =>
        {
            p.WriteStartArray("patterns");
            foreach (var pattern in NavigationRules.Patterns) Pattern(p, pattern, "Request");
            // Whether an upgraded address answered: a failed connection never gets this far.
            Pattern(p, "https://*", "Response");
            p.WriteEndArray();
        }, session).ConfigureAwait(false);
        await cdp.SendAsync("Network.setExtraHTTPHeaders", p =>
        {
            p.WriteStartObject("headers");
            p.WriteString("Sec-GPC", "1");
            p.WriteEndObject();
        }, session).ConfigureAwait(false);
        await cdp.SendAsync("Page.addScriptToEvaluateOnNewDocument", p => p.WriteString("source",
            "Object.defineProperty(Navigator.prototype,'globalPrivacyControl',{get:()=>true,configurable:true,enumerable:true})"),
            session).ConfigureAwait(false);
    }

    private static void Pattern(Utf8JsonWriter p, string url, string stage)
    {
        p.WriteStartObject();
        p.WriteString("urlPattern", url);
        p.WriteString("resourceType", "Document");
        p.WriteString("requestStage", stage);
        p.WriteEndObject();
    }

    private void Paused(JsonElement e)
    {
        var id = e.GetProperty("requestId").GetString()!;
        var main = e.TryGetProperty("frameId", out var frame) && frame.GetString() == _frame;
        if (e.TryGetProperty("responseStatusCode", out _) || e.TryGetProperty("responseErrorReason", out _))
        {
            if (main) _answered = true;
            _ = Answer("Fetch.continueResponse", id);
            return;
        }
        var request = e.GetProperty("request");
        var url = request.GetProperty("url").GetString()!;
        var next = request.GetProperty("method").GetString() == "GET" ? NavigationRules.Cleaned(url) : url;
        if (NavigationRules.Secured(next) is { } secure && !PlainHosts.ContainsKey(new Uri(next).IdnHost))
        {
            if (main)
            {
                // A server that sends HTTPS back to plain HTTP would go round for ever.
                if (++_upgrades > UpgradesPerNavigation)
                {
                    GiveUp(next);
                    _ = _cdp.SendAsync("Fetch.failRequest", p =>
                    {
                        p.WriteString("requestId", id);
                        p.WriteString("errorReason", "Failed");
                    }, Session);
                    return;
                }
                (_upgraded, _answered) = (next, false);
            }
            next = secure;
        }
        if (next == url) _ = Answer("Fetch.continueRequest", id);
        else _ = RedirectAsync(id, next);
    }

    private async Task Answer(string method, string id)
    {
        try { await _cdp.SendAsync(method, p => p.WriteString("requestId", id), Session).ConfigureAwait(false); }
        catch (CdpException) { } // The page has moved on, or is gone.
    }

    private async Task RedirectAsync(string id, string to)
    {
        try
        {
            await _cdp.SendAsync("Fetch.fulfillRequest", p =>
            {
                p.WriteString("requestId", id);
                p.WriteNumber("responseCode", 307); // Keeps the method and what was posted.
                p.WriteStartArray("responseHeaders");
                p.WriteStartObject();
                p.WriteString("name", "Location");
                p.WriteString("value", to);
                p.WriteEndObject();
                p.WriteEndArray();
            }, Session).ConfigureAwait(false);
        }
        catch (CdpException) { }
    }

    /// <summary>The main frame stopped loading with an upgrade that nothing answered.</summary>
    private void Stopped()
    {
        if (_upgraded is { } plain && !_answered) GiveUp(plain);
        (_upgraded, _upgrades) = (null, 0);
    }

    private void GiveUp(string plain)
    {
        (_upgraded, Insecure) = (null, plain);
        Changed?.Invoke();
    }

    /// <summary>A navigation of ours is starting, or the user stopped one: nothing is pending.</summary>
    private void Forget() => (_upgraded, _upgrades, Insecure) = (null, 0, null);

    /// <summary>The user would rather not: show again the page that is there.</summary>
    public Task StayAsync()
    {
        Forget();
        Error = null;
        return SyncAsync();
    }

    /// <summary>The user's word: open it without HTTPS.</summary>
    public Task ContinuePlainAsync()
    {
        if (Insecure is not { } plain) return Task.CompletedTask;
        PlainHosts[new Uri(plain).IdnHost] = true;
        return NavigateAsync(plain);
    }
}
