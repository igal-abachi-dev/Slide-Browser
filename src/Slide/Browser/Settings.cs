using System.Text.Json;
using System.Text.Json.Serialization;

namespace Slide.Browser.Browser;

public enum ThemeChoice { System, Light, Dark }

/// <summary>The one settings file. A missing or damaged file means the defaults, never a failed start.</summary>
public sealed record Settings
{
    public ThemeChoice Theme { get; set; }
    public string SearchPrefix { get; set; } = UrlInput.SearchPrefix;
    /// <summary>Empty means the user's Downloads folder.</summary>
    public string DownloadFolder { get; set; } = "";
    /// <summary>Keep visited pages and open tabs on this PC.</summary>
    public bool Remember { get; set; } = true;
    /// <summary>Send search words to the search engine as they are typed, for its suggestions.</summary>
    public bool SearchSuggestions { get; set; } = true;
    /// <summary>Give back the memory of tabs left unused.</summary>
    public bool SuspendTabs { get; set; } = true;
    /// <summary>Keep the cookies, encrypted, so that sites stay logged in.</summary>
    public bool KeepLoggedIn { get; set; }
    /// <summary>Do not fetch from known advertising and tracking servers.</summary>
    public bool BlockAds { get; set; } = true;
    /// <summary>Sites where the user has turned that off.</summary>
    public string[] AdsAllowedOn { get; set; } = [];
    /// <summary>Do not let a site's cookies be read or set while another site is being visited.</summary>
    public bool BlockThirdPartyCookies { get; set; } = true;
    /// <summary>The first-run words have been seen.</summary>
    public bool Welcomed { get; set; }

    public static Settings Load(string path)
    {
        try
        {
            var read = JsonSerializer.Deserialize(File.ReadAllBytes(path), SettingsJson.Default.Settings) ?? new Settings();
            return read.Valid();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new Settings();
        }
    }

    /// <summary>Writes beside the file and then swaps, so a crash cannot leave half of it.</summary>
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var next = path + ".new";
        using (var file = new FileStream(next, FileMode.Create))
        {
            file.Write(JsonSerializer.SerializeToUtf8Bytes(this, SettingsJson.Default.Settings));
            file.Flush(flushToDisk: true);
        }
        File.Move(next, path, overwrite: true);
    }

    private Settings Valid() => this with
    {
        Theme = Enum.IsDefined(Theme) ? Theme : ThemeChoice.System,
        // What was typed is appended to this, so it must be a web address.
        SearchPrefix = Uri.TryCreate(SearchPrefix, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http"
            ? SearchPrefix
            : UrlInput.SearchPrefix,
        DownloadFolder = DownloadFolder ?? "",
        // The one empty array, so that settings with nothing in it compare equal.
        AdsAllowedOn = AdsAllowedOn is { Length: > 0 } excused ? excused : [],
    };
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Settings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
