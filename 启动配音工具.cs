// 文字朗读 · 配音工具 —— 静默启动器（winexe，双击不弹黑框）
// 编译：C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe -nologo -codepage:65001 -target:winexe -optimize+ -out:启动配音工具.exe -win32icon:icon.ico -r:System.dll -r:System.Windows.Forms.dll 启动配音工具.cs
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

static class Launcher
{
    [STAThread]
    static void Main(string[] args)
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        string self = Process.GetCurrentProcess().MainModule.FileName;

        // 每次启动顺手把桌面快捷方式校正到当前 exe（解压到别处/移动目录后也不会指向旧位置）
        EnsureShortcut(baseDir, self);

        string pyw = Path.Combine(baseDir, @"runtime\python\pythonw.exe");
        if (!File.Exists(pyw)) pyw = "pythonw.exe";
        string script = Path.Combine(baseDir, "start_dubbing.py");
        if (!File.Exists(script)) script = Path.Combine(baseDir, "tts_server.py");
        if (!File.Exists(script))
        {
            MessageBox.Show("找不到 start_dubbing.py / tts_server.py，请把整个工具文件夹解压完整后再启动。", "文字朗读 · 配音工具",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = pyw;
            psi.Arguments = "\"" + script + "\"";
            psi.WorkingDirectory = baseDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = pyw;
                psi.Arguments = "\"" + script + "\"";
                psi.WorkingDirectory = baseDir;
                psi.UseShellExecute = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch
            {
                MessageBox.Show("启动失败：" + ex.Message + "\n请确认已安装 Python（pythonw 在 PATH 中或位于 runtime\\python\\）。", "文字朗读 · 配音工具",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    static void EnsureShortcut(string baseDir, string self)
    {
        try
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(desktop)) return;
            string lnk = Path.Combine(desktop, "文字朗读配音工具.lnk");
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return;
            object sh = Activator.CreateInstance(t);
            object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
            if (sc == null) return;
            Type st = sc.GetType();
            st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { self });
            st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { baseDir });
            st.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { "" });
            string ico = Path.Combine(baseDir, "icon.ico");
            st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { (File.Exists(ico) ? ico : self) + ",0" });
            st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "文字朗读 · 配音工具（文字转语音 + 音效库 + 拖拽窗）" });
            st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, new object[0]);
        }
        catch { }
    }
}
