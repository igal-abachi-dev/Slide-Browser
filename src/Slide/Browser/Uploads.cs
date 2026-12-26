using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Slide.Browser.Browser;

/// <summary>
/// Copies of the files the user picked. The processes that run pages may not read the user's files,
/// so what is uploaded is first put where they can, and nothing else is.
/// </summary>
internal sealed class Uploads : IDisposable
{
    private readonly string _mine;
    private int _count;

    public Uploads(string root)
    {
        _mine = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Sweep(root);
    }

    /// <summary>Where the engine is to read each of them. Throws when one cannot be copied.</summary>
    public IReadOnlyList<string> Stage(IReadOnlyList<string> paths)
    {
        if (!OperatingSystem.IsWindows()) return paths;
        LetRead(Directory.CreateDirectory(_mine));
        var staged = new List<string>(paths.Count);
        foreach (var path in paths)
        {
            var folder = Directory.CreateDirectory(Path.Combine(_mine, Interlocked.Increment(ref _count).ToString())).FullName;
            var copy = Path.Combine(folder, Path.GetFileName(path));
            // A spreadsheet that is still open elsewhere must upload all the same.
            using var from = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var to = File.Create(copy);
            from.CopyTo(to);
            staged.Add(copy);
        }
        return staged;
    }

    /// <summary>Restricted processes may read what is put in this folder.</summary>
    [SupportedOSPlatform("windows")]
    private static void LetRead(DirectoryInfo folder)
    {
        var security = folder.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.RestrictedCodeSid, null),
            FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        folder.SetAccessControl(security);
    }

    /// <summary>What a run that did not end properly left behind.</summary>
    private static void Sweep(string root)
    {
        try
        {
            if (!Directory.Exists(root)) return;
            foreach (var folder in Directory.GetDirectories(root))
                if (Directory.GetLastWriteTimeUtc(folder) < DateTime.UtcNow.AddDays(-2)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_mine)) Directory.Delete(_mine, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
