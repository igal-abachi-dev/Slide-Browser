<#
  Starts the published app, records startup time and memory, asks Windows what
  each spot of the title bar is (WM_NCHITTEST), saves a screenshot and closes it.
  With -Url it also types that address into the window, as a user would, before measuring.
  With -Kill it ends slide.exe abruptly, to show that the engine goes with it.
  The engine is the one Slide finds (SLIDE_ENGINE chooses another). Run scripts/publish.ps1 first.
#>
[CmdletBinding()]
param(
    [string]$Exe = (Join-Path $PSScriptRoot '..\artifacts\win-x64\slide.exe'),
    [string]$Screenshot = (Join-Path $PSScriptRoot '..\artifacts\window.png'),
    [switch]$Maximized,
    [switch]$Kill,
    [string]$Url
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class Win {
  [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out Rect r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref Point p);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
}
'@
[void][Win]::SetProcessDPIAware()

# Slide and every process it started, so that the engine is counted too.
function Get-Tree([int]$root) {
    $all = Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId
    $ids = @($root)
    for ($i = 0; $i -lt $ids.Count; $i++) {
        foreach ($p in $all) { if ($p.ParentProcessId -eq $ids[$i] -and $p.ProcessId -notin $ids) { $ids += $p.ProcessId } }
    }
    Get-Process -Id $ids -ErrorAction SilentlyContinue
}

$said = New-TemporaryFile
$watch = [Diagnostics.Stopwatch]::StartNew()
$app = Start-Process -FilePath (Resolve-Path $Exe) -PassThru -RedirectStandardError $said
try {
    while ($true) {
        $app.Refresh()
        if ($app.HasExited) { throw "slide exited with code $($app.ExitCode)" }
        if ($app.MainWindowHandle -ne 0 -and [Win]::IsWindowVisible($app.MainWindowHandle)) { break }
        if ($watch.ElapsedMilliseconds -gt 10000) { throw 'No window after 10 s' }
        Start-Sleep -Milliseconds 5
    }
    $startup = $watch.ElapsedMilliseconds
    $h = $app.MainWindowHandle
    if ($Maximized) { [void][Win]::ShowWindow($h, 3) }
    Start-Sleep -Seconds 2
    if ($Url) {
        # Posted to Slide's own window, so nothing is typed anywhere else. The address bar has focus.
        foreach ($c in $Url.ToCharArray()) { [void][Win]::PostMessage($h, 0x102, [IntPtr][int]$c, [IntPtr]1) }
        Start-Sleep -Milliseconds 200
        [void][Win]::PostMessage($h, 0x100, [IntPtr]13, [IntPtr]0x001C0001)
        [void][Win]::PostMessage($h, 0x101, [IntPtr]13, [IntPtr]0xC01C0001)
        Start-Sleep -Seconds 4
    }
    $app.Refresh()
    $cpuBefore = $app.TotalProcessorTime
    Start-Sleep -Seconds 2
    $app.Refresh()
    $idleCpu = ($app.TotalProcessorTime - $cpuBefore).TotalMilliseconds / 2000 * 100

    $client = New-Object Win+Rect
    [void][Win]::GetClientRect($h, [ref]$client)
    $scale = [Win]::GetDpiForWindow($h) / 96.0
    $width = $client.Right / $scale

    function Test-Spot([string]$name, [double]$x, [double]$y) {
        $p = New-Object Win+Point
        $p.X = [int]($x * $scale); $p.Y = [int]($y * $scale)
        [void][Win]::ClientToScreen($h, [ref]$p)
        $packed = [IntPtr](($p.Y -shl 16) -bor ($p.X -band 0xFFFF))
        $code = [Win]::SendMessage($h, 0x84, [IntPtr]::Zero, $packed).ToInt64()
        $names = @{1 = 'HTCLIENT'; 2 = 'HTCAPTION'; 8 = 'HTMINBUTTON'; 9 = 'HTMAXBUTTON'; 20 = 'HTCLOSE' }
        '{0,-18} {1}' -f $name, $(if ($names.ContainsKey([int]$code)) { $names[[int]$code] } else { "code $code" })
    }

    "startup            $startup ms"
    $tree = @(Get-Tree $app.Id)
    $working = ($tree | Measure-Object WorkingSet64 -Sum).Sum
    $private = ($tree | Measure-Object PrivateMemorySize64 -Sum).Sum
    "working set        $([math]::Round($working / 1MB)) MB (private $([math]::Round($private / 1MB)) MB) in $($tree.Count) process(es)"
    "graphics           $((Get-Content $said | Where-Object { $_ -like 'graphics:*' }) -replace '^graphics: ')"
    "idle CPU           $([math]::Round($idleCpu, 2)) % of one core"
    "scaling            $($scale * 100) %  client $($client.Right) x $($client.Bottom) px"
    Test-Spot 'minimize button' ($width - 115) 18
    Test-Spot 'maximize button' ($width - 69) 18
    Test-Spot 'close button' ($width - 23) 18
    Test-Spot 'empty tab strip' ($width - 250) 18
    Test-Spot 'first tab' 60 22
    Test-Spot 'back button' 21 56

    $bitmap = New-Object Drawing.Bitmap($client.Right, $client.Bottom)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $hdc = $graphics.GetHdc()
    [void][Win]::PrintWindow($h, $hdc, 3)   # client area, including GPU content
    $graphics.ReleaseHdc($hdc)
    $bitmap.Save([IO.Path]::GetFullPath($Screenshot), [Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose(); $bitmap.Dispose()
}
finally {
    if (-not $app.HasExited) {
        if (-not $Kill) { [void]$app.CloseMainWindow() }
        if ($Kill -or -not $app.WaitForExit(3000)) { $app.Kill() }
    }
    Remove-Item $said -ErrorAction SilentlyContinue
    if ($tree) {
        Start-Sleep -Milliseconds 800
        $left = @($tree | Where-Object { Get-Process -Id $_.Id -ErrorAction SilentlyContinue })
        "left running      $($left.Count)$(if ($left) { ': ' + ($left.ProcessName -join ', ') })"
    }
}
