using System.Text.Json;
using Slide.Browser.Engine;

namespace Slide.Browser.Browser;

/// <summary>A select or date-like field, and where it is in page pixels.</summary>
public sealed record Picker(string Kind, string Value, int Index, double Left, double Bottom, double Width,
    IReadOnlyList<(string Label, bool Disabled)> Options);

public sealed partial class PageSession
{
    private int? _world;

    /// <summary>The value of <paramref name="expression"/>, awaited if it is a promise.</summary>
    public async Task<JsonElement> EvaluateAsync(string expression, bool ownWorld = false)
    {
        try { return await Run(ownWorld ? await World().ConfigureAwait(false) : null).ConfigureAwait(false); }
        catch (CdpException) when (ownWorld && _world is not null)
        {
            // The document changed under the old world. Once more in a new one.
            _world = null;
            return await Run(await World().ConfigureAwait(false)).ConfigureAwait(false);
        }

        async Task<JsonElement> Run(int? context)
        {
            var result = await _cdp.SendAsync("Runtime.evaluate", p =>
            {
                p.WriteString("expression", expression);
                p.WriteBoolean("returnByValue", true);
                p.WriteBoolean("awaitPromise", true);
                p.WriteBoolean("userGesture", true);
                if (context is { } id) p.WriteNumber("contextId", id);
            }, Session, InputTimeout).ConfigureAwait(false);
            if (result.TryGetProperty("exceptionDetails", out _)) throw new CdpException("The page's script failed.");
            return result.GetProperty("result").TryGetProperty("value", out var value) ? value : default;
        }
    }

    private async Task<int> World()
    {
        if (_world is { } known) return known;
        var made = await _cdp.SendAsync("Page.createIsolatedWorld", p =>
        {
            p.WriteString("frameId", _frame);
            p.WriteString("worldName", "slide");
        }, Session).ConfigureAwait(false);
        return (_world = made.GetProperty("executionContextId").GetInt32()).Value;
    }

    /// <summary>The cursor the page wants at a point, and the link there, if any.</summary>
    public async Task<(string Cursor, string Link)> HoverAsync(double x, double y)
    {
        var found = await EvaluateAsync(Scripts.Hover(x, y), ownWorld: true).ConfigureAwait(false);
        return found.ValueKind == JsonValueKind.Array ? (found[0].GetString() ?? "", found[1].GetString() ?? "") : ("", "");
    }

    public async Task<Picker?> PickerAsync(string script)
    {
        var found = await EvaluateAsync(script, ownWorld: true).ConfigureAwait(false);
        if (found.ValueKind != JsonValueKind.Object) return null;
        var options = found.GetProperty("options").EnumerateArray()
            .Select(o => (o[0].GetString() ?? "", o[1].ValueKind == JsonValueKind.True)).ToList();
        return new Picker(found.GetProperty("kind").GetString()!, found.GetProperty("value").GetString() ?? "",
            found.GetProperty("index").GetInt32(), found.GetProperty("left").GetDouble(),
            found.GetProperty("bottom").GetDouble(), found.GetProperty("width").GetDouble(), options);
    }

    /// <summary>What the page last copied, or "".</summary>
    public async Task<string> TakeClipboardAsync()
    {
        var text = await EvaluateAsync(Scripts.TakeClipboard).ConfigureAwait(false);
        return text.ValueKind == JsonValueKind.String ? text.GetString()! : "";
    }
}
