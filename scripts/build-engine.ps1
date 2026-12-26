# Builds Slide's engine, a patched Blood Browser, for Windows x64. See engine/README.md.
# Takes 20 to 30 minutes and peaks at 16 GB of memory. Writes artifacts/engine.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$repo = Split-Path $PSScriptRoot
$pin = Get-Content -Raw "$repo\engine\engine.json" | ConvertFrom-Json
$tools = "$repo\.tools"
$work = "$repo\engine\work"
$started = Get-Date
function Step($text) { Write-Host ("[{0:mm\:ss}] {1}" -f ((Get-Date) - $started), $text) }
function Assert-Exit($what) { if ($LASTEXITCODE -ne 0) { throw "$what failed (exit $LASTEXITCODE)" } }

# Visual Studio's clang (or set BLOOD_CC) and Node.
if (-not $env:BLOOD_CC) {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    $vs = if (Test-Path $vswhere) { & $vswhere -latest -products * -property installationPath }
    $env:BLOOD_CC = "$vs\VC\Tools\Llvm\x64\bin\clang.exe"
}
if (-not (Test-Path $env:BLOOD_CC)) {
    throw 'clang.exe not found. Install the "Desktop development with C++" workload with "C++ Clang tools", or set BLOOD_CC.'
}
if (-not (Get-Command node -ErrorAction SilentlyContinue)) { throw 'Node.js is needed to apply the patches.' }

# The Blood compiler, portable, kept in .tools.
$blood = "$tools\blood-$($pin.toolchain.version)\bin\blood.exe"
if (-not (Test-Path $blood)) {
    Step "downloading the Blood $($pin.toolchain.version) compiler"
    $zip = "$tools\dl\blood-$($pin.toolchain.version)-windows-x86_64.zip"
    New-Item -ItemType Directory -Force "$tools\dl" | Out-Null
    if (-not (Test-Path $zip)) { Invoke-WebRequest $pin.toolchain.url -OutFile $zip }
    if ((Get-FileHash $zip).Hash -ne $pin.toolchain.sha256) { throw "checksum mismatch: $zip" }
    Expand-Archive $zip "$tools\blood-$($pin.toolchain.version)" -Force
}

# A fresh copy of the pinned source, then our changes.
$commit = $pin.source.commit
$archive = "$tools\dl\blood-browser-$commit.zip"
if (-not (Test-Path $archive)) {
    Step "downloading blood-browser $($commit.Substring(0, 8))"
    New-Item -ItemType Directory -Force "$tools\dl" | Out-Null
    Invoke-WebRequest "$($pin.source.repository)/archive/$commit.zip" -OutFile $archive
}
$source = "$work\blood-browser-$commit"
if (Test-Path $source) { Remove-Item -Recurse -Force $source }
New-Item -ItemType Directory -Force $work | Out-Null
Expand-Archive $archive $work
Step 'applying patches'
node "$repo\engine\patches\apply.mjs" $source; Assert-Exit 'patching'

# Blood lowers the program to LLVM IR; clang and lld do the rest.
$ir = "$source\out\ir"
New-Item -ItemType Directory -Force $ir | Out-Null
$env:BLOOD_QUERY_V2_COLD = '1'
Push-Location $source
try {
    Step 'fetching engine packages'
    & $blood pkg fetch; Assert-Exit 'blood pkg fetch'
    Step 'emitting LLVM IR (about 16 minutes)'
    & $blood build app.main --emit-ir --target x86_64-pc-windows-msvc -o $ir; Assert-Exit 'blood build'
}
finally { Pop-Location }

Step 'compiling and linking'
foreach ($c in 'roots.c', 'slide.c') {
    Copy-Item "$source\packaging\windows\$c" $ir
    Add-Content "$ir\MANIFEST.txt" "native-src: $c 1"
}
# The emitted script links without the two libraries the C files need.
$script = Get-Content -Raw "$ir\bootstrap.ps1"
if (-not $script.Contains("'-lvcruntime')")) { throw 'bootstrap.ps1 changed: link line not found' }
$script.Replace("'-lvcruntime')", "'-lvcruntime', '-lcrypt32', '-ladvapi32')") | Set-Content "$ir\bootstrap-slide.ps1"
$env:CC = $env:BLOOD_CC
& "$ir\bootstrap-slide.ps1"

# The program, what it needs beside it, its licence texts and a checksum: what a release needs.
$out = "$repo\artifacts\engine"
New-Item -ItemType Directory -Force "$out\licenses" | Out-Null
Copy-Item "$ir\blood0.exe" "$out\blood-browser.exe" -Force
foreach ($file in 'LICENSE', 'THIRD-PARTY.md', 'UNICODE-LICENSE.txt', 'pkg\fonts\OFL.txt', 'pkg\webcrypto\LICENSE', 'packaging\blood-notices.md') {
    Copy-Item "$source\$file" "$out\licenses\$($file -replace '\\', '-')" -Force
}

# The C runtime, so that a PC without it can run the engine.
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -property installationPath
$runtime = Get-ChildItem "$vs\VC\Redist\MSVC\*\x64\*.CRT\vcruntime140.dll" | Sort-Object { [version]$_.VersionInfo.FileVersion } | Select-Object -Last 1
if (-not $runtime) { throw 'vcruntime140.dll not found in the Visual Studio redistributable folder' }
Copy-Item $runtime "$out\vcruntime140.dll" -Force

# Time zone data, which Windows does not have in the form the engine reads.
$wheel = "$tools\dl\tzdata-$($pin.zones.version).zip"
if (-not (Test-Path $wheel)) {
    Step "downloading time zone data $($pin.zones.version)"
    Invoke-WebRequest $pin.zones.url -OutFile $wheel
}
if ((Get-FileHash $wheel).Hash -ne $pin.zones.sha256) { throw "checksum mismatch: $wheel" }
$unpacked = "$work\tzdata"
if (Test-Path $unpacked) { Remove-Item -Recurse -Force $unpacked }
Expand-Archive $wheel $unpacked
if (Test-Path "$out\zoneinfo") { Remove-Item -Recurse -Force "$out\zoneinfo" }
Copy-Item "$unpacked\tzdata\zoneinfo" "$out\zoneinfo" -Recurse
Get-ChildItem "$out\zoneinfo" -Recurse -Filter '__*' | Remove-Item -Recurse -Force
Get-ChildItem $unpacked -Recurse -File -Filter 'LICENSE*' | ForEach-Object { Copy-Item $_.FullName "$out\licenses\tzdata-$($_.Name)" -Force }

$hash = (Get-FileHash "$out\blood-browser.exe").Hash.ToLower()
"$hash  blood-browser.exe" | Set-Content "$out\SHA256SUMS.txt"
Step ("done: {0} ({1:n1} MB, sha256 {2})" -f "$out\blood-browser.exe", ((Get-Item "$out\blood-browser.exe").Length / 1MB), $hash)
