using Avalonia.Controls;
using Avalonia.Input;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>The settings, each taking effect as it is changed.</summary>
public sealed partial class SettingsView : UserControl
{
    private static readonly (string Name, string Prefix)[] Known =
    [
        ("DuckDuckGo", UrlInput.SearchPrefix),
        ("Google", "https://www.google.com/search?q="),
        ("Bing", "https://www.bing.com/search?q="),
    ];

    private Settings _settings = new();
    private string[] _prefixes = [];
    private bool _showing;

    public SettingsView()
    {
        InitializeComponent();
        ThemeBox.ItemsSource = new[] { "Follow the system", "Light", "Dark" };
        CloseButton.Click += (_, _) => Close();
        ThemeBox.SelectionChanged += (_, _) => Set(s => s with { Theme = (ThemeChoice)Math.Max(ThemeBox.SelectedIndex, 0) });
        EngineBox.SelectionChanged += (_, _) =>
        {
            if (EngineBox.SelectedIndex >= 0) Set(s => s with { SearchPrefix = _prefixes[EngineBox.SelectedIndex] });
        };
        Suggest.IsCheckedChanged += (_, _) => Set(s => s with { SearchSuggestions = Suggest.IsChecked == true });
        Ads.IsCheckedChanged += (_, _) => Set(s => s with { BlockAds = Ads.IsChecked == true });
        Cookies.IsCheckedChanged += (_, _) => Set(s => s with { BlockThirdPartyCookies = Cookies.IsChecked == true });
        Remember.IsCheckedChanged += (_, _) => Set(s => s with { Remember = Remember.IsChecked == true });
        Suspend.IsCheckedChanged += (_, _) => Set(s => s with { SuspendTabs = Suspend.IsChecked == true });
        Logins.IsCheckedChanged += (_, _) => Set(s => s with { KeepLoggedIn = Logins.IsChecked == true });
        Logins.IsVisible = LoginsNote.IsVisible = Data.CookieVault.Available;
        Change.Click += (_, _) => _ = ChooseFolderAsync();
        UseDefault.Click += (_, _) => SetFolder("");
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            Close();
            e.Handled = true;
        };
    }

    public event Action<Settings>? Changed;
    public event Action? Closed;

    public void Open(Settings settings)
    {
        _showing = true;
        _settings = settings;
        ThemeBox.SelectedIndex = (int)settings.Theme;
        // An address of the user's own, written into the settings file, stays on offer.
        var own = Known.All(k => k.Prefix != settings.SearchPrefix);
        _prefixes = [.. Known.Select(k => k.Prefix), .. own ? [settings.SearchPrefix] : Array.Empty<string>()];
        EngineBox.ItemsSource = (string[])[.. Known.Select(k => k.Name), .. own ? ["Your own (settings file)"] : Array.Empty<string>()];
        EngineBox.SelectedIndex = Array.IndexOf(_prefixes, settings.SearchPrefix);
        Suggest.IsChecked = settings.SearchSuggestions;
        Ads.IsChecked = settings.BlockAds;
        Cookies.IsChecked = settings.BlockThirdPartyCookies;
        Remember.IsChecked = settings.Remember;
        Suspend.IsChecked = settings.SuspendTabs;
        Logins.IsChecked = settings.KeepLoggedIn;
        ShowFolder();
        IsVisible = true;
        UpdateLayout();
        ThemeBox.Focus();
        _showing = false;
    }

    public void Close()
    {
        if (!IsVisible) return;
        IsVisible = false;
        Closed?.Invoke();
    }

    private void Set(Func<Settings, Settings> change)
    {
        if (_showing) return;
        var next = change(_settings);
        if (next == _settings) return;
        _settings = next;
        Changed?.Invoke(next);
    }

    private void SetFolder(string folder)
    {
        Set(s => s with { DownloadFolder = folder });
        ShowFolder();
    }

    private void ShowFolder()
    {
        Folder.Text = _settings.DownloadFolder is { Length: > 0 } chosen ? chosen : DownloadFolders.Default();
        UseDefault.IsVisible = _settings.DownloadFolder.Length > 0;
    }

    private async Task ChooseFolderAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        var chosen = await top.StorageProvider.OpenFolderPickerAsync(new() { Title = "Download folder" });
        if (chosen is [var folder] && folder.Path.IsFile) SetFolder(folder.Path.LocalPath);
    }
}
