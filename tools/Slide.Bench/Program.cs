using Avalonia;
using Slide.Bench;

// Usage: Slide.Bench [--size 1280x800] [--seconds 10] [--url https://...] [--clicks 50]
var options = Options.Parse(args);
if (options is null)
{
    Console.Error.WriteLine("usage: Slide.Bench [--size 1280x800] [--seconds 10] [--url address] [--clicks n]");
    return 2;
}

return AppBuilder.Configure(() => new BenchApp(options))
    .UsePlatformDetect()
    .StartWithClassicDesktopLifetime([]);
