using Avalonia;
using Avalonia.Input.TextInput;

namespace Slide.Browser.View;

/// <summary>
/// Tells the system's input method that the page takes text, and where to show its candidates. The
/// composed text arrives as ordinary text input.
/// </summary>
internal sealed class PageIme(Visual view) : TextInputMethodClient
{
    private Rect _caret = new(8, 8, 1, 16);

    public override Visual TextViewVisual => view;
    public override bool SupportsPreedit => false;
    public override bool SupportsSurroundingText => false;
    public override string SurroundingText => "";
    public override Rect CursorRectangle => _caret;
    public override TextSelection Selection { get; set; }

    /// <summary>The last place the user clicked, which is where they are about to type.</summary>
    public void MoveTo(Point point)
    {
        _caret = new Rect(point.X, point.Y, 1, 16);
        RaiseCursorRectangleChanged();
    }
}
