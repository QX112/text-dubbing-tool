# 编译桌面拖拽窗与静默启动器（Windows 自带 .NET Framework 4 的 csc，无需安装 Visual Studio）
# 用法：powershell -ExecutionPolicy Bypass -File .\build.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location -LiteralPath $root

$csc = $null
foreach ($v in @('Framework64', 'Framework')) {
  $p = Join-Path $env:WINDIR "Microsoft.NET\$v\v4.0.30319\csc.exe"
  if (Test-Path -LiteralPath $p) { $csc = $p; break }
}
if (-not $csc) {
  throw '找不到 .NET Framework 4 的 csc.exe，请确认系统已启用 .NET Framework 4.x。'
}
Write-Host "使用编译器: $csc"

# 1. 图标（可选）：把自己的 icon.ico 放到本目录即可被 exe 使用
$ico = Join-Path $root 'icon.ico'

# 2. 编译拖拽窗 drag_panel.exe
$refs = @(
  'System.dll', 'System.Core.dll', 'System.Drawing.dll',
  'System.Windows.Forms.dll', 'System.Web.Extensions.dll'
)
$args1 = @('-nologo', '-codepage:65001', '-target:winexe', '-optimize+',
  "-out:$root\drag_panel.exe")
if (Test-Path -LiteralPath $ico) { $args1 += "-win32icon:$ico" }
foreach ($r in $refs) { $args1 += "-r:$r" }
$args1 += (Join-Path $root 'drag_panel.cs')
& $csc @args1
if ($LASTEXITCODE -ne 0) { throw "编译 drag_panel.exe 失败 (exit $LASTEXITCODE)" }
Write-Host '已生成 drag_panel.exe'

# 3. 编译静默启动器 启动配音工具.exe
$args2 = @('-nologo', '-codepage:65001', '-target:winexe', '-optimize+',
  "-out:$root\启动配音工具.exe")
if (Test-Path -LiteralPath $ico) { $args2 += "-win32icon:$ico" }
$args2 += '-r:System.dll', '-r:System.Windows.Forms.dll'
$args2 += (Join-Path $root '启动配音工具.cs')
& $csc @args2
if ($LASTEXITCODE -ne 0) { throw "编译 启动配音工具.exe 失败 (exit $LASTEXITCODE)" }
Write-Host '已生成 启动配音工具.exe'

Write-Host ''
Write-Host '完成：双击「启动配音工具.exe」即可使用；若未安装 Python，请先阅读 README.md。'
