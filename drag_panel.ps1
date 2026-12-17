# 生成音频 · 拖拽小窗
# 列出「生成音频」里的真实 mp3 文件，按住文件名直接拖进剪映时间线 / 素材区即可导入。
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class JyFore {
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
  [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
  [DllImport("user32.dll")] static extern IntPtr SetActiveWindow(IntPtr hWnd);
  [DllImport("user32.dll")] static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
  [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
  [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
  public static void Activate(IntPtr h) {
    if (h == IntPtr.Zero) return;
    if (IsIconic(h)) ShowWindow(h, 9);
    uint pid;
    uint cur = GetCurrentThreadId();
    uint tgt = GetWindowThreadProcessId(h, out pid);
    bool att = AttachThreadInput(cur, tgt, true);
    BringWindowToTop(h);
    keybd_event(0x12, 0, 0, UIntPtr.Zero);        // 按一下 Alt 解开 Windows 的前台限制
    SetForegroundWindow(h);
    keybd_event(0x12, 0, 2, UIntPtr.Zero);
    SetActiveWindow(h);
    if (att) AttachThreadInput(cur, tgt, false);
  }
}
"@

# 点一下拖拽窗 / 开始拖文件时，把剪映窗口切到前台（最小化就还原）
function Switch-ToJianying {
  try {
    $jy = Get-Process -Name JianyingPro -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero } | Select-Object -First 1
    if ($jy) { [JyFore]::Activate($jy.MainWindowHandle) }
  } catch {}
}

$outDir = Join-Path $PSScriptRoot "生成音频"
if (-not (Test-Path -LiteralPath $outDir)) { New-Item -ItemType Directory -Force -Path $outDir | Out-Null }

# 单实例：已经开着就不重复开
$mutex = New-Object System.Threading.Mutex($false, "Local\VoiceDubbing_DragPanel")
$owned = $false
try { $owned = $mutex.WaitOne(0, $false) } catch { $owned = $true }
if (-not $owned) { exit }

$script:outDir = $outDir
$form = New-Object System.Windows.Forms.Form
$form.Text = "生成音频 · 按住文件拖进剪映"
$form.ClientSize = New-Object System.Drawing.Size(410, 420)
$form.StartPosition = [System.Windows.Forms.FormStartPosition]::Manual
$form.WindowState = [System.Windows.Forms.FormWindowState]::Normal
$form.TopMost = $true
$form.Font = New-Object System.Drawing.Font("Microsoft YaHei UI", 9.5)
$form.BackColor = [System.Drawing.Color]::FromArgb(247, 251, 248)
try {
  $ico = Join-Path $PSScriptRoot "icon.ico"
  if (Test-Path -LiteralPath $ico) { $form.Icon = New-Object System.Drawing.Icon($ico) }
} catch {}

$tip = New-Object System.Windows.Forms.Label
$tip.Text = "按住文件名，直接拖到剪映的时间线或素材区"
$tip.Dock = [System.Windows.Forms.DockStyle]::Top
$tip.Height = 36
$tip.TextAlign = [System.Drawing.ContentAlignment]::MiddleLeft
$tip.Padding = New-Object System.Windows.Forms.Padding(12, 0, 0, 0)
$tip.ForeColor = [System.Drawing.Color]::FromArgb(35, 110, 62)
$tip.BackColor = [System.Drawing.Color]::FromArgb(232, 246, 237)
$form.Controls.Add($tip)

$list = New-Object System.Windows.Forms.ListView
$list.Dock = [System.Windows.Forms.DockStyle]::Fill
$list.View = [System.Windows.Forms.View]::Details
$list.FullRowSelect = $true
$list.MultiSelect = $true
$list.HideSelection = $false
$list.BorderStyle = [System.Windows.Forms.BorderStyle]::None
$list.HeaderStyle = [System.Windows.Forms.ColumnHeaderStyle]::Nonclickable
$list.ShowItemToolTips = $true
$list.BackColor = [System.Drawing.Color]::White
[void]$list.Columns.Add("文件名（拖进剪映）", 282)
[void]$list.Columns.Add("时间", 96)
$form.Controls.Add($list)
$list.BringToFront()

# 拖出去 = 真实文件（CF_HDROP），剪映、资源管理器都认
$list.Add_ItemDrag({
  try {
    $files = New-Object System.Collections.Generic.List[string]
    foreach ($it in $list.SelectedItems) {
      $p = [string]$it.Tag
      if ($p -and (Test-Path -LiteralPath $p)) { $files.Add($p) }
    }
    if ($files.Count -gt 0) {
      Switch-ToJianying   # 开始拖就把剪映拉到前台，松手直接落进剪映
      $data = New-Object System.Windows.Forms.DataObject
      $data.SetData([System.Windows.Forms.DataFormats]::FileDrop, $files.ToArray())
      [void]$list.DoDragDrop($data, [System.Windows.Forms.DragDropEffects]::Copy)
    }
  } catch {}
})

$list.Add_MouseClick({ Switch-ToJianying })

$list.Add_DoubleClick({
  try {
    if ($list.SelectedItems.Count -gt 0) {
      $p = [string]$list.SelectedItems[0].Tag
      if ($p -and (Test-Path -LiteralPath $p)) { Start-Process -FilePath $p }
    }
  } catch {}
})

$script:lastSig = ""
$refresh = {
  try {
    $d = $script:outDir
    if (-not (Test-Path -LiteralPath $d)) { return }
    $files = @(Get-ChildItem -LiteralPath $d -Filter *.mp3 -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending)
    $sig = ($files | ForEach-Object { $_.Name + "|" + $_.Length + "|" + $_.LastWriteTime.Ticks }) -join ";"
    if ($sig -eq $script:lastSig) { return }
    $script:lastSig = $sig
    $sel = @{}
    foreach ($it in $list.SelectedItems) { $sel[[string]$it.Tag] = $true }
    $list.BeginUpdate()
    $list.Items.Clear()
    foreach ($f in $files) {
      $li = New-Object System.Windows.Forms.ListViewItem -ArgumentList ([string]$f.Name)
      [void]$li.SubItems.Add($f.LastWriteTime.ToString("MM-dd HH:mm"))
      $li.Tag = [string]$f.FullName
      $li.ToolTipText = [string]$f.FullName
      [void]$list.Items.Add($li)
      if ($sel.ContainsKey([string]$f.FullName)) { $li.Selected = $true }
    }
    $list.EndUpdate()
  } catch {}
}

$form.Add_Shown({
  try {
    $w = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $form.WindowState = [System.Windows.Forms.FormWindowState]::Normal
    $form.Location = New-Object System.Drawing.Point([Math]::Max($w.Left, $w.Right - $form.Width - 24), [Math]::Max($w.Top, $w.Bottom - $form.Height - 24))
  } catch {}
})

$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 800
$timer.Add_Tick({ & $refresh })
$timer.Start()
& $refresh

[System.Windows.Forms.Application]::Run($form)
try { $mutex.ReleaseMutex() } catch {}
