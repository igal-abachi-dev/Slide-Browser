namespace Slide.Browser.Browser;

/// <summary>One slide as the UI shows it. <see cref="Id"/> stays the same for the life of the tab.</summary>
public sealed record Tab(int Id, string Title, string Url, bool IsActive = false,
    bool IsLoading = false, bool IsCracked = false, bool IsSuspended = false,
    int MemoryMb = 0);
