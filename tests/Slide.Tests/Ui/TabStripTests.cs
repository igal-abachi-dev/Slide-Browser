using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Slide.Browser.Browser;
using Slide.Browser.UI;
using Xunit;

namespace Slide.Tests.Ui;

public sealed class TabStripTests
{
    private static (TabStrip Strip, Window Window) Show(params Tab[] tabs)
    {
        var strip = new TabStrip();
        var window = new Window { Width = 900, Height = 100, Content = strip };
        window.Show();
        strip.Show(tabs);
        Dispatcher.UIThread.RunJobs();
        return (strip, window);
    }

    private static List<(string Title, Border Control, bool Active)> Read(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return [.. window.GetVisualDescendants().OfType<Border>()
            .Where(b => b.Classes.Contains("tab"))
            .OrderBy(b => b.TranslatePoint(default, window)!.Value.X)
            .Select(b => (((TabView)b.DataContext!).Title, b, b.Classes.Contains("active")))];
    }

    [AvaloniaFact]
    public void A_new_title_and_selection_keep_the_controls()
    {
        var (strip, window) = Show(new Tab(1, "one", "a", IsActive: true), new Tab(2, "two", "b"));
        var before = Read(window);

        strip.Show([new Tab(1, "one", "a"), new Tab(2, "renamed", "b", IsActive: true)]);
        var after = Read(window);

        Assert.Equal(["one", "renamed"], after.Select(t => t.Title));
        Assert.Equal([false, true], after.Select(t => t.Active));
        Assert.Equal(before.Select(t => t.Control), after.Select(t => t.Control));
    }

    [AvaloniaFact]
    public void Tabs_are_added_removed_and_reordered_by_id()
    {
        var (strip, window) = Show(new Tab(1, "one", "a"), new Tab(2, "two", "b"), new Tab(3, "three", "c"));

        strip.Show([new Tab(3, "three", "c"), new Tab(4, "four", "d"), new Tab(1, "one", "a")]);
        Assert.Equal(["three", "four", "one"], Read(window).Select(t => t.Title));

        strip.Show([]);
        Assert.Empty(Read(window));
    }
}
