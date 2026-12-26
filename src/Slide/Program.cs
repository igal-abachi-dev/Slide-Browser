using Avalonia;
using Slide.Browser.Browser;
using Slide.Browser.Data;

namespace Slide.Browser;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => CrashLog.Write(Profile.DefaultFolder, $"Slide stopped: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) => CrashLog.Write(Profile.DefaultFolder, $"A task failed: {e.Exception}");
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
