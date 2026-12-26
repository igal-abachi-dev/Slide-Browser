using Avalonia.Controls;

namespace Slide.Browser.UI;

public sealed partial class NewSlide : UserControl
{
    public NewSlide() => InitializeComponent();

    /// <summary>Shows the words for someone new.</summary>
    public bool FirstRun
    {
        set => Welcome.IsVisible = value;
    }
}
