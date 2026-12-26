using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>Find in page, view source and save as PDF, on the real engine.</summary>
public class ToolTests
{
    private static async Task<string> Selected(MainWindow window) =>
        (await window.Current!.EvaluateAsync("getSelection().toString()")).GetString()!;

    [AvaloniaFact]
    public async Task Find_counts_and_steps_through_matches_across_tags_and_leaves_no_trace()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Form(window, site);
            await window.Current!.EvaluateAsync("""
                document.body.insertAdjacentHTML('beforeend', '<div>Inv<b>oice</b> one</div><div style="height:2000px">x</div>'
                  + '<p>INVOICE two</p><div>inv</div><div>oice</div><p hidden>invoice hidden</p><script>"invoice"</' + 'script>'); 1
                """);
            Press(window, PhysicalKey.F, RawInputModifiers.Control);
            var bar = Part<FindBar>(window, "Finder");
            var count = Part<TextBlock>(bar, "Count");
            Assert.True(bar.IsVisible);
            window.KeyTextInput("invoice");
            await Until(() => count.Text == "1 of 2", $"count: {count.Text}");
            Assert.Equal("Invoice", await Selected(window));
            var top = (await window.Current.EvaluateAsync("scrollY")).GetDouble();
            Press(window, PhysicalKey.Enter);
            await Until(() => count.Text == "2 of 2", $"count: {count.Text}");
            Assert.Equal("INVOICE", await Selected(window));
            Assert.True((await window.Current.EvaluateAsync("scrollY")).GetDouble() > top, "scrolled to the match");
            Press(window, PhysicalKey.Enter); // Round to the first.
            await Until(() => count.Text == "1 of 2", $"count: {count.Text}");
            Press(window, PhysicalKey.Enter, RawInputModifiers.Shift);
            await Until(() => count.Text == "2 of 2", $"count: {count.Text}");

            Part<TextBox>(bar, "Query").Text = "\"'); alert(1); //";
            await Until(() => count.Text == "No matches", $"count: {count.Text}");
            Press(window, PhysicalKey.Escape);
            Assert.False(bar.IsVisible);
            await LiveWindow.Page(window, "getSelection().toString() + (typeof __slideFind)", "undefined");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_source_shows_what_scripts_built_and_the_page_can_be_saved_as_pdf()
    {
        using var site = new TestSite();
        var window = await Open();
        var file = Path.Combine(Path.GetTempPath(), $"slide-{Guid.NewGuid():N}.pdf");
        try
        {
            await Form(window, site);
            await window.Current!.EvaluateAsync(
                "document.title = '../..\\\\CON:report'; document.body.append(Object.assign(document.createElement('h2'), { textContent: 'built by script' })); 1");
            Press(window, PhysicalKey.U, RawInputModifiers.Control);
            var source = Part<SourceView>(window, "Source");
            await Until(() => source.IsVisible, "the source opens");
            var lines = Part<ListBox>(source, "Lines");
            window.KeyTextInput("BUILT BY");
            Press(window, PhysicalKey.Enter);
            await Until(() => lines.SelectedItem is string line && line.Contains("<h2>built by script</h2>", StringComparison.Ordinal),
                "found in the source");
            Press(window, PhysicalKey.Escape);
            Assert.False(source.IsVisible);

            var offered = "";
            window.PickSavePath = name =>
            {
                offered = name;
                return Task.FromResult<string?>(file);
            };
            await Until(() => window.Current.Title.Contains("report", StringComparison.Ordinal), "retitled");
            Press(window, PhysicalKey.P, RawInputModifiers.Control);
            await Until(() => File.Exists(file) && new FileInfo(file).Length > 400, "a PDF is written");
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(await File.ReadAllBytesAsync(file, Cancel), 0, 5));
            Assert.EndsWith(".pdf", offered);
            Assert.DoesNotContain("..", offered.Split('.')[0]);
            Assert.True(offered.IndexOfAny(['\\', '/', ':']) < 0, offered);
        }
        finally
        {
            window.Close();
            File.Delete(file);
        }
    }
}
