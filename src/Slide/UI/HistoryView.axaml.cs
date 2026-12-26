using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Slide.Browser.Data;

namespace Slide.Browser.UI;

/// <summary>One line of the history view.</summary>
public sealed record HistoryRow(string Url, string Title, bool Bookmarked, string When);

/// <summary>Visited and bookmarked pages: search, open, delete one, clear all.</summary>
public sealed partial class HistoryView : UserControl
{
    private const string ClearText = "Clear all history";

    public HistoryView()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
        Query.TextChanged += (_, _) => Searched?.Invoke(Search);
        Clear.Click += (_, _) =>
        {
            // Asked twice, since it cannot be undone.
            if (Clear.Content as string == ClearText) Clear.Content = "Click again to clear";
            else
            {
                Clear.Content = ClearText;
                ClearRequested?.Invoke();
            }
        };
        Clear.LostFocus += (_, _) => Clear.Content = ClearText;
        Entries.AddHandler(Button.ClickEvent, (_, e) =>
        {
            if (e.Source is Button { Tag: string url }) Deleted?.Invoke(url);
        });
        Entries.DoubleTapped += (_, _) => Choose();
        // From the search box: down into the list, or Enter for the first match.
        Query.KeyDown += (_, e) =>
        {
            if (Entries.ItemCount == 0 || e.Key is not (Key.Down or Key.Enter)) return;
            Entries.SelectedIndex = 0;
            if (e.Key == Key.Enter) Choose();
            else Entries.ContainerFromIndex(0)?.Focus(NavigationMethod.Directional);
            e.Handled = true;
        };
        // On the way down: the list takes Enter for itself before it would reach us on the way up.
        Entries.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Source is Button) return; // A row's own button does what it says.
            if (e.Key == Key.Enter) Choose();
            else if (e.Key == Key.Delete && Entries.SelectedItem is HistoryRow row) Deleted?.Invoke(row.Url);
            else return;
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            Close();
            e.Handled = true;
        };
    }

    public event Action<string>? Searched;
    public event Action<string>? Chosen;
    public event Action<string>? Deleted;
    public event Action? ClearRequested;
    public event Action? Closed;

    public string Search => Query.Text ?? "";

    /// <summary>Whether only bookmarks are listed.</summary>
    public bool BookmarksOnly { get; private set; }

    public void Open(bool bookmarksOnly = false)
    {
        BookmarksOnly = bookmarksOnly;
        Query.PlaceholderText = bookmarksOnly ? "Search bookmarks" : "Search history and bookmarks";
        Clear.IsVisible = !bookmarksOnly;
        IsVisible = true;
        Query.Text = "";
        Clear.Content = ClearText;
        UpdateLayout(); // It must be laid out to take the keyboard.
        Query.Focus();
    }

    public void Close()
    {
        if (!IsVisible) return;
        IsVisible = false;
        Entries.ItemsSource = null;
        Closed?.Invoke();
    }

    public void Show(IReadOnlyList<PageEntry> found)
    {
        Empty.IsVisible = found.Count == 0;
        Entries.ItemsSource = found.Select(e => new HistoryRow(e.Url, e.Title.Length > 0 ? e.Title : e.Url, e.Bookmarked,
            e.LastVisit == 0 ? "" : DateTimeOffset.FromUnixTimeSeconds(e.LastVisit).LocalDateTime.ToString("g", CultureInfo.CurrentCulture))).ToArray();
    }

    private void Choose()
    {
        if (Entries.SelectedItem is not HistoryRow row) return;
        Close();
        Chosen?.Invoke(row.Url);
    }
}
