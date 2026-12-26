<#
.SYNOPSIS
  Makes the release files in artifacts\release: the Windows x64 zip, its SHA-256 and the installer.
.DESCRIPTION
  Needs the engine (scripts\build-engine.ps1) and Visual Studio. Publishes the app first unless -SkipPublish.
  Fails if a shipped program imports a library that is neither in the package nor part of Windows.
#>
[CmdletBinding()]
param([switch]$SkipPublish)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$app = Join-Path $root 'artifacts\win-x64'
$engine = Join-Path $root 'artifacts\engine'
$release = Join-Path $root 'artifacts\release'
$stage = Join-Path $root 'artifacts\package\Slide'
$version = ([xml](Get-Content (Join-Path $root 'src\Slide\Slide.csproj') -Raw)).Project.PropertyGroup.Version
if (-not $version) { throw 'No <Version> in Slide.csproj' }

if (-not (Test-Path (Join-Path $engine 'blood-browser.exe'))) { throw 'No engine: run scripts\build-engine.ps1 first.' }
if (-not $SkipPublish) { & (Join-Path $PSScriptRoot 'publish.ps1') }

if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Force $stage, $release, "$stage\licenses\engine", "$stage\licenses\app" | Out-Null
Copy-Item "$app\*" $stage -Recurse
# The engine sits beside slide.exe, which is where it is looked for first.
foreach ($item in 'blood-browser.exe', 'vcruntime140.dll', 'zoneinfo') { Copy-Item (Join-Path $engine $item) $stage -Recurse }
Copy-Item "$engine\licenses\*" "$stage\licenses\engine" -Recurse
Copy-Item (Join-Path $PSScriptRoot 'install.ps1') $stage
Copy-Item (Join-Path $root 'LICENSE') $stage

# Licence files that travel with the libraries themselves.
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
$assets = Get-Content (Join-Path $root 'src\Slide\obj\project.assets.json') -Raw | ConvertFrom-Json
foreach ($library in $assets.libraries.PSObject.Properties) {
    if ($library.Name -notmatch '^(SkiaSharp|HarfBuzzSharp)\.NativeAssets\.Win32/|^Avalonia\.Angle\.|^runtime\.win-x64\.|^Microsoft\.DotNet\.ILCompiler/') { continue }
    $folder = Join-Path $packages $library.Value.path
    Get-ChildItem $folder -File -ErrorAction SilentlyContinue |
        Where-Object Name -match '^(LICENSE|THIRD-PARTY)' |
        ForEach-Object { Copy-Item $_.FullName "$stage\licenses\app\$($library.Name.Split('/')[0])-$($_.Name)" }
}
# The .NET runtime is compiled into slide.exe.
$dotnet = Get-ChildItem (Join-Path $packages 'runtime.win-x64.microsoft.dotnet.ilcompiler') -Directory | Sort-Object Name | Select-Object -Last 1
Copy-Item (Join-Path $dotnet.FullName 'THIRD-PARTY-NOTICES.TXT') "$stage\licenses\app\dotnet-THIRD-PARTY-NOTICES.txt"
Copy-Item "$engine\licenses\tzdata-LICENSE_APACHE" "$stage\licenses\app\Apache-2.0.txt"

@"
Slide Browser $version is under the BSD 3-Clause License (LICENSE). It ships these works of others. Their full texts are in the licenses folder.

In slide.exe and the libraries beside it
  Avalonia                 MIT         Copyright 2013-2026 The AvaloniaUI Project
  SkiaSharp and Skia       MIT, BSD    Copyright Microsoft Corporation; Google Inc. (licenses\app\SkiaSharp*)
  HarfBuzzSharp, HarfBuzz  MIT         Copyright Microsoft Corporation and the HarfBuzz authors (licenses\app\HarfBuzz*)
  ANGLE                    BSD         Copyright The ANGLE Project Authors (licenses\app\Avalonia.Angle*)
  .NET runtime             MIT         Copyright .NET Foundation and Contributors (licenses\app\dotnet-*)
  Microsoft.Data.Sqlite    MIT         Copyright Microsoft Corporation
  SQLitePCLRaw             Apache-2.0  Copyright SourceGear, LLC (licenses\app\Apache-2.0.txt)
  SQLite                   public domain
  MicroCom.Runtime         MIT         Copyright Nikita Tsukanov

The engine, blood-browser.exe
  An unofficial, patched build of Blood Browser (MIT). See licenses\engine.
  vcruntime140.dll is the Microsoft Visual C++ runtime, redistributed under Microsoft's terms.

The MIT License, for the works marked MIT above:

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
documentation files (the "Software"), to deal in the Software without restriction, including without limitation
the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and
to permit persons to whom the Software is furnished to do so, subject to the following conditions: The above
copyright notice and this permission notice shall be included in all copies or substantial portions of the
Software. THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT
LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT
SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.
"@ | Set-Content "$stage\NOTICES.txt" -Encoding utf8

# Nothing may be needed that a clean Windows 11 lacks: every import is ours or Windows' own.
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$dumpbin = & $vswhere -latest -find 'VC\Tools\MSVC\**\bin\Hostx64\x64\dumpbin.exe' | Select-Object -Last 1
if (-not $dumpbin) { throw 'dumpbin not found: cannot check what the programs import.' }
$ours = @(Get-ChildItem $stage -Recurse -Include *.exe, *.dll)
$missing = foreach ($file in $ours) {
    foreach ($line in & $dumpbin /nologo /dependents $file.FullName) {
        if ($line -notmatch '^\s+(\S+\.dll)\s*$') { continue }
        $name = $Matches[1]
        if ($ours.Name -contains $name -or $name -like 'api-ms-win-*') { continue }
        # The Visual C++ runtime is in System32 on many PCs, but Windows does not come with it.
        if ($name -notmatch '^(vcruntime|msvcp|concrt|vcomp)\d' -and (Test-Path "$env:SystemRoot\System32\$name")) { continue }
        "$($file.Name) needs $name"
    }
}
if ($missing) { throw "The package is not self-contained:`n$($missing -join "`n")" }

$zip = Join-Path $release 'Slide-win-x64.zip'
if (Test-Path $zip) { Remove-Item -Force $zip }
Compress-Archive -Path "$stage\*" -DestinationPath $zip -CompressionLevel Optimal
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  Slide-win-x64.zip" | Set-Content "$zip.sha256" -Encoding ascii
Copy-Item (Join-Path $PSScriptRoot 'install.ps1') $release

$unpacked = (Get-ChildItem $stage -Recurse -File | Measure-Object Length -Sum).Sum
"Slide $version -> $release"
"  zip $([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB, unpacked $([math]::Round($unpacked / 1MB, 1)) MB"
"  imports checked in $($ours.Count) programs and libraries: nothing outside the package and Windows"
"  sha256 $hash"
