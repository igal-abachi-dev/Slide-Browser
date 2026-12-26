using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Slide.Browser.Data;
using Slide.Browser.UI;

namespace Slide.Browser;

public sealed partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow { Profile = Profile.Open(Profile.DefaultFolder), StartAddresses = Addresses(desktop.Args ?? []) };
            window.Opened += async (_, _) => await window.ConnectAsync();
            desktop.MainWindow = window;
        }

        FollowContrast();
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>The web addresses among what Slide was started with; nothing else opens.</summary>
    internal static string[] Addresses(IEnumerable<string> arguments) =>
        [.. arguments.Where(a => Uri.TryCreate(a, UriKind.Absolute, out var at) && at.Scheme is "http" or "https")];
}
