namespace Slide.Browser.Browser;

internal static partial class Scripts
{
    /// <summary>
    /// Finds text across element boundaries but not across blocks, without regard to case. Runs in our
    /// own world, which keeps the matches between calls.
    /// </summary>
    public static string FindText(string text, int step) => FormattableString.Invariant($$"""
        ((wanted, step) => {
          let s = globalThis.__slideFind;
          if (!s || s.wanted !== wanted || step === 0) {
            s = globalThis.__slideFind = { wanted, ranges: [], at: -1 };
            let all = '', block = null; const nodes = [];
            const walk = document.createTreeWalker(document.body || document.documentElement, NodeFilter.SHOW_TEXT);
            for (let n; (n = walk.nextNode());) {
              const p = n.parentElement;
              if (!p || /^(SCRIPT|STYLE|NOSCRIPT|TEMPLATE|TEXTAREA|SELECT)$/.test(p.tagName) || !p.getClientRects().length
                  || getComputedStyle(p).visibility === 'hidden') continue;
              let b = p;
              while (b && getComputedStyle(b).display.startsWith('inline')) b = b.parentElement;
              if (b !== block) { all += '\n'; block = b; }
              nodes.push([all.length, n]);
              all += n.data;
            }
            const hay = all.toLowerCase(), needle = wanted.toLowerCase();
            // Lower case can change the length of a few letters; then only exact case is safe.
            const exact = hay.length !== all.length || needle.length !== wanted.length;
            const where = exact ? all : hay, what = exact ? wanted : needle;
            const point = at => {
              let lo = 0, hi = nodes.length - 1;
              while (lo < hi) { const mid = (lo + hi + 1) >> 1; if (nodes[mid][0] <= at) lo = mid; else hi = mid - 1; }
              return [nodes[lo][1], at - nodes[lo][0]];
            };
            for (let i = what ? where.indexOf(what) : -1; i >= 0 && s.ranges.length < 1000; i = where.indexOf(what, i + what.length)) {
              const range = document.createRange(), [a, from] = point(i), [z, to] = point(i + what.length - 1);
              range.setStart(a, from); range.setEnd(z, Math.min(to + 1, z.data.length));
              s.ranges.push(range);
            }
          }
          const count = s.ranges.length, chosen = getSelection();
          chosen.removeAllRanges();
          if (!count) return [0, 0];
          s.at = s.at < 0 ? 0 : (s.at + (step || 0) + count) % count;
          const range = s.ranges[s.at];
          chosen.addRange(range);
          const box = range.getBoundingClientRect();
          if (box.top < 0 || box.bottom > innerHeight || box.left < 0 || box.right > innerWidth)
            range.startContainer.parentElement.scrollIntoView({ block: 'center', inline: 'nearest', behavior: 'instant' });
          return [s.at + 1, count];
        })({{Literal(text)}}, {{step}})
        """);

    public const string EndFind = "delete globalThis.__slideFind; getSelection().removeAllRanges()";

    public static string Download(string url) => FormattableString.Invariant($$"""
        (href => {
          const a = document.createElement('a');
          a.href = href; a.download = '';
          document.documentElement.appendChild(a);
          a.click();
          a.remove();
        })({{Literal(url)}})
        """);

    public const string Source = """
        (() => {
          const t = document.doctype;
          return (t ? '<!DOCTYPE ' + t.name + '>\n' : '') + (document.documentElement ? document.documentElement.outerHTML : '');
        })()
        """;
}
