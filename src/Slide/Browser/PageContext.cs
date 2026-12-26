using System.Text.Json;

namespace Slide.Browser.Browser;

/// <summary>What is under a right click: a link, a picture, selected text, a field to type in.</summary>
public sealed record PageContext(string Link, string Image, string Selection, bool Editable);

public sealed partial class PageSession
{
    /// <summary>The middle, near enough, of whatever has the page's focus.</summary>
    public async Task<(double X, double Y)> FocusPointAsync()
    {
        var at = await EvaluateAsync(Scripts.FocusedAt, ownWorld: true).ConfigureAwait(false);
        return at.ValueKind == JsonValueKind.Array ? (at[0].GetDouble(), at[1].GetDouble()) : (1, 1);
    }

    public async Task<PageContext> ContextAsync(double x, double y)
    {
        var found = await EvaluateAsync(Scripts.ContextAt(x, y), ownWorld: true).ConfigureAwait(false);
        if (found.ValueKind != JsonValueKind.Array) return new PageContext("", "", "", false);
        return new PageContext(found[0].GetString() ?? "", found[1].GetString() ?? "", found[2].GetString() ?? "",
            found[3].ValueKind == JsonValueKind.True);
    }
}
