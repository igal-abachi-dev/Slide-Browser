using Avalonia.Controls;

namespace Slide.Browser.UI;

/// <summary>One line under the address field: a page seen before, or a search.</summary>
public sealed record Suggestion(string Url, string Title, string Detail, bool Bookmarked, bool IsSearch);

/// <summary>The list under the address field. The keyboard stays in the field.</summary>
public sealed partial class Suggestions : UserControl
{
    public Suggestions()
    {
        InitializeComponent();
        Matches.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            if (Selected is { } entry) Chosen?.Invoke(entry.Url);
        }, handledEventsToo: true);
    }

    public event Action<string>? Chosen;

    public bool IsOpen => List.IsOpen;
    public Suggestion? Selected => IsOpen ? Matches.SelectedItem as Suggestion : null;

    /// <param name="more">These continue the list already shown: what was chosen in it stays chosen.</param>
    public void Show(Control under, IReadOnlyList<Suggestion> found, bool more)
    {
        if (found.Count == 0)
        {
            Close();
            return;
        }
        var chosen = more && IsOpen ? Matches.SelectedIndex : -1;
        Matches.ItemsSource = found;
        // Nothing is chosen until an arrow says so: Enter means what was typed.
        Matches.SelectedIndex = chosen < found.Count ? chosen : -1;
        List.PlacementTarget = under;
        ((Control)List.Child!).Width = under.Bounds.Width;
        List.IsOpen = true;
    }

    public void Close() => List.IsOpen = false;

    public void Step(int by)
    {
        var count = Matches.ItemCount;
        // One step past either end is back to what was typed.
        Matches.SelectedIndex = (Matches.SelectedIndex + 1 + by + count + 1) % (count + 1) - 1;
    }
}
