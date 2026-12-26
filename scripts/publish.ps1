<# Publishes the NativeAOT app for one platform into artifacts/<rid>. #>
[CmdletBinding()]
param([string]$Runtime = 'win-x64')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root "artifacts\$Runtime"

# The AOT linker step finds Visual Studio through vswhere.
$installer = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
if ($IsWindows -ne $false -and (Test-Path $installer)) { $env:PATH += ";$installer" }

if (Test-Path $out) { Remove-Item -Recurse -Force $out }
dotnet publish (Join-Path $root 'src\Slide') -c Release -r $Runtime -o $out -nologo
if ($LASTEXITCODE -ne 0) { throw 'publish failed' }

# Debug symbols (ours and the native libraries') don't ship.
Get-ChildItem $out -Filter *.pdb | Remove-Item
$bytes = (Get-ChildItem $out -Recurse -File | Measure-Object Length -Sum).Sum
"Published to $out ($([math]::Round($bytes / 1MB, 1)) MB)"
