namespace Slide.Browser.Browser;

internal static partial class Scripts
{
    /// <summary>Whether a field, here or in a frame we may read, differs from what the page gave it.</summary>
    public const string AnyFieldChanged = """
        (() => {
          const chosen = e => {
            const all = [...e.options];
            if (all.some(o => o.defaultSelected)) return all.some(o => o.selected !== o.defaultSelected);
            return e.multiple ? all.some(o => o.selected) : e.selectedIndex > 0;
          };
          const field = e => e.tagName === 'SELECT' ? chosen(e)
            : e.type === 'checkbox' || e.type === 'radio' ? e.checked !== e.defaultChecked
            : e.type === 'file' ? e.files.length > 0
            : !/^(hidden|submit|button|reset|image|range|color)$/.test(e.type) && e.value !== e.defaultValue;
          const changed = root => [...root.querySelectorAll('input,textarea,select')].some(field)
            || [...root.querySelectorAll('iframe')].some(f => {
              try { return !!f.contentDocument && changed(f.contentDocument); } catch { return false; }
            });
          return changed(document);
        })()
        """;
}
