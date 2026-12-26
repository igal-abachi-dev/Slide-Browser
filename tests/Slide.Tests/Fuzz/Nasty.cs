namespace Slide.Browser.Tests.Fuzz;

/// <summary>Random text made of the pieces that break parsers. Seeded, so a failure comes back.</summary>
internal static class Nasty
{
    private static readonly string[] Pieces =
    [
        "a", "Z", "9", " ", "\t", "\r\n", "\0", "\u0001", ":", "/", "\\", "//", "?", "#", "@", "%", "%00", "%2e", "..", ".",
        "-", "_", "[", "]", "\"", "'", "`", "<", ">", "{", "}", "|", "&", "=", ";", "$", "javascript", "JaVaScRiPt", "file",
        "data", "http", "https", "about", "view-source", "localhost", "127.0.0.1", "[::1]", ":80", ":99999", "example.com",
        "good.com", "evil.com", "\u202e", "\u200b", "\ufeff", "\u2028", "\u2029", "\ud83d\ude00", "\ud800", "\udfff", "é",
        "שלום", "中文", "ａ", "。", "</script>", "\\u0022", "${x}", "'); alert(1);//", "xn--",
    ];

    public static IEnumerable<string> Strings(int count, int seed = 1, int pieces = 12)
    {
        var random = new Random(seed);
        for (var i = 0; i < count; i++)
            yield return string.Concat(Enumerable.Range(0, random.Next(pieces)).Select(_ => Pieces[random.Next(Pieces.Length)]));
    }

    /// <summary>For a failure message: every odd character spelled out.</summary>
    public static string Shown(string text) =>
        string.Concat(text.Select(c => c is >= ' ' and < '\u007f' ? c.ToString() : $"\\u{(int)c:x4}"));
}
