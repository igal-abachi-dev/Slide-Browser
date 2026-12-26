using Slide.Browser.Browser;
using Slide.Browser.Engine;

namespace Slide.Browser.View;

/// <summary>
/// One page's input, sent in the order it happened. Moves and wheel turns that wait are merged;
/// presses and keys never are. All members are used from the UI thread.
/// </summary>
internal sealed class InputSender(PageSession page)
{
    private sealed class Pointing
    {
        public double X, Y, DeltaX, DeltaY;
        public int Buttons, Modifiers;
    }

    private Task _last = Task.CompletedTask;
    private Pointing? _moving, _wheeling;
    private bool _swallow;

    /// <summary>A select or date field was pressed; the press stays here.</summary>
    public event Action<Picker>? Pick;
    /// <summary>The page copied text.</summary>
    public event Action<string>? Copied;

    /// <summary>Everything asked for so far has been sent and answered.</summary>
    public Task Idle => _last;

    public void Move(double x, double y, int buttons, int modifiers)
    {
        _wheeling = null;
        if (_moving is { } waiting)
        {
            (waiting.X, waiting.Y, waiting.Buttons, waiting.Modifiers) = (x, y, buttons, modifiers);
            return;
        }
        var next = _moving = new Pointing { X = x, Y = y, Buttons = buttons, Modifiers = modifiers };
        Queue(async () =>
        {
            if (_moving == next) _moving = null;
            await page.MouseAsync("mouseMoved", next.X, next.Y, "none", next.Buttons, modifiers: next.Modifiers);
        });
    }

    public void Wheel(double x, double y, double deltaX, double deltaY, int modifiers)
    {
        _moving = null;
        if (_wheeling is { } waiting)
        {
            (waiting.X, waiting.Y) = (x, y);
            waiting.DeltaX += deltaX;
            waiting.DeltaY += deltaY;
            return;
        }
        var next = _wheeling = new Pointing { X = x, Y = y, DeltaX = deltaX, DeltaY = deltaY, Modifiers = modifiers };
        Queue(async () =>
        {
            if (_wheeling == next) _wheeling = null;
            await page.WheelAsync(next.X, next.Y, next.DeltaX, next.DeltaY, next.Modifiers);
        });
    }

    public void Press(double x, double y, string button, int buttons, int clicks, int modifiers) => Then(async () =>
    {
        if (button == "left" && modifiers == 0 && await page.PickerAsync(Scripts.PickerAt(x, y)) is { } picker)
        {
            _swallow = true;
            Pick?.Invoke(picker);
            return;
        }
        await page.MouseAsync("mousePressed", x, y, button, buttons, clicks, modifiers);
    });

    public void Release(double x, double y, string button, int buttons, int clicks, int modifiers) => Then(async () =>
    {
        if (_swallow) { _swallow = false; return; }
        await page.MouseAsync("mouseReleased", x, y, button, buttons, clicks, modifiers);
        _ = CopyOutAsync(TimeSpan.FromMilliseconds(100)); // A "copy" button on the page.
    });

    public void KeyDown(DomKey key, int modifiers, bool repeat) => Then(async () =>
    {
        var plain = (modifiers & (Modifiers.Ctrl | Modifiers.Alt | Modifiers.Meta)) == 0;
        // Space, or Alt+Down, opens a select or date field, as in other browsers.
        if ((plain && key.Key == " " || modifiers == Modifiers.Alt && key.Key == "ArrowDown")
            && await page.PickerAsync(Scripts.PickerFocused) is { } picker)
        {
            Pick?.Invoke(picker);
            return;
        }
        var scrolls = plain && key.Key is " " or "ArrowUp" or "ArrowDown" or "ArrowLeft" or "ArrowRight"
            or "PageUp" or "PageDown" or "Home" or "End";
        if (scrolls) await page.EvaluateAsync(Scripts.WatchKey, ownWorld: true);
        // Enter brings its own character; the others get theirs from the keyboard layout.
        if (key.Key == "Enter") await page.KeyAsync("keyDown", key, modifiers, "\r", repeat);
        else await page.KeyAsync("rawKeyDown", key, modifiers, repeat: repeat);
        if (scrolls) await page.EvaluateAsync(Scripts.ScrollFor(key.Key, (modifiers & Modifiers.Shift) != 0), ownWorld: true);
    });

    public void KeyUp(DomKey key, int modifiers) => Then(() => page.KeyAsync("keyUp", key, modifiers));

    /// <summary>One typed character, as the page's key handlers expect to see it.</summary>
    public void Type(string character, DomKey key, int modifiers) =>
        Then(() => page.KeyAsync("char", key with { Key = character }, modifiers, character));

    /// <summary>Text composed by an input method, or typed with a dead key.</summary>
    public void Insert(string text) => Then(() => page.InsertTextAsync(text));

    /// <summary>Ctrl+C or Ctrl+X: the page does it on its own clipboard, and we take the result.</summary>
    public void Copy(DomKey key, int modifiers) => Then(async () =>
    {
        await page.KeyAsync("rawKeyDown", key, modifiers);
        await CopyOutAsync(TimeSpan.Zero);
    });

    /// <summary>The system's text goes on the page's clipboard, so that the page gets a real paste.</summary>
    public void Paste(DomKey key, int modifiers, Func<Task<string?>> read) => Then(async () =>
    {
        if (await read() is not { Length: > 0 } text) return;
        await page.EvaluateAsync(Scripts.PutClipboard(text));
        await page.KeyAsync("rawKeyDown", key, modifiers);
        await page.TakeClipboardAsync(); // So that what we put there is not copied back.
    });

    public void Choose(int index) => Then(() => page.EvaluateAsync(Scripts.Choose(index), ownWorld: true));
    public void SetValue(string value) => Then(() => page.EvaluateAsync(Scripts.SetValue(value), ownWorld: true));

    private async Task CopyOutAsync(TimeSpan after)
    {
        try
        {
            if (after > TimeSpan.Zero) await Task.Delay(after);
            if (await page.TakeClipboardAsync() is { Length: > 0 } text) Copied?.Invoke(text);
        }
        catch (CdpException) { } // The page has moved on.
    }

    private void Then(Func<Task> step)
    {
        // Moves and turns after this must not join ones from before it.
        _moving = null;
        _wheeling = null;
        Queue(step);
    }

    private void Queue(Func<Task> step) => _last = After(_last, step);

    private static async Task After(Task before, Func<Task> step)
    {
        await before;
        try { await step(); }
        catch (Exception e) when (e is CdpException or InvalidOperationException or KeyNotFoundException)
        {
            // The page is closing or navigating. Later input must still go.
        }
    }
}
