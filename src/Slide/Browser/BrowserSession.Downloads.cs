using System.Text.Json;

namespace Slide.Browser.Browser;

public sealed partial class BrowserSession
{
    /// <summary>News of a download, to be handed to <see cref="Downloads.Handle"/>.</summary>
    public event Action<string, JsonElement>? Downloading;

    /// <summary>Has the engine write downloads into a folder, each under its id.</summary>
    public Task SetDownloadFolderAsync(string folder) => _cdp.SendAsync("Browser.setDownloadBehavior", p =>
    {
        p.WriteString("behavior", "allowAndName");
        p.WriteString("downloadPath", folder);
        p.WriteBoolean("eventsEnabled", true);
    });

    public Task CancelDownloadAsync(string id) => _cdp.SendAsync("Browser.cancelDownload", p => p.WriteString("guid", id));
}
