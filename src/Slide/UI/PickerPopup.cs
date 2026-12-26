using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Layout;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>
/// The list of a <c>select</c>, or the calendar of a date field. The engine draws neither, so Slide
/// opens its own under the field.
/// </summary>
public sealed class PickerPopup : Popup
{
    public PickerPopup()
    {
        IsLightDismissEnabled = true;
        Placement = PlacementMode.AnchorAndGravity;
        PlacementAnchor = PopupAnchor.TopLeft;
        PlacementGravity = PopupGravity.BottomRight;
    }

    /// <summary>An option of a select was chosen.</summary>
    public event Action<int>? Chosen;
    /// <summary>A value for a date or similar field, in the form HTML wants.</summary>
    public event Action<string>? Entered;

    public void Open(Control view, Picker picker, double zoom)
    {
        PlacementTarget = view;
        HorizontalOffset = picker.Left * zoom;
        VerticalOffset = picker.Bottom * zoom;
        var content = picker.Kind == "select" ? List(picker, picker.Width * zoom) : Field(picker);
        Child = new Border { Classes = { "popup" }, Child = content };
        IsOpen = true;
        content.Focus();
    }

    private Control List(Picker picker, double width)
    {
        var list = new ListBox
        {
            MinWidth = Math.Max(width, 120),
            MaxHeight = 320,
            ItemsSource = picker.Options
                .Select(o => new ListBoxItem { Content = o.Label, IsEnabled = !o.Disabled }).ToList(),
            SelectedIndex = picker.Index,
        };
        void Take()
        {
            if (list.SelectedIndex < 0) return;
            IsOpen = false;
            Chosen?.Invoke(list.SelectedIndex);
        }
        list.Tapped += (_, _) => Take();
        list.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Take();
            else if (e.Key == Key.Escape) IsOpen = false;
            else return;
            e.Handled = true;
        };
        return list;
    }

    private Control Field(Picker picker)
    {
        var date = picker.Kind == "date";
        var text = new TextBox
        {
            MinWidth = 200,
            Text = picker.Value,
            PlaceholderText = picker.Kind switch
            {
                "date" => CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern,
                "time" => "HH:mm",
                "month" => "yyyy-MM",
                "week" => "yyyy-Www",
                "datetime-local" => "yyyy-MM-ddTHH:mm",
                _ => "#rrggbb",
            },
        };
        void Take(string value)
        {
            IsOpen = false;
            Entered?.Invoke(value);
        }
        text.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) IsOpen = false;
            else if (e.Key != Key.Enter) return;
            else if (!date) Take(text.Text?.Trim() ?? "");
            else if (ParseDate(text.Text) is { } typed) Take(typed);
            e.Handled = true;
        };
        if (!date) return text;

        var calendar = new Avalonia.Controls.Calendar();
        if (DateTime.TryParseExact(picker.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var now))
        {
            calendar.DisplayDate = now;
            calendar.SelectedDate = now;
        }
        calendar.SelectedDatesChanged += (_, _) =>
        {
            if (calendar.SelectedDate is { } day) Take(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        };
        return new StackPanel { Orientation = Orientation.Vertical, Spacing = 4, Children = { text, calendar } };
    }

    /// <summary>A date as typed here, in the user's own format or ISO's, as HTML wants it.</summary>
    internal static string? ParseDate(string? typed) =>
        DateTime.TryParse(typed, CultureInfo.CurrentCulture, DateTimeStyles.None, out var date)
            ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : null;
}
