using Avalonia.Controls;
using Avalonia.Threading;

namespace Slide.Browser.UI;

/// <summary>Now and then, how much memory each slide holds, so the heavy ones can be marked.</summary>
public sealed partial class MainWindow
{
    private bool _weighing;

    private void WireWeights()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        // Nobody sees the strip of a minimised window.
        timer.Tick += (_, _) => { if (WindowState != WindowState.Minimized) Run(WeighAsync()); };
        Opened += (_, _) => timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    internal async Task WeighAsync()
    {
        if (_weighing || _session is not { } session || _tabs is not { } tabs) return;
        _weighing = true;
        try
        {
            var sizes = await session.PageMemoryAsync();
            var changed = false;
            foreach (var tab in tabs.All)
            {
                var size = tab.Page is { } page && sizes.TryGetValue(page.TargetId, out var mb) ? mb : 0;
                // Small drift is not worth a redraw.
                if (Math.Abs(size - tab.MemoryMb) < 16 && (size == 0) == (tab.MemoryMb == 0)) continue;
                tab.MemoryMb = size;
                changed = true;
            }
            if (changed) Render();
        }
        finally { _weighing = false; }
    }
}
