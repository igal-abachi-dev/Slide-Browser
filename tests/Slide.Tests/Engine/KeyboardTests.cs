using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>What would otherwise need a mouse.</summary>
public class KeyboardTests
{
    [AvaloniaFact]
    public async Task Menu_items_views_and_dialogs_are_worked_with_keys_alone()
    {
        using var site = new TestSite();
        var window = await Open(profile: Directory.CreateTempSubdirectory("slide-kb").FullName);
        try
        {
            var tabs = window.Slides!;
            async Task Shows(string title) =>
                await Until(() => window.Current is { IsLoading: false } page && page.Title == title, title);
            await tabs.NavigateAsync(tabs.Active!, site.Root + "one");
            await Shows("one");

            Press(window, PhysicalKey.F10);
            await Task.Delay(100, Cancel);
            Press(window, PhysicalKey.Enter); // The first item has the focus.
            await Until(() => tabs.All.Count == 2, $"the first menu item, by keys: {tabs.All.Count} tabs");
            await tabs.NavigateAsync(tabs.Active!, site.Root + "two");
            await Shows("two");

            var second = tabs.Active!;
            Press(window, PhysicalKey.PageUp, RawInputModifiers.Control | RawInputModifiers.Shift);
            Assert.Same(second, tabs.All[0]);
            Press(window, PhysicalKey.PageDown, RawInputModifiers.Control | RawInputModifiers.Shift);
            Assert.Same(second, tabs.All[1]);

            // History: find a page by typing, step into the list, open it.
            Press(window, PhysicalKey.H, RawInputModifiers.Control);
            var history = Part<HistoryView>(window, "History");
            var entries = Part<ListBox>(history, "Entries");
            await Until(() => entries.ItemCount >= 2, "listed");
            window.KeyTextInput("one");
            await Until(() => entries.ItemCount == 1, "found");
            Press(window, PhysicalKey.ArrowDown);
            Assert.True(entries.ContainerFromIndex(0)!.IsKeyboardFocusWithin);
            Press(window, PhysicalKey.Enter);
            await Shows("one");
            Assert.False(history.IsVisible);

            // From the address bar, the buttons around it are a Shift+Tab away.
            Press(window, PhysicalKey.L, RawInputModifiers.Control);
            var bar = Part<AddressBar>(window, "Toolbar");
            var reached = new HashSet<object?>();
            for (var i = 0; i < 8; i++)
            {
                Press(window, PhysicalKey.Tab, RawInputModifiers.Shift);
                reached.Add(window.FocusManager!.GetFocusedElement());
            }
            foreach (var name in (string[])["Star", "Site", "Reload", "Back"])
                Assert.True(reached.Contains(Part<Button>(bar, name)), $"{name} is reached by Tab");

            // A page's question is answered without the pointer.
            Part<Slide.Browser.View.Viewport>(window, "Page").Focus();
            _ = window.Current!.EvaluateAsync("setTimeout(() => window.answer = confirm('Sure?'), 0); 1");
            var question = Part<PageQuestion>(window, "Question");
            await Until(() => question.IsVisible, "asked");
            Press(window, PhysicalKey.Enter);
            await LiveWindow.Page(window, "window.answer", "true");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Both_menus_open_from_the_keyboard()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Form(window, site);
            await window.Current!.EvaluateAsync("document.querySelector('a').focus(); 1");

            Press(window, PhysicalKey.F10, RawInputModifiers.Shift);
            await Until(() => window.PageMenu is not null, "the page menu opens");
            Assert.Contains(window.PageMenu!.ItemsSource!.OfType<MenuItem>(), i => (string)i.Header! == "Open link in new slide");
            window.PageMenu!.Hide();

            var menu = Part<Button>(Part<AddressBar>(window, "Toolbar"), "Menu");
            Press(window, PhysicalKey.F10);
            await Until(() => menu.Flyout!.IsOpen, "the browser menu opens");
        }
        finally { window.Close(); }
    }
}
