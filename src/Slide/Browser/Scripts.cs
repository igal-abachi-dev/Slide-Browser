using System.Text.Json;

namespace Slide.Browser.Browser;

/// <summary>The small scripts Slide runs in a page, in a world of their own where it matters.</summary>
internal static partial class Scripts
{
    /// <summary><paramref name="text"/> as a JavaScript string.</summary>
    public static string Literal(string text) => "\"" + JsonEncodedText.Encode(text.WellFormed()) + "\"";

    /// <summary>The element at a point, looking into frames of the same site. Leaves x and y in its document.</summary>
    private const string Find = """
        let d = document, e = d.elementFromPoint(x, y), ox = 0, oy = 0;
        while (e && e.tagName === 'IFRAME') {
          let inner = null; try { inner = e.contentDocument; } catch {}
          if (!inner) break;
          const r = e.getBoundingClientRect(); ox += r.left + e.clientLeft; oy += r.top + e.clientTop;
          d = inner; e = d.elementFromPoint(x - ox, y - oy);
        }
        """;

    /// <summary>[cursor, link address] under a point.</summary>
    public static string Hover(double x, double y) => FormattableString.Invariant($$"""
        ((x, y) => {
          {{Find}}
          if (!e) return ['', ''];
          const a = e.closest('a[href], area[href]');
          let c = d.defaultView.getComputedStyle(e).cursor;
          if (c === 'auto') {
            if (a) c = 'pointer';
            else if (e.matches('textarea, [contenteditable=""], [contenteditable="true"], input:not([type=button],[type=submit],[type=reset],[type=checkbox],[type=radio],[type=range],[type=color],[type=file],[type=image])')) c = 'text';
            else for (const n of e.childNodes) {
              if (n.nodeType !== 3 || !n.textContent.trim()) continue;
              const range = d.createRange(); range.selectNodeContents(n);
              for (const r of range.getClientRects())
                if (x - ox >= r.left && x - ox <= r.right && y - oy >= r.top && y - oy <= r.bottom) c = 'text';
            }
          }
          return [c, a ? a.href : ''];
        })({{x}}, {{y}})
        """);

    /// <summary>[link, picture, selected text, editable] under a point. A password is never read.</summary>
    public static string ContextAt(double x, double y) => FormattableString.Invariant($$"""
        ((x, y) => {
          {{Find}}
          if (!e) return ['', '', '', false];
          const a = e.closest('a[href], area[href]'), img = e.closest('img');
          const field = e.closest('input, textarea, [contenteditable=""], [contenteditable="true"]');
          let chosen = String(d.getSelection ? d.getSelection() : '');
          if (field && typeof field.selectionStart === 'number')
            chosen = field.type === 'password' ? '' : field.value.substring(field.selectionStart, field.selectionEnd);
          const editable = !!field && !field.readOnly && !field.disabled
            && !/^(button|submit|reset|checkbox|radio|range|color|file|image)$/.test(field.type || '');
          return [a ? String(a.href) : '', img ? String(img.currentSrc || img.src) : '', chosen.slice(0, 4000), editable];
        })({{x}}, {{y}})
        """);

    /// <summary>A select or date-like field at a point, which the engine cannot open by itself.</summary>
    public static string PickerAt(double x, double y) => FormattableString.Invariant($$"""
        ((x, y) => {
          {{Find}}
          {{Describe}}
        })({{x}}, {{y}})
        """);

    /// <summary>The same for the field that has the keyboard.</summary>
    public const string PickerFocused = """
        (() => {
          let e = document.activeElement, ox = 0, oy = 0;
          while (e && e.tagName === 'IFRAME') {
            const r = e.getBoundingClientRect(); ox += r.left; oy += r.top;
            try { e = e.contentDocument.activeElement; } catch { return null; }
          }
        """ + Describe + "})()";

    private const string Describe = """
          if (!e) return null;
          e = e.closest('select, input');
          if (!e || e.disabled || e.readOnly) return null;
          const select = e.tagName === 'SELECT';
          if (select ? e.multiple || e.size > 1 : !['date', 'time', 'month', 'week', 'datetime-local', 'color'].includes(e.type)) return null;
          e.focus();
          globalThis.slidePicked = e;
          const r = e.getBoundingClientRect();
          return { kind: select ? 'select' : e.type, value: e.value, index: select ? e.selectedIndex : -1,
            left: r.left + ox, bottom: r.bottom + oy, width: r.width,
            options: select ? [...e.options].map(o => [o.label, o.disabled || (o.parentElement.disabled === true)]) : [] };
        """;

    public static string Choose(int index) => FormattableString.Invariant($$"""
        (() => { const e = globalThis.slidePicked; if (!e || e.selectedIndex === {{index}}) return;
          e.selectedIndex = {{index}};
          e.dispatchEvent(new Event('input', { bubbles: true })); e.dispatchEvent(new Event('change', { bubbles: true })); })()
        """);

    public static string SetValue(string value) => $$"""
        (() => { const e = globalThis.slidePicked; if (!e) return;
          e.value = {{Literal(value)}};
          e.dispatchEvent(new Event('input', { bubbles: true })); e.dispatchEvent(new Event('change', { bubbles: true })); })()
        """;

    /// <summary>Notes the next key, to learn afterwards whether the page took it for itself.</summary>
    public const string WatchKey = """
        globalThis.slideKey = null;
        globalThis.slideWatching ||= (addEventListener('keydown', e => globalThis.slideKey = e, true), true);
        1
        """;

    /// <summary>The engine does not scroll for the keyboard, so Slide does, unless a field or the page wants the key.</summary>
    public static string ScrollFor(string key, bool shift) => $$"""
        ((key, shift) => {
          if (globalThis.slideKey?.defaultPrevented) return;
          let t = document.activeElement;
          if (t && (t.isContentEditable || t.matches('input, textarea, select, iframe'))) return;
          if (key === ' ' && t && t.matches('button, summary, [role=button]')) return;
          const page = innerHeight * 0.875;
          const [dx, dy] = { ArrowDown: [0, 40], ArrowUp: [0, -40], ArrowLeft: [-40, 0], ArrowRight: [40, 0],
            PageDown: [0, page], PageUp: [0, -page], ' ': [0, shift ? -page : page], Home: [0, -1e9], End: [0, 1e9] }[key];
          for (; t && t !== document.body && t !== document.documentElement; t = t.parentElement)
            if (/auto|scroll/.test(getComputedStyle(t).overflowY) && t.scrollHeight > t.clientHeight) break;
          (t && t !== document.body && t !== document.documentElement ? t : window).scrollBy(dx, dy);
        })({{Literal(key)}}, {{(shift ? "true" : "false")}})
        """;

    /// <summary>What the page has on its own clipboard, emptying it so the next copy is noticed.</summary>
    public const string TakeClipboard =
        "navigator.clipboard.readText().then(t => t ? navigator.clipboard.writeText('').then(() => t) : '')";

    public static string PutClipboard(string text) => $"navigator.clipboard.writeText({Literal(text)})";
}
