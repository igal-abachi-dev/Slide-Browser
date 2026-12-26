using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

public sealed partial class TabStrip : UserControl
{
    private static readonly TimeSpan Leaving = TimeSpan.FromMilliseconds(120);
    private const double Widest = 200, Narrowest = 72, Spacing = 4;
    /// <summary>Room kept beside the tabs: the new-tab button, and somewhere to drag the window by.</summary>
    private const double Reserved = 6 + 38 + 48;

    private readonly ObservableCollection<TabView> _shown = [];
    private (int Id, double From)? _dragging;

    public TabStrip()
    {
        InitializeComponent();
        Items.ItemsSource = _shown;
        Add.Click += (_, _) => NewRequested?.Invoke();
        Items.AddHandler(Button.ClickEvent, (_, e) =>
        {
            if (ViewOf(e.Source) is not { } view) return;
            e.Handled = true;
            CloseRequested?.Invoke(view.Id);
        });
        Items.AddHandler(PointerPressedEvent, Pressed);
        Items.AddHandler(PointerMovedEvent, Dragged);
        Items.AddHandler(PointerReleasedEvent, (_, _) => _dragging = null, RoutingStrategies.Bubble, handledEventsToo: true);
        DragArea.SizeChanged += (_, _) => Fit();
    }

    /// <summary>A tab was chosen.</summary>
    public event Action<int>? Chosen;
    public event Action<int>? CloseRequested;
    public event Action? NewRequested;
    /// <summary>A tab was dragged to another place.</summary>
    public event Action<int, int>? Moved;

    /// <summary>
    /// Changes only what differs, matching tabs by id. Replacing the list would rebuild every control
    /// on each title change, losing hover and focus.
    /// </summary>
    public void Show(IReadOnlyList<Tab> tabs)
    {
        var wanted = tabs.Select(t => t.Id).ToHashSet();
        var moves = TopLevel.GetTopLevel(this)?.Classes.Contains("motion") == true;
        for (var i = _shown.Count - 1; i >= 0; i--)
        {
            if (wanted.Contains(_shown[i].Id)) continue;
            if (moves) Leave(_shown[i]);
            else _shown.RemoveAt(i);
        }

        var at = 0;
        var added = false;
        foreach (var tab in tabs)
        {
            while (at < _shown.Count && _shown[at].IsLeaving) at++;
            var found = at;
            while (found < _shown.Count && _shown[found].Id != tab.Id) found++;
            if (found == _shown.Count)
            {
                _shown.Insert(at, new TabView(tab));
                added = true;
            }
            else
            {
                if (found != at) _shown.Move(found, at);
                _shown[at].Update(tab);
            }
            at++;
        }
        Fit();
        var active = _shown.FirstOrDefault(t => t.IsActive && !t.IsLeaving);
        if (active is not null && (added || active.Id != _active))
            Dispatcher.UIThread.Post(() => Items.ContainerFromItem(active)?.BringIntoView(), DispatcherPriority.Loaded);
        _active = active?.Id ?? 0;
    }

    private int _active;

    /// <summary>Tabs share the room there is, down to a width that still shows something, then scroll.</summary>
    private void Fit()
    {
        var room = Math.Max(Narrowest + Spacing, DragArea.Bounds.Width - Reserved);
        var count = Math.Max(1, _shown.Count(t => !t.IsLeaving));
        var width = Math.Clamp(Math.Floor(room / count) - Spacing, Narrowest, Widest);
        Scroller.MaxWidth = room;
        foreach (var view in _shown) view.Width = width;
    }

    private void Leave(TabView view)
    {
        if (view.IsLeaving) return;
        view.IsLeaving = true;
        DispatcherTimer.RunOnce(() =>
        {
            _shown.Remove(view);
            Fit();
        }, Leaving);
    }

    private static TabView? ViewOf(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>()
            .FirstOrDefault(b => b.Classes.Contains("tab"))?.DataContext as TabView;

    private void Pressed(object? sender, PointerPressedEventArgs e)
    {
        if (ViewOf(e.Source) is not { } view) return;
        var point = e.GetCurrentPoint(this);
        if (point.Properties.IsMiddleButtonPressed) CloseRequested?.Invoke(view.Id);
        else if (point.Properties.IsLeftButtonPressed)
        {
            _dragging = (view.Id, point.Position.X);
            Chosen?.Invoke(view.Id);
        }
        else return;
        e.Handled = true;
    }

    /// <summary>A tab dragged past the middle of its neighbour takes that place.</summary>
    private void Dragged(object? sender, PointerEventArgs e)
    {
        if (_dragging is not { } drag || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var x = e.GetPosition(this).X;
        if (Math.Abs(x - drag.From) < 8) return;
        var tabs = _shown.Where(t => !t.IsLeaving).ToList();
        var at = tabs.FindIndex(t => t.Id == drag.Id);
        var to = at;
        for (var i = 0; i < tabs.Count; i++)
        {
            if (Items.ContainerFromItem(tabs[i]) is not { } slot) continue;
            var middle = slot.TranslatePoint(new Point(slot.Bounds.Width / 2, 0), this)!.Value.X;
            if (i < at && x < middle) { to = i; break; }
            if (i > at && x > middle) to = i;
        }
        if (to != at) Moved?.Invoke(drag.Id, to);
    }

    public void ShowState(WindowState state) => Caption.ShowState(state);
}
