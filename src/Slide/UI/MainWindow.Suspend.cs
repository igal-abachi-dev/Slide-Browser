using Avalonia.Threading;
using Slide.Browser.Browser;

namespace Slide.Browser.UI;

/// <summary>Suspends tabs left unused: after half an hour, or after two minutes if memory is short.</summary>
public sealed partial class MainWindow
{
    private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(30), PressedLimit = TimeSpan.FromMinutes(2);

    private void WireSuspension()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        timer.Tick += (_, _) => Run(SuspendIdleAsync(SystemMemory.IsLow() ? PressedLimit : IdleLimit));
        Opened += (_, _) => timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    internal async Task SuspendIdleAsync(TimeSpan idle)
    {
        if (_tabs is not { } tabs || Profile?.Settings.SuspendTabs == false) return;
        // A download ends with the page that asked for it.
        if (_downloads?.All.Any(d => d.State == DownloadState.Running) == true) return;
        var now = Environment.TickCount64;
        foreach (var tab in tabs.All.Where(t => t != tabs.Active && now - t.LastShown >= idle.TotalMilliseconds)
                     .OrderBy(t => t.LastShown).ToList())
            await tabs.SuspendAsync(tab);
    }
}
