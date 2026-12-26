using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Slide.Browser.Browser;
using Slide.Browser.UI;
using Xunit;

namespace Slide.Tests.Ui;

public sealed class PolishTests
{
    private static T Named<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static MainWindow Open()
    {
        var window = new MainWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [AvaloniaFact]
    public void The_host_stands_out_at_rest_and_typing_shows_plain_text()
    {
        var window = Open();
        var bar = Named<AddressBar>(window, "Toolbar");
        var box = Named<TextBox>(bar, "Address");
        var line = Named<TextBlock>(bar, "Location");
        Named<Button>(bar, "Menu").Focus();

        bar.Show("https://example.com/path");
        Dispatcher.UIThread.RunJobs();
        Assert.True(line.IsVisible);
        var runs = line.Inlines!.OfType<Avalonia.Controls.Documents.Run>().ToList();
        Assert.Equal(["https://", "example.com", "/path"], runs.Select(r => r.Text));
        Assert.NotEqual(((ISolidColorBrush)runs[0].Foreground!).Color, ((ISolidColorBrush)runs[1].Foreground!).Color);

        box.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.False(line.IsVisible);
        Assert.Equal("https://example.com/path", box.Text);
    }

    [AvaloniaTheory]
    [InlineData("http://example.com/", true)]
    [InlineData("https://example.com/", false)]
    [InlineData("about:blank", false)]
    public void Only_unencrypted_pages_are_called_not_secure(string url, bool warned)
    {
        var bar = Named<AddressBar>(Open(), "Toolbar");

        bar.Show(url);

        Assert.Equal(warned, Named<Border>(bar, "NotSecure").IsVisible);
    }

    [AvaloniaFact]
    public void The_address_hint_is_shown_at_full_strength()
    {
        var box = Named<TextBox>(Named<AddressBar>(Open(), "Toolbar"), "Address");

        var hint = box.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "placeholder");

        Assert.Equal(1, hint.Opacity);
        Assert.Equal(Color.Parse(box.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? "#98A2B0" : "#5A6472"),
            ((ISolidColorBrush)hint.Foreground!).Color);
    }

    [AvaloniaFact]
    public async Task A_closed_tab_fades_before_it_goes_when_motion_is_on()
    {
        var window = Open();
        window.Classes.Set("motion", true);
        var strip = Named<TabStrip>(window, "Tabs");
        List<string> Titles() => [.. strip.GetVisualDescendants().OfType<Border>()
            .Where(b => b.Classes.Contains("tab"))
            .Select(b => ((TabView)b.DataContext!).Title)];

        strip.Show([new Tab(1, "one", "a"), new Tab(2, "two", "b")]);
        strip.Show([new Tab(2, "two", "b"), new Tab(3, "three", "c")]);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("one", Titles());

        for (var i = 0; i < 100 && Titles().Contains("one"); i++)
            await Task.Delay(20, TestContext.Current.CancellationToken);
        Assert.Equal(["two", "three"], Titles());
    }
}
