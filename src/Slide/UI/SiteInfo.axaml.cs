using Avalonia.Controls;

namespace Slide.Browser.UI;

public sealed partial class SiteInfo : UserControl
{
    private bool _showing;

    public SiteInfo()
    {
        InitializeComponent();
        Blocking.IsCheckedChanged += (_, _) =>
        {
            if (!_showing) BlockingChosen?.Invoke(Blocking.IsChecked == true);
        };
        Forget.Click += (_, _) => ForgetClicked?.Invoke();
        Less.Click += (_, _) => Chosen?.Invoke("zoom-out");
        More.Click += (_, _) => Chosen?.Invoke("zoom-in");
    }

    /// <summary>A zoom button, by the menu's name for it.</summary>
    public event Action<string>? Chosen;
    public event Action? ForgetClicked;
    public event Action<bool>? BlockingChosen;

    public void ShowBlocking(bool offered, bool here)
    {
        _showing = true;
        Blocking.IsVisible = offered;
        Blocking.IsChecked = here;
        _showing = false;
    }

    public void Show(string url)
    {
        var secure = url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        Host.Text = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Authority : url;
        Connection.Text = secure
            ? "The connection is encrypted (HTTPS). Slide cannot show the certificate."
            : "Not encrypted: others on the network can read what you send.";
        Cookies.Text = "Cookies: …";
    }

    public void ShowCookies(int count) => Cookies.Text = count == 1 ? "1 cookie" : $"{count} cookies";

    public void ShowZoom(string level) => Level.Text = level;
}
