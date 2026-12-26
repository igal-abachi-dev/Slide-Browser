using System.Text.Json;

namespace Slide.Browser.Browser;

/// <summary>What the user has typed into a page, so that it can be put back if the page is lost.</summary>
public sealed partial class PageSession
{
    /// <summary>Keys or text were sent since the fields were last read.</summary>
    internal bool TypedSince { get; set; }

    /// <summary>The changed fields, as text to hand back to <see cref="RestoreTypedAsync"/>; null when there are none.</summary>
    public async Task<string?> TypedAsync()
    {
        var read = await EvaluateAsync(Scripts.TypedFields, ownWorld: true).ConfigureAwait(false);
        return read.ValueKind == JsonValueKind.String && read.GetString() is { } fields && fields != "[]" ? fields : null;
    }

    /// <summary>How many fields were put back.</summary>
    public async Task<int> RestoreTypedAsync(string fields)
    {
        var put = await EvaluateAsync(Scripts.PutBack(fields), ownWorld: true).ConfigureAwait(false);
        return put.ValueKind == JsonValueKind.Number ? put.GetInt32() : 0;
    }
}
