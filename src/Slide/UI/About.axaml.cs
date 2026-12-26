using Avalonia.Controls;
using Avalonia.Input;

namespace Slide.Browser.UI;

/// <summary>What Slide is. Closes with its button, Esc, or a click beside the card.</summary>
public partial class About : UserControl
{
    private IInputElement? _before;

    public About()
    {
        InitializeComponent();
        Done.Click += (_, _) => Close();
        Scrim.PointerPressed += (_, e) => { if (ReferenceEquals(e.Source, Scrim)) Close(); };
    }

    public void Open()
    {
        _before = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        IsVisible = true;
        UpdateLayout(); // The first time, the button does not exist until now, and could not take the keyboard.
        Done.Focus(NavigationMethod.Tab);
    }

    public void Close()
    {
        IsVisible = false;
        _before?.Focus(); // Back to whoever had the keyboard.
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Escape) return;
        Close();
        e.Handled = true;
    }
}
