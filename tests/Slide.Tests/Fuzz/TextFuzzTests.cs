using System.Text;
using System.Text.Json;
using SkiaSharp;
using Slide.Browser.Browser;
using Slide.Browser.View;
using Xunit;

namespace Slide.Browser.Tests.Fuzz;

/// <summary>Whatever is typed, pasted or read from a page must not crash, smuggle or mislead.</summary>
public class TextFuzzTests
{
    private const int Rounds = 100_000;

    [Fact]
    public void The_address_bar_opens_only_web_addresses_and_searches()
    {
        foreach (var typed in Nasty.Strings(Rounds).Concat(Nasty.Strings(Rounds, 2).Select(s => "javascript:" + s))
            .Concat(Nasty.Strings(Rounds, 3).Select(s => " \tFILE:" + s)))
        {
            var url = Record(() => UrlInput.ToUrl(typed), typed);
            if (url is null) continue;
            Assert.True(new[] { "http:", "https:", "about:", "data:" }.Any(s => url.StartsWith(s, StringComparison.OrdinalIgnoreCase)),
                $"{Nasty.Shown(typed)} became {Nasty.Shown(url)}");
        }
    }

    [Fact]
    public void A_very_long_address_is_handled_at_once()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var typed in new[] { new string('a', 2_000_000), "a." + new string('.', 2_000_000), new string(' ', 1_000_000) + "x",
            string.Concat(Enumerable.Repeat("a-", 500_000)) + ".com", new string(':', 1_000_000) })
        {
            _ = UrlInput.ToUrl(typed);
            _ = UrlParts.Split("https://" + typed);
        }
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(3), $"took {clock.Elapsed.TotalSeconds:F1} s");
    }

    [Fact]
    public void The_host_shown_is_the_host_visited()
    {
        static bool Plain(string s) => s.Length > 0 && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-');
        foreach (var tail in Nasty.Strings(Rounds * 2, 4, 8))
        {
            var url = "https://" + tail;
            var (before, host, after) = Record(() => UrlParts.Split(url), url);
            Assert.StartsWith(before, url);
            Assert.EndsWith(after, url);
            if (!Uri.TryCreate(url, UriKind.Absolute, out var real) || !Plain(real.Host)) continue;
            if (real.HostNameType == UriHostNameType.IPv4) continue; // "9" is shorthand for 0.0.0.9.
            var shown = host.Split(':')[0];
            if (Plain(shown) && !shown.Contains("…"))
                Assert.True(real.Host.Equals(shown.TrimEnd('.'), StringComparison.OrdinalIgnoreCase)
                    || real.Host.Equals(shown, StringComparison.OrdinalIgnoreCase),
                    $"{Nasty.Shown(url)} shows {shown} but visits {real.Host}");
        }
        Assert.Equal("good.com", UrlParts.Split("https://good.com\\@evil.com/").Host);
        Assert.Equal("evil.com", UrlParts.Split("https://good.com@evil.com/").Host);
    }

    [Fact]
    public void Search_suggestions_from_the_network_are_read_or_ignored_and_addresses_stay_home()
    {
        foreach (var text in Nasty.Strings(Rounds, 11))
        {
            foreach (var reply in new[] { text, "[\"q\",[" + text + "]]", "[\"q\"," + Scripts.Literal(text) + "]", "[\"q\",[" + Scripts.Literal(text) + ",1,null]]" })
                Assert.All(Record(() => SearchSuggest.Parse(reply), reply), t => Assert.True(t.Length <= 100 && !t.Any(char.IsControl)));
            var asked = Record(() => SearchSuggest.Endpoint(UrlInput.SearchPrefix, text), text);
            if (asked is null) continue;
            Assert.Equal("duckduckgo.com", asked.Host);
            Assert.False(text.Contains('@') || text.Contains("://", StringComparison.Ordinal), Nasty.Shown(text));
        }
    }

    [Fact]
    public void A_file_name_made_from_a_page_title_stays_one_harmless_file()
    {
        var folder = Path.GetFullPath(Path.GetTempPath());
        foreach (var text in Nasty.Strings(Rounds, 12, 30).Concat(["CON", "con.txt", "LPT1 .pdf", "..", " . ", new string('a', 500) + ".exe",
            string.Concat(Enumerable.Repeat("\ud83d\ude00", 100))]))
        {
            var name = Record(() => FileNames.Safe(text), text);
            Assert.InRange(name.Length, 1, 121);
            var full = Record(() => Path.GetFullPath(Path.Combine(folder, name)), text);
            Assert.True(Path.GetDirectoryName(full) == Path.TrimEndingDirectorySeparator(folder), $"{Nasty.Shown(text)} left the folder as {Nasty.Shown(name)}");
            Assert.True(name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !name.Contains('\u202e'), Nasty.Shown(name));
            Assert.False(name.Split('.')[0].TrimEnd().ToUpperInvariant() is "CON" or "NUL" or "AUX" or "PRN" or "COM1" or "LPT1", Nasty.Shown(name));
        }
    }

    [Fact]
    public void Text_put_into_a_script_stays_a_string()
    {
        foreach (var text in Nasty.Strings(Rounds, 5, 20))
        {
            var literal = Record(() => Scripts.Literal(text), text);
            Assert.DoesNotContain('\n', literal);
            Assert.DoesNotContain('\u2028', literal);
            // Broken halves of a pair become the replacement character; all else is exact.
            Assert.Equal(Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text)), JsonSerializer.Deserialize<string>(literal));
        }
    }

    [Fact]
    public void A_damaged_settings_file_means_the_defaults()
    {
        var random = new Random(6);
        var file = Path.GetTempFileName();
        try
        {
            var good = """{"theme":"Dark","searchPrefix":"https://example.com/?q=","downloadFolder":"D:\\x"}"""u8.ToArray();
            for (var i = 0; i < 3000; i++)
            {
                var bytes = good.ToArray();
                for (var n = random.Next(1, 6); n > 0; n--) bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
                File.WriteAllBytes(file, i % 7 == 0 ? bytes[..random.Next(bytes.Length)] : bytes);
                var settings = Settings.Load(file);
                Assert.True(Enum.IsDefined(settings.Theme));
                Assert.StartsWith("http", settings.SearchPrefix);
                Assert.NotNull(settings.DownloadFolder);
            }
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void A_damaged_or_enormous_picture_is_refused_not_fatal()
    {
        using var source = new SKBitmap(64, 48);
        source.Erase(SKColors.Teal);
        var good = source.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        var random = new Random(7);
        SKBitmap? bitmap = null;
        for (var i = 0; i < 5000; i++)
        {
            var bytes = good.ToArray();
            for (var n = random.Next(1, 5); n > 0; n--) bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
            _ = FramePump.Decode(i % 5 == 0 ? bytes.AsSpan(0, random.Next(bytes.Length)) : bytes, ref bitmap);
        }
        // A header that claims 100 000 by 100 000 pixels, with a matching checksum.
        var huge = good.ToArray();
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(huge.AsSpan(16), 100_000);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(huge.AsSpan(20), 100_000);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(huge.AsSpan(29), Crc(huge.AsSpan(12, 17)));
        Assert.False(FramePump.Decode(huge, ref bitmap));
        Assert.True(FramePump.Decode(good, ref bitmap));
        bitmap!.Dispose();

        static uint Crc(ReadOnlySpan<byte> data)
        {
            var crc = uint.MaxValue;
            foreach (var b in data)
            {
                crc ^= b;
                for (var k = 0; k < 8; k++) crc = (crc >> 1) ^ (0xEDB88320u & (0u - (crc & 1)));
            }
            return ~crc;
        }
    }

    private static T Record<T>(Func<T> act, string input)
    {
        try { return act(); }
        catch (Exception e) { throw new Xunit.Sdk.XunitException($"{e.GetType().Name} for \"{Nasty.Shown(input)}\": {e.Message}"); }
    }
}
