using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Simple;
using Slide.Browser.Browser;
using Slide.Browser.View;

namespace Slide.Bench;

/// <summary>A bare window holding one viewport of the asked size.</summary>
internal sealed class BenchApp(Options options) : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Light;
        Styles.Add(new SimpleTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var view = new Viewport { Width = options.Width, Height = options.Height };
            var window = new Window
            {
                Title = "Slide.Bench",
                SizeToContent = SizeToContent.WidthAndHeight,
                Content = new Panel { Children = { new GraphicsProbe(), view } },
            };
            window.Opened += async (_, _) =>
            {
                var code = await RunAsync(window, view);
                desktop.Shutdown(code);
            };
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }

    private async Task<int> RunAsync(Window window, Viewport view)
    {
        try
        {
            using var local = new LocalPage();
            await using var session = await BrowserSession.StartAsync();
            session.Frame += view.Receive;
            var page = await session.OpenPageAsync();
            await view.ShowAsync(page);
            var url = options.Clicks > 0 ? Measure.ClickPage : options.Url ?? local.Address;
            var loading = await TimeLoadAsync(page, view, url);
            await Task.Delay(1000);

            var scale = window.RenderScaling;
            Console.WriteLine($"page         {options.Width}x{options.Height} at {scale:P0} " +
                $"({options.Width * scale:F0}x{options.Height * scale:F0} pixels), {options.Url ?? "local page"}");
            Console.WriteLine(loading);
            Console.WriteLine(options.Clicks > 0
                ? await Measure.ClicksAsync(page, view, options)
                : await Measure.RunAsync(page, view, options));
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }

    /// <summary>From asking for the address to the first new picture, and to the end of loading.</summary>
    private static async Task<string> TimeLoadAsync(PageSession page, Viewport view, string url)
    {
        await Task.Delay(500);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long first = -1;
        void Drawn() => Interlocked.CompareExchange(ref first, clock.ElapsedMilliseconds, -1);
        view.Drawn += Drawn;
        var navigating = page.NavigateAsync(url);
        await Task.Delay(50);
        for (var i = 0; i < 1500 && (page.IsLoading || !navigating.IsCompleted); i++) await Task.Delay(20);
        var done = clock.ElapsedMilliseconds;
        await navigating;
        view.Drawn -= Drawn;
        return $"load         first picture {Interlocked.Read(ref first)} ms, finished {done} ms";
    }
}
