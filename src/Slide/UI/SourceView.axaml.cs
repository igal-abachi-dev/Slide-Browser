using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;

namespace Slide.Browser.UI;

/// <summary>A page's source, read-only: searchable, copyable, a line at a time so that large ones stay quick.</summary>
public sealed partial class SourceView : UserControl
{
    private const int Widest = 2000;
    private string _source = "";
    private List<string> _lines = [];

    public SourceView()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
        CopyAll.Click += (_, _) => _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(_source);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Enter && e.Source == Query) Seek(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1);
            else return;
            e.Handled = true;
        };
    }

    public event Action? Closed;

    public void Open(string source)
    {
        _source = source;
        // Minified pages put everything on one line, which no text control draws quickly: long ones are cut.
        _lines = [];
        foreach (var line in source.Split('\n'))
        {
            for (var at = 0; at == 0 || at < line.Length; at += Widest)
                _lines.Add(line.Substring(at, Math.Min(Widest, line.Length - at)).TrimEnd('\r'));
        }
        Lines.ItemsSource = _lines;
        (Query.Text, Count.Text) = ("", "");
        IsVisible = true;
        UpdateLayout();
        Query.Focus();
    }

    public void Close()
    {
        if (!IsVisible) return;
        IsVisible = false;
        Lines.ItemsSource = null;
        (_source, _lines) = ("", []);
        Closed?.Invoke();
    }

    private void Seek(int step)
    {
        var text = Query.Text ?? "";
        if (text.Length == 0 || _lines.Count == 0) return;
        var from = Lines.SelectedIndex < 0 ? (step > 0 ? -1 : 0) : Lines.SelectedIndex;
        for (var i = 1; i <= _lines.Count; i++)
        {
            var at = ((from + step * i) % _lines.Count + _lines.Count) % _lines.Count;
            if (!_lines[at].Contains(text, StringComparison.OrdinalIgnoreCase)) continue;
            Lines.SelectedIndex = at;
            Lines.ScrollIntoView(at);
            Count.Text = $"line {at + 1} of {_lines.Count}";
            return;
        }
        Count.Text = "Not found";
    }
}
