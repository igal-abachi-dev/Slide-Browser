namespace Slide.Browser.Browser;

/// <summary>A key as the page knows it: DOM <c>key</c> and <c>code</c>, and the Windows key number.</summary>
public readonly record struct DomKey(string Key, string Code, int Number)
{
    /// <summary>It types a character, which arrives on its own.</summary>
    public bool Printable => Key.Length == 1 || (Key.Length == 2 && char.IsSurrogatePair(Key, 0));
}

/// <summary>A question a page is waiting on.</summary>
public sealed record PageDialog(string Kind, string Message, string DefaultText);

/// <summary>Modifier bits as DevTools counts them.</summary>
public static class Modifiers
{
    public const int Alt = 1, Ctrl = 2, Meta = 4, Shift = 8;
}

public sealed partial class PageSession
{
    private static readonly TimeSpan InputTimeout = TimeSpan.FromSeconds(10);

    /// <summary>A pointer move, press or release, at a point of the page in its own pixels.</summary>
    public Task MouseAsync(string type, double x, double y, string button = "none", int buttons = 0,
        int clicks = 0, int modifiers = 0)
    {
        if (type == "mousePressed") Acted();
        return _cdp.SendAsync("Input.dispatchMouseEvent", p =>
        {
            p.WriteString("type", type);
            p.WriteNumber("x", x);
            p.WriteNumber("y", y);
            p.WriteString("button", button);
            p.WriteNumber("buttons", buttons);
            p.WriteNumber("clickCount", clicks);
            p.WriteNumber("modifiers", modifiers);
        }, Session, InputTimeout);
    }

    /// <summary>A wheel turn at a point of the page.</summary>
    public Task WheelAsync(double x, double y, double deltaX, double deltaY, int modifiers = 0) =>
        _cdp.SendAsync("Input.dispatchMouseEvent", p =>
        {
            p.WriteString("type", "mouseWheel");
            p.WriteNumber("x", x);
            p.WriteNumber("y", y);
            p.WriteNumber("deltaX", deltaX);
            p.WriteNumber("deltaY", deltaY);
            p.WriteNumber("modifiers", modifiers);
        }, Session, InputTimeout);

    /// <summary>One step of a key: <c>rawKeyDown</c>, <c>keyDown</c>, <c>char</c> or <c>keyUp</c>.</summary>
    public Task KeyAsync(string type, DomKey key, int modifiers = 0, string? text = null, bool repeat = false)
    {
        if (type != "keyUp" && key.Key != "Escape")
        {
            Acted();
            TypedSince = true;
            if (Changes(type, key, modifiers)) Edited();
        }
        return _cdp.SendAsync("Input.dispatchKeyEvent", p =>
        {
            p.WriteString("type", type);
            p.WriteString("key", key.Key);
            p.WriteString("code", key.Code);
            p.WriteNumber("windowsVirtualKeyCode", key.Number);
            p.WriteNumber("modifiers", modifiers);
            p.WriteBoolean("autoRepeat", repeat);
            if (text is not null) p.WriteString("text", text.WellFormed());
        }, Session, InputTimeout);
    }

    /// <summary>Text from an input method, as one piece.</summary>
    private static bool Changes(string type, DomKey key, int modifiers) =>
        type == "char" || key.Key is "Backspace" or "Delete" or "Enter"
        || (modifiers & (Modifiers.Ctrl | Modifiers.Meta)) != 0 && key.Key.ToLowerInvariant() is "x" or "v" or "z" or "y";

    public Task InsertTextAsync(string text)
    {
        TypedSince = true;
        Edited();
        return _cdp.SendAsync("Input.insertText", p => p.WriteString("text", text.WellFormed()), Session, InputTimeout);
    }

    /// <summary>Gives the files the user picked to the file input that asked.</summary>
    public async Task SetFilesAsync(long node, IReadOnlyList<string> paths)
    {
        Edited();
        var readable = Uploads is { } uploads ? await Task.Run(() => uploads.Stage(paths)).ConfigureAwait(false) : paths;
        await _cdp.SendAsync("DOM.setFileInputFiles", p =>
        {
            p.WriteStartArray("files");
            // The engine takes the file's name as what follows the last forward slash.
            foreach (var path in readable) p.WriteStringValue(path.Replace('\\', '/'));
            p.WriteEndArray();
            p.WriteNumber("backendNodeId", node);
        }, Session).ConfigureAwait(false);
    }

    public Task AnswerDialogAsync(bool accept, string? text = null) =>
        _cdp.SendAsync("Page.handleJavaScriptDialog", p =>
        {
            p.WriteBoolean("accept", accept);
            if (text is not null) p.WriteString("promptText", text.WellFormed());
        }, Session);
}
