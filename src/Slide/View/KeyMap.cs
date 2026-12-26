using Avalonia.Input;
using Slide.Browser.Browser;

namespace Slide.Browser.View;

/// <summary>Avalonia's keys as a page knows them.</summary>
internal static class KeyMap
{
    public static int Modifiers(KeyModifiers keys) =>
        (keys.HasFlag(KeyModifiers.Alt) ? Browser.Modifiers.Alt : 0) |
        (keys.HasFlag(KeyModifiers.Control) ? Browser.Modifiers.Ctrl : 0) |
        (keys.HasFlag(KeyModifiers.Meta) ? Browser.Modifiers.Meta : 0) |
        (keys.HasFlag(KeyModifiers.Shift) ? Browser.Modifiers.Shift : 0);

    /// <summary>Null for a key an input method or a dead key is still composing with.</summary>
    public static DomKey? From(Key key, PhysicalKey physical, string? symbol)
    {
        if (key is Key.None or Key.ImeProcessed or Key.DeadCharProcessed or Key.ImeConvert or Key.ImeNonConvert) return null;
        var name = key switch
        {
            Key.Back => "Backspace", Key.Tab => "Tab", Key.Return => "Enter", Key.Escape => "Escape",
            Key.Left => "ArrowLeft", Key.Right => "ArrowRight", Key.Up => "ArrowUp", Key.Down => "ArrowDown",
            Key.PageUp => "PageUp", Key.PageDown => "PageDown", Key.Home => "Home", Key.End => "End",
            Key.Insert => "Insert", Key.Delete => "Delete", Key.CapsLock => "CapsLock", Key.Apps => "ContextMenu",
            Key.LeftShift or Key.RightShift => "Shift",
            Key.LeftCtrl or Key.RightCtrl => "Control",
            Key.LeftAlt or Key.RightAlt => "Alt",
            Key.LWin or Key.RWin => "Meta",
            >= Key.F1 and <= Key.F24 => "F" + (key - Key.F1 + 1),
            _ when symbol is { Length: > 0 } && !char.IsControl(symbol[0]) => symbol,
            // With Ctrl held there is no symbol, but shortcuts still name their letter.
            >= Key.A and <= Key.Z => ((char)('a' + (key - Key.A))).ToString(),
            >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
            Key.Space => " ",
            _ => "Unidentified",
        };
        return new DomKey(name, Code(physical), Number(key));
    }

    /// <summary>The DOM's name for the key's place on the keyboard.</summary>
    private static string Code(PhysicalKey physical)
    {
        if (physical == PhysicalKey.None) return "";
        var name = physical.ToString();
        if (name.Length == 1) return "Key" + name;
        return name.Replace("NumPad", "Numpad", StringComparison.Ordinal);
    }

    /// <summary>The Windows virtual key number, which old pages read as <c>keyCode</c>.</summary>
    private static int Number(Key key) => key switch
    {
        >= Key.A and <= Key.Z => 'A' + (key - Key.A),
        >= Key.D0 and <= Key.D9 => '0' + (key - Key.D0),
        >= Key.NumPad0 and <= Key.NumPad9 => 96 + (key - Key.NumPad0),
        >= Key.F1 and <= Key.F24 => 112 + (key - Key.F1),
        Key.Back => 8, Key.Tab => 9, Key.Return => 13, Key.LeftShift or Key.RightShift => 16,
        Key.LeftCtrl or Key.RightCtrl => 17, Key.LeftAlt or Key.RightAlt => 18, Key.Pause => 19, Key.CapsLock => 20,
        Key.Escape => 27, Key.Space => 32, Key.PageUp => 33, Key.PageDown => 34, Key.End => 35, Key.Home => 36,
        Key.Left => 37, Key.Up => 38, Key.Right => 39, Key.Down => 40, Key.Insert => 45, Key.Delete => 46,
        Key.LWin => 91, Key.RWin => 92, Key.Apps => 93, Key.Multiply => 106, Key.Add => 107, Key.Subtract => 109,
        Key.Decimal => 110, Key.Divide => 111, Key.OemSemicolon => 186, Key.OemPlus => 187, Key.OemComma => 188,
        Key.OemMinus => 189, Key.OemPeriod => 190, Key.OemQuestion => 191, Key.OemTilde => 192,
        Key.OemOpenBrackets => 219, Key.OemPipe => 220, Key.OemCloseBrackets => 221, Key.OemQuotes => 222,
        _ => 0,
    };
}
