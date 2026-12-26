namespace Slide.Browser.Browser;

internal static partial class Scripts
{
    /// <summary>Where the focused element is, for a menu asked for with the keyboard.</summary>
    public const string FocusedAt = """
        (() => {
          let e = document.activeElement;
          if (!e || e === document.body) return [1, 1];
          const r = e.getBoundingClientRect();
          return [Math.max(1, r.left + Math.min(r.width / 2, 40)), Math.max(1, r.top + r.height / 2)];
        })()
        """;
}
