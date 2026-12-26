using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Slide.Browser.Browser;
using Slide.Browser.Engine;

namespace Slide.Browser.View;

/// <summary>Mouse, keyboard and text, passed on to the page.</summary>
public sealed partial class Viewport
{
    private const double WheelStep = 100;
    private static readonly TimeSpan HoverEvery = TimeSpan.FromMilliseconds(100);

    private readonly HashSet<PhysicalKey> _down = [];
    private InputSender? _input;
    private PageIme? _ime;
    private DomKey? _lastKey;
    private long _hovered;
    private bool _hovering;
    private int _clicks = 1;

    /// <summary>The address under the pointer, or "".</summary>
    public event Action<string>? LinkHovered;
    /// <summary>A select or date field was opened.</summary>
    public event Action<Picker>? PickRequested;
    /// <summary>Back (-1) or forward (+1) from a mouse button.</summary>
    public event Action<int>? HistoryRequested;
    /// <summary>Ctrl with the wheel: in (+1) or out (-1).</summary>
    public event Action<int>? ZoomRequested;
    /// <summary>A right click, and what is under it.</summary>
    public event Action<PageContext>? MenuRequested;
    /// <summary>Text, or a picked file, was given to the page. It now holds something of the user's.</summary>
    public event Action<PageSession>? Edited;

    internal InputSender? Input => _input;
    private string _link = "";

    private void InitializeInput()
    {
        _ime = new PageIme(this);
        AddHandler(TextInputMethodClientRequestedEvent, (_, e) => e.Client = _ime);
    }

    private void Attach(PageSession page)
    {
        _input = new InputSender(page);
        _input.Pick += picker => PickRequested?.Invoke(picker);
        _input.Copied += text => _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(text);
        _down.Clear();
        Cursor = Cursor.Default;
        SetLink("");
    }

    private (double X, double Y) InPage(PointerEventArgs e)
    {
        var at = e.GetPosition(this);
        return (at.X / Zoom, at.Y / Zoom);
    }

    private static int Buttons(PointerPointProperties p) =>
        (p.IsLeftButtonPressed ? 1 : 0) | (p.IsRightButtonPressed ? 2 : 0) | (p.IsMiddleButtonPressed ? 4 : 0);

    private static string Button(MouseButton button) => button switch
    {
        MouseButton.Right => "right",
        MouseButton.Middle => "middle",
        _ => "left",
    };

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var point = e.GetCurrentPoint(this);
        var kind = point.Properties.PointerUpdateKind;
        if (kind is PointerUpdateKind.XButton1Pressed or PointerUpdateKind.XButton2Pressed)
        {
            HistoryRequested?.Invoke(kind == PointerUpdateKind.XButton1Pressed ? -1 : 1);
            e.Handled = true;
            return;
        }
        var button = kind switch
        {
            PointerUpdateKind.RightButtonPressed => "right",
            PointerUpdateKind.MiddleButtonPressed => "middle",
            _ => "left",
        };
        _ime?.MoveTo(point.Position);
        _clicks = e.ClickCount;
        var (x, y) = InPage(e);
        _input?.Press(x, y, button, Buttons(point.Properties), _clicks, KeyMap.Modifiers(e.KeyModifiers));
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.InitialPressMouseButton is MouseButton.XButton1 or MouseButton.XButton2) return;
        var (x, y) = InPage(e);
        var button = Button(e.InitialPressMouseButton);
        _input?.Release(x, y, button, Buttons(e.GetCurrentPoint(this).Properties), _clicks,
            KeyMap.Modifiers(e.KeyModifiers));
        if (button == "right") _ = MenuAsync(x, y);
        e.Handled = true;
    }

    private async Task MenuAsync(double x, double y)
    {
        if (_page is not { } page) return;
        PageContext found;
        try { found = await page.ContextAsync(x, y); }
        catch (CdpException) { found = new PageContext("", "", "", false); }
        if (page == _page) MenuRequested?.Invoke(found);
    }

    /// <summary>Cut, copy, paste or select all, as their keys would do it.</summary>
    public void Edit(Key which)
    {
        var physical = which switch { Key.C => PhysicalKey.C, Key.X => PhysicalKey.X, Key.V => PhysicalKey.V, _ => PhysicalKey.A };
        if (_input is not { } input || KeyMap.From(which, physical, which.ToString().ToLowerInvariant()) is not { } key) return;
        var command = OperatingSystem.IsMacOS() ? Modifiers.Meta : Modifiers.Ctrl;
        if (which is Key.C or Key.X) input.Copy(key, command);
        else if (which == Key.V)
        {
            input.Paste(key, command, ReadClipboard);
            Raise(Edited);
        }
        else input.KeyDown(key, command, false);
        input.KeyUp(key, command);
        Focus();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var (x, y) = InPage(e);
        _input?.Move(x, y, Buttons(e.GetCurrentPoint(this).Properties), KeyMap.Modifiers(e.KeyModifiers));
        _ = HoverAsync(x, y);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _input?.Move(-1, -1, 0, 0);
        SetLink("");
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        e.Handled = true;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (e.Delta.Y != 0) ZoomRequested?.Invoke(Math.Sign(e.Delta.Y));
            return;
        }
        var (dx, dy) = (-e.Delta.X * WheelStep, -e.Delta.Y * WheelStep);
        // Shift turns an ordinary wheel sideways.
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && dx == 0) (dx, dy) = (dy, 0);
        var (x, y) = InPage(e);
        _input?.Wheel(x, y, dx, dy, KeyMap.Modifiers(e.KeyModifiers));
    }

    /// <summary>The cursor and link under the pointer, asked at most ten times a second.</summary>
    private async Task HoverAsync(double x, double y)
    {
        if (_hovering || _page is not { } page || Environment.TickCount64 - _hovered < HoverEvery.TotalMilliseconds)
            return;
        _hovering = true;
        _hovered = Environment.TickCount64;
        try
        {
            var (cursor, link) = await page.HoverAsync(x, y);
            if (page != _page) return;
            Cursor = Cursors.For(cursor);
            SetLink(link);
        }
        catch (CdpException) { }
        finally { _hovering = false; }
    }

    private void SetLink(string link)
    {
        if (link == _link) return;
        _link = link;
        LinkHovered?.Invoke(link);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _input is not { } input || KeyMap.From(e.Key, e.PhysicalKey, e.KeySymbol) is not { } key) return;
        var modifiers = KeyMap.Modifiers(e.KeyModifiers);
        var command = OperatingSystem.IsMacOS() ? Modifiers.Meta : Modifiers.Ctrl;
        // AltGr is Ctrl+Alt on Windows, and types characters.
        var altGr = key.Printable && (modifiers & (Modifiers.Ctrl | Modifiers.Alt)) == (Modifiers.Ctrl | Modifiers.Alt);
        if (altGr) modifiers &= ~(Modifiers.Ctrl | Modifiers.Alt);
        _lastKey = key;
        var repeat = !_down.Add(e.PhysicalKey);
        if ((modifiers & ~Modifiers.Shift) == command && e.Key is Key.C or Key.X) input.Copy(key, modifiers);
        else if ((modifiers & ~Modifiers.Shift) == command && e.Key == Key.V)
        {
            input.Paste(key, modifiers, ReadClipboard);
            Raise(Edited);
        }
        else input.KeyDown(key, modifiers, repeat);
        // A key that types is left unhandled, or its character would never arrive.
        e.Handled = !key.Printable || (modifiers & (Modifiers.Ctrl | Modifiers.Meta | Modifiers.Alt)) != 0;
    }

    private async Task<string?> ReadClipboard() =>
        TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null;

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        _down.Remove(e.PhysicalKey);
        if (_input is null || KeyMap.From(e.Key, e.PhysicalKey, e.KeySymbol) is not { } key) return;
        _input.KeyUp(key, KeyMap.Modifiers(e.KeyModifiers));
        e.Handled = true;
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled || _input is null || e.Text is not { Length: > 0 } text || text.All(char.IsControl)) return;
        // One character from the key just pressed goes as a keystroke; anything longer was composed.
        if (text.EnumerateRunes().Count() == 1 && _lastKey is { Printable: true } key)
            _input.Type(text, key, 0);
        else
            _input.Insert(text);
        Raise(Edited);
        e.Handled = true;
    }

    private void Raise(Action<PageSession>? edited)
    {
        if (_page is { } page) edited?.Invoke(page);
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _down.Clear();
    }
}
