using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Slide.Browser.UI;
using Xunit;

namespace Slide.Tests.Ui;

public sealed class MainWindowTests
{
    private static MainWindow Show()
    {
        var window = new MainWindow();
        window.Show();
        return window;
    }

    private static IEnumerable<T> All<T>(Window window) => window.GetVisualDescendants().OfType<T>();

    [AvaloniaFact]
    public void Starts_with_one_live_tab()
    {
        var tabs = All<Border>(Show()).Where(b => b.Classes.Contains("tab")).ToList();

        Assert.Single(tabs);
        Assert.Single(tabs, t => t.Classes.Contains("active"));
    }

    [AvaloniaFact]
    public void Every_button_has_an_accessible_name()
    {
        var unnamed = All<Button>(Show())
            .Where(b => b.TemplatedParent is null or UserControl)
            .Where(b => string.IsNullOrEmpty(AutomationProperties.GetName(b)));

        Assert.Empty(unnamed);
    }

    [AvaloniaFact]
    public void Title_bar_elements_carry_their_window_roles()
    {
        var roles = Show().GetVisualDescendants()
            .Select(v => Avalonia.Controls.Chrome.WindowDecorationProperties.GetElementRole(v))
            .ToHashSet();

        Assert.Superset(
            new HashSet<WindowDecorationsElementRole>
            {
                WindowDecorationsElementRole.TitleBar,
                WindowDecorationsElementRole.MinimizeButton,
                WindowDecorationsElementRole.MaximizeButton,
                WindowDecorationsElementRole.CloseButton,
            },
            roles);
    }

    [AvaloniaFact]
    public void Palette_follows_the_theme()
    {
        var window = Show();

        window.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.Equal(Color.Parse("#14171D"), ((ISolidColorBrush)window.Background!).Color);

        window.RequestedThemeVariant = ThemeVariant.Light;
        Assert.Equal(Color.Parse("#F3F5F7"), ((ISolidColorBrush)window.Background!).Color);
    }
}
