using Avalonia.Controls;
using Avalonia.Input;
using Slide.Browser.Browser;
using Slide.Browser.Engine;

namespace Slide.Browser.UI;

/// <summary>The small bar over the page's corner that finds text in it.</summary>
public sealed partial class FindBar : UserControl
{
    private PageSession? _page;
    private string _sought = "";
    private (int Step, bool Fresh)? _next;
    private bool _busy;

    public FindBar()
    {
        InitializeComponent();
        Query.TextChanged += (_, _) =>
        {
            if (IsVisible && Query.Text != _sought) Seek(0);
        };
        Previous.Click += (_, _) => Seek(-1);
        Next.Click += (_, _) => Seek(1);
        CloseButton.Click += (_, _) => Close();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Seek(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1);
            else if (e.Key == Key.Escape) Close();
            else return;
            e.Handled = true;
        };
    }

    public event Action? Closed;

    public void Open(PageSession page)
    {
        _page = page;
        IsVisible = true;
        UpdateLayout();
        Query.Focus();
        Query.SelectAll();
        if (Query.Text is { Length: > 0 }) Seek(0);
    }

    /// <summary>Hides the bar and lets the page be as it was.</summary>
    public async void Close()
    {
        if (!IsVisible) return;
        var page = _page;
        (IsVisible, _page, _sought, Count.Text) = (false, null, "", "");
        Closed?.Invoke();
        try { if (page is not null) await page.EndFindAsync(); }
        catch (CdpException) { } // The page is gone.
    }

    /// <summary>One search at a time; while one runs, only the last asked for waits.</summary>
    private async void Seek(int step)
    {
        _next = (step, step == 0);
        if (_busy) return;
        _busy = true;
        while (_next is { } asked && _page is { } page)
        {
            _next = null;
            var text = Query.Text ?? "";
            _sought = text;
            try
            {
                var (which, count) = await page.FindAsync(text, asked.Step);
                if (page == _page) Count.Text = text.Length == 0 ? "" : count == 0 ? "No matches" : $"{which} of {count}";
            }
            catch (CdpException) { }
        }
        _busy = false;
    }
}
