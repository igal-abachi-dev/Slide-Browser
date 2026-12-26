using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Slide.Browser.Tests.Engine;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Fuzz;

/// <summary>Pages that try to break, hang, fool or rob the browser, on the real engine.</summary>
public class RedTeamTests
{
    private static async Task Loaded(MainWindow window, string name) =>
        await Until(() => window.Title == $"{name} - Slide" && window.Current is { IsLoading: false },
            $"wanted {name}, have {window.Title}");

    private static Task Run(MainWindow window, string script) => window.Current!.EvaluateAsync(script);

    private static async Task StillWorks(MainWindow window, TestSite site, string after)
    {
        await Go(window, site.Root + after);
        await Loaded(window, after);
        await Page(window, "document.title", after);
    }

    [AvaloniaFact]
    public async Task Hostile_titles_messages_and_addresses_do_not_break_the_connection()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Go(window, site.Root + "one");
            await Loaded(window, "one");
            // Half pairs, NUL, direction overrides and a megabyte of each, everywhere text comes back to us.
            foreach (var evil in new[] { @"'\ud800x\udfff'", @"'a\u0000b\u202egpj.exe\u2028'", "'A'.repeat(1 << 20)" })
            {
                await Run(window, $"document.title = {evil}; history.replaceState(null, '', '#' + encodeURIComponent('é'.repeat(9)));"
                    + $"(() => {{ const a = document.createElement('a'); a.href = 'http://x/' + {evil}.toWellFormed(); document.body.append(a) }})(); 1");
                await Run(window, $"setTimeout(() => alert({evil}), 0); 1");
                var question = Part<PageQuestion>(window, "Question");
                await Until(() => question.IsVisible, "the alert shows");
                Press(window, PhysicalKey.Enter);
                await Until(() => !question.IsVisible, "and goes");
            }
            await StillWorks(window, site, "two");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_page_that_rewrites_the_language_cannot_steer_our_scripts()
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Form(window, site);
            // What the hover probe and the pickers use, replaced in the page's own world.
            await Run(window, """
                window.fooled = 0;
                const trap = () => { window.fooled++; throw new Error('trap') };
                Document.prototype.elementFromPoint = trap; window.getComputedStyle = trap;
                Element.prototype.closest = trap; JSON.stringify = trap; Array.from = trap; 1
                """);
            window.MouseMove(LiveWindow.At(window, 40, 228));
            await Until(() => Part<TextBlock>(window, "LinkText").Text == site.Root + "linked", "the link is still read");
            LiveWindow.Click(window, 100, 114);
            await Until(() => Part<PickerPopup>(window, "Picking").IsOpen, "the list still opens");
            Press(window, PhysicalKey.Escape);
            await Page(window, "window.fooled", "0");
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("for (;;) {}")]
    [InlineData("const f = () => f(); f()")]
    [InlineData("/(a+)+b/.test('a'.repeat(34))")]
    [InlineData("let s = 'x'; for (let i = 0; i < 27; i++) s += s; document.body.textContent = s.slice(0, 5e6)")]
    [InlineData("for (;;) alert('again')")]
    [InlineData("for (let i = 0; i < 300; i++) open('about:blank#' + i)")]
    public async Task A_hostile_script_leaves_the_other_slide_working_and_its_own_closable(string script)
    {
        using var site = new TestSite();
        var window = await Open();
        try
        {
            await Go(window, site.Root + "one");
            await Loaded(window, "one");
            var victim = window.Slides!.Active!;
            Press(window, PhysicalKey.T, RawInputModifiers.Control);
            await window.Slides.Active!.Loaded;
            await StillWorks(window, site, "two");
            Press(window, PhysicalKey.Digit1, RawInputModifiers.Control);
            await Run(window, $"setTimeout(() => {{ {script} }}, 0); 1");
            await Task.Delay(700, Cancel);

            Press(window, PhysicalKey.Digit2, RawInputModifiers.Control);
            await StillWorks(window, site, "three");
            Press(window, PhysicalKey.Digit1, RawInputModifiers.Control);
            Press(window, PhysicalKey.W, RawInputModifiers.Control);
            await Until(() => window.Slides.All.Count == 1 && window.Slides.Active != victim,
                $"the hostile slide closes; left: {string.Join(' ', window.Slides.All.Select(t => t.Name))}");
            Assert.InRange(victim.Blocked.Count, 0, 20);
            await StillWorks(window, site, "four");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_web_page_cannot_read_a_local_file()
    {
        using var site = new TestSite();
        var secret = Path.Combine(Path.GetTempPath(), $"slide-secret-{Guid.NewGuid():N}.js");
        await File.WriteAllTextAsync(secret, "window.leaked = 'SECRET-7741';", Cancel);
        var window = await Open();
        try
        {
            await Go(window, site.Root + "one");
            await Loaded(window, "one");
            var url = new Uri(secret).AbsoluteUri;
            await Run(window, $$"""
                window.got = [];
                const note = t => got.push(String(t));
                fetch('{{url}}').then(r => r.text()).then(note, () => {});
                const x = new XMLHttpRequest(); try { x.open('GET', '{{url}}', false); x.send(); note(x.responseText) } catch {}
                const s = document.createElement('script'); s.src = '{{url}}'; document.body.append(s);
                const f = document.createElement('iframe'); f.onload = () => { try { note(f.contentDocument.body.textContent) } catch {} };
                f.src = '{{url}}'; document.body.append(f);
                window.w = open('{{url}}'); 1
                """);
            await Task.Delay(800, Cancel);
            await Page(window, "String(window.leaked) + got.join('').includes('SECRET')", "undefinedfalse");
            await Run(window, $"location.href = '{url}'; 1");
            await Task.Delay(800, Cancel);
            var text = await window.Current!.EvaluateAsync("document.body?.textContent ?? ''");
            Assert.DoesNotContain("SECRET", text.GetString());
            // Nor can the address bar be talked into it.
            await Go(window, url);
            await Task.Delay(500, Cancel);
            Assert.DoesNotContain("file:", window.Current.Url);
        }
        finally
        {
            window.Close();
            File.Delete(secret);
        }
    }

    [AvaloniaFact]
    public async Task Awkward_file_names_arrive_exactly_and_typed_code_is_only_text()
    {
        using var site = new TestSite();
        var folder = Directory.CreateTempSubdirectory("slide-red-");
        var window = await Open();
        try
        {
            string[] names = ["it's.txt", "a%00 b%2e.txt", "#1 & 2;.txt", "-rf.txt", "\u202egpj.exe", "😀 שלום.txt",
                new string('n', 180) + ".txt"];
            var paths = names.Select(n => Path.Combine(folder.FullName, n)).ToArray();
            foreach (var path in paths) await File.WriteAllTextAsync(path, Path.GetFileName(path), Cancel);
            await Form(window, site);
            window.PickFiles = _ => Task.FromResult<IReadOnlyList<string>>(paths);
            LiveWindow.Click(window, 60, 154);
            await Page(window, "[...f.files].map(x => x.name).join('|')", string.Join('|', names));

            const string Code = "\"'); alert(1);//</script><img src=x onerror=alert(2)>${7*7}`\\";
            LiveWindow.Click(window, 100, 34);
            window.KeyTextInput(Code);
            await Page(window, "a.value", Code);
            Assert.False(Part<PageQuestion>(window, "Question").IsVisible);
        }
        finally
        {
            window.Close();
            folder.Delete(recursive: true);
        }
    }
}
