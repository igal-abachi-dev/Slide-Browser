using System.Text;

namespace Slide.Browser.Browser;

internal static class WellFormedText
{
    /// <summary>
    /// The text with any half of a surrogate pair replaced. Clipboards, pages and file names can hold
    /// such halves, and they cannot be put into JSON.
    /// </summary>
    public static string WellFormed(this string text) =>
        text.AsSpan().ContainsAnyInRange('\ud800', '\udfff') ? Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text)) : text;
}
