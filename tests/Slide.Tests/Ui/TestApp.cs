using Avalonia;
using Avalonia.Headless;
using Slide.Browser;
using Slide.Tests.Ui;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace Slide.Tests.Ui;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        // Real Skia drawing, so tests can look at the pixels.
        AppBuilder.Configure<App>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
