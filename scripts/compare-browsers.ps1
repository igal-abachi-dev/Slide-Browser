<#
.SYNOPSIS
  Startup time and memory of Slide beside other installed browsers, on this PC.
.DESCRIPTION
  Each browser gets a throwaway profile and the same pages. Only processes this script starts are stopped.
  Startup: from launch until a window shows, the median of -Runs after one warm-up.
  Memory: private working set of the whole process tree, -Settle seconds after starting with 1 and 10 pages.
  Close nothing: your own browser windows are left alone and not counted.
#>
[CmdletBinding()]
param([int]$Runs = 5, [int]$Settle = 30, [string]$Slide, [string[]]$Only)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (-not $Slide) { $Slide = Join-Path $root 'artifacts\package\Slide\slide.exe' }
$work = Join-Path ([IO.Path]::GetTempPath()) "slide-compare-$([Guid]::NewGuid().ToString('N').Substring(0, 8))"

$pages = 'https://en.wikipedia.org/wiki/Web_browser', 'https://news.ycombinator.com/',
    'https://developer.mozilla.org/en-US/docs/Web/API', 'https://github.com/context-dot-dev/blood-browser',
    'https://www.bbc.com/news', 'https://avaloniaui.net/', 'https://stripe.com/', 'https://learn.microsoft.com/',
    'https://he.wikipedia.org/', 'https://example.com/'

$browsers = @([pscustomobject]@{ Name = 'Slide'; Path = $Slide; Flags = @() })
foreach ($other in 'msedge.exe', 'chrome.exe', 'brave.exe', 'vivaldi.exe', 'firefox.exe') {
    $path = foreach ($hive in 'HKLM:', 'HKCU:') {
        (Get-ItemProperty "$hive\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\$other" -ErrorAction SilentlyContinue).'(default)' }
    $path = @($path | Where-Object { $_ })[0]
    $flags = @('--no-first-run', '--no-default-browser-check')
    # Edge signs a new profile into the Windows account by itself. Guest mode signs into nothing.
    if ($other -eq 'msedge.exe') { $flags += '--guest' }
    if ($path) { $browsers += [pscustomobject]@{ Name = $other -replace '\.exe$'; Path = $path.Trim('"'); Flags = $flags } }
}
if ($Only) { $browsers = @($browsers | Where-Object { $_.Name -in $Only }) }

function Get-Tree([int]$Id, [string]$Profile) {
    $all = Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, CommandLine
    $ours = [Collections.Generic.HashSet[int]]::new()
    [void]$ours.Add($Id)
    # A browser may hand over to another process, which names the profile folder we made.
    foreach ($p in $all) { if ($p.CommandLine -and $p.CommandLine.Contains($Profile)) { [void]$ours.Add([int]$p.ProcessId) } }
    do {
        $more = $false
        foreach ($p in $all) { if ($ours.Contains([int]$p.ParentProcessId) -and $ours.Add([int]$p.ProcessId)) { $more = $true } }
    } while ($more)
    @($all | Where-Object { $ours.Contains([int]$_.ProcessId) } | ForEach-Object { [int]$_.ProcessId })
}

function Start-Browser($Browser, [string]$Profile, [string[]]$Urls) {
    New-Item -ItemType Directory -Force $Profile | Out-Null
    $env:SLIDE_PROFILE = $Profile
    $arguments = @($Browser.Flags) + $(if ($Browser.Name -ne 'Slide') { "--user-data-dir=`"$Profile`"" }) + $Urls
    $start = @{ FilePath = $Browser.Path; PassThru = $true }
    if ($arguments) { $start.ArgumentList = $arguments }
    Start-Process @start
}

function Stop-Browser($Process, [string]$Profile) {
    foreach ($id in Get-Tree $Process.Id $Profile) { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Seconds 2
}

# The window may belong to the process started or to one it handed over to.
function Wait-Window($Process, [string]$Profile) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while ($clock.Elapsed.TotalSeconds -lt 20) {
        $Process.Refresh()
        if (-not $Process.HasExited) {
            if ($Process.MainWindowHandle -ne 0) { return $clock.ElapsedMilliseconds }
        }
        else {
            foreach ($id in Get-Tree $Process.Id $Profile) {
                if ((Get-Process -Id $id -ErrorAction SilentlyContinue).MainWindowHandle) { return $clock.ElapsedMilliseconds }
            }
        }
        Start-Sleep -Milliseconds 5
    }
    $null
}

function Get-PrivateMB([int[]]$Ids) {
    $sum = 0
    foreach ($p in Get-CimInstance Win32_PerfRawData_PerfProc_Process -Property IDProcess, WorkingSetPrivate) {
        if ($Ids -contains [int]$p.IDProcess) { $sum += [long]$p.WorkingSetPrivate }
    }
    [math]::Round($sum / 1MB)
}

try {
    $results = foreach ($browser in $browsers) {
        $profile = Join-Path $work "$($browser.Name)-start"
        $times = foreach ($run in 0..$Runs) {
            $process = Start-Browser $browser $profile @()
            $time = Wait-Window $process $profile
            Start-Sleep -Seconds 3
            Stop-Browser $process $profile
            if ($run -gt 0 -and $time) { $time } # The first makes the profile.
        }
        $memory = foreach ($count in 1, $pages.Count) {
            $profile = Join-Path $work "$($browser.Name)-$count"
            $process = Start-Browser $browser $profile $pages[0..($count - 1)]
            Start-Sleep -Seconds $Settle
            $ids = Get-Tree $process.Id $profile
            [pscustomobject]@{ MB = Get-PrivateMB $ids; Processes = $ids.Count }
            Stop-Browser $process $profile
        }
        $sorted = @($times | Sort-Object)
        [pscustomobject]@{
            Browser = $browser.Name
            Version = (Get-Item $browser.Path).VersionInfo.ProductVersion -replace '\+.*$'
            'Window ms' = if ($sorted.Count) { $sorted[[int][math]::Floor($sorted.Count / 2)] } else { 'none' }
            'MB, 1 page' = $memory[0].MB
            'MB, 10 pages' = $memory[1].MB
            'Processes, 10' = $memory[1].Processes
        }
        Write-Host "measured $($browser.Name)"
    }
    $results | Format-Table -AutoSize | Out-String -Width 200
}
finally {
    $env:SLIDE_PROFILE = $null
    Start-Sleep -Seconds 2
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
