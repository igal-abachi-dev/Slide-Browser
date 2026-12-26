namespace Slide.Browser.Browser;

public enum DownloadState
{
    Running,
    /// <summary>A program: here, but not in the download folder until the user says so.</summary>
    Waiting,
    Done,
    Cancelled,
    Failed,
}

/// <summary>One file a page sent.</summary>
public sealed class Download
{
    public required string Id { get; init; }
    public required string Url { get; init; }
    /// <summary>The page's suggestion, made safe to be a file name.</summary>
    public required string Name { get; init; }
    public DownloadState State { get; internal set; }
    public long Received { get; internal set; }
    /// <summary>Zero when the server did not say.</summary>
    public long Total { get; internal set; }
    /// <summary>Where the file is: staged while waiting, in the download folder once done.</summary>
    public string Path { get; internal set; } = "";
}
