using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Slide.Browser.Browser;
using Slide.Browser.UI;
using Xunit;
using static Slide.Browser.Tests.Engine.LiveWindow;

namespace Slide.Browser.Tests.Engine;

/// <summary>Files that pages send, on the real engine.</summary>
public class DownloadTests
{
    [AvaloniaFact]
    public async Task Files_arrive_under_safe_names_marked_as_from_the_web_and_programs_wait_for_a_yes()
    {
        using var site = new TestSite();
        var folder = Directory.CreateTempSubdirectory("slide-dl-").FullName;
        var profile = Directory.CreateTempSubdirectory("slide-profile-").FullName;
        var window = await Open(profile: profile, downloads: folder);
        try
        {
            await Form(window, site);
            async Task Fetch(string name) => await window.Current!.DownloadAsync(site.Root + "file/" + name);

            await Fetch("report.pdf");
            var report = Path.Combine(folder, "report.pdf");
            await Until(() => File.Exists(report), "the file arrives");
            Assert.Equal("contents of report.pdf", await File.ReadAllTextAsync(report, Cancel));
            if (OperatingSystem.IsWindows())
                Assert.Contains("ZoneId=3", await File.ReadAllTextAsync(report + ":Zone.Identifier", Cancel));

            await Fetch("report.pdf"); // Never over an earlier file.
            await Until(() => File.Exists(Path.Combine(folder, "report (2).pdf")), "a second copy");
            await Fetch("..%2F..%2Fsneaky.txt");
            await Until(() => Directory.GetFiles(folder, "*sneaky.txt").Length == 1, "stays in the folder");

            await Fetch("setup.exe");
            var pill = Part<Button>(Part<AddressBar>(window, "Toolbar"), "Transfers");
            await Until(() => pill.Content as string == "Keep file?", $"asked: {pill.Content}");
            Assert.False(File.Exists(Path.Combine(folder, "setup.exe")));

            Press(window, PhysicalKey.J, RawInputModifiers.Control);
            var view = Part<DownloadsView>(window, "Downloaded");
            var rows = Part<ListBox>(view, "Entries");
            await Until(() => view.IsVisible && rows.ItemCount == 4, $"{rows.ItemCount} rows");
            var program = (DownloadRow)rows.Items[0]!;
            Assert.True(program.Waiting && program.Name == "setup.exe", program.ToString());
            window.Close();

            // The next run lists what arrived; the program nobody said yes to is gone.
            window = await LiveWindow.Open(profile: profile, downloads: folder);
            Press(window, PhysicalKey.J, RawInputModifiers.Control);
            rows = Part<ListBox>(Part<DownloadsView>(window, "Downloaded"), "Entries");
            await Until(() => rows.ItemCount == 3, $"{rows.ItemCount} rows after a restart");
            Assert.All(rows.Items.Cast<DownloadRow>(), r => Assert.True(r.Done));
            Assert.Empty(Directory.GetFiles(folder, "setup.exe"));
        }
        finally
        {
            window.Close();
            Directory.Delete(folder, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task A_download_under_way_is_listed_and_can_be_cancelled()
    {
        using var site = new TestSite();
        var folder = Directory.CreateTempSubdirectory("slide-dl-").FullName;
        var window = await Open(downloads: folder);
        try
        {
            await Form(window, site);
            await window.Current!.DownloadAsync(site.Root + "drip");
            Press(window, PhysicalKey.J, RawInputModifiers.Control);
            var view = Part<DownloadsView>(window, "Downloaded");
            var rows = Part<ListBox>(view, "Entries");
            await Until(() => rows.ItemCount == 1, "listed while still arriving");
            var row = (DownloadRow)rows.Items[0]!;
            Assert.False(row.Done, row.ToString());
            Push(window, view, "cancel");
            await Until(() => rows.ItemCount == 0 || !((DownloadRow)rows.Items[0]!).ToString().Contains("Running = True", StringComparison.Ordinal), "cancelled");
            await Task.Delay(500, Cancel);
            Assert.Empty(Directory.GetFiles(folder, "big*"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_kept_program_arrives_and_can_be_shown_in_its_folder()
    {
        using var site = new TestSite();
        var folder = Directory.CreateTempSubdirectory("slide-dl-").FullName;
        var revealed = new List<string>();
        var window = await Open(downloads: folder, reveal: revealed.Add);
        try
        {
            await Form(window, site);
            await window.Current!.DownloadAsync(site.Root + "file/tool.bat");
            Press(window, PhysicalKey.J, RawInputModifiers.Control);
            var view = Part<DownloadsView>(window, "Downloaded");
            var rows = Part<ListBox>(view, "Entries");
            await Until(() => rows.ItemCount == 1 && ((DownloadRow)rows.Items[0]!).Waiting, "waits");
            Push(window, view, "keep");
            var kept = Path.Combine(folder, "tool.bat");
            await Until(() => File.Exists(kept) && ((DownloadRow)rows.Items[0]!).Done, "kept");
            Push(window, view, "show");
            Assert.Equal([kept], revealed);
            Push(window, view, "remove");
            await Until(() => rows.ItemCount == 0, "off the list");
            Assert.True(File.Exists(kept));
        }
        finally
        {
            window.Close();
            Directory.Delete(folder, recursive: true);
        }
    }
}
