namespace Slide.Browser.Browser;

/// <summary>Names for files, from text that a web page chose.</summary>
public static class FileNames
{
    private const int Longest = 120;

    /// <summary>
    /// The text as a file name and nothing more: no folders, no characters a file system refuses, no
    /// trick that hides the real extension, and never a device name such as CON.
    /// </summary>
    public static string Safe(string text)
    {
        var kept = new string([.. text.WellFormed().Select(c =>
            char.IsControl(c) || "<>:\"/\\|?*".Contains(c) || IsDirectionMark(c) ? '_' : c)]);
        kept = kept.Trim().TrimEnd('.', ' ').TrimStart('.');
        if (kept.Length > Longest)
        {
            var extension = Path.GetExtension(kept) is { Length: <= 12 } end ? end : "";
            var cut = Longest - extension.Length;
            if (char.IsHighSurrogate(kept[cut - 1])) cut--;
            kept = kept[..cut].TrimEnd('.', ' ') + extension;
        }
        if (kept.Length == 0) return "file";
        var stem = kept.Split('.')[0].TrimEnd().ToUpperInvariant();
        var device = stem is "CON" or "PRN" or "AUX" or "NUL"
            || stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal))
               && !char.IsAsciiLetter(stem[3]);
        return device ? "_" + kept : kept;
    }

    /// <summary>Marks that reorder text, which can make "gpj.exe" read as "exe.jpg".</summary>
    private static bool IsDirectionMark(char c) => c is '\u200e' or '\u200f' or >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069';
}
