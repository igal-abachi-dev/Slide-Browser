namespace Slide.Browser.Browser;

/// <summary>
/// One slide: its page in the engine, once there is one, and what is needed to show it meanwhile.
/// </summary>
public sealed class PageTab(int id)
{
    public int Id { get; } = id;
    public PageSession? Page { get; internal set; }
    /// <summary>Windows this page tried to open unasked.</summary>
    public List<string> Blocked { get; } = [];
    /// <summary>A question the page is waiting on, or null.</summary>
    public PageDialog? Dialog { get; set; }
    /// <summary>Where the slide was, while its page is being asked to close.</summary>
    internal int? ClosingFrom { get; set; }
    /// <summary>The slide whose page opened this one, to go back to when it closes.</summary>
    public PageTab? Opener { get; internal set; }
    /// <summary>Its page was opened by a script, which may still hold on to it.</summary>
    internal bool Scripted { get; init; }
    /// <summary>When it was last on the stage, or was made.</summary>
    internal long LastShown { get; set; } = Environment.TickCount64;
    /// <summary>What its page's process holds, in MB; 0 when it has none or it is not known yet.</summary>
    public int MemoryMb { get; internal set; }
    /// <summary>Its page was given back to save memory, and comes when the tab is shown.</summary>
    public bool Suspended { get; internal set; }
    /// <summary>Its page is being closed for that.</summary>
    internal bool Suspending { get; set; }
    /// <summary>Where to scroll a suspended tab's page when it is back.</summary>
    internal double ScrollTop { get; set; }
    /// <summary>Where to go when the page arrives.</summary>
    public string StartUrl { get; internal set; } = "about:blank";
    /// <summary>What a restored slide was called, until its page says.</summary>
    public string SavedTitle { get; internal set; } = "";
    /// <summary>The page as last seen, compressed, shown at once on coming back to it.</summary>
    public byte[]? Picture { get; set; }
    /// <summary>The fields last typed into, and on which address.</summary>
    internal (string Url, string Fields)? Typed { get; set; }
    /// <summary>What a page that was lost had typed into it, offered back.</summary>
    internal (string Url, string Fields)? Lost { get; set; }
    /// <summary>Counts the pages the tab has given up, so that one arriving late is not taken.</summary>
    internal int Generation { get; set; }
    /// <summary>Done when the tab has its page, or has failed to get one.</summary>
    public Task Loaded { get; internal set; } = Task.CompletedTask;
    /// <summary>Why the tab has no page, or null.</summary>
    public string? Failure { get; internal set; }

    public string Url => Page?.Url ?? StartUrl;
    public bool IsLoading => Page?.IsLoading ?? (!Loaded.IsCompleted && StartUrl != "about:blank");
    public string? Error => Failure ?? Page?.Error;

    /// <summary>What the slide is called.</summary>
    public string Name
    {
        get
        {
            var title = Page?.Title ?? "";
            if (title.Length == 0 && Url == StartUrl) title = SavedTitle;
            return title.Length > 0 && title != "about:blank" ? title
                : IsLoading ? "Loading…" : Url == "about:blank" ? "New slide" : Url;
        }
    }

    /// <summary>How the tab strip draws it.</summary>
    public Tab Show(bool active) =>
        new(Id, Name, Url, active, IsLoading, Error is not null, Suspended, Page is null ? 0 : MemoryMb);
}
