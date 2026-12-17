# Build drag_panel.exe and the silent launcher with the .NET Framework 4 csc.exe
# Usage: powershell -ExecutionPolicy Bypass -File .\build.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location -LiteralPath $root

$csc = $null
foreach ($v in @('Framework64', 'Framework')) {
  $p = Join-Path $env:WINDIR "Microsoft.NET\$v\v4.0.30319\csc.exe"
  if (Test-Path -LiteralPath $p) { $csc = $p; break }
}
if (-not $csc) {
  throw 'csc.exe (.NET Framework 4.x) not found. Enable .NET Framework 4.x and retry.'
}
Write-Host "Compiler: $csc"

# Optional icon: put your own icon.ico next to this script to embed it in the exe files
$ico = Join-Path $root 'icon.ico'

# 1. Build drag_panel.exe
$refs = @(
  'System.dll', 'System.Core.dll', 'System.Drawing.dll',
  'System.Windows.Forms.dll', 'System.Web.Extensions.dll'
)
$dragOut = Join-Path $root 'drag_panel.exe'
$args1 = @('-nologo', '-codepage:65001', '-target:winexe', '-optimize+', "-out:$dragOut")
if (Test-Path -LiteralPath $ico) { $args1 += "-win32icon:$ico" }
foreach ($r in $refs) { $args1 += "-r:$r" }
$args1 += (Join-Path $root 'drag_panel.cs')
& $csc @args1
if ($LASTEXITCODE -ne 0) { throw "Failed to build drag_panel.exe (exit $LASTEXITCODE)" }
Write-Host 'Built drag_panel.exe'

# 2. Build the silent launcher from the other .cs file (works with non-ASCII filenames without encoding issues)
$launcherCs = Get-ChildItem -LiteralPath $root -Filter '*.cs' |
  Where-Object { $_.Name -ne 'drag_panel.cs' } |
  Select-Object -First 1
if (-not $launcherCs) { throw 'Launcher .cs file not found.' }
$launcherOut = Join-Path $root ($launcherCs.BaseName + '.exe')
$args2 = @('-nologo', '-codepage:65001', '-target:winexe', '-optimize+', "-out:$launcherOut")
if (Test-Path -LiteralPath $ico) { $args2 += "-win32icon:$ico" }
$args2 += '-r:System.dll', '-r:System.Windows.Forms.dll'
$args2 += $launcherCs.FullName
& $csc @args2
if ($LASTEXITCODE -ne 0) { throw "Failed to build launcher (exit $LASTEXITCODE)" }
Write-Host "Built $($launcherCs.BaseName).exe"

Write-Host ''
Write-Host 'Done. Double-click the launcher exe to start. If Python is missing, read README.md first.'
