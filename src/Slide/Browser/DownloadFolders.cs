using System.Runtime.InteropServices;

namespace Slide.Browser.Browser;

/// <summary>Where the user's downloads go.</summary>
public static class DownloadFolders
{
    /// <summary>The system's Downloads folder, which on Windows may have been moved.</summary>
    public static string Default()
    {
        var downloads = new Guid("374DE290-123F-4565-9164-39C4925E467B");
        if (OperatingSystem.IsWindows()
            && SHGetKnownFolderPath(ref downloads, 0, 0, out var found) == 0)
        {
            try { return Marshal.PtrToStringUni(found)!; }
            finally { Marshal.FreeCoTaskMem(found); }
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    [DllImport("shell32")]
    private static extern int SHGetKnownFolderPath(ref Guid folder, uint flags, nint token, out nint path);

    /// <summary>Shows the file in its folder. It is never opened.</summary>
    public static void Reveal(string path)
    {
        var start = new System.Diagnostics.ProcessStartInfo();
        if (OperatingSystem.IsWindows())
        {
            // Explorer reads its own command line: the quotes go after the comma. A path cannot hold one.
            (start.FileName, start.Arguments) = ("explorer.exe", $"/select,\"{path}\"");
        }
        else
        {
            start.FileName = OperatingSystem.IsMacOS() ? "open" : "xdg-open";
            if (OperatingSystem.IsMacOS()) start.ArgumentList.Add("-R");
            start.ArgumentList.Add(OperatingSystem.IsMacOS() ? path : Path.GetDirectoryName(path)!);
        }
        try { System.Diagnostics.Process.Start(start)?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { }
    }
}
