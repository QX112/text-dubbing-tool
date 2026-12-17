using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
namespace DubbingDragPanel
{
public static class NativeFore
{
[DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
[DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
[DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
[DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
[DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
[DllImport("user32.dll")] static extern IntPtr SetActiveWindow(IntPtr hWnd);
[DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")] static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
[DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
[DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
[DllImport("user32.dll")] static extern void SwitchToThisWindow(IntPtr hWnd, bool fAltTab);
[DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
[DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
[DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
struct RECT { public int L, T, R, B; }
static HashSet<uint> _probe = new HashSet<uint>();
static IntPtr _best = IntPtr.Zero;
static long _bestScore = -1;
public static bool ActivateJianying()
{
try
{
IntPtr h = FindJianyingWindow();
if (h == IntPtr.Zero) return false;
return Activate(h);
}
catch { return false; }
}
static bool EnumCb(IntPtr h, IntPtr lp)
{
try
{
uint pid;
GetWindowThreadProcessId(h, out pid);
if (!_probe.Contains(pid)) return true;
bool iconic = IsIconic(h);
RECT r;
if (!GetWindowRect(h, out r)) return true;
int w = r.R - r.L, hh = r.B - r.T;
if (!iconic && (w < 420 || hh < 320)) return true;
StringBuilder sb = new StringBuilder(160);
GetWindowText(h, sb, 160);
string title = sb.ToString();
StringBuilder cb = new StringBuilder(128);
GetClassName(h, cb, 128);
string cls = cb.ToString();
if (cls.IndexOf("TrayIconMessageWindow", StringComparison.OrdinalIgnoreCase) >= 0) return true;
if (cls.IndexOf("QWindowToolTip", StringComparison.OrdinalIgnoreCase) >= 0) return true;
if (cls.IndexOf("SysShadow", StringComparison.OrdinalIgnoreCase) >= 0) return true;
if (cls.IndexOf("IME", StringComparison.OrdinalIgnoreCase) >= 0) return true;
if (cls.IndexOf("BroadcastEventWindow", StringComparison.OrdinalIgnoreCase) >= 0) return true;
if (title == "QTrayIconMessageWindow") return true;
if (title.IndexOf("更新", StringComparison.OrdinalIgnoreCase) >= 0) return true;
bool vis = IsWindowVisible(h) || iconic;   // 最小化到任务栏的窗 IsWindowVisible 仍为 true；彻底隐藏的内部窗不算
if (!vis) return true;
bool looksMain = title.IndexOf("剪映", StringComparison.Ordinal) >= 0
|| title.IndexOf("Jianying", StringComparison.OrdinalIgnoreCase) >= 0
|| title.IndexOf("CapCut", StringComparison.OrdinalIgnoreCase) >= 0
|| cls.IndexOf("Chrome_WidgetWin", StringComparison.OrdinalIgnoreCase) >= 0
|| cls.IndexOf("Qt", StringComparison.OrdinalIgnoreCase) >= 0;
if (!looksMain && title.Length == 0) return true;
long area = (long)Math.Max(1, w) * Math.Max(1, hh);
long score = iconic ? (4000000000L + area) : area;   // 最小化的主窗优先还原
if (title.IndexOf("剪映", StringComparison.Ordinal) >= 0 ||
title.IndexOf("JianyingPro", StringComparison.OrdinalIgnoreCase) >= 0 ||
title.IndexOf("CapCut", StringComparison.OrdinalIgnoreCase) >= 0)
score += 5000000000L;
if (cls.IndexOf("Chrome_WidgetWin", StringComparison.OrdinalIgnoreCase) >= 0 && title.Length > 0)
score += 1000000000L;
if (score > _bestScore) { _bestScore = score; _best = h; }
}
catch { }
return true;
}
static IntPtr FindJianyingWindow()
{
_probe = new HashSet<uint>();
try
{
foreach (Process p in Process.GetProcessesByName("JianyingPro"))
_probe.Add((uint)p.Id);
}
catch { }
if (_probe.Count == 0) return IntPtr.Zero;
_best = IntPtr.Zero;
_bestScore = -1;
try { EnumWindows(EnumCb, IntPtr.Zero); } catch { }
return _best;
}
public static bool IsJianyingForeground()
{
IntPtr f = GetForegroundWindow();
if (f == IntPtr.Zero) return false;
uint fpid;
GetWindowThreadProcessId(f, out fpid);
return _probe.Contains(fpid);
}
public static bool Activate(IntPtr hWnd)
{
if (hWnd == IntPtr.Zero) return false;
if (IsIconic(hWnd)) { ShowWindow(hWnd, 9); Thread.Sleep(40); }   // SW_RESTORE：最小化时先还原，否则切不过去
ShowWindow(hWnd, 5);                        // SW_SHOW
uint pid;
uint tarThread = GetWindowThreadProcessId(hWnd, out pid);
uint curThread = GetCurrentThreadId();
IntPtr fg = GetForegroundWindow();
uint fgPid;
uint fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out fgPid) : 0;
bool a1 = false, a2 = false;
if (fgThread != 0 && fgThread != curThread) a1 = AttachThreadInput(curThread, fgThread, true);
if (tarThread != 0 && tarThread != curThread) a2 = AttachThreadInput(curThread, tarThread, true);
keybd_event(0x12, 0, 0, UIntPtr.Zero);
keybd_event(0x12, 0, 2, UIntPtr.Zero);
BringWindowToTop(hWnd);
SetForegroundWindow(hWnd);
SetActiveWindow(hWnd);
if (a1) { try { AttachThreadInput(curThread, fgThread, false); } catch { } }
if (a2) { try { AttachThreadInput(curThread, tarThread, false); } catch { } }
if (GetForegroundWindow() != hWnd && !IsJianyingForeground())
{
try { SwitchToThisWindow(hWnd, true); } catch { }
SetForegroundWindow(hWnd);
}
if (GetForegroundWindow() != hWnd && !IsJianyingForeground())
{
keybd_event(0x12, 0, 0, UIntPtr.Zero);
SetForegroundWindow(hWnd);
keybd_event(0x12, 0, 2, UIntPtr.Zero);
}
return GetForegroundWindow() == hWnd || IsJianyingForeground();
}
}
public class MciPlayer
{
[DllImport("winmm.dll", CharSet = CharSet.Unicode)]
static extern int mciSendString(string cmd, StringBuilder ret, int retLen, IntPtr hwnd);
const string ALIAS = "dubpreview";
public string CurrentPath = "";
public long Duration = 0;
public long Position = 0;
public bool Playing = false;
public bool Opened = false;
static string Cmd(string c)
{
StringBuilder sb = new StringBuilder(256);
try { mciSendString(c, sb, sb.Capacity, IntPtr.Zero); } catch { }
return sb.ToString();
}
public void Close()
{
if (Opened)
{
Cmd("stop " + ALIAS);
Cmd("close " + ALIAS);
}
Opened = false;
Playing = false;
CurrentPath = "";
Duration = 0;
Position = 0;
}
public bool Open(string path)
{
Close();
string p = path.Replace("\"", "");
int err = mciSendString("open \"" + p + "\" type mpegvideo alias " + ALIAS, null, 0, IntPtr.Zero);
if (err != 0)
err = mciSendString("open \"" + p + "\" alias " + ALIAS, null, 0, IntPtr.Zero);
if (err != 0)
err = mciSendString("open \"" + p + "\" type waveaudio alias " + ALIAS, null, 0, IntPtr.Zero);
if (err != 0) return false;
Opened = true;
Cmd("set " + ALIAS + " time format milliseconds");
long len;
if (long.TryParse(Cmd("status " + ALIAS + " length").Trim(), out len) && len > 0) Duration = len;
CurrentPath = path;
Position = 0;
Playing = false;
return true;
}
public void PlayFrom(long ms)
{
if (!Opened) return;
if (ms < 0) ms = 0;
if (Duration > 0 && ms >= Duration - 30) ms = 0;
Cmd("play " + ALIAS + " from " + ms);
Position = ms;
Playing = true;
}
public void Pause()
{
if (!Opened || !Playing) return;
Cmd("pause " + ALIAS);
long p;
if (long.TryParse(Cmd("status " + ALIAS + " position").Trim(), out p)) Position = p;
Playing = false;
}
public void SeekTo(long ms)
{
if (!Opened) return;
if (ms < 0) ms = 0;
if (Duration > 0 && ms > Duration - 20) ms = Math.Max(0, Duration - 20);
if (Playing) Cmd("play " + ALIAS + " from " + ms);
else Cmd("seek " + ALIAS + " to " + ms);
Position = ms;
}
public bool Poll()
{
if (!Opened || !Playing) return false;
long p;
if (long.TryParse(Cmd("status " + ALIAS + " position").Trim(), out p)) Position = p;
string mode = Cmd("status " + ALIAS + " mode").Trim();
if (mode == "stopped")
{
Playing = false;
Position = Duration;
return false;
}
return true;
}
}
public class Item
{
public string Path;        // 本地文件路径；在线音效为已缓存的试听 wav 路径
public string Name;
public string Meta;
public bool IsSfx;
public string OnlineId;    // 非空 = 在线音效
public string TargetFile;  // 下载到「音效库」后的文件名
public bool Downloaded;
public string Key { get { return OnlineId != null ? ("online:" + OnlineId) : Path; } }
public bool IsOnline { get { return OnlineId != null; } }
}
public class PanelForm : Form
{
const int W = 436;
const int H = 628;
const int HeaderH = 74;
const int TabH = 46;
const int BodyTop = HeaderH + TabH;
const int SubH = 42;      // 音效页签下「在线 / 本地」切换条
const int FooterH = 46;
const int MarginX = 14;
const int ItemH = 62;
const int ItemGap = 8;
const int CardW = 398;
static readonly Color CBg1 = Color.FromArgb(13, 20, 17);
static readonly Color CBg2 = Color.FromArgb(20, 30, 25);
static readonly Color ColAccent = Color.FromArgb(62, 220, 147);
static readonly Color ColAccent2 = Color.FromArgb(111, 227, 172);
static readonly Color ColText = Color.FromArgb(228, 242, 233);
static readonly Color ColTextBright = Color.FromArgb(243, 251, 246);
static readonly Color ColMuted = Color.FromArgb(127, 153, 139);
static readonly Color ColMuted2 = Color.FromArgb(104, 131, 117);
static readonly Color ColSep = Color.FromArgb(31, 45, 37);
Font fTitle, fSec, fPill, fName, fMeta;
List<Item> voices = new List<Item>();
List<Item> sfx = new List<Item>();
HashSet<string> sfxNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // 已入库文件名缓存，绘制时不再逐个 File.Exists
List<Item> online = new List<Item>();
List<Rectangle> voiceRects = new List<Rectangle>();
List<Rectangle> sfxRects = new List<Rectangle>();
int tab = 0;             // 0 = 配音，1 = 音效；默认显示配音
int sfxSrc = 0;          // 音效来源：0 = 在线（默认），1 = 本地
int emptyY, contentBottom;
int scrollY = 0, maxScroll = 0;
bool onlineLoading = false, onlineLoaded = false;
string onlineError = "";
int onlineMatched = 0, onlineTotal = 0;
DateTime lastOnlineTry = DateTime.MinValue;
HashSet<string> loadingPreview = new HashSet<string>();
string _serverBase = null;
HashSet<string> selected = new HashSet<string>();
bool bandActive = false;
Rectangle bandRect;
Point bandStart;
HashSet<string> preview = null;
HashSet<string> bandBase = new HashSet<string>();
int downIdx = -1;
Point downPt;
bool dragStarted = false;
bool draggingForm = false;
Point dragOffset;
bool scrollDragging = false;
int scrollDragOff = 0;
Rectangle closeRect, minRect, switchRect, thumbRect, trackRect;
Rectangle tabVoiceRect, tabSfxRect, onlineBtnRect, localBtnRect;
int hoverIdx = -1;
int hoverTab = -1;
int hoverSub = -1;
int hoverBtn = 0; // 1 min, 2 close, 3 switch
int hoverZone = 0; // 卡片内悬停分区：1 播放键, 2 进度条
bool switchFlash = false;
DateTime switchFlashAt = DateTime.MinValue;
string flashText = "";
bool flashOk = true;
MciPlayer player = new MciPlayer();
bool seeking = false;
int seekIdx = -1;
System.Windows.Forms.Timer timer;
System.Windows.Forms.Timer oneShot;
System.Windows.Forms.Timer playTimer;
System.Windows.Forms.Timer activateTimer;
bool feedbackOn = true;
string lastSig = "";
string appDir, voiceDir, sfxDir;
public PanelForm()
{
appDir = Path.GetDirectoryName(Application.ExecutablePath);
voiceDir = Path.Combine(appDir, "生成音频");
sfxDir = Path.Combine(appDir, "音效库");
FormBorderStyle = FormBorderStyle.None;
TopMost = true;
ShowInTaskbar = true;
StartPosition = FormStartPosition.Manual;
ClientSize = new Size(W, H);
Text = "配音 · 音效拖拽窗";
try
{
string ico = Path.Combine(appDir, "icon.ico");
if (File.Exists(ico)) Icon = new Icon(ico);
else
{
Icon exeIco = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
if (exeIco != null) Icon = exeIco;
}
}
catch { }
DoubleBuffered = true;
SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
fTitle = new Font("Microsoft YaHei UI", 13.5f, FontStyle.Bold);
fSec = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
fPill = new Font("Microsoft YaHei UI", 7.8f, FontStyle.Bold);
fName = new Font("Microsoft YaHei UI", 9.8f, FontStyle.Bold);
fMeta = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Regular);
UpdateRegion();
LoadLists(true);
ComputeLayout();
timer = new System.Windows.Forms.Timer();
timer.Interval = 700;
timer.Tick += delegate
{
if (!Visible)   // 收起时不做目录刷新，省点 CPU；再弹出时 ShowFromSignal 会刷新
{
if (switchFlash && (DateTime.Now - switchFlashAt).TotalMilliseconds > 1900) switchFlash = false;
return;
}
RefreshData(false);
if (switchFlash && (DateTime.Now - switchFlashAt).TotalMilliseconds > 1900)
{
switchFlash = false;
Invalidate();
}
};
timer.Start();
playTimer = new System.Windows.Forms.Timer();
playTimer.Interval = 120;
playTimer.Tick += delegate
{
if (player.Opened && player.Playing)
{
player.Poll();
Invalidate();
}
};
playTimer.Start();
}
bool everShown = false;
public void ShowFromSignal()
{
RefreshData(false);
if (!everShown)
{
Rectangle wa = Screen.PrimaryScreen.WorkingArea;
Location = new Point(wa.Right - W - 24, wa.Bottom - H - 24);
}
if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
if (!Visible) Show();
EnsureOnlineLoaded();   // Show() 之后句柄一定存在
TopMost = false;
TopMost = true;   // 强制重新套用置顶（构造函数里设过 true，句柄后建时不会再触发一次）
BringToFront();
Invalidate();
everShown = true;
}
protected override void OnVisibleChanged(EventArgs e)
{
base.OnVisibleChanged(e);
if (!Visible && player.Playing)
{
player.Pause();
Invalidate();
}
}
public void WarmUp()
{
try
{
IntPtr h = Handle;
EnsureOnlineLoaded();   // 句柄已建好再拉在线音效，避免 BeginInvoke 落空
using (Bitmap b = new Bitmap(W, H))
{
using (Graphics gb = Graphics.FromImage(b))
{
PaintEventArgs pe = new PaintEventArgs(gb, new Rectangle(0, 0, W, H));
OnPaint(pe);
}
}
}
catch { }
}
protected override void OnFormClosing(FormClosingEventArgs e)
{
if (e.CloseReason == CloseReason.UserClosing)
{
e.Cancel = true;
Hide();
return;
}
base.OnFormClosing(e);
}
protected override CreateParams CreateParams
{
get
{
CreateParams cp = base.CreateParams;
cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
return cp;
}
}
void UpdateRegion()
{
using (GraphicsPath p = RoundRect(new RectangleF(0, 0, W, H), 14))
{
Region old = Region;
Region = new Region(p);
if (old != null) old.Dispose();
}
}
protected override void OnResize(EventArgs e)
{
base.OnResize(e);
if (Region == null) UpdateRegion();
Invalidate();
}
static string FmtSize(long len)
{
if (len >= 1024 * 1024) return (len / 1048576.0).ToString("0.0") + " MB";
return Math.Max(1, (int)Math.Round(len / 1024.0)) + " KB";
}
string ComputeSig()
{
StringBuilder sb = new StringBuilder();
try
{
if (Directory.Exists(voiceDir))
{
FileInfo[] fis = new DirectoryInfo(voiceDir).GetFiles("*.mp3");
sb.Append("|V").Append(fis.Length);
foreach (FileInfo f in fis) sb.Append(';').Append(f.Name).Append(':').Append(f.LastWriteTimeUtc.Ticks).Append(':').Append(f.Length);
}
}
catch { }
try
{
if (Directory.Exists(sfxDir))
{
List<FileInfo> all = new List<FileInfo>();
foreach (string ext in new string[] { "*.mp3", "*.wav", "*.m4a", "*.flac", "*.ogg" })
all.AddRange(new DirectoryInfo(sfxDir).GetFiles(ext));
sb.Append("|S").Append(all.Count);
foreach (FileInfo f in all) sb.Append(';').Append(f.Name).Append(':').Append(f.LastWriteTimeUtc.Ticks).Append(':').Append(f.Length);
}
}
catch { }
return sb.ToString();
}
void RefreshData(bool force)
{
string sig = ComputeSig();
if (!force && sig == lastSig) return;
lastSig = sig;
int oldVoices = voices.Count;
LoadLists(false);
if (voices.Count > oldVoices && tab != 0)
{
tab = 0;
scrollY = 0;
hoverIdx = -1;
hoverZone = 0;
selected.Clear();
}
if (player.CurrentPath != "" && !File.Exists(player.CurrentPath)) player.Close();
ComputeLayout();
Invalidate();
}
void LoadLists(bool initial)
{
voices.Clear();
sfx.Clear();
sfxNames.Clear();
try
{
if (Directory.Exists(voiceDir))
{
FileInfo[] fis = new DirectoryInfo(voiceDir).GetFiles("*.mp3");
Array.Sort(fis, delegate(FileInfo a, FileInfo b)
{
int c = b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);
if (c != 0) return c;
return string.Compare(b.Name, a.Name, StringComparison.OrdinalIgnoreCase);
});
foreach (FileInfo f in fis)
{
if (f.Name.StartsWith("~") || f.Length <= 0) continue;
Item it = new Item();
it.Path = f.FullName;
it.Name = Path.GetFileNameWithoutExtension(f.Name);
it.Meta = f.LastWriteTime.ToString("HH:mm") + " · " + FmtSize(f.Length);
it.IsSfx = false;
voices.Add(it);
}
}
}
catch { }
try
{
if (Directory.Exists(sfxDir))
{
List<FileInfo> all = new List<FileInfo>();
foreach (string ext in new string[] { "*.mp3", "*.wav", "*.m4a", "*.flac", "*.ogg" })
all.AddRange(new DirectoryInfo(sfxDir).GetFiles(ext));
all.Sort(delegate(FileInfo a, FileInfo b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
foreach (FileInfo f in all)
{
if (f.Name.StartsWith("~") || f.Length <= 0) continue;
Item it = new Item();
it.Path = f.FullName;
string nm = Path.GetFileNameWithoutExtension(f.Name);
nm = Regex.Replace(nm, @"^[0-9０-９]+[\s\-_\.、]*", "");
it.Name = nm;
it.Meta = "音效 · " + FmtSize(f.Length);
it.IsSfx = true;
sfx.Add(it);
sfxNames.Add(f.Name);
}
}
}
catch { }
if (!initial)
{
HashSet<string> exists = new HashSet<string>();
foreach (Item it in voices) exists.Add(it.Key);
foreach (Item it in sfx) exists.Add(it.Key);
foreach (Item it in online) exists.Add(it.Key);
List<string> dead = new List<string>();
foreach (string p in selected) if (!exists.Contains(p)) dead.Add(p);
foreach (string p in dead) selected.Remove(p);
}
}
static string SafeId(string sid)
{
return Regex.Replace(sid ?? "", @"[^a-zA-Z0-9_.-]+", "_");
}
static string ReadResp(HttpWebRequest req)
{
using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
using (Stream s = resp.GetResponseStream())
using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
return sr.ReadToEnd();
}
string GetServerBase()
{
if (_serverBase != null) return _serverBase;
for (int port = 8765; port < 8785; port++)
{
try
{
HttpWebRequest req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/api/health");
req.Proxy = null;
req.Timeout = 450;
req.ReadWriteTimeout = 450;
req.KeepAlive = false;
string t = ReadResp(req);
if (t.IndexOf("voice-dubbing-tool", StringComparison.Ordinal) >= 0)
{
_serverBase = "http://127.0.0.1:" + port;
return _serverBase;
}
}
catch { }
}
return null;
}
string HttpGetText(string url, int timeoutMs)
{
HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
req.Proxy = null;
req.Timeout = timeoutMs;
req.ReadWriteTimeout = timeoutMs;
req.KeepAlive = false;
return ReadResp(req);
}
string HttpPostJson(string url, string json, int timeoutMs)
{
HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
req.Proxy = null;
req.Method = "POST";
req.ContentType = "application/json; charset=utf-8";
req.Timeout = timeoutMs;
req.ReadWriteTimeout = timeoutMs;
req.KeepAlive = false;
byte[] body = Encoding.UTF8.GetBytes(json);
req.ContentLength = body.Length;
using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
return ReadResp(req);
}
static string JsonStr(Dictionary<string, object> d, string k)
{
object v;
if (d != null && d.TryGetValue(k, out v) && v != null) return Convert.ToString(v);
return "";
}
static bool JsonBool(Dictionary<string, object> d, string k)
{
object v;
if (d == null || !d.TryGetValue(k, out v) || v == null) return false;
if (v is bool) return (bool)v;
string s = Convert.ToString(v);
return s == "True" || s == "true" || s == "1";
}
static double JsonDbl(Dictionary<string, object> d, string k)
{
object v;
if (d == null || !d.TryGetValue(k, out v) || v == null) return 0;
try { return Convert.ToDouble(v); } catch { return 0; }
}
List<Item> ParseOnline(string json, out int matched, out int total)
{
matched = 0; total = 0;
List<Item> res = new List<Item>();
JavaScriptSerializer js = new JavaScriptSerializer();
js.MaxJsonLength = 16 * 1024 * 1024;
Dictionary<string, object> root = js.DeserializeObject(json) as Dictionary<string, object>;
if (root == null) return res;
if (root.ContainsKey("ok") && !JsonBool(root, "ok")) throw new Exception(JsonStr(root, "error"));
object mo, to;
if (root.TryGetValue("matched", out mo) && mo != null) { try { matched = Convert.ToInt32(mo); } catch { } }
if (root.TryGetValue("total_catalog", out to) && to != null) { try { total = Convert.ToInt32(to); } catch { } }
object io;
if (root.TryGetValue("items", out io) && io is object[])
{
foreach (object o in (object[])io)
{
Dictionary<string, object> d = o as Dictionary<string, object>;
if (d == null) continue;
string id = JsonStr(d, "id");
if (id.Length == 0) continue;
Item it = new Item();
it.OnlineId = id;
it.TargetFile = JsonStr(d, "target");
it.Name = JsonStr(d, "name");
if (it.Name.Length == 0) it.Name = id;
string cat = JsonStr(d, "cat_cn");
if (cat.Length == 0) cat = "音效";
double dur = JsonDbl(d, "duration");
string meta = "在线 · " + cat;
if (dur > 0) meta += " · " + dur.ToString("0.0") + "s";
it.Meta = meta;
it.IsSfx = true;
it.Downloaded = JsonBool(d, "downloaded");
res.Add(it);
}
}
return res;
}
void EnsureOnlineLoaded()
{
if (onlineLoaded || onlineLoading) return;
if (onlineError.Length > 0 && (DateTime.Now - lastOnlineTry).TotalSeconds < 4) return;
LoadOnlineAsync(false);
}
void LoadOnlineAsync(bool append)
{
if (onlineLoading) return;
if (append && (online.Count >= onlineMatched)) return;
onlineLoading = true;
lastOnlineTry = DateTime.Now;
if (!append) onlineError = "";
int reqOffset = append ? online.Count : 0;
Invalidate();
ThreadPool.QueueUserWorkItem(delegate
{
List<Item> got = null;
int matched = 0, total = 0;
string err = null;
try
{
string b = GetServerBase();
if (b == null) throw new Exception("本地服务未启动");
string txt = HttpGetText(b + "/api/sfx/online?limit=100&offset=" + reqOffset, 25000);
got = ParseOnline(txt, out matched, out total);
}
catch (Exception ex) { err = ex.Message ?? "加载失败"; _serverBase = null; }
try
{
BeginInvoke((MethodInvoker)delegate
{
onlineLoading = false;
if (err != null)
{
if (online.Count == 0) onlineError = "在线音效加载失败，检查网络后点「在线」重试";
}
else
{
if (!append) online.Clear();
HashSet<string> have = new HashSet<string>();
foreach (Item x in online) have.Add(x.OnlineId);
foreach (Item x in got)
if (!have.Contains(x.OnlineId)) { online.Add(x); have.Add(x.OnlineId); }
onlineMatched = matched;
onlineTotal = total;
onlineLoaded = true;
onlineError = "";
}
if (tab == 1) ComputeLayout();
Invalidate();
});
}
catch { }
});
}
string OnlineCachePath(Item it)
{
string dir = Path.Combine(appDir, "_sfx_cache", "panel_wav");
return Path.Combine(dir, SafeId(it.OnlineId) + ".wav");
}
bool OnlinePreviewReady(Item it)
{
if (!it.IsOnline) return !string.IsNullOrEmpty(it.Path) && File.Exists(it.Path);
if (!string.IsNullOrEmpty(it.Path) && File.Exists(it.Path) && new FileInfo(it.Path).Length > 1000) return true;
string srvWav = Path.Combine(appDir, "_sfx_cache", "wav", SafeId(it.OnlineId) + ".wav");
if (File.Exists(srvWav) && new FileInfo(srvWav).Length > 1000) { it.Path = srvWav; return true; }
return false;
}
void RequestOnlinePreview(Item it)
{
if (it == null || !it.IsOnline) return;
if (loadingPreview.Contains(it.OnlineId)) return;
loadingPreview.Add(it.OnlineId);
flashText = "正在加载试听…";
flashOk = true;
switchFlash = true;
switchFlashAt = DateTime.Now;
Invalidate();
string sid = it.OnlineId;
ThreadPool.QueueUserWorkItem(delegate
{
string cache = OnlineCachePath(it);
string err = null;
try
{
string b = GetServerBase();
if (b == null) throw new Exception("本地服务未启动");
string url = b + "/api/sfx/online/audio?id=" + Uri.EscapeDataString(sid);
HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
req.Proxy = null;
req.Timeout = 30000;
req.ReadWriteTimeout = 30000;
req.KeepAlive = false;
byte[] data;
using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
using (Stream s = resp.GetResponseStream())
using (MemoryStream ms = new MemoryStream())
{
s.CopyTo(ms);
data = ms.ToArray();
}
if (data.Length < 1000) throw new Exception("音频为空");
Directory.CreateDirectory(Path.GetDirectoryName(cache));
string tmp = cache + "." + Thread.CurrentThread.ManagedThreadId + ".tmp";
File.WriteAllBytes(tmp, data);
if (File.Exists(cache)) File.Delete(cache);
File.Move(tmp, cache);
}
catch (Exception ex) { err = ex.Message ?? "加载失败"; _serverBase = null; }
try
{
BeginInvoke((MethodInvoker)delegate
{
loadingPreview.Remove(sid);
if (err != null)
{
flashText = "在线音效加载失败，检查网络";
flashOk = false;
switchFlash = true;
switchFlashAt = DateTime.Now;
Invalidate();
return;
}
it.Path = cache;
if (tab == 1 && sfxSrc == 0) PlayItemNow(it);
});
}
catch { }
});
}
string ResolveOnlineToLibrary(Item it)
{
if (!it.IsOnline) return it.Path;
if (!string.IsNullOrEmpty(it.TargetFile))
{
string ex = Path.Combine(sfxDir, it.TargetFile);
if (File.Exists(ex) && new FileInfo(ex).Length > 1000) { it.Downloaded = true; return ex; }
}
string b = GetServerBase();
if (b == null) throw new Exception("本地服务未启动");
string json = "{\"id\":" + new JavaScriptSerializer().Serialize(it.OnlineId) + "}";
string resp = HttpPostJson(b + "/api/sfx/online/download", json, 45000);
Dictionary<string, object> d = new JavaScriptSerializer().DeserializeObject(resp) as Dictionary<string, object>;
if (d == null || !JsonBool(d, "ok"))
throw new Exception(d != null && JsonStr(d, "error").Length > 0 ? JsonStr(d, "error") : "下载失败");
string file = JsonStr(d, "file");
if (file.Length == 0) file = it.TargetFile;
string path = Path.Combine(sfxDir, file);
if (!File.Exists(path)) throw new Exception("下载后找不到文件");
it.Downloaded = true;
it.TargetFile = file;
return path;
}
List<Item> SfxVisible()
{
return sfxSrc == 0 ? online : sfx;
}
int ListTop()
{
return BodyTop + (tab == 1 ? SubH : 0);
}
void ComputeLayout()
{
voiceRects.Clear();
sfxRects.Clear();
int y = ListTop() + 8;
emptyY = y;
if (tab == 0)
{
for (int i = 0; i < voices.Count; i++)
{
voiceRects.Add(new Rectangle(MarginX, y, CardW, ItemH));
y += ItemH + ItemGap;
}
}
else
{
List<Item> sf = SfxVisible();
for (int i = 0; i < sf.Count; i++)
{
sfxRects.Add(new Rectangle(MarginX, y, CardW, ItemH));
y += ItemH + ItemGap;
}
}
contentBottom = y + 6;
maxScroll = Math.Max(0, contentBottom - (H - FooterH));
ClampScroll();
}
Item ItemAt(int idx)
{
if (idx < voices.Count) return voices[idx];
int j = idx - voices.Count;
List<Item> sf = SfxVisible();
if (j >= 0 && j < sf.Count) return sf[j];
return null;
}
Rectangle RectAt(int idx)
{
if (idx < voices.Count && idx < voiceRects.Count) return voiceRects[idx];
int j = idx - voices.Count;
if (j >= 0 && j < sfxRects.Count) return sfxRects[j];
return Rectangle.Empty;
}
int HitItem(Point clientPt)
{
if (clientPt.Y < ListTop() || clientPt.Y >= H - FooterH) return -1;
int cy = clientPt.Y + scrollY;
if (tab == 0)
{
for (int i = 0; i < voiceRects.Count; i++)
{
Rectangle r = voiceRects[i];
if (clientPt.X >= r.X && clientPt.X <= r.Right && cy >= r.Y && cy <= r.Bottom) return i;
}
}
else
{
int baseIdx = voices.Count;
for (int i = 0; i < sfxRects.Count; i++)
{
Rectangle r = sfxRects[i];
if (clientPt.X >= r.X && clientPt.X <= r.Right && cy >= r.Y && cy <= r.Bottom) return baseIdx + i;
}
}
return -1;
}
bool IsSelForPaint(Item it, Rectangle rect)
{
if (bandActive)
{
if (preview != null && preview.Contains(it.Key)) return true;
return rect.IntersectsWith(bandRect);
}
return selected.Contains(it.Key);
}
void RecomputePreview()
{
preview = new HashSet<string>(bandBase);
if (tab == 0)
{
for (int i = 0; i < voices.Count; i++)
if (voiceRects[i].IntersectsWith(bandRect)) preview.Add(voices[i].Key);
}
else
{
List<Item> sf = SfxVisible();
for (int i = 0; i < sf.Count && i < sfxRects.Count; i++)
if (sfxRects[i].IntersectsWith(bandRect)) preview.Add(sf[i].Key);
}
}
List<Item> OrderedSelectedItems()
{
List<Item> res = new List<Item>();
foreach (Item it in voices) if (selected.Contains(it.Key)) res.Add(it);
foreach (Item it in sfx) if (selected.Contains(it.Key)) res.Add(it);
foreach (Item it in online) if (selected.Contains(it.Key)) res.Add(it);
return res;
}
void ClampScroll()
{
if (scrollY > maxScroll) scrollY = maxScroll;
if (scrollY < 0) scrollY = 0;
}
static GraphicsPath RoundRect(RectangleF r, float rad)
{
GraphicsPath p = new GraphicsPath();
float d = rad * 2f;
if (d > r.Width) d = r.Width;
if (d > r.Height) d = r.Height;
p.AddArc(r.X, r.Y, d, d, 180, 90);
p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
p.CloseFigure();
return p;
}
protected override void OnPaint(PaintEventArgs e)
{
Graphics g = e.Graphics;
g.SmoothingMode = SmoothingMode.AntiAlias;
g.PixelOffsetMode = PixelOffsetMode.HighQuality;
using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, W, H + 1), CBg1, CBg2, 90f))
g.FillRectangle(bg, 0, 0, W, H);
using (GraphicsPath gp = new GraphicsPath())
{
gp.AddEllipse(W - 200, -170, 360, 320);
using (PathGradientBrush pgb = new PathGradientBrush(gp))
{
pgb.CenterColor = Color.FromArgb(44, 46, 196, 128);
pgb.SurroundColors = new Color[] { Color.FromArgb(0, 46, 196, 128) };
g.FillPath(pgb, gp);
}
}
using (GraphicsPath outer = RoundRect(new RectangleF(0.5f, 0.5f, W - 1f, H - 1f), 14))
using (Pen pen = new Pen(Color.FromArgb(46, 62, 88, 72), 1f))
g.DrawPath(pen, outer);
DrawHeader(g);
DrawTabs(g);
if (tab == 1) DrawSubTabs(g);
int listTop = ListTop();
int viewH = H - listTop - FooterH;
using (Bitmap bodyBmp = new Bitmap(W, viewH, PixelFormat.Format32bppPArgb))
{
using (Graphics gb = Graphics.FromImage(bodyBmp))
{
gb.SmoothingMode = SmoothingMode.AntiAlias;
gb.PixelOffsetMode = PixelOffsetMode.HighQuality;
gb.Clear(Color.Transparent);
DrawBody(gb, -listTop - scrollY);   // 位图局部坐标：0 = 视口顶部
}
g.DrawImage(bodyBmp, new Rectangle(0, listTop, W, viewH), 0, 0, W, viewH, GraphicsUnit.Pixel);
}
DrawFooter(g);
DrawScrollbar(g);
}
void DrawTabs(Graphics g)
{
Rectangle bar = new Rectangle(MarginX, HeaderH + 8, CardW, 31);
using (GraphicsPath bp = RoundRect(new RectangleF(bar.X, bar.Y, bar.Width, bar.Height), 10))
{
using (SolidBrush b = new SolidBrush(Color.FromArgb(16, 26, 21))) g.FillPath(b, bp);
using (Pen p = new Pen(Color.FromArgb(31, 45, 37), 1f)) g.DrawPath(p, bp);
}
int pad = 3;
int halfW = (CardW - pad * 2) / 2;
tabVoiceRect = new Rectangle(bar.X + pad, bar.Y + pad, halfW, bar.Height - pad * 2);
tabSfxRect = new Rectangle(tabVoiceRect.Right, bar.Y + pad, halfW, bar.Height - pad * 2);
string sfxCountTxt;
if (sfxSrc == 0) sfxCountTxt = onlineLoaded ? onlineMatched.ToString() : (onlineLoading ? "…" : "0");
else sfxCountTxt = sfx.Count.ToString();
DrawTab(g, tabVoiceRect, 0, "配音", voices.Count.ToString());
DrawTab(g, tabSfxRect, 1, "音效", sfxCountTxt);
using (Pen sp = new Pen(Color.FromArgb(24, 36, 30), 1f))
g.DrawLine(sp, 14, BodyTop - 1, W - 14, BodyTop - 1);
}
void DrawSubTabs(Graphics g)
{
Rectangle bar = new Rectangle(MarginX, BodyTop + 7, 196, 28);
using (GraphicsPath bp = RoundRect(new RectangleF(bar.X, bar.Y, bar.Width, bar.Height), 9))
{
using (SolidBrush b = new SolidBrush(Color.FromArgb(14, 23, 19))) g.FillPath(b, bp);
using (Pen p = new Pen(Color.FromArgb(29, 43, 35), 1f)) g.DrawPath(p, bp);
}
int pad = 3;
int halfW = (bar.Width - pad * 2) / 2;
onlineBtnRect = new Rectangle(bar.X + pad, bar.Y + pad, halfW, bar.Height - pad * 2);
localBtnRect = new Rectangle(onlineBtnRect.Right, bar.Y + pad, halfW, bar.Height - pad * 2);
DrawSubBtn(g, onlineBtnRect, 0, onlineLoading && !onlineLoaded ? "在线 …" : "在线");
DrawSubBtn(g, localBtnRect, 1, "本地 " + sfx.Count);
string hint = sfxSrc == 0
? (onlineTotal > 0 ? "CC0 可商用 · " + onlineTotal + " 条" : "CC0 可商用 · 在线音效")
: "本地 · 可拖进剪映";
Rectangle hr = new Rectangle(bar.Right + 6, bar.Y, W - MarginX - bar.Right - 6, bar.Height);
TextRenderer.DrawText(g, hint, fMeta, hr, ColMuted2, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
}
void DrawSubBtn(Graphics g, Rectangle r, int id, string label)
{
bool active = (sfxSrc == id);
bool hov = hoverSub == id;
if (active)
{
using (GraphicsPath p = RoundRect(new RectangleF(r.X, r.Y, r.Width, r.Height), 7))
{
using (SolidBrush b = new SolidBrush(Color.FromArgb(27, 60, 45))) g.FillPath(b, p);
using (Pen pen = new Pen(Color.FromArgb(52, 112, 84), 1f)) g.DrawPath(pen, p);
}
}
else if (hov)
{
using (GraphicsPath p = RoundRect(new RectangleF(r.X, r.Y, r.Width, r.Height), 7))
using (SolidBrush b = new SolidBrush(Color.FromArgb(23, 38, 30))) g.FillPath(b, p);
}
Color tc = active ? ColAccent2 : (hov ? ColText : ColMuted);
TextRenderer.DrawText(g, label, fMeta, r, tc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
}
void DrawTab(Graphics g, Rectangle r, int id, string label, string count)
{
bool active = (tab == id);
bool hov = hoverTab == id;
if (active)
{
using (GraphicsPath p = RoundRect(new RectangleF(r.X, r.Y, r.Width, r.Height), 8))
using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height + 1), Color.FromArgb(87, 231, 163), Color.FromArgb(30, 190, 123), 0f))
g.FillPath(lb, p);
}
else if (hov)
{
using (GraphicsPath p = RoundRect(new RectangleF(r.X, r.Y, r.Width, r.Height), 8))
using (SolidBrush b = new SolidBrush(Color.FromArgb(24, 39, 31))) g.FillPath(b, p);
}
string txt = label + "  " + count;
Color tc = active ? Color.FromArgb(8, 30, 21) : (hov ? ColText : ColMuted);
TextRenderer.DrawText(g, txt, fSec, r, tc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
}
void DrawBody(Graphics g, int offsetY)
{
int viewH = H - ListTop() - FooterH;
if (tab == 0)
{
if (voices.Count == 0)
{
DrawEmpty(g, emptyY + offsetY, "生成好的语音会出现在这里，直接拖进剪映");
}
else
{
for (int i = 0; i < voices.Count && i < voiceRects.Count; i++)
{
Rectangle r = voiceRects[i];
int cy = r.Y + offsetY;
if (cy + r.Height <= 0 || cy >= viewH) continue;
Item it = voices[i];
DrawCard(g, new Rectangle(r.X, cy, r.Width, r.Height), it, i, IsSelForPaint(it, r), hoverIdx == i);
}
}
}
else
{
List<Item> sf = SfxVisible();
if (sf.Count == 0)
{
string msg;
if (sfxSrc == 0)
{
if (onlineError.Length > 0) msg = "在线音效加载失败 · 点「在线」重试";
else if (onlineLoading) msg = "在线音效加载中…";
else msg = "在线音效库暂时是空的";
}
else
{
msg = "本地音效库是空的，把音效文件放进「音效库」就会出现在这里";
}
DrawEmpty(g, emptyY + offsetY, msg);
}
else
{
int baseIdx = voices.Count;
for (int i = 0; i < sf.Count && i < sfxRects.Count; i++)
{
Rectangle r = sfxRects[i];
int cy = r.Y + offsetY;
if (cy + r.Height <= 0 || cy >= viewH) continue;
Item it = sf[i];
DrawCard(g, new Rectangle(r.X, cy, r.Width, r.Height), it, baseIdx + i, IsSelForPaint(it, r), hoverIdx == baseIdx + i);
}
}
}
if (bandActive && bandRect.Width > 0 && bandRect.Height > 0)
{
RectangleF br = new RectangleF(bandRect.X, bandRect.Y + offsetY, bandRect.Width, bandRect.Height);
using (GraphicsPath bp = RoundRect(br, 4))
{
using (SolidBrush bf = new SolidBrush(Color.FromArgb(40, 62, 220, 147))) g.FillPath(bf, bp);
using (Pen pen = new Pen(Color.FromArgb(200, 62, 220, 147), 1.2f))
{
pen.DashStyle = DashStyle.Dash;
pen.DashPattern = new float[] { 4f, 3f };
g.DrawPath(pen, bp);
}
}
}
}
void DrawHeader(Graphics g)
{
RectangleF lr = new RectangleF(18, 18, 38, 38);
using (GraphicsPath lp = RoundRect(lr, 11))
using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(18, 18, 38, 39), Color.FromArgb(87, 231, 163), Color.FromArgb(25, 178, 116), 45f))
g.FillPath(lb, lp);
float[] hs = new float[] { 9f, 17f, 23f, 13f };
using (SolidBrush wb = new SolidBrush(Color.FromArgb(240, 255, 255, 255)))
{
for (int i = 0; i < 4; i++)
{
float bx = 25.5f + i * 5.6f;
float bh = hs[i];
using (GraphicsPath barp = RoundRect(new RectangleF(bx, 37f - bh / 2f, 3.2f, bh), 1.6f))
g.FillPath(wb, barp);
}
}
TextRenderer.DrawText(g, "配音 · 音效 拖拽窗", fTitle, new Point(66, 14), ColTextBright, TextFormatFlags.NoPadding);
TextRenderer.DrawText(g, "点 ▶ 试听 · 拖进度条 · 拖卡片进剪映", fMeta, new Point(67, 43), ColMuted, TextFormatFlags.NoPadding);
minRect = new Rectangle(W - 78, 18, 30, 30);
closeRect = new Rectangle(W - 44, 18, 30, 30);
bool hMin = hoverBtn == 1;
bool hClose = hoverBtn == 2;
if (hMin)
{
using (GraphicsPath p = RoundRect(new RectangleF(minRect.X, minRect.Y, minRect.Width, minRect.Height), 8))
using (SolidBrush b = new SolidBrush(Color.FromArgb(28, 40, 33))) g.FillPath(b, p);
}
if (hClose)
{
using (GraphicsPath p = RoundRect(new RectangleF(closeRect.X, closeRect.Y, closeRect.Width, closeRect.Height), 8))
using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 52, 44))) g.FillPath(b, p);
}
using (Pen pen = new Pen(hMin ? ColTextBright : ColMuted, 1.6f))
g.DrawLine(pen, minRect.X + 10, minRect.Y + 15, minRect.X + 20, minRect.Y + 15);
using (Pen pen = new Pen(hClose ? Color.FromArgb(255, 214, 205) : ColMuted, 1.6f))
{
g.DrawLine(pen, closeRect.X + 10, closeRect.Y + 10, closeRect.X + 20, closeRect.Y + 20);
g.DrawLine(pen, closeRect.X + 20, closeRect.Y + 10, closeRect.X + 10, closeRect.Y + 20);
}
using (Pen sp = new Pen(ColSep, 1f))
g.DrawLine(sp, 14, HeaderH - 1, W - 14, HeaderH - 1);
}
void DrawSectionHeader(Graphics g, int y, string title, int count, string hint)
{
using (GraphicsPath bar = RoundRect(new RectangleF(MarginX + 1, y + 10, 3.5f, 15), 1.8f))
using (SolidBrush b = new SolidBrush(ColAccent)) g.FillPath(b, bar);
TextRenderer.DrawText(g, title, fSec, new Point(MarginX + 12, y + 8), ColText, TextFormatFlags.NoPadding);
Size ts = TextRenderer.MeasureText(g, title, fSec, new Size(600, 60), TextFormatFlags.NoPadding);
string cnt = count.ToString();
Size cs = TextRenderer.MeasureText(g, cnt, fPill, new Size(200, 60), TextFormatFlags.NoPadding);
RectangleF pr = new RectangleF(MarginX + 12 + ts.Width + 8, y + 10, Math.Max(20, cs.Width + 10), 16);
using (GraphicsPath pp = RoundRect(pr, 8))
using (SolidBrush pb = new SolidBrush(Color.FromArgb(26, 45, 36))) g.FillPath(pb, pp);
TextRenderer.DrawText(g, cnt, fPill, Rectangle.Round(pr), ColAccent2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
Rectangle hr = new Rectangle(W - MarginX - 160, y + 8, 160, 20);
TextRenderer.DrawText(g, hint, fMeta, hr, ColMuted2, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
}
void DrawEmpty(Graphics g, int y, string text)
{
RectangleF r = new RectangleF(MarginX, y, CardW, 46);
using (GraphicsPath p = RoundRect(r, 12))
{
using (SolidBrush b = new SolidBrush(Color.FromArgb(20, 30, 24))) g.FillPath(b, p);
using (Pen pen = new Pen(Color.FromArgb(38, 55, 45), 1f))
{
pen.DashStyle = DashStyle.Dash;
pen.DashPattern = new float[] { 4f, 3f };
g.DrawPath(pen, p);
}
}
TextRenderer.DrawText(g, text, fMeta, Rectangle.Round(r), ColMuted2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
}
const int TextPadLeft = 56;
const int TrackRightGap = 14;
static Rectangle PlayBtnRect(Rectangle r) { return new Rectangle(r.X + 11, r.Y + 14, 34, 34); }
static Rectangle TrackHitRect(Rectangle r) { int tx = r.X + TextPadLeft; return new Rectangle(tx, r.Y + 38, r.Right - TrackRightGap - tx, 22); }
static int TrackWidthOf(Rectangle r) { return r.Right - TrackRightGap - (r.X + TextPadLeft); }
static string FmtTime(long ms)
{
if (ms < 0) ms = 0;
if (ms < 10000) return (ms / 1000.0).ToString("0.0") + "s";   // 短音效显示 0.3s，不再出现 0:00 / 0:00
long s = ms / 1000;
return (s / 60) + ":" + (s % 60).ToString("00");
}
void DrawCard(Graphics g, Rectangle r, Item it, int idx, bool sel, bool hover)
{
bool isCur = (player.CurrentPath == it.Path);
bool isPlay = isCur && player.Playing;
Color fillA, fillB, border;
float bw;
if (sel)
{
fillA = Color.FromArgb(25, 58, 44);
fillB = Color.FromArgb(16, 41, 31);
border = ColAccent;
bw = 1.5f;
}
else if (hover || isCur)
{
fillA = Color.FromArgb(31, 47, 38);
fillB = Color.FromArgb(25, 39, 31);
border = isCur ? Color.FromArgb(52, 108, 82) : Color.FromArgb(49, 74, 60);
bw = 1f;
}
else
{
fillA = Color.FromArgb(24, 35, 29);
fillB = Color.FromArgb(20, 30, 25);
border = Color.FromArgb(35, 50, 41);
bw = 1f;
}
using (GraphicsPath p = RoundRect(new RectangleF(r.X, r.Y, r.Width, r.Height), 12))
{
if (sel)
{
using (Pen glow = new Pen(Color.FromArgb(34, 62, 220, 147), 4f))
{
glow.LineJoin = LineJoin.Round;
g.DrawPath(glow, p);
}
}
using (LinearGradientBrush br = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height + 1), fillA, fillB, 0f))
g.FillPath(br, p);
using (Pen pen = new Pen(border, bw)) g.DrawPath(pen, p);
}
int bx = r.X + 28, by = r.Y + 31;
bool hovPlay = hover && hoverIdx == idx && hoverZone == 1;
if (isPlay)
{
using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(bx - 16, by - 16, 32, 33), Color.FromArgb(87, 231, 163), Color.FromArgb(27, 188, 121), 45f))
g.FillEllipse(lb, bx - 16, by - 16, 32, 32);
using (SolidBrush pb = new SolidBrush(Color.FromArgb(9, 32, 22)))
{
using (GraphicsPath b1 = RoundRect(new RectangleF(bx - 7f, by - 7f, 4.6f, 14), 1.7f)) g.FillPath(pb, b1);
using (GraphicsPath b2 = RoundRect(new RectangleF(bx + 2.4f, by - 7f, 4.6f, 14), 1.7f)) g.FillPath(pb, b2);
}
}
else
{
Color bf = hovPlay ? Color.FromArgb(46, 88, 67) : Color.FromArgb(30, 52, 42);
Color bb = isCur ? ColAccent : Color.FromArgb(46, 76, 61);
using (SolidBrush fb2 = new SolidBrush(bf)) g.FillEllipse(fb2, bx - 16, by - 16, 32, 32);
using (Pen bp2 = new Pen(bb, 1.3f)) g.DrawEllipse(bp2, bx - 16, by - 16, 32, 32);
PointF[] tri = new PointF[]
{
new PointF(bx - 4.6f, by - 7.2f),
new PointF(bx + 7.0f, by),
new PointF(bx - 4.6f, by + 7.2f)
};
using (SolidBrush tg = new SolidBrush(hovPlay || isCur ? ColAccent2 : Color.FromArgb(130, 208, 174)))
g.FillPolygon(tg, tri);
}
int tx = r.X + TextPadLeft;
int tw = r.Right - (sel ? 32 : 14) - tx;
TextRenderer.DrawText(g, it.Name, fName, new Rectangle(tx, r.Y + 5, tw, 20), sel ? ColTextBright : ColText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
string meta = it.Meta ?? "";
if (it.IsOnline && meta.IndexOf("已入库", StringComparison.Ordinal) < 0)
{
bool inLib = it.Downloaded || (!string.IsNullOrEmpty(it.TargetFile) && sfxNames.Contains(it.TargetFile));
if (inLib) meta += " · 已入库";
}
int metaW = tw;
if (isCur)
{
metaW = Math.Max(40, tw - 72);
string tm = FmtTime(player.Position) + " / " + FmtTime(player.Duration);
TextRenderer.DrawText(g, tm, fMeta, new Rectangle(tx, r.Y + 23, tw, 16), ColAccent2, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
}
TextRenderer.DrawText(g, meta, fMeta, new Rectangle(tx, r.Y + 23, metaW, 16), sel ? Color.FromArgb(154, 190, 170) : ColMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
int trackW = TrackWidthOf(r);
int trackY = r.Y + 49;
using (GraphicsPath tp = RoundRect(new RectangleF(tx, trackY, trackW, 4), 2f))
using (SolidBrush tb = new SolidBrush(Color.FromArgb(31, 47, 40))) g.FillPath(tb, tp);
if (isCur && player.Duration > 0)
{
float prog = (float)player.Position / (float)player.Duration;
if (prog < 0f) prog = 0f;
if (prog > 1f) prog = 1f;
float fw = Math.Max(2f, trackW * prog);
using (GraphicsPath fp = RoundRect(new RectangleF(tx, trackY, fw, 4), 2f))
using (LinearGradientBrush fb = new LinearGradientBrush(new RectangleF(tx, trackY, Math.Max(fw, 1f), 4.1f), Color.FromArgb(96, 236, 176), Color.FromArgb(40, 196, 126), 0f))
g.FillPath(fb, fp);
float knobX = tx + trackW * prog;
float kr = (seeking && seekIdx == idx) ? 6.5f : 5f;
using (SolidBrush kb = new SolidBrush(Color.FromArgb(236, 251, 243))) g.FillEllipse(kb, knobX - kr, trackY + 2 - kr, kr * 2, kr * 2);
using (Pen kp = new Pen(ColAccent, 1.8f)) g.DrawEllipse(kp, knobX - kr, trackY + 2 - kr, kr * 2, kr * 2);
}
if (sel) DrawCheckCircle(g, r.Right - 22, r.Y + 31);
}
void DrawWaveIcon(Graphics g, int cx, int cy, Color col)
{
float[] hs = new float[] { 7f, 13f, 19f, 11f, 5f };
using (SolidBrush b = new SolidBrush(col))
{
for (int i = 0; i < 5; i++)
{
float bx = cx - 13f + i * 5.4f;
float bh = hs[i];
using (GraphicsPath p = RoundRect(new RectangleF(bx, cy - bh / 2f, 2.8f, bh), 1.4f))
g.FillPath(b, p);
}
}
}
void DrawSparkle(Graphics g, int cx, int cy, float s, Color col)
{
PointF[] pts = new PointF[]
{
new PointF(cx, cy - s), new PointF(cx + s * 0.26f, cy - s * 0.26f),
new PointF(cx + s, cy), new PointF(cx + s * 0.26f, cy + s * 0.26f),
new PointF(cx, cy + s), new PointF(cx - s * 0.26f, cy + s * 0.26f),
new PointF(cx - s, cy), new PointF(cx - s * 0.26f, cy - s * 0.26f)
};
using (SolidBrush b = new SolidBrush(col)) g.FillPolygon(b, pts);
}
void DrawCheckCircle(Graphics g, int cx, int cy)
{
using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(cx - 10, cy - 10, 20, 21), Color.FromArgb(87, 231, 163), Color.FromArgb(28, 190, 122), 45f))
g.FillEllipse(lb, cx - 10, cy - 10, 20, 20);
using (Pen pen = new Pen(Color.FromArgb(9, 32, 22), 2.1f))
{
pen.StartCap = LineCap.Round;
pen.EndCap = LineCap.Round;
pen.LineJoin = LineJoin.Round;
g.DrawLines(pen, new PointF[]
{
new PointF(cx - 4.4f, cy + 0.3f),
new PointF(cx - 1.2f, cy + 3.5f),
new PointF(cx + 4.8f, cy - 3.3f)
});
}
}
void DrawGrip(Graphics g, int cx, int cy, bool hover)
{
Color c = hover ? Color.FromArgb(120, 158, 138) : Color.FromArgb(68, 92, 79);
using (SolidBrush b = new SolidBrush(c))
{
for (int col = 0; col < 2; col++)
for (int row = -1; row <= 1; row++)
g.FillEllipse(b, cx - 4.5f + col * 5.6f, cy - 7.5f + row * 6.2f + 1.2f, 2.6f, 2.6f);
}
}
void DrawFooter(Graphics g)
{
using (Pen sp = new Pen(ColSep, 1f))
g.DrawLine(sp, 14, H - FooterH, W - 14, H - FooterH);
string tip;
Color tipCol;
if (switchFlash)
{
tip = flashText;
tipCol = flashOk ? ColAccent : Color.FromArgb(242, 176, 96);
}
else
{
tip = "拖卡片进剪映 · 点右下按钮切剪映 · Ctrl 多选";
tipCol = ColMuted;
}
TextRenderer.DrawText(g, tip, fMeta, new Rectangle(18, H - FooterH + 2, W - 132, FooterH - 2), tipCol, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
switchRect = new Rectangle(W - 110, H - FooterH + 11, 92, 25);
bool hov = hoverBtn == 3;
bool flashOn = switchFlash && flashOk && (DateTime.Now - switchFlashAt).TotalMilliseconds < 1900;
using (GraphicsPath p = RoundRect(new RectangleF(switchRect.X, switchRect.Y, switchRect.Width, switchRect.Height), 12.5f))
{
if (hov || flashOn)
{
using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(switchRect.X, switchRect.Y, switchRect.Width, switchRect.Height + 1), Color.FromArgb(87, 231, 163), Color.FromArgb(30, 190, 123), 0f))
g.FillPath(lb, p);
}
else
{
using (SolidBrush b = new SolidBrush(Color.FromArgb(22, 38, 30))) g.FillPath(b, p);
using (Pen pen = new Pen(Color.FromArgb(52, 92, 72), 1f)) g.DrawPath(pen, p);
}
}
string btnTxt = flashOn ? "已切换 ✓" : "切到剪映";
TextRenderer.DrawText(g, btnTxt, fMeta, switchRect, (hov || flashOn) ? Color.FromArgb(8, 30, 21) : ColAccent2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
}
void DrawScrollbar(Graphics g)
{
if (maxScroll <= 0)
{
thumbRect = Rectangle.Empty;
trackRect = Rectangle.Empty;
return;
}
int trackTop = ListTop() + 4;
int trackBottom = H - FooterH - 4;
int trackH = trackBottom - trackTop;
int viewH = H - ListTop() - FooterH;
float ratio = (float)viewH / (float)Math.Max(1, contentBottom - ListTop());
if (ratio > 1f) ratio = 1f;
int thumbH = Math.Max(28, (int)(trackH * ratio));
int thumbY = trackTop + (int)((trackH - thumbH) * ((float)scrollY / maxScroll));
thumbRect = new Rectangle(W - 9, thumbY, 4, thumbH);
trackRect = new Rectangle(W - 9, trackTop, 4, trackH);
using (GraphicsPath p = RoundRect(new RectangleF(thumbRect.X, thumbRect.Y, thumbRect.Width, thumbRect.Height), 2f))
using (SolidBrush b = new SolidBrush(scrollDragging ? ColAccent : Color.FromArgb(46, 70, 56))) g.FillPath(b, p);
}
protected override void OnMouseDown(MouseEventArgs e)
{
base.OnMouseDown(e);
if (e.Button == MouseButtons.Right && closeRect.Contains(e.Location)) { Application.Exit(); return; }
if (e.Button != MouseButtons.Left) return;
Point pt = e.Location;
if (closeRect.Contains(pt)) { Hide(); return; }
if (minRect.Contains(pt)) { WindowState = FormWindowState.Minimized; return; }
if (pt.Y < HeaderH)
{
draggingForm = true;
dragOffset = new Point(Cursor.Position.X - Left, Cursor.Position.Y - Top);
return;
}
if (pt.Y >= H - FooterH)
{
if (switchRect.Contains(pt))
{
DoActivateFeedback();
Invalidate();
}
return;
}
if (pt.Y < BodyTop)
{
if (tabVoiceRect.Contains(pt)) SwitchTab(0);
else if (tabSfxRect.Contains(pt)) SwitchTab(1);
return;
}
if (tab == 1)
{
if (onlineBtnRect.Contains(pt)) { SwitchSfxSrc(0); return; }
if (localBtnRect.Contains(pt)) { SwitchSfxSrc(1); return; }
}
if (maxScroll > 0 && thumbRect.Contains(pt))
{
scrollDragging = true;
scrollDragOff = pt.Y - thumbRect.Y;
return;
}
int idx = HitItem(pt);
if (idx >= 0)
{
Item it = ItemAt(idx);
Rectangle rr = RectAt(idx);
Point cp = new Point(pt.X, pt.Y + scrollY);
if (PlayBtnRect(rr).Contains(cp))
{
TogglePlay(it);
return;
}
if (TrackHitRect(rr).Contains(cp))
{
BeginSeek(idx, cp.X);
return;
}
bool ctrl = (Control.ModifierKeys & Keys.Control) == Keys.Control;
if (ctrl)
{
if (selected.Contains(it.Key)) selected.Remove(it.Key);
else selected.Add(it.Key);
}
else
{
selected.Clear();
selected.Add(it.Key);
}
downIdx = idx;
downPt = pt;
dragStarted = false;
Invalidate();
}
else
{
bandActive = true;
bandStart = new Point(pt.X, pt.Y + scrollY);
bandRect = new Rectangle(bandStart.X, bandStart.Y, 0, 0);
bandBase = ((Control.ModifierKeys & Keys.Control) == Keys.Control) ? new HashSet<string>(selected) : new HashSet<string>();
preview = new HashSet<string>(bandBase);
Capture = true;
Invalidate();
}
}
protected override void OnMouseMove(MouseEventArgs e)
{
base.OnMouseMove(e);
Point pt = e.Location;
if (draggingForm)
{
Location = new Point(Cursor.Position.X - dragOffset.X, Cursor.Position.Y - dragOffset.Y);
return;
}
if (scrollDragging)
{
int trackTop = ListTop() + 4;
int trackBottom = H - FooterH - 4;
int trackH = trackBottom - trackTop;
int range = trackH - thumbRect.Height;
if (range > 0)
{
float t = (float)(pt.Y - scrollDragOff - trackTop) / (float)range;
if (t < 0f) t = 0f;
if (t > 1f) t = 1f;
scrollY = (int)(t * maxScroll);
MaybeLoadMoreOnline();
Invalidate();
}
return;
}
if (bandActive)
{
Point c = new Point(pt.X, pt.Y + scrollY);
int x1 = Math.Min(bandStart.X, c.X), x2 = Math.Max(bandStart.X, c.X);
int y1 = Math.Min(bandStart.Y, c.Y), y2 = Math.Max(bandStart.Y, c.Y);
bandRect = new Rectangle(x1, y1, x2 - x1, y2 - y1);
RecomputePreview();
Invalidate();
return;
}
if (seeking)
{
UpdateSeekToX(seekIdx, pt.X);
return;
}
if (downIdx >= 0 && e.Button == MouseButtons.Left && !dragStarted)
{
int dx = e.X - downPt.X, dy = e.Y - downPt.Y;
if (dx * dx + dy * dy > 25)
{
dragStarted = true;
StartFileDrag();
return;
}
}
if (downIdx >= 0 && e.Button == MouseButtons.Left && dragStarted) return;
int newHover = HitItem(pt);
int newBtn = 0;
if (minRect.Contains(pt)) newBtn = 1;
else if (closeRect.Contains(pt)) newBtn = 2;
else if (pt.Y >= H - FooterH && switchRect.Contains(pt)) newBtn = 3;
int newTab = -1;
if (pt.Y >= HeaderH && pt.Y < BodyTop)
{
if (tabVoiceRect.Contains(pt)) newTab = 0;
else if (tabSfxRect.Contains(pt)) newTab = 1;
}
int newSub = -1;
if (tab == 1)
{
if (onlineBtnRect.Contains(pt)) newSub = 0;
else if (localBtnRect.Contains(pt)) newSub = 1;
}
int newZone = 0;
if (newHover >= 0)
{
Rectangle zr = RectAt(newHover);
Point zcp = new Point(pt.X, pt.Y + scrollY);
if (PlayBtnRect(zr).Contains(zcp)) newZone = 1;
else if (TrackHitRect(zr).Contains(zcp)) newZone = 2;
}
if (newHover != hoverIdx || newBtn != hoverBtn || newZone != hoverZone || newTab != hoverTab || newSub != hoverSub)
{
hoverIdx = newHover;
hoverBtn = newBtn;
hoverZone = newZone;
hoverTab = newTab;
hoverSub = newSub;
Invalidate();
}
if (newHover >= 0 || newBtn != 0 || newTab >= 0 || newSub >= 0) Cursor = Cursors.Hand;
else Cursor = Cursors.Default;
}
protected override void OnMouseUp(MouseEventArgs e)
{
base.OnMouseUp(e);
if (e.Button != MouseButtons.Left) return;
if (seeking)
{
seeking = false;
seekIdx = -1;
Capture = false;
Invalidate();
return;
}
if (bandActive)
{
bandActive = false;
Capture = false;
if (preview != null) selected = preview;
preview = null;
bandRect = Rectangle.Empty;
Invalidate();   // 框选只选中，不切剪映
return;
}
if (scrollDragging)
{
scrollDragging = false;
MaybeLoadMoreOnline();
Invalidate();
return;
}
if (draggingForm)
{
draggingForm = false;
return;
}
if (downIdx >= 0)
{
downIdx = -1;
dragStarted = false;
Invalidate();   // 点卡片只选中，不切剪映；切剪映只走右下按钮或直接拖拽
}
}
protected override void OnMouseDoubleClick(MouseEventArgs e)
{
base.OnMouseDoubleClick(e);
if (e.Button != MouseButtons.Left) return;
int idx = HitItem(e.Location);
if (idx >= 0)
{
Item it = ItemAt(idx);
Rectangle rr = RectAt(idx);
Point cp = new Point(e.X, e.Y + scrollY);
if (!PlayBtnRect(rr).Contains(cp) && !TrackHitRect(rr).Contains(cp))
TogglePlay(it);
}
}
void TogglePlay(Item it)
{
if (it == null) return;
if (it.IsOnline && !OnlinePreviewReady(it))
{
RequestOnlinePreview(it);
return;
}
PlayItemNow(it);
}
void PlayItemNow(Item it)
{
if (it == null) return;
if (string.IsNullOrEmpty(it.Path) || !File.Exists(it.Path))
{
flashText = "找不到音频文件";
flashOk = false;
switchFlash = true;
switchFlashAt = DateTime.Now;
Invalidate();
return;
}
if (player.CurrentPath == it.Path)
{
if (player.Playing) player.Pause();
else
{
if (player.Duration > 0 && player.Position >= player.Duration - 60) player.PlayFrom(0);
else player.PlayFrom(player.Position);
}
}
else
{
if (!player.Open(it.Path))
{
flashText = "这个文件没法试听（格式不支持）";
flashOk = false;
switchFlash = true;
switchFlashAt = DateTime.Now;
}
else
{
player.PlayFrom(0);
}
}
Invalidate();
}
void BeginSeek(int idx, int x)
{
Item it = ItemAt(idx);
if (it == null) return;
if (it.IsOnline && !OnlinePreviewReady(it))
{
RequestOnlinePreview(it);
return;
}
if (player.CurrentPath != it.Path)
{
if (!player.Open(it.Path))
{
flashText = "这个文件没法试听（格式不支持）";
flashOk = false;
switchFlash = true;
switchFlashAt = DateTime.Now;
Invalidate();
return;
}
}
seeking = true;
seekIdx = idx;
lastSeekMs = -1000;
Capture = true;
UpdateSeekToX(idx, x);
}
long lastSeekMs = -1000;
void UpdateSeekToX(int idx, int x)
{
Item it = ItemAt(idx);
if (it == null || player.CurrentPath != it.Path || player.Duration <= 0) return;
Rectangle r = RectAt(idx);
int tx = r.X + TextPadLeft;
int tw = TrackWidthOf(r);
float f = tw > 0 ? (float)(x - tx) / (float)tw : 0f;
if (f < 0f) f = 0f;
if (f > 1f) f = 1f;
long ms = (long)(player.Duration * f);
if (Math.Abs(ms - lastSeekMs) < 90 && seeking) return;
lastSeekMs = ms;
player.PlayFrom(ms);
Invalidate();
}
protected override void OnMouseLeave(EventArgs e)
{
base.OnMouseLeave(e);
if (!bandActive)
{
if (hoverIdx != -1 || hoverBtn != 0 || hoverTab != -1 || hoverSub != -1)
{
hoverIdx = -1;
hoverBtn = 0;
hoverTab = -1;
hoverSub = -1;
Invalidate();
}
}
}
protected override void OnMouseWheel(MouseEventArgs e)
{
base.OnMouseWheel(e);
if (maxScroll <= 0) return;
scrollY -= (e.Delta / 120) * 58;
ClampScroll();
MaybeLoadMoreOnline();
Invalidate();
}
void MaybeLoadMoreOnline()
{
if (tab != 1 || sfxSrc != 0 || !onlineLoaded || onlineLoading) return;
if (online.Count >= onlineMatched) return;
int viewH = H - ListTop() - FooterH;
if (scrollY + viewH >= contentBottom - 220) LoadOnlineAsync(true);
}
void StartFileDrag()
{
Item it = ItemAt(downIdx);
if (it == null) return;
List<Item> chosen;
if (selected.Contains(it.Key))
{
chosen = OrderedSelectedItems();
}
else
{
selected.Clear();
selected.Add(it.Key);
chosen = new List<Item>();
chosen.Add(it);
}
downIdx = -1;
dragStarted = false;
bool hadOnline = false;
foreach (Item x in chosen) if (x.IsOnline) { hadOnline = true; break; }
List<string> paths = new List<string>();
try
{
if (hadOnline)
{
Cursor = Cursors.WaitCursor;
flashText = "正在把在线音效存进音效库…";
flashOk = true;
switchFlash = true;
switchFlashAt = DateTime.Now;
Invalidate();
}
foreach (Item x in chosen)
{
string p = x.IsOnline ? ResolveOnlineToLibrary(x) : x.Path;
if (!string.IsNullOrEmpty(p) && File.Exists(p)) paths.Add(p);
}
}
catch (Exception ex)
{
Cursor = Cursors.Default;
flashText = "在线音效下载失败：" + (ex.Message ?? "检查网络");
flashOk = false;
switchFlash = true;
switchFlashAt = DateTime.Now;
Invalidate();
return;
}
Cursor = Cursors.Default;
if (paths.Count == 0)
{
flashText = "没有可拖出的文件";
flashOk = false;
switchFlash = true;
switchFlashAt = DateTime.Now;
Invalidate();
return;
}
if (hadOnline)
{
flashText = "已存进音效库，拖进剪映吧";
flashOk = true;
switchFlash = true;
switchFlashAt = DateTime.Now;
}
NativeFore.ActivateJianying();   // 拖出前先同步把剪映切前台（此时不能延迟，否则 DoDragDrop 已开始）
DataObject data = new DataObject(DataFormats.FileDrop, paths.ToArray());
try
{
DoDragDrop(data, DragDropEffects.Copy);
}
catch { }
hoverIdx = -1;
Invalidate();
}
void SwitchSfxSrc(int next)
{
if (next == sfxSrc)
{
if (next == 0 && !onlineLoaded && !onlineLoading)
{
onlineError = "";
LoadOnlineAsync(false);
}
return;
}
sfxSrc = next;
scrollY = 0;
hoverIdx = -1;
hoverZone = 0;
hoverSub = -1;
bandActive = false;
preview = null;
bandRect = Rectangle.Empty;
selected.Clear();
if (player.Opened) player.Close();
if (next == 0) EnsureOnlineLoaded();
ComputeLayout();
Invalidate();
}
void SwitchTab(int next)
{
if (next == tab) return;
tab = next;
scrollY = 0;
hoverIdx = -1;
hoverZone = 0;
hoverSub = -1;
bandActive = false;
preview = null;
bandRect = Rectangle.Empty;
selected.Clear();
if (player.Opened) player.Close();   // 切页签停掉试听，免得放的是看不见的那一页
if (next == 1) EnsureOnlineLoaded();
ComputeLayout();
Invalidate();
}
void DoActivateFeedback()
{
StartActivate(true);
}
void StartActivate(bool feedback)
{
feedbackOn = feedback;
if (activateTimer == null)
{
activateTimer = new System.Windows.Forms.Timer();
activateTimer.Interval = 45;
activateTimer.Tick += delegate
{
activateTimer.Stop();
bool ok = NativeFore.ActivateJianying();
if (ok)
{
TopMost = false;
SendToBack();
}
if (feedbackOn)
{
flashText = ok ? "已把剪映切到前台" : "没找到剪映窗口，先打开剪映";
flashOk = ok;
switchFlash = true;
switchFlashAt = DateTime.Now;
Invalidate();
}
};
}
activateTimer.Stop();
activateTimer.Start();
}
}
static class Program
{
static PanelForm form;
static EventWaitHandle showEvent;
static void WaitLoop()
{
while (true)
{
try
{
showEvent.WaitOne();
if (form != null && form.IsHandleCreated)
{
form.BeginInvoke((MethodInvoker)delegate
{
try { form.ShowFromSignal(); } catch { }
});
}
}
catch { Thread.Sleep(200); }
}
}
[STAThread]
static void Main(string[] args)
{
bool prewarm = args != null && args.Length > 0 && args[0] == "--prewarm";
bool created;
Mutex mutex = new Mutex(true, "Local\\VoiceDubbing_DragPanel", out created);
if (!created) return; // 已有实例常驻，由 /api/panel 发信号唤醒
bool evCreated;
showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\VoiceDubbing_DragPanel_Show", out evCreated);
Application.EnableVisualStyles();
Application.SetCompatibleTextRenderingDefault(false);
form = new PanelForm();
if (prewarm)
{
form.WarmUp();   // 先建好窗口句柄再开监听线程，避免预热期收到信号被丢掉
}
Thread th = new Thread(WaitLoop);
th.IsBackground = true;
th.Start();
if (!prewarm)
{
form.ShowFromSignal();
}
Application.Run(new ApplicationContext());
GC.KeepAlive(mutex);
GC.KeepAlive(showEvent);
}
}
}
