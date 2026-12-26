namespace Slide.Browser.Browser;

internal static partial class Scripts
{
    public const string ForgetStorage = """
        (async () => {
          try { localStorage.clear(); sessionStorage.clear(); } catch {}
          try { for (const db of await indexedDB.databases()) indexedDB.deleteDatabase(db.name); } catch {}
          try { for (const key of await caches.keys()) await caches.delete(key); } catch {}
          return true;
        })()
        """;
}
