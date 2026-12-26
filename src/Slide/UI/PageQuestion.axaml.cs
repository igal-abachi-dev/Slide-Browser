using Avalonia.Controls;
using Avalonia.Input;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>The page's question and the two answers. Enter accepts, Esc declines.</summary>
public partial class PageQuestion : UserControl
{
    private string? _kind;

    public PageQuestion()
    {
        InitializeComponent();
        Yes.Click += (_, _) => Give(true);
        No.Click += (_, _) => Give(false);
    }

    /// <summary>Accepted or not, and the text for a prompt.</summary>
    public event Action<bool, string?>? Answered;

    /// <summary>Shows <paramref name="dialog"/> from the page at <paramref name="url"/>, or nothing.</summary>
    public void Present(PageDialog? dialog, string url)
    {
        _kind = dialog?.Kind;
        IsVisible = dialog is not null;
        if (dialog is null) return;
        var leaving = dialog.Kind == "beforeunload";
        var host = Uri.TryCreate(url, UriKind.Absolute, out var at) && at.Host.Length > 0 ? at.Host : "This page";
        // The host is ours to say, so a page cannot pose as the browser.
        Who.Text = $"{host} {(leaving ? "has unsaved changes" : "says")}";
        Message.Text = leaving ? "Leave this page? Changes you made may not be saved." : dialog.Message;
        Reply.IsVisible = dialog.Kind == "prompt";
        Reply.Text = dialog.DefaultText;
        Yes.Content = leaving ? "Leave" : "OK";
        No.Content = leaving ? "Stay" : "Cancel";
        No.IsVisible = dialog.Kind != "alert";
        UpdateLayout(); // Built on first show; only then can it take the keyboard.
        // Leaving loses work, so the safe answer has the keyboard.
        ((Control)(Reply.IsVisible ? Reply : leaving ? No : Yes)).Focus(NavigationMethod.Tab);
    }

    private void Give(bool accept) => Answered?.Invoke(accept, accept && _kind == "prompt" ? Reply.Text ?? "" : null);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.Key == Key.Escape) Give(false);
        else if (e.Key == Key.Enter && Reply.IsFocused) Give(true);
        else return;
        e.Handled = true;
    }
}
