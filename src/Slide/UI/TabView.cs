using System.ComponentModel;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>What one tab's controls are bound to. It changes in place, so the controls stay.</summary>
public sealed class TabView(Tab tab) : INotifyPropertyChanged
{
    /// <summary>Where a tab is marked, softly and then plainly. A usual page holds about 135 MB.</summary>
    public const int HeavyMb = 256, VeryHeavyMb = 512;

    private Tab _tab = tab;
    private bool _leaving;
    private double _width = 200;

    public event PropertyChangedEventHandler? PropertyChanged;

    public int Id => _tab.Id;
    public string Title => _tab.Title;
    public bool IsActive => _tab.IsActive;
    public bool IsLoading => _tab.IsLoading;
    public bool IsCracked => _tab.IsCracked;
    public bool IsSuspended => _tab.IsSuspended;
    public bool IsHeavy => _tab.MemoryMb >= HeavyMb;
    public bool IsVeryHeavy => _tab.MemoryMb >= VeryHeavyMb;
    public string Hint => IsSuspended ? $"{Title} (suspended to save memory)"
        : _tab.MemoryMb == 0 ? Title
        : $"{Title}\nUsing {_tab.MemoryMb} MB of memory{(IsHeavy ? ". Close it to free memory." : "")}";

    /// <summary>The room this tab has, when many share the strip.</summary>
    public double Width
    {
        get => _width;
        set
        {
            if (_width == value) return;
            _width = value;
            Raise(nameof(Width));
        }
    }

    /// <summary>Closed, and fading out before its controls go.</summary>
    public bool IsLeaving
    {
        get => _leaving;
        set
        {
            _leaving = value;
            Raise(nameof(IsLeaving));
        }
    }

    public void Update(Tab next)
    {
        var last = _tab;
        _tab = next;
        if (last.Title != next.Title) Raise(nameof(Title));
        if (last.Title != next.Title || last.IsSuspended != next.IsSuspended || last.MemoryMb != next.MemoryMb) Raise(nameof(Hint));
        if (last.MemoryMb != next.MemoryMb)
        {
            Raise(nameof(IsHeavy));
            Raise(nameof(IsVeryHeavy));
        }
        if (last.IsSuspended != next.IsSuspended) Raise(nameof(IsSuspended));
        if (last.IsActive != next.IsActive) Raise(nameof(IsActive));
        if (last.IsLoading != next.IsLoading) Raise(nameof(IsLoading));
        if (last.IsCracked != next.IsCracked) Raise(nameof(IsCracked));
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
