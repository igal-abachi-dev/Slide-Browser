using Slide.Browser.Browser;
using Xunit;

namespace Slide.Browser.Tests.Unit;

public sealed class SettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("slide-test-").FullName;
    private string File_ => Path.Combine(_folder, "sub", "settings.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void What_is_saved_is_loaded()
    {
        var saved = new Settings { Theme = ThemeChoice.Dark, SearchPrefix = "https://example.com/s?q=", DownloadFolder = "D:\\in" };

        saved.Save(File_);
        saved.Save(File_);

        Assert.Equal(saved, Settings.Load(File_));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(File_)!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ half")]
    [InlineData("null")]
    [InlineData("""{"theme":"Purple"}""")]
    public void A_missing_or_damaged_file_means_the_defaults(string? content)
    {
        if (content is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
            File.WriteAllText(File_, content);
        }

        Assert.Equal(new Settings(), Settings.Load(File_));
    }

    [Theory]
    [InlineData("javascript:alert(1)//")]
    [InlineData("file:///c:/")]
    [InlineData("not a url")]
    public void A_search_address_must_be_on_the_web(string prefix)
    {
        new Settings { SearchPrefix = prefix, Theme = ThemeChoice.Light }.Save(File_);

        var loaded = Settings.Load(File_);

        Assert.Equal(UrlInput.SearchPrefix, loaded.SearchPrefix);
        Assert.Equal(ThemeChoice.Light, loaded.Theme);
    }

    [Fact]
    public void The_chosen_search_engine_is_used() =>
        Assert.Equal("https://example.com/s?q=a%20b", UrlInput.ToUrl("a b", "https://example.com/s?q="));
}
