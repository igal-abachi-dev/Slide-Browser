using System.Text.Json;

namespace Slide.Browser.Browser;

/// <summary>Whether loading the page again would lose something.</summary>
public sealed partial class PageSession
{
    private const long SubmitTakes = 10_000;

    private long? _edited;
    private bool _sentByForm;

    /// <summary>Text or files were given to it, or it is the answer to something that was.</summary>
    internal bool HoldsWork => _edited is not null || _sentByForm;

    /// <summary>It objected to being left.</summary>
    internal bool AsksBeforeLeaving { get; set; }

    private void Edited() => _edited = Environment.TickCount64;

    private void NewDocument()
    {
        // A page arriving straight after typing is what a form sent: asking again may not give the same.
        _sentByForm = _edited is { } at && Environment.TickCount64 - at < SubmitTakes;
        _edited = null;
        AsksBeforeLeaving = false;
    }

    /// <summary>Some field differs from what the page gave it, however it came to.</summary>
    public async Task<bool> HasChangedFieldsAsync() =>
        (await EvaluateAsync(Scripts.AnyFieldChanged, ownWorld: true).ConfigureAwait(false)).ValueKind != JsonValueKind.False;
}
