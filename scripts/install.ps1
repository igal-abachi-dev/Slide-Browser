<#
.SYNOPSIS
  Installs, updates or removes Slide Browser for the current user. No administrator rights.
.DESCRIPTION
  irm https://github.com/igal-abachi-dev/Slide-Browser/releases/latest/download/install.ps1 | iex

  Running it again updates. -Uninstall removes the program and keeps your profile (history, bookmarks,
  settings). Also removable from Windows Settings, Installed apps.
.PARAMETER Source
  Where Slide-win-x64.zip and its .sha256 are: a release address (the default) or a local folder.
#>
param(
    [string]$Source = 'https://github.com/igal-abachi-dev/Slide-Browser/releases/latest/download',
    [string]$Destination = (Join-Path $env:LOCALAPPDATA 'Programs\Slide'),
    [switch]$Uninstall
)

& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue' # Windows PowerShell downloads many times faster without the bar.
    $Destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
    $shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Slide Browser.lnk'
    $registration = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\SlideBrowser'
    $marker = Join-Path $Destination 'installed.txt'
    $program = Join-Path $Destination 'slide.exe'

    # Only a folder this script made is ever replaced or removed.
    $existing = Test-Path $Destination
    if ($existing -and -not (Test-Path $marker) -and (Get-ChildItem $Destination -Force)) {
        throw "$Destination holds something that was not installed by this script. Nothing was changed."
    }
    $running = Get-Process slide -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $program }
    if ($running) { throw 'Slide is open. Close it and run this again.' }

    if ($Uninstall) {
        if ($existing) { Remove-Item -Recurse -Force $Destination }
        if (Test-Path $shortcut) { Remove-Item -Force $shortcut }
        if (Test-Path $registration) { Remove-Item -Recurse -Force $registration }
        "Slide is removed. Your profile is still in $(Join-Path $env:LOCALAPPDATA 'Slide')."
        return
    }

    $work = Join-Path ([IO.Path]::GetTempPath()) "slide-install-$([Guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory $work | Out-Null
    try {
        foreach ($name in 'Slide-win-x64.zip', 'Slide-win-x64.zip.sha256') {
            if ($Source -match '^https://') { Invoke-WebRequest -UseBasicParsing "$($Source.TrimEnd('/'))/$name" -OutFile (Join-Path $work $name) }
            elseif (Test-Path (Join-Path $Source $name)) { Copy-Item (Join-Path $Source $name) $work }
            else { throw "No $name in $Source (a download address must start with https://)." }
        }
        $zip = Join-Path $work 'Slide-win-x64.zip'
        $expected = ((Get-Content "$zip.sha256" -Raw).Trim() -split '\s+')[0]
        $actual = (Get-FileHash $zip -Algorithm SHA256).Hash
        if ($actual -ne $expected) { throw "The download is damaged or altered: SHA-256 is $actual, expected $expected. Nothing was changed." }

        # Unpacked beside the old one first, so a failure leaves the old one working.
        $fresh = "$Destination.new"
        if (Test-Path $fresh) { Remove-Item -Recurse -Force $fresh }
        Expand-Archive $zip -DestinationPath $fresh
        if (-not (Test-Path (Join-Path $fresh 'slide.exe'))) { throw 'The archive holds no slide.exe. Nothing was changed.' }
        'Slide Browser, installed by install.ps1' | Set-Content (Join-Path $fresh 'installed.txt')
        if ($existing) { Remove-Item -Recurse -Force $Destination }
        Move-Item $fresh $Destination
    }
    finally { Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue }

    $link = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
    $link.TargetPath = $program
    $link.WorkingDirectory = $Destination
    $link.Description = 'Slide Browser'
    $link.Save()

    $version = (Get-Item $program).VersionInfo.ProductVersion -replace '\+.*$'
    New-Item -Path $registration -Force | Out-Null
    $remove = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $Destination 'install.ps1')`" -Uninstall -Destination `"$Destination`""
    $values = @{ DisplayName = 'Slide Browser'; DisplayVersion = $version; DisplayIcon = $program; InstallLocation = $Destination
                 UninstallString = $remove; NoModify = 1; NoRepair = 1 }
    foreach ($key in $values.Keys) { Set-ItemProperty -Path $registration -Name $key -Value $values[$key] }

    "Slide $version is installed in $Destination."
    'Start it from the Start menu: Slide Browser. The files are not signed by a certificate.'
}
