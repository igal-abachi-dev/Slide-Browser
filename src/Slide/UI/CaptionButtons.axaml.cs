using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Slide.Browser.UI;

public sealed partial class CaptionButtons : UserControl
{
    public CaptionButtons()
    {
        InitializeComponent();
        IsVisible = !OperatingSystem.IsMacOS();
        Minimize.Click += (_, _) => Owner(w => w.WindowState = WindowState.Minimized);
        Maximize.Click += (_, _) => Owner(w => w.WindowState =
            w.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        Close.Click += (_, _) => Owner(w => w.Close());
    }

    public void ShowState(WindowState state)
    {
        var key = state == WindowState.Maximized ? "RestoreIcon" : "MaximizeIcon";
        if (Application.Current!.TryGetResource(key, null, out var icon))
        {
            MaximizeGlyph.Data = (Geometry)icon!;
        }
    }

    private void Owner(Action<Window> act)
    {
        if (TopLevel.GetTopLevel(this) is Window window)
        {
            act(window);
        }
    }
}
