using Avalonia.Platform.Storage;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>Find in page, view source and save as PDF.</summary>
public sealed partial class MainWindow
{
    /// <summary>Asks where to save a file of the suggested name; null to give up. Replaced in tests.</summary>
    public Func<string, Task<string?>>? PickSavePath { get; set; }

    private void FindInPage()
    {
        if (Current is { } page) Finder.Open(page);
    }

    private async Task ViewSourceAsync()
    {
        if (Current is not { } page) return;
        var source = await page.SourceAsync();
        if (page == Current) Source.Open(source);
    }

    private async Task SaveAsPdfAsync()
    {
        if (Current is not { } page) return;
        var name = FileNames.Safe(page.Title.Length > 0 ? page.Title : "page") + ".pdf";
        if (await (PickSavePath ?? AskWhereToSave)(name) is not { } path) return;
        var pdf = await page.PdfAsync();
        try
        {
            await File.WriteAllBytesAsync(path, pdf);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Say($"The file could not be saved.\n{e.Message}", warning: true);
        }
    }

    private async Task<string?> AskWhereToSave(string name)
    {
        var chosen = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = name,
            DefaultExtension = "pdf",
        });
        return chosen?.TryGetLocalPath();
    }
}
