using System.Globalization;

namespace Slide.Bench;

/// <summary>What to measure. The size is the page's, in device-independent pixels.</summary>
internal sealed record Options(int Width, int Height, int Seconds, string? Url, int Clicks = 0)
{
    public static Options? Parse(string[] args)
    {
        var options = new Options(1280, 800, 10, null);
        for (var i = 0; i + 1 < args.Length; i += 2)
        {
            var value = args[i + 1];
            switch (args[i])
            {
                case "--size" when value.Split('x') is [var w, var h] && Number(w) is > 0 and var width && Number(h) is > 0 and var height:
                    options = options with { Width = width, Height = height };
                    break;
                case "--seconds" when Number(value) is > 0 and var seconds:
                    options = options with { Seconds = seconds };
                    break;
                // Instead of scrolling: how long from a click to the changed picture.
                case "--clicks" when Number(value) is > 0 and var clicks:
                    options = options with { Clicks = clicks };
                    break;
                case "--url":
                    options = options with { Url = value };
                    break;
                default:
                    return null;
            }
        }
        return args.Length % 2 == 0 ? options : null;
    }

    private static int Number(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
}
