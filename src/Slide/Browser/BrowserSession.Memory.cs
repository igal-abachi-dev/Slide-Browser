using System.Diagnostics;

namespace Slide.Browser.Browser;

/// <summary>What each page costs this PC.</summary>
public sealed partial class BrowserSession
{
    /// <summary>
    /// Private memory of each page's process, in MB, by target. Empty with an engine that does not say
    /// which process holds which page.
    /// </summary>
    public async Task<Dictionary<string, int>> PageMemoryAsync()
    {
        var reply = await _cdp.SendAsync("SystemInfo.getProcessInfo").ConfigureAwait(false);
        var sizes = new Dictionary<string, int>();
        foreach (var row in reply.GetProperty("processInfo").EnumerateArray())
        {
            if (!row.TryGetProperty("targetId", out var target)) continue;
            try
            {
                using var process = Process.GetProcessById(row.GetProperty("id").GetInt32());
                sizes[target.GetString()!] = (int)(process.PrivateMemorySize64 >> 20);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { } // Just ended.
        }
        return sizes;
    }
}
