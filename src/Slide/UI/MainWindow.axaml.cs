using Avalonia;
using Avalonia.Controls;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // macOS keeps its own traffic lights. Elsewhere we draw the caption buttons.
        if (!OperatingSystem.IsMacOS())
        {
            WindowDecorations = WindowDecorations.BorderOnly;
        }

        Classes.Set("motion", Motion.Allowed);
        Activated += (_, _) => Classes.Set("motion", Motion.Allowed);
        WirePage();
        WireChrome();
        WireMemory();
        WireSettings();
        WireRecovery();
        WireSuspension();
        WireWeights();
        WireLogins();
        WireMenus();
        // What there is to see until the engine is up.
        Tabs.Show([new Tab(1, "New slide", "about:blank", IsActive: true)]);
        Toolbar.ShowNavigation(false, false, false);
        Opened += (_, _) => Toolbar.Edit();
    }

    private void Say(string? text, bool warning = false)
    {
        NoticeGlyph.IsVisible = warning;
        NoticeText.Text = text;
        Notice.IsVisible = text is not null;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // A maximized borderless window hangs over the screen edges by this margin.
        if (change.Property == OffScreenMarginProperty)
        {
            Padding = OffScreenMargin;
        }

        if (change.Property == WindowStateProperty)
        {
            Tabs?.ShowState(WindowState);
        }
    }
}
