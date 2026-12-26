using Microsoft.Data.Sqlite;
using Slide.Browser.Browser;

namespace Slide.Browser.Data;

/// <summary>The user's own things, in one folder: settings and what is remembered.</summary>
public sealed class Profile : IAsyncDisposable
{
    private readonly FileStream? _claim;

    private Profile(string folder, Store? store, FileStream? claim) =>
        (Folder, Store, _claim, Settings) = (folder, store, claim, Settings.Load(Path.Combine(folder, "settings.json")));

    public string Folder { get; }
    public Settings Settings { get; private set; }
    /// <summary>Null when the file cannot be used; Slide then remembers nothing.</summary>
    public Store? Store { get; }
    /// <summary>Only one window at a time keeps the list of open tabs: the first.</summary>
    public bool OwnsTabs => _claim is not null;

    /// <summary>SLIDE_PROFILE moves it, for tests and scripts.</summary>
    public static string DefaultFolder => Environment.GetEnvironmentVariable("SLIDE_PROFILE") is { Length: > 0 } folder
        ? folder
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Slide");

    /// <summary>Takes new settings and writes them down.</summary>
    public void Update(Settings settings)
    {
        Settings = settings;
        try { settings.Save(Path.Combine(Folder, "settings.json")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // They hold for this run.
    }

    public static Profile Open(string folder)
    {
        Store? store = null;
        FileStream? claim = null;
        try
        {
            Directory.CreateDirectory(folder);
            store = Store.Open(Path.Combine(folder, "slide.db"));
            claim = new FileStream(Path.Combine(folder, "slide.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException)
        {
            // Another window has the claim, or the folder is not ours to write.
        }
        return new Profile(folder, store, claim);
    }

    public async ValueTask DisposeAsync()
    {
        // The window waits for this on its own thread, so nothing here may come back to it.
        if (Store is not null) await Store.DisposeAsync().ConfigureAwait(false);
        _claim?.Dispose();
    }
}
