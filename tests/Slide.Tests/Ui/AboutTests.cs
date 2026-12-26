using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Slide.Browser.UI;
using Xunit;

namespace Slide.Browser.Tests.Ui;

public class AboutTests
{
    [AvaloniaFact]
    public void The_menu_opens_about_and_it_closes_with_Escape_and_with_its_button()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var menu = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "Menu");
            var item = ((MenuFlyout)menu.Flyout!).Items.OfType<MenuItem>().Single(i => i.Tag as string == "about");
            var about = window.GetVisualDescendants().OfType<About>().Single();
            Assert.False(about.IsVisible);

            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.True(about.IsVisible);
            window.UpdateLayout();
            var words = about.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("made by the d@rk p@ss3ng3r", words);

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(about.IsVisible);

            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); // The Close button has the keyboard.
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.False(about.IsVisible);
        }
        finally { window.Close(); }
    }
}
