using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>One line of the downloads view.</summary>
public sealed record DownloadRow(Download Item, string Name, string Detail, bool Running, bool Waiting, bool Done)
{
    public bool Over => !Running && !Waiting;
}

/// <summary>What has been downloaded and what is coming: keep, cancel, find in its folder.</summary>
public sealed partial class DownloadsView : UserControl
{
    public DownloadsView()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
        Entries.AddHandler(Button.ClickEvent, (_, e) =>
        {
            if (e.Source is Button { Tag: string what, DataContext: DownloadRow row }) Chosen?.Invoke(what, row.Item);
        });
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            Close();
            e.Handled = true;
        };
    }

    /// <summary>A button of a row: keep, discard, cancel, show or remove.</summary>
    public event Action<string, Download>? Chosen;
    public event Action? Closed;

    public void Open(IReadOnlyList<Download> all)
    {
        IsVisible = true;
        Show(all);
        UpdateLayout();
        CloseButton.Focus();
    }

    public void Close()
    {
        if (!IsVisible) return;
        IsVisible = false;
        Entries.ItemsSource = null;
        Closed?.Invoke();
    }

    public void Show(IReadOnlyList<Download> all)
    {
        if (!IsVisible) return;
        Empty.IsVisible = all.Count == 0;
        Entries.ItemsSource = all.Select(Row).ToArray();
    }

    private static DownloadRow Row(Download d) => new(d, d.Name, d.State switch
    {
        DownloadState.Running => d.Total > 0 ? $"{Size(d.Received)} of {Size(d.Total)}" : Size(d.Received),
        DownloadState.Waiting => "This is a program. Keep it only if you meant to download it.",
        DownloadState.Cancelled => "Cancelled",
        DownloadState.Failed => "Could not be saved",
        _ => File.Exists(d.Path) ? $"{Size(d.Received)} · {From(d.Url)}" : "Moved or deleted",
    }, d.State == DownloadState.Running, d.State == DownloadState.Waiting, d.State == DownloadState.Done);

    private static string From(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : "";

    internal static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => string.Create(CultureInfo.CurrentCulture, $"{bytes / 1024.0:0} KB"),
        < 1024L * 1024 * 1024 => string.Create(CultureInfo.CurrentCulture, $"{bytes / (1024.0 * 1024):0.0} MB"),
        _ => string.Create(CultureInfo.CurrentCulture, $"{bytes / (1024.0 * 1024 * 1024):0.00} GB"),
    };
}
