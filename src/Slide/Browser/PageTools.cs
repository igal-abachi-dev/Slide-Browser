using System.Text.Json;

namespace Slide.Browser.Browser;

/// <summary>Find in page, the page's source and the page as a PDF.</summary>
public sealed partial class PageSession
{
    /// <summary>
    /// Selects the next (1) or previous (-1) place <paramref name="text"/> appears, or the first again
    /// for new text (0). Returns which one, counted from 1, and how many there are.
    /// </summary>
    public async Task<(int Which, int Count)> FindAsync(string text, int step)
    {
        var found = await EvaluateAsync(Scripts.FindText(text, step), ownWorld: true).ConfigureAwait(false);
        return found.ValueKind == JsonValueKind.Array ? (found[0].GetInt32(), found[1].GetInt32()) : (0, 0);
    }

    public Task EndFindAsync() => EvaluateAsync(Scripts.EndFind, ownWorld: true);

    /// <summary>Saves what the address holds, as a link marked for download would.</summary>
    public Task DownloadAsync(string url) => EvaluateAsync(Scripts.Download(url), ownWorld: true);

    /// <summary>The document as it is now, after its scripts have run.</summary>
    public async Task<string> SourceAsync()
    {
        var source = await EvaluateAsync(Scripts.Source, ownWorld: true).ConfigureAwait(false);
        return source.ValueKind == JsonValueKind.String ? source.GetString()! : "";
    }

    /// <summary>Ends the page's process, as a fault in it would. For tests.</summary>
    internal Task CrashAsync() => _cdp.SendAsync("Page.crash", session: Session);

    public async Task<byte[]> PdfAsync() =>
        (await _cdp.SendAsync("Page.printToPDF", p => p.WriteBoolean("printBackground", true), Session, TimeSpan.FromMinutes(2))
            .ConfigureAwait(false)).GetProperty("data").GetBytesFromBase64();
}
