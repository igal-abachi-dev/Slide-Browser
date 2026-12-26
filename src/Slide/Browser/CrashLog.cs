using System.Text.RegularExpressions;

namespace Slide.Browser.Browser;

/// <summary>
/// What went wrong, in a small file on this PC. Nothing sends it anywhere, and web addresses are left
/// out of it.
/// </summary>
internal static partial class CrashLog
{
    private const int Largest = 256 * 1024;
    private static readonly Lock Gate = new();

    public static void Write(string folder, string what)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, "crash.log");
                // One earlier file is kept, so the newest entries are never the ones thrown away.
                if (File.Exists(path) && new FileInfo(path).Length > Largest) File.Move(path, path + ".old", overwrite: true);
                var said = Address().Replace(what.Length > 4000 ? what[..4000] : what, "<address>");
                File.AppendAllText(path, $"{DateTime.UtcNow:u} {said}{Environment.NewLine}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Never a reason to fail.
    }

    [GeneratedRegex(@"[a-z][a-z0-9+.-]*://[^\s""']+", RegexOptions.IgnoreCase)]
    private static partial Regex Address();
}
