namespace Slide.Browser.Browser;

internal static partial class Scripts
{
    /// <summary>
    /// The plain fields whose text differs from what the page gave them. Never passwords, card numbers,
    /// one-time codes or anything named like a secret.
    /// </summary>
    public const string TypedFields = """
        (() => {
          const kinds = ['text', 'search', 'email', 'url', 'tel', 'number', 'date', 'time', 'datetime-local', 'month', 'week'];
          const secret = /passw|passcode|secret|token|\bpin\b|otp|cvv|cvc|iban|card|account.?n/i, out = [];
          let size = 0;
          document.querySelectorAll('input,textarea').forEach((e, i) => {
            if (e.tagName === 'INPUT' && !kinds.includes(e.type)) return;
            if (/^cc-|one-time-code|password/.test(e.getAttribute('autocomplete') || '')) return;
            if (secret.test((e.name || '') + ' ' + (e.id || ''))) return;
            if (!e.value || e.value === e.defaultValue || out.length >= 200 || size > 200000) return;
            out.push([e.id, e.name, i, e.value.slice(0, 20000)]);
            size += e.value.length;
          });
          return JSON.stringify(out);
        })()
        """;

    /// <summary>Puts the fields back where they are still empty or as the page gave them, and tells the page.</summary>
    public static string PutBack(string fields) => FormattableString.Invariant($$"""
        (saved => {
          const all = document.querySelectorAll('input,textarea');
          let put = 0;
          for (const [id, name, i, value] of JSON.parse(saved)) {
            let e = id ? document.getElementById(id) : null;
            if (!e && all[i] && (all[i].name || '') === name) e = all[i];
            if (!e || !/^(INPUT|TEXTAREA)$/.test(e.tagName) || e.type === 'password' || e.value !== e.defaultValue) continue;
            const kind = e.tagName === 'TEXTAREA' ? HTMLTextAreaElement : HTMLInputElement;
            Object.getOwnPropertyDescriptor(kind.prototype, 'value').set.call(e, value);
            e.dispatchEvent(new Event('input', { bubbles: true }));
            e.dispatchEvent(new Event('change', { bubbles: true }));
            put++;
          }
          return put;
        })({{Literal(fields)}})
        """);
}
