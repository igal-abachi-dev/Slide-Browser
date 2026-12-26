using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>Mouse and keyboard, from the window to the page in the real engine.</summary>
public class InputTests
{
    [AvaloniaFact]
    public async Task Clicking_typing_and_editing_keys_reach_the_page()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Form(window, site);
            Click(window, 100, 34);
            await Page(window, "document.activeElement.id", "a");
            Type(window, "Hi there");
            await Page(window, "a.value", "Hi there");
            // The page's own key handlers must see each keystroke.
            await Page(window, "['keydown','keypress','input'].every(t => seen.includes(t))", "true");
            Press(window, PhysicalKey.Backspace);
            await Page(window, "a.value", "Hi ther");
            Press(window, PhysicalKey.ArrowLeft);
            Type(window, "x");
            await Page(window, "a.value", "Hi thexr");
            Press(window, PhysicalKey.A, RawInputModifiers.Control);
            window.KeyTextInput("שלום 日本語"); // As an input method hands over what it composed.
            await Page(window, "a.value", "שלום 日本語");
            Press(window, PhysicalKey.Tab);
            await Page(window, "document.activeElement.id", "b");
            Press(window, PhysicalKey.Tab, RawInputModifiers.Shift);
            await Page(window, "document.activeElement.id", "a");
            Press(window, PhysicalKey.A, RawInputModifiers.Control);
            Type(window, "q");
            Press(window, PhysicalKey.Enter);
            await Until(() => window.Current!.Url.Contains("/sent?a=q"), "Enter submits the form");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Double_click_and_drag_select_and_copy_and_paste_use_the_system_clipboard()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Form(window, site);
            var clipboard = window.Clipboard!;
            Click(window, 100, 270);
            Click(window, 100, 270);
            await Page(window, "seen.includes('dblclick') && getSelection().toString()", "gamma");

            var from = At(window, 22, 270);
            var to = At(window, 120, 270);
            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            window.MouseUp(to, MouseButton.Left);
            await Page(window, "getSelection().toString().startsWith('alpha beta')", "true");
            Press(window, PhysicalKey.C, RawInputModifiers.Control);
            var copied = "";
            for (var i = 0; i < 100 && !copied.StartsWith("alpha", StringComparison.Ordinal); i++)
            {
                await Task.Delay(20, Cancel);
                copied = await clipboard.TryGetTextAsync() ?? "";
            }
            Assert.StartsWith("alpha beta", copied);

            // Something copied in another program arrives as a real paste.
            await clipboard.SetTextAsync("from another program");
            Click(window, 100, 74);
            await Page(window, "document.activeElement.id", "b");
            Press(window, PhysicalKey.V, RawInputModifiers.Control);
            await Page(window, "b.value", "from another program");
            await Page(window, "seen.includes('paste:from another program')", "true");

            // A page's own copy button reaches the system clipboard too.
            Click(window, 100, 314);
            for (var i = 0; i < 100 && copied != "from the button"; i++)
            {
                await Task.Delay(20, Cancel);
                copied = await clipboard.TryGetTextAsync() ?? "";
            }
            Assert.Equal("from the button", copied);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_wheel_and_the_keyboard_scroll_and_links_show_where_they_lead()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Form(window, site);
            window.MouseWheel(At(window, 400, 300), new Avalonia.Vector(0, -1));
            await Page(window, "scrollY", "100");
            Press(window, PhysicalKey.Home);
            await Page(window, "scrollY", "0");
            Click(window, 600, 400); // Nothing there: the page has the keys.
            Press(window, PhysicalKey.ArrowDown);
            await Page(window, "scrollY", "40");
            Press(window, PhysicalKey.PageDown);
            await Page(window, "scrollY > 400", "true");
            Press(window, PhysicalKey.Home);
            await Page(window, "scrollY", "0");

            await Task.Delay(150, Cancel); // The pointer is asked about at most ten times a second.
            window.MouseMove(At(window, 40, 228));
            await Until(() => Part<TextBlock>(window, "LinkText").Text == site.Root + "linked", "link under pointer");
            Click(window, 40, 228);
            await Until(() => window.Title == "linked - Slide", "the link is followed");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Select_and_date_fields_open_their_own_lists()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Form(window, site);
            var picking = Part<PickerPopup>(window, "Picking");
            Click(window, 100, 114);
            await Until(() => picking.IsOpen, "the list opens");
            var list = ((Border)picking.Child!).Child as ListBox;
            list!.SelectedIndex = 2;
            list.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            await Page(window, "s.value + ' ' + seen.includes('input')", "three true");

            Click(window, 100, 194);
            await Until(() => picking.IsOpen, "the calendar opens");
            var field = ((Border)picking.Child!).Child!.GetVisualDescendants().OfType<TextBox>().First();
            field.Text = new DateTime(2026, 3, 14).ToShortDateString();
            field.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            await Page(window, "d.value", "2026-03-14");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_file_input_gets_the_picked_files_and_nothing_on_cancel()
    {
        using var site = new TestSite();
        var folder = Directory.CreateTempSubdirectory("slide-upload-");
        var window = await Open();
        try
        {
            var one = Path.Combine(folder.FullName, "one.txt");
            var two = Path.Combine(folder.FullName, "two שתיים.csv");
            await File.WriteAllTextAsync(one, "first", Cancel);
            await File.WriteAllTextAsync(two, "second", Cancel);
            await Form(window, site);

            var asked = 0;
            window.PickFiles = _ => { asked++; return Task.FromResult<IReadOnlyList<string>>([]); };
            Click(window, 60, 154);
            await Until(() => asked == 1, "the picker is asked for");
            await Page(window, "f.files.length", "0");

            var several = false;
            window.PickFiles = many => { several = many; return Task.FromResult<IReadOnlyList<string>>([one, two]); };
            Click(window, 60, 154);
            await Page(window, "[...f.files].map(x => x.name).join('|')", "one.txt|two שתיים.csv");
            Assert.True(several);
            var read = await window.Current!.EvaluateAsync("f.files[1].text()");
            Assert.Equal("second", read.GetString());
        }
        finally
        {
            window.Close();
            folder.Delete(recursive: true);
        }
    }
}
