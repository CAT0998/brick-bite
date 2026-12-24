// Brick Bite Shell — 双进程并发 + 双向工程同步（v1.5.0-dual-sync-preview.1）。
//
// 目标：需要签名的界面与全部发送/打印都由官方签名的 Bambu Studio 02.09.02.65 完成；
// 未签名的 Brick Bite v1.3.2 仅用于原生「准备 / 预览」里的砖砌咬合切片。
// 本文件负责数据同步，ShellRouter.cs 负责单窗口/单任务栏标签路由。
//
//  1. 观察功能版：切片按钮与打印按钮同时禁用（正在切）→ 打印按钮重新可用、切片按钮仍禁用（完成）。
//     必须是真实一次切片的状态跃迁，启动时已有的旧切片不会自动再导一遍。
//  2. Ctrl+G 打开功能版原生保存框，自动写入 .\auto\auto_时间.gcode.3mf；校验 ZIP/gcode 后，
//     交给已在运行的同一官方进程原地载入（单实例 WM_COPYDATA），不再关闭或重启官方。
//  3. WH_MOUSE_LL 只拦截功能版上四个未签名发送动作（主按钮或下拉项）。若当前还没导出，会先切到
//     功能版「预览」再导出；随后在原版中选同名模式并点原版主按钮。套壳从不点原版最终「发送」。
//  4. 官方打开/修改模型后，套壳用官方自身“项目另存为”采集纯工程 .3mf 到 .\project-sync，
//     再经功能版自身单实例通道载入同一工程（必要时对旧脏视图选择“否”）。详见 DualSync.cs。
//  5. 两个进程从启动到退出保持同一 PID，只在两个顶层窗口间选择显示；功能版只在准备/预览显示，
//     首页/在线模型与所有其它界面用官方版；透明热区由 ShellRouter.cs 管理。
//
// 构建：运行同目录 build.cmd（.NET Framework x64 csc，输出 dist\BrickBite.Shell.exe）。
// 注意：交付/运行目录请放在纯 ASCII 路径；部署后在套壳界面内完成全部操作，由套壳启动的子进程
// 继承 ASCII 工作目录。开发环境路径常量见下方 OfficialExe / FeatureExe。
// 诊断：BrickBite.Shell.exe --export-once （只导出当前切片到 .\auto\ 后退出）。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace BrickBite.Shell
{
    internal static class Native
    {
        public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
        public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; public int L { get { return Left; } } public int T { get { return Top; } } public int R { get { return Right; } } public int B { get { return Bottom; } } public int W { get { return Right - Left; } } public int H { get { return Bottom - Top; } } public int Width { get { return W; } } public int Height { get { return H; } } }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextLengthW(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool SetWindowTextW(IntPtr h, string text);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern int GetDlgCtrlID(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);

        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SendMessageTimeoutStr(IntPtr h, uint msg, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SendMessageTimeoutText(IntPtr h, uint msg, IntPtr wParam, StringBuilder lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extraInfo);

        public static string Text(IntPtr h)
        {
            int len = GetWindowTextLengthW(h);
            if (len <= 0) return "";
            StringBuilder sb = new StringBuilder(len + 2);
            int n = GetWindowTextW(h, sb, sb.Capacity);
            return n > 0 ? sb.ToString(0, n) : "";
        }
        public static string Cls(IntPtr h)
        {
            StringBuilder sb = new StringBuilder(256);
            int n = GetClassNameW(h, sb, sb.Capacity);
            return n > 0 ? sb.ToString(0, n) : "";
        }
        public static int PidOf(IntPtr h) { uint p; GetWindowThreadProcessId(h, out p); return (int)p; }
        public static RECT Box(IntPtr h) { RECT r; GetWindowRect(h, out r); return r; }
        public static bool Contains(RECT r, int x, int y) { return x >= r.Left && x <= r.Right && y >= r.Top && y <= r.Bottom; }
        public static bool IsDialog(IntPtr h) { return Cls(h) == "#32770"; }
        // Own WS_VISIBLE bit only: unlike IsWindowVisible this stays true for children of a hidden dialog.
        public static bool SelfVisible(IntPtr h) { return (RouteNative.GetWindowLongPtr(h, -16).ToInt64() & 0x10000000L) != 0; }
    }

    internal sealed class Target
    {
        public string Kind, Action;
        public Native.RECT Rect;
        public IntPtr Hwnd;
    }

    internal sealed class Snapshot
    {
        public int FeaturePid;
        public IntPtr Main;
        public bool MainVisible;
        public Native.RECT PrintRect;
        public string SliceLabel = "", PrintLabel = "";
        public bool SliceEnabled, PrintEnabled;
        public IntPtr Popup;
        public readonly List<Target> Targets = new List<Target>();
        public bool Busy { get { return MainVisible && SliceLabel.Length > 0 && PrintLabel.Length > 0 && !SliceEnabled && !PrintEnabled; } }
    }

    internal sealed class OfficialView
    {
        public IntPtr Main;
        public readonly List<KeyValuePair<string, Native.RECT>> Buttons = new List<KeyValuePair<string, Native.RECT>>();
        public string PrintLabel = "";
        public Native.RECT PrintRect;
        public Native.RECT ArrowRect;
        public IntPtr PrintHandle = IntPtr.Zero;
        public IntPtr ArrowHandle = IntPtr.Zero;
        public bool HasPrint { get { return PrintLabel.Length > 0 && PrintRect.Width > 0; } }
        public bool PrintEnabled;
        public bool ArrowEnabled;
    }

    internal sealed class Job
    {
        public string Kind, Action;
        public long Generation;
        public int FeaturePid;
    }

    internal sealed partial class AutoHandoffContext : IDisposable
    {
        private static readonly string OfficialExe = ShellConfig.Executable("OfficialExe", @"E:\bambu-official-2.9.2.65\bambu-studio.exe");
        private static readonly string FeatureExe = ShellConfig.Executable("FeatureExe", @"E:\bambu-test\feature-install\bambu-studio.exe");
        public static string FeatureExecutable { get { return FeatureExe; } }
        private readonly string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        private readonly string logPath, autoDir, projectSyncDir;
        private static readonly object logLock = new object();

        // Exact labels shown by this Chinese Bambu Studio UI. They are identical on both builds.
        public static readonly string[] Actions = { "打印单盘", "打印所有盘", "发送", "发送所有盘" };
        public static bool IsAction(string s) { foreach (string a in Actions) if (s == a) return true; return false; }

        private Form pump;
        private NotifyIcon tray;
        private ContextMenuStrip trayMenu;
        private ToolStripMenuItem pluginToggleItem;
        private bool enhancedFeatureEnabled = true;
        private System.Windows.Forms.Timer timer;
        private IntPtr hookHandle = IntPtr.Zero;
        private Native.HookProc hookProc;
        private volatile Snapshot cache = new Snapshot();
        private bool swallowUp = false;
        private bool paused = false;

        private readonly object sync = new object();
        private readonly Queue<Job> jobs = new Queue<Job>();
        private readonly AutoResetEvent jobReady = new AutoResetEvent(false);
        private Thread worker;
        private volatile bool stopping = false;
        private long generation = 0;
        private string latestExport = null;
        private long latestExportGen = -1;
        private string officialLoadedPath = null;
        private int managedOfficialPid = 0;
        private string lastFeatureSig = "";
        private readonly HashSet<IntPtr> announcedNags = new HashSet<IntPtr>();
        private readonly object nagLock = new object();

        public AutoHandoffContext()
        {
            logPath = Path.Combine(baseDir, "brickbite_shell.log");
            autoDir = Path.Combine(baseDir, "auto");
            projectSyncDir = Path.Combine(baseDir, "project-sync");
            Directory.CreateDirectory(autoDir);
            Directory.CreateDirectory(projectSyncDir);
        }

        public string LogPath { get { return logPath; } }

        public void Log(string msg)
        {
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + " [" + Thread.CurrentThread.ManagedThreadId + "] " + msg;
            lock (logLock)
            {
                try { File.AppendAllText(logPath, line + "\r\n", new UTF8Encoding(false)); } catch { }
            }
            try { Debug.WriteLine(line); } catch { }
        }

        private static bool SameExe(Process p, string expected)
        {
            try
            {
                string actual = RouteNative.ImagePath(p.Id);
                if (actual.Length == 0) actual = p.MainModule.FileName;
                return string.Equals(Path.GetFullPath(actual), Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static List<Process> FindProcesses(string exe)
        {
            List<Process> list = new List<Process>();
            foreach (int pid in RouteNative.PidsByName(Path.GetFileName(exe)))
            {
                try
                {
                    Process p = Process.GetProcessById(pid);
                    if (SameExe(p, exe)) list.Add(p);
                }
                catch { }
            }
            return list;
        }

        public static IntPtr FindMainWindow(int pid)
        {
            IntPtr best = IntPtr.Zero; int bestArea = 0;
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (Native.PidOf(h) != pid) return true;
                if (Native.Cls(h) != "wxWindowNR") return true;
                string t = Native.Text(h);
                if (t.IndexOf("BambuStudio", StringComparison.OrdinalIgnoreCase) < 0) return true;
                if (t.StartsWith("新版本") || t.StartsWith("配置更新")) return true;
                Native.RECT r = Native.Box(h);
                int area = r.Width * r.Height;
                if (r.Width > 500 && r.Height > 300 && area > bestArea) { best = h; bestArea = area; }
                return true;
            }, IntPtr.Zero);
            return best;
        }

        private static List<IntPtr> TopWindowsOf(int pid, bool visibleOnly)
        {
            List<IntPtr> list = new List<IntPtr>();
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (Native.PidOf(h) != pid) return true;
                if (visibleOnly && !Native.IsWindowVisible(h)) return true;
                list.Add(h); return true;
            }, IntPtr.Zero);
            return list;
        }

        private static string CleanLabel(string s) { return (s ?? "").Trim(); }

        // Read the feature build's visible native controls. wxWidgets draws these as child windows.
        private static Snapshot CaptureFeature(int featurePid)
        {
            Snapshot s = new Snapshot();
            s.FeaturePid = featurePid;
            IntPtr main = FindMainWindow(featurePid);
            if (main == IntPtr.Zero) return s;
            s.Main = main;
            s.MainVisible = Native.IsWindowVisible(main) && !Native.IsIconic(main);
            if (!s.MainVisible) return s;
            Native.RECT mr = Native.Box(main);
            IntPtr slice = IntPtr.Zero, print = IntPtr.Zero;
            Native.EnumChildWindows(main, delegate(IntPtr h, IntPtr l)
            {
                if (!Native.IsWindowVisible(h)) return true;
                if (Native.Cls(h) != "wxWindowNR") return true;
                string t = CleanLabel(Native.Text(h));
                if (t.Length == 0 || t == "panel" || t == "control" || t == "wxWebView") return true;
                Native.RECT r = Native.Box(h);
                if (r.Top > mr.Top + 130 || r.Left < mr.Left + mr.Width * 3 / 5) return true;
                if (r.Width < 50 || r.Height < 16) return true;
                if (t.StartsWith("切片") && !t.Contains("文件")) { slice = h; s.SliceLabel = t; s.SliceEnabled = Native.IsWindowEnabled(h); }
                else { print = h; s.PrintLabel = t; s.PrintRect = r; s.PrintEnabled = Native.IsWindowEnabled(h); }
                return true;
            }, IntPtr.Zero);
            if (!s.SliceEnabled) s.SliceEnabled = slice != IntPtr.Zero && Native.IsWindowEnabled(slice);
            if (!s.PrintEnabled) s.PrintEnabled = print != IntPtr.Zero && Native.IsWindowEnabled(print);

            // Targets on the green main button: only when it currently represents one of the four actions.
            if (s.PrintEnabled && IsAction(s.PrintLabel))
                s.Targets.Add(new Target { Kind = "主按钮", Action = s.PrintLabel, Rect = s.PrintRect });

            // The print popup is a top-level borderless wxWindowNR titled "panel" owned by the feature pid.
            foreach (IntPtr top in TopWindowsOf(featurePid, true))
            {
                if (top == main || Native.Cls(top) != "wxWindowNR" || Native.Text(top) != "panel") continue;
                Native.RECT pr = Native.Box(top);
                if (pr.Width < 90 || pr.Height < 60 || pr.Height > 500) continue;
                bool any = false;
                Native.EnumChildWindows(top, delegate(IntPtr ch, IntPtr l)
                {
                    if (!Native.IsWindowVisible(ch) || !Native.IsWindowEnabled(ch) || Native.Cls(ch) != "wxWindowNR") return true;
                    string t = CleanLabel(Native.Text(ch));
                    if (!IsAction(t)) return true;
                    Native.RECT cr = Native.Box(ch);
                    if (cr.Width < 40 || cr.Height < 15) return true;
                    s.Targets.Add(new Target { Kind = "下拉项", Action = t, Rect = cr });
                    s.Popup = top; any = true; return true;
                }, IntPtr.Zero);
                if (any) break;
            }
            return s;
        }

        private void Tick()
        {
            try
            {
                if (stopping) return;
                try { UpdateStartupNotice(); } catch { }
                try { RouterTick(); }
                catch (Exception rex) { Log("路由异常 " + rex.Message); }
                int watchingOfficial;
                lock (sync) { watchingOfficial = managedOfficialPid; }
                if (watchingOfficial != 0) SweepOfficialNags(watchingOfficial);
                List<Process> features = FindProcesses(FeatureExe);
                if (paused || features.Count == 0)
                {
                    cache = new Snapshot();
                    if (!paused) { lastFeatureSig = ""; }
                    return;
                }
                Process fp = features[0];
                Snapshot s = CaptureFeature(fp.Id);
                cache = s;
                string sig = "pid=" + s.FeaturePid + " visible=" + s.MainVisible + " slice=" + s.SliceLabel + ":" + s.SliceEnabled + " print=" + s.PrintLabel + ":" + s.PrintEnabled + " targets=" + s.Targets.Count;
                if (sig != lastFeatureSig)
                {
                    lastFeatureSig = sig;
                    if (s.MainVisible) Log("功能版状态 " + sig);
                }
                if (!s.MainVisible || s.SliceLabel.Length == 0 || s.PrintLabel.Length == 0) return;

                if (s.Busy) { sawBusy = true; return; }
                if (sawBusy)
                {
                    if (s.PrintEnabled && !s.SliceEnabled && IsAction(s.PrintLabel))
                    {
                        // The slice run really finished: print button became enabled after both were disabled.
                        sawBusy = false;
                        long gen;
                        lock (sync)
                        {
                            generation++;
                            gen = generation;
                            latestExport = null;
                            latestExportGen = -1;
                            jobs.Enqueue(new Job { Kind = "auto", Generation = gen, FeaturePid = s.FeaturePid });
                        }
                        Log("检测到切片完成（打印按钮重新可用）gen=" + gen + "，排队自动导出并交接");
                        jobReady.Set();
                    }
                    else if (s.SliceEnabled) { sawBusy = false; }
                }
            }
            catch (Exception ex) { Log("Tick 异常 " + ex.Message); }
        }
        private bool sawBusy = false;

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == 0x0201 || msg == 0x0202)
                {
                    Native.MSLLHOOKSTRUCT m = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                    if (msg == 0x0201)
                    {
                        if (!paused && !stopping)
                        {
                            Snapshot s = cache;
                            if (s.FeaturePid != 0 && s.MainVisible)
                            {
                                IntPtr fgw = Native.GetForegroundWindow();
                                int fg = Native.PidOf(fgw);
                                bool onFeatureSurface = fg == s.FeaturePid && (fgw == s.Main || (s.Popup != IntPtr.Zero && fgw == s.Popup));
                                if (onFeatureSurface)
                                {
                                    foreach (Target t in s.Targets)
                                    {
                                        if (Native.Contains(t.Rect, m.pt.X, m.pt.Y))
                                        {
                                            swallowUp = true;
                                            try
                                            {
                                                Log("拦截功能版 " + t.Kind + "「" + t.Action + "」@ " + m.pt.X + "," + m.pt.Y);
                                                lock (sync) { jobs.Enqueue(new Job { Kind = "action", Action = t.Action, FeaturePid = s.FeaturePid, Generation = generation }); }
                                                jobReady.Set();
                                            }
                                            catch (Exception ex) { Log("入队拦截任务失败 " + ex.Message); }
                                            return (IntPtr)1;
                                        }
                                    }
                                }
                            }
                        }
                    }
                    else if (swallowUp)
                    {
                        swallowUp = false;
                        return (IntPtr)1;
                    }
                }
            }
            return Native.CallNextHookEx(hookHandle, nCode, wParam, lParam);
        }

        private void EnqueueAuto(string why)
        {
            long gen;
            lock (sync) { generation++; gen = generation; latestExport = null; latestExportGen = -1; jobs.Enqueue(new Job { Kind = "auto", Generation = gen, FeaturePid = FeaturePidNow() }); }
            Log("排队导出并交接（" + why + "）gen=" + gen);
            jobReady.Set();
        }

        private static int FeaturePidNow()
        {
            List<Process> list = FindProcesses(FeatureExe);
            return list.Count == 0 ? 0 : list[0].Id;
        }

        public void Start()
        {
            enhancedFeatureEnabled = ShellConfig.Bool("EnablePluginVersion", true);
            if (enhancedFeatureEnabled) ShellConfig.EnsureSingleInstanceProfiles();
            Log("========== BrickBite Shell 启动 ==========");
            foreach (string cfgNote in ShellConfig.Notes) Log("配置 " + cfgNote);
            Log("插件版本开关 EnablePluginVersion=" + (enhancedFeatureEnabled ? "true（增强准备/预览 + 官方宿主）" : "false（纯官方原版模式；不启动增强版）"));
            Log("功能版=" + FeatureExe + "；原版=" + OfficialExe + "；输出=" + autoDir);
            if (enhancedFeatureEnabled)
            {
                InitializeDialogCurtain();
                worker = new Thread(WorkerLoop);
                worker.IsBackground = true; worker.Name = "ShellSyncWorker"; worker.Start();
            }

            pump = new Form();
            pump.Text = "BrickBite Shell";
            pump.ShowInTaskbar = false;
            pump.FormBorderStyle = FormBorderStyle.None;
            pump.Size = new Size(1, 1);
            pump.StartPosition = FormStartPosition.Manual;
            pump.Location = new Point(-32000, -32000);
            pump.Opacity = 0.01;

            tray = new NotifyIcon();
            tray.Icon = SystemIcons.Application;
            tray.Text = enhancedFeatureEnabled ? ("Brick Bite 已启用插件｜增强版 " + EnhancedVersion) : "Brick Bite 纯原版模式（插件版本已关闭）";
            trayMenu = new ContextMenuStrip();
            pluginToggleItem = new ToolStripMenuItem("启用 Brick Bite 插件版本（保存设置，下次干净启动生效）");
            pluginToggleItem.Checked = enhancedFeatureEnabled;
            pluginToggleItem.Click += delegate
            {
                bool next = !ShellConfig.Bool("EnablePluginVersion", true);
                ShellConfig.PersistBool("EnablePluginVersion", next);
                pluginToggleItem.Checked = next;
                if (enhancedPrompt != null) enhancedPrompt.SetNextStart(next);
                Log("托盘开关：EnablePluginVersion=" + (next ? "true" : "false") + "；保存到配置，下次干净启动生效，当前运行不中途切换");
                try { tray.ShowBalloonTip(3500, "Brick Bite 插件版本开关", next ? "已保存：下次启动启用增强版；当前运行保持不变。" : "已保存：下次启动仅运行官方原版；当前运行保持不变。", ToolTipIcon.Info); } catch { }
            };
            trayMenu.Items.Add(pluginToggleItem);
            trayMenu.Items.Add(new ToolStripSeparator());
            if (enhancedFeatureEnabled)
            {
                trayMenu.Items.Add("显示功能版（准备 / 预览）", null, delegate { ShowFeatureTab("准备"); });
                trayMenu.Items.Add("显示官方版（设备 / 其它界面）", null, delegate { ShowOfficialTab("设备"); });
                trayMenu.Items.Add("显示官方首页 / 在线模型", null, delegate { ShowOfficialTab("首页"); });
                trayMenu.Items.Add(new ToolStripSeparator());
                trayMenu.Items.Add("立即导出当前切片并交给原版", null, delegate { EnqueueAuto("托盘菜单"); });
                trayMenu.Items.Add("暂停 / 恢复同步", null, delegate { paused = !paused; cache = new Snapshot(); sawBusy = false; Log(paused ? "已暂停" : "已恢复"); });
                trayMenu.Items.Add(new ToolStripSeparator());
                trayMenu.Items.Add("打开交接文件目录", null, delegate { try { Process.Start("explorer.exe", "\"" + autoDir + "\""); } catch { } });
                trayMenu.Items.Add("打开工程同步目录", null, delegate { try { Process.Start("explorer.exe", "\"" + projectSyncDir + "\""); } catch { } });
                trayMenu.Items.Add("打开套壳日志", null, delegate { try { Process.Start("notepad.exe", "\"" + logPath + "\""); } catch { } });
                trayMenu.Items.Add(new ToolStripSeparator());
            }
            trayMenu.Items.Add("退出 Brick Bite 套壳（原版程序保持运行）", null, delegate { Shutdown(); });
            tray.ContextMenuStrip = trayMenu;
            if (enhancedFeatureEnabled) tray.DoubleClick += delegate { ShowFeatureTab("准备"); };
            tray.Visible = true;

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 80;
            timer.Tick += delegate { Tick(); };
            timer.Start();

            if (!enhancedFeatureEnabled)
            {
                Log("纯原版模式：不启动增强版、不安装鼠标钩子、不设透明热区、不显示增强徽标/启动叠层、不做自动同步");
                StartStockOfficialOnly();
                return;
            }

            hookProc = new Native.HookProc(HookCallback);
            hookHandle = Native.SetWindowsHookEx(14 /* WH_MOUSE_LL */, hookProc, Native.GetModuleHandle(null), 0);
            if (hookHandle == IntPtr.Zero) Log("错误：安装鼠标低级钩子失败 Win32=" + Marshal.GetLastWin32Error());
            else Log("鼠标低级钩子已安装，等待功能版切片或发送点击");
            InitializeBranding();
            InitializeRouter();
        }

        private void Shutdown()
        {
            if (stopping) return;
            stopping = true;
            try { if (hookHandle != IntPtr.Zero) Native.UnhookWindowsHookEx(hookHandle); } catch { }
            hookHandle = IntPtr.Zero;
            try { if (timer != null) { timer.Stop(); timer.Dispose(); } } catch { }
            try { ShutdownRouter(); } catch { }
            try { ShutdownBranding(); } catch { }
            try { ShutdownDialogCurtain(); } catch { }
            try { if (tray != null) { tray.Visible = false; tray.Dispose(); } } catch { }
            jobReady.Set();
            Log("BrickBite Shell 退出");
            Application.Exit();
        }

        public void Dispose()
        {
            stopping = true;
            jobReady.Set();
            try { if (hookHandle != IntPtr.Zero) Native.UnhookWindowsHookEx(hookHandle); } catch { }
            try { ShutdownRouter(); } catch { }
            try { ShutdownBranding(); } catch { }
            try { ShutdownDialogCurtain(); } catch { }
            try { if (tray != null) tray.Dispose(); } catch { }
        }

        // ----------------------------- worker -----------------------------
        private void WorkerLoop()
        {
            while (!stopping)
            {
                Job job = null;
                lock (sync) { if (jobs.Count > 0) job = jobs.Dequeue(); }
                if (job == null) { jobReady.WaitOne(200); continue; }
                try
                {
                    if (job.Kind == "auto") RunAuto(job);
                    else if (job.Kind == "action") RunAction(job);
                    else if (job.Kind == "tofeature") RunOfficialToFeature(job);
                }
                catch (Exception ex) { Log("任务异常 " + job.Kind + "/" + job.Action + "：" + ex.ToString()); }
            }
        }

        private void RunAuto(Job job)
        {
            lock (sync) { if (latestExport != null && latestExportGen == job.Generation && File.Exists(latestExport)) { Log("自动导出任务已完成，跳过重复导出"); return; } }
            Log("自动任务：准备导出刚切好的当前盘");
            string path = ExportCurrentSlice(job.FeaturePid);
            if (path == null) { Log("自动任务失败：未取得有效切片文件"); return; }
            lock (sync) { latestExport = path; latestExportGen = job.Generation; }
            Log("自动导出成功：" + path + " (" + new FileInfo(path).Length + " 字节)");
            // 数据交接只在后台发生：保持功能版预览可见，官方原地接收，不抢焦点/不改显示窗口。
            int official = HandoffFile(path, false);
            if (official != 0) Log("自动任务完成：切片已由原版 pid=" + official + " 在后台原地载入；屏幕继续显示功能版预览");
        }

        private void RunAction(Job job)
        {
            Log("转交任务：功能版选择「" + job.Action + "」");
            // A dropdown click is swallowed by the hook; on the cached-file path no export runs below,
            // so the feature popup must still be dismissed explicitly before the signed UI takes over.
            DismissFeaturePopup(job.FeaturePid);
            string path = null;
            lock (sync) { if (latestExport != null && File.Exists(latestExport)) path = latestExport; }
            if (path == null)
            {
                path = ExportCurrentSlice(job.FeaturePid);
                if (path == null) { Log("转交失败：未能从功能版导出切片"); return; }
                lock (sync) { latestExport = path; latestExportGen = generation; }
                Log("转交前导出成功：" + path + " (" + new FileInfo(path).Length + " 字节)");
            }
            else Log("复用本次切片已导出的文件：" + path);

            int official;
            bool needLaunch;
            lock (sync)
            {
                official = managedOfficialPid;
                needLaunch = official == 0 || !IsOfficialAlive(official) || officialLoadedPath != path || FindMainWindow(official) == IntPtr.Zero;
            }
            if (needLaunch)
            {
                official = HandoffFile(path);
                if (official == 0) { Log("转交失败：原版未能打开切片"); return; }
            }
            else Log("复用已打开该切片的原版 pid=" + official);
            bool ok = InvokeOfficialAction(official, job.Action);
            if (ok)
            {
                Log("转交任务已发起：原版已点「" + job.Action + "」，等待用户在原版确认或取消");
                MonitorOfficialActionView(official, job.FeaturePid, job.Action);
            }
            else
            {
                Log("转交任务未完成：原版「" + job.Action + "」未成功触发，返回功能版并查看日志");
                activeKind = 2;
            }
        }

        private static bool IsOfficialAlive(int pid)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    if (p.HasExited) return false;
                    return SameExe(p, OfficialExe);
                }
            }
            catch { return false; }
        }

        // ----------------------------- export -----------------------------
        private static bool ActivateWindow(IntPtr h)
        {
            if (h == IntPtr.Zero || !Native.IsWindow(h)) return false;
            if (Native.IsIconic(h)) Native.ShowWindow(h, 9 /* SW_RESTORE */);
            Native.ShowWindow(h, 5 /* SW_SHOW */);
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == h) return true;
            Native.SetForegroundWindow(h);
            Thread.Sleep(100);
            if (Native.GetForegroundWindow() == h) return true;
            // Foreground-lock workaround via thread input attachment; no synthetic keyboard or mouse.
            IntPtr fgWin = Native.GetForegroundWindow();
            uint fgPid, thisPid;
            uint me = Native.GetCurrentThreadId();
            uint targetThread = h == IntPtr.Zero ? 0 : Native.GetWindowThreadProcessId(h, out thisPid);
            uint fgThread = fgWin == IntPtr.Zero ? 0 : Native.GetWindowThreadProcessId(fgWin, out fgPid);
            if (fgThread != 0) Native.AttachThreadInput(me, fgThread, true);
            if (targetThread != 0) Native.AttachThreadInput(me, targetThread, true);
            Native.SetForegroundWindow(h);
            if (targetThread != 0) Native.AttachThreadInput(me, targetThread, false);
            if (fgThread != 0) Native.AttachThreadInput(me, fgThread, false);
            Thread.Sleep(160);
            return Native.GetForegroundWindow() == h;
        }

        // Targeted window-message activation of a real child control. Never moves the system cursor
        // or injects global mouse events. Works for native buttons and Bambu's wxWindow tab/button controls.
        private static bool ClickControl(IntPtr h)
        {
            if (h == IntPtr.Zero || !Native.IsWindow(h)) return false;
            if (Native.Cls(h) == "Button")
            {
                // Synchronous for native buttons: a hidden modal confirmation must actually be
                // dispatched (PostMessage can remain queued and leave the owning main window disabled).
                IntPtr clickResult;
                return Native.SendMessageTimeout(h, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero, 0x0002, 3500, out clickResult) != IntPtr.Zero;
            }
            Native.RECT r = Native.Box(h);
            Native.POINT p = new Native.POINT((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
            Native.ScreenToClient(h, ref p);
            IntPtr lp = (IntPtr)(((p.Y & 0xFFFF) << 16) | (p.X & 0xFFFF));
            Native.PostMessage(h, 0x0200 /* WM_MOUSEMOVE */, IntPtr.Zero, lp);
            bool down = Native.PostMessage(h, 0x0201 /* WM_LBUTTONDOWN */, (IntPtr)1, lp);
            Thread.Sleep(45);
            // A wx button can destroy its dialog synchronously on mouse-down; losing the handle
            // for WM_LBUTTONUP is a successful activation, not a failure.
            if (Native.IsWindow(h)) Native.PostMessage(h, 0x0202 /* WM_LBUTTONUP */, IntPtr.Zero, lp);
            return down || !Native.IsWindow(h);
        }

        private static void TapKey(byte vk, byte scan) { Native.keybd_event(vk, scan, 0, UIntPtr.Zero); Thread.Sleep(55); Native.keybd_event(vk, scan, 2, UIntPtr.Zero); }

        private void DismissFeaturePopup(int featurePid)
        {
            List<IntPtr> pops = new List<IntPtr>();
            foreach (IntPtr top in TopWindowsOf(featurePid, true))
            {
                if (Native.Cls(top) == "wxWindowNR" && Native.Text(top) == "panel" && top != FindMainWindow(featurePid))
                {
                    Native.RECT r = Native.Box(top);
                    if (r.Width > 80 && r.Width < 500 && r.Height > 40 && r.Height < 600) pops.Add(top);
                }
            }
            if (pops.Count == 0) return;
            Log("关闭仍停留的功能版弹出菜单 " + pops.Count + " 个");
            foreach (IntPtr p in pops) Native.PostMessage(p, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
            Thread.Sleep(200);
            foreach (IntPtr p in pops) if (Native.IsWindowVisible(p))
            {
                // A click on the feature title bar is harmless and dismisses the wx popup if WM_CLOSE was ignored.
                IntPtr main = FindMainWindow(featurePid);
                if (main != IntPtr.Zero)
                {
                    ActivateWindow(main); // refocus main window to dismiss a lingering non-native popup; no pointer input
                }
                Thread.Sleep(250);
            }
        }

        public string ExportCurrentSlice(int featurePid)
        {
            if (featurePid == 0) featurePid = FeaturePidNow();
            if (featurePid == 0) { Log("导出失败：未找到功能版进程"); return null; }
            IntPtr main = FindMainWindow(featurePid);
            if (main == IntPtr.Zero) { Log("导出失败：未找到功能版主窗口"); return null; }

            BeginInternalDialogSuppression(featurePid, 75000);
            try {
            DismissFeaturePopup(featurePid);
            if (!ActivateWindow(main)) Log("警告：未能确认功能版为前台，仍尝试发送 Ctrl+G");
            // Ctrl+G is handled by the preview workspace. An action click may originate on Prepare.
            if (ClickRouterTab(main, "预览")) { Thread.Sleep(650); ActivateWindow(main); }
            Thread.Sleep(220);
            // Ctrl+G is the feature build's real accelerator for Export plate sliced file.
            Native.keybd_event(0x11, 0, 0, UIntPtr.Zero); Thread.Sleep(65);
            Native.keybd_event(0x47, 0, 0, UIntPtr.Zero); Thread.Sleep(80);
            Native.keybd_event(0x47, 0, 2, UIntPtr.Zero); Thread.Sleep(55);
            Native.keybd_event(0x11, 0, 2, UIntPtr.Zero);

            IntPtr dlg = IntPtr.Zero;
            Stopwatch sw = Stopwatch.StartNew();
            HashSet<IntPtr> exportPrompts = new HashSet<IntPtr>();
            while (sw.ElapsedMilliseconds < 6000)
            {
                Thread.Sleep(5);
                HandleTransferDialogs(featurePid, "功能版切片导出", false, exportPrompts);
                foreach (IntPtr h in TopWindowsOf(featurePid, false))
                {
                    if (Native.IsDialog(h) && Native.IsWindowEnabled(h))
                    {
                        string t = Native.Text(h);
                        if (t.Contains("切片文件") || t.ToLowerInvariant().Contains("save sliced") || t.ToLowerInvariant().Contains("save as")) { dlg = h; break; }
                    }
                }
                if (dlg != IntPtr.Zero) break;
            }
            if (dlg == IntPtr.Zero)
            {
                Log("导出失败：按下 Ctrl+G 后未出现“切片文件另存为”对话框");
                return null;
            }
            Log("保存对话框已出现 hwnd=0x" + dlg.ToInt64().ToString("X") + " title=" + Native.Text(dlg));

            string name = "auto_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            string dest = Path.Combine(autoDir, name + ".gcode.3mf");
            int n = 1;
            while (File.Exists(dest)) { dest = Path.Combine(autoDir, name + "_" + (++n) + ".gcode.3mf"); }
            IntPtr result;
            bool submitted = false;
            for (int submitTry = 1; submitTry <= 3 && !submitted; submitTry++)
            {
                IntPtr edit, saveBtn; string actual;
                if (!FillSaveDialogVerified(dlg, dest, out edit, out saveBtn, out actual))
                {
                    Log("导出失败：保存框路径回读校验失败（尝试 " + submitTry + "）actual「" + actual + "」expected「" + dest + "」；不会对非目标文件点保存");
                    return null;
                }
                Native.ShowWindow(dlg, 0);
                ActivateWindow(main);
                if (!Native.PostMessage(saveBtn, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero))
                    Native.SendMessageTimeout(saveBtn, 0x00F5, IntPtr.Zero, IntPtr.Zero, 0x0002, 1500, out result);
                Log("隐藏切片保存框已回读确认目标并提交保存（第 " + submitTry + " 次）：" + dest);
                Stopwatch accept = Stopwatch.StartNew();
                while (accept.ElapsedMilliseconds < 1600)
                {
                    Thread.Sleep(8);
                    HandleTransferDialogs(featurePid, "功能版切片导出", false, exportPrompts);
                    if ((File.Exists(dest) && new FileInfo(dest).Length > 0) || !Native.IsWindow(dlg)) { submitted = true; break; }
                }
                if (!submitted) Log("导出：保存框未受理本次目标（仍停留在另存框），不采用默认文件名；准备重新填入并回读");
            }
            if (!submitted) { Log("导出失败：无法把切片保存到受控 auto 路径，已安全放弃；不会覆盖默认目录文件"); return null; }

            sw.Restart(); long lastSize = -1; DateTime stableSince = DateTime.MinValue;
            while (sw.ElapsedMilliseconds < 60000)
            {
                Thread.Sleep(8);
                HandleTransferDialogs(featurePid, "功能版切片导出", false, exportPrompts);
                if (File.Exists(dest))
                {
                    long len = new FileInfo(dest).Length;
                    if (len > 0 && len == lastSize) { if (stableSince == DateTime.MinValue) stableSince = DateTime.UtcNow; }
                    else { stableSince = DateTime.MinValue; lastSize = len; }
                    bool dialogGone = !Native.IsWindow(dlg) || !Native.IsWindowVisible(dlg);
                    if (dialogGone && stableSince != DateTime.MinValue && (DateTime.UtcNow - stableSince).TotalMilliseconds > 350)
                    {
                        string why;
                        if (ValidateSlicedFile(dest, out why)) return dest;
                        Log("导出文件校验失败：" + why); return null;
                    }
                }
            }
            Log("导出等待超时 dest=" + dest + " exists=" + File.Exists(dest));
            LogTransferTimeout("功能版切片导出", featurePid, "导出当前切片受超时保护");
            return null;
            } finally { EndInternalDialogSuppression(featurePid); }
        }

        private static bool ValidateSlicedFile(string path, out string why)
        {
            why = "";
            try
            {
                long len = new FileInfo(path).Length;
                if (len < 500) { why = "文件过小 " + len; return false; }
                using (ZipArchive zip = ZipFile.OpenRead(path))
                {
                    bool gcode = false, md5 = false;
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        if (e.FullName.EndsWith(".gcode", StringComparison.OrdinalIgnoreCase) && e.Length > 0) gcode = true;
                        if (e.FullName.EndsWith(".gcode.md5", StringComparison.OrdinalIgnoreCase) && e.Length > 0) md5 = true;
                    }
                    if (!gcode) { why = "3MF 中没有 .gcode 条目"; return false; }
                    if (!md5) why = "未找到 .gcode.md5（仍接受）";
                }
                return true;
            }
            catch (Exception ex) { why = ex.Message; return false; }
        }

        // ----------------------------- official handoff -----------------------------
        private static bool IsNagTitle(string t)
        {
            if (t.IndexOf("新版本的Bambu", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (t.IndexOf("配置更新", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (t.IndexOf("New version", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (t.IndexOf("Configuration update", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private void CloseManagedOfficial(int pid)
        {
            if (pid == 0 || pid == Process.GetCurrentProcess().Id) return;
            try
            {
                Process p = Process.GetProcessById(pid);
                if (!SameExe(p, OfficialExe)) return;
                Log("关闭上一份自动交接打开的原版实例 pid=" + pid);
                // First close its modal windows (e.g. a still-open old send dialog), then the main frame.
                List<IntPtr> tops = TopWindowsOf(pid, true);
                IntPtr main = FindMainWindow(pid);
                foreach (IntPtr h in tops) if (h != main) Native.PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);
                Thread.Sleep(250);
                if (main != IntPtr.Zero && Native.IsWindow(main)) Native.PostMessage(main, 0x0010, IntPtr.Zero, IntPtr.Zero);
                if (!p.WaitForExit(5000)) Log("上一原版实例未在 5 秒内退出，保留它并继续打开新实例");
                else Log("上一原版实例已退出");
            }
            catch (Exception ex) { Log("关闭上一原版实例异常 " + ex.Message); }
        }

        private int HandoffFile(string path, bool revealOfficial = true)
        {
            // 真正并发：官方实例保持同一 PID，只通过它的单实例消息通道原地载入新切片。
            return ImportSliceInPlace(path, revealOfficial);
        }

        // Close only the known update/configuration notices of the official instance we launched.
        // The official build can show them late (after its main frame is briefly enabled), so this
        // also runs from the UI timer for the lifetime of the managed instance.
        private bool SweepOfficialNags(int pid)
        {
            bool visible = false;
            // Include hidden notices: while an internal transfer curtain is active a late update
            // dialog may already have been hidden yet still disable the enhanced main window.
            // It must be closed, not merely invisible, or the next import cannot complete.
            foreach (IntPtr h in TopWindowsOf(pid, false))
            {
                if (Native.Cls(h) != "#32770") continue;
                string dt = Native.Text(h);
                if (!IsNagTitle(dt)) continue;
                visible = true;
                bool announce;
                lock (nagLock) { announce = announcedNags.Add(h); }
                if (!Native.IsWindowEnabled(h)) continue; // owned by the other notice; close enabled one first, retry next tick
                if (announce) Log("关闭原版/功能版启动提示：" + dt + " hwnd=" + h);
                Native.ShowWindow(h, 0);
                IntPtr closeResult;
                Native.SendMessageTimeout(h, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero, 0x0002, 1200, out closeResult);
            }
            return visible;
        }

        private bool WaitOfficialReady(int pid, string path)
        {
            string stem = Path.GetFileNameWithoutExtension(path);
            Stopwatch sw = Stopwatch.StartNew();
            DateTime stableSince = DateTime.MinValue;
            while (sw.ElapsedMilliseconds < 65000)
            {
                if (!IsOfficialAlive(pid)) { Log("原版 pid=" + pid + " 在加载期间退出"); return false; }
                bool nagVisible = SweepOfficialNags(pid);
                IntPtr main = FindMainWindow(pid);
                if (main != IntPtr.Zero && !nagVisible)
                {
                    string title = Native.Text(main);
                    if (title.IndexOf(stem, StringComparison.OrdinalIgnoreCase) >= 0 && Native.IsWindowVisible(main) && Native.IsWindowEnabled(main))
                    {
                        OfficialView v = CaptureOfficial(main);
                        if (v.HasPrint && v.PrintEnabled)
                        {
                            if (stableSince == DateTime.MinValue) stableSince = DateTime.UtcNow;
                            // Grace window: update notices can appear after the main frame is first usable.
                            if ((DateTime.UtcNow - stableSince).TotalMilliseconds >= 1800)
                            {
                                activeKind = 1;
                                Log("原版已就绪 pid=" + pid + " title=" + title + " 主按钮=" + v.PrintLabel + " 可用");
                                ActivateWindow(main);
                                return true;
                            }
                        }
                        else stableSince = DateTime.MinValue;
                    }
                    else stableSince = DateTime.MinValue;
                }
                else stableSince = DateTime.MinValue;
                Thread.Sleep(180);
            }
            return false;
        }

        // Right before injecting a click, make sure the managed official main frame is interactive
        // (not disabled behind a late update/configuration prompt).
        private bool WaitOfficialInteractive(int pid, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            DateTime healthySince = DateTime.MinValue;
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                bool nag = SweepOfficialNags(pid);
                IntPtr main = FindMainWindow(pid);
                if (!nag && main != IntPtr.Zero && Native.IsWindowVisible(main) && Native.IsWindowEnabled(main))
                {
                    OfficialView v = CaptureOfficial(main);
                    if (v.HasPrint && v.PrintEnabled)
                    {
                        if (healthySince == DateTime.MinValue) healthySince = DateTime.UtcNow;
                        if ((DateTime.UtcNow - healthySince).TotalMilliseconds >= 450) return true;
                    }
                    else healthySince = DateTime.MinValue;
                }
                else healthySince = DateTime.MinValue;
                Thread.Sleep(90);
            }
            return false;
        }

        private static OfficialView CaptureOfficial(IntPtr main)
        {
            OfficialView v = new OfficialView();
            v.Main = main;
            Native.RECT mr = Native.Box(main);
            List<KeyValuePair<IntPtr, Native.RECT>> blanks = new List<KeyValuePair<IntPtr, Native.RECT>>();
            Native.EnumChildWindows(main, delegate(IntPtr h, IntPtr l)
            {
                if (!Native.IsWindowVisible(h) || Native.Cls(h) != "wxWindowNR") return true;
                Native.RECT r = Native.Box(h);
                if (r.Top > mr.Top + 130 || r.Left < mr.Left + mr.Width * 3 / 5) return true;
                string t = CleanLabel(Native.Text(h));
                if (IsAction(t) && r.Width >= 45 && r.Height >= 16)
                {
                    v.Buttons.Add(new KeyValuePair<string, Native.RECT>(t, r));
                    if (t == "打印单盘" || v.PrintLabel.Length == 0) { v.PrintLabel = t; v.PrintRect = r; v.PrintEnabled = Native.IsWindowEnabled(h); v.PrintHandle = h; }
                }
                else if (t.Length == 0 && r.Width >= 16 && r.Width <= 40 && r.Height >= 16 && r.Height <= 40)
                    blanks.Add(new KeyValuePair<IntPtr, Native.RECT>(h, r));
                return true;
            }, IntPtr.Zero);
            if (v.HasPrint)
            {
                Native.RECT best = new Native.RECT(); int bestGap = int.MaxValue;
                foreach (KeyValuePair<IntPtr, Native.RECT> b in blanks)
                {
                    Native.RECT r = b.Value;
                    if (Math.Abs(r.Top - v.PrintRect.Top) > 4 || Math.Abs(r.Height - v.PrintRect.Height) > 4) continue;
                    int gap = v.PrintRect.Left - r.Right;
                    if (gap >= -2 && gap <= 16 && gap < bestGap) { bestGap = gap; best = r; v.ArrowEnabled = Native.IsWindowEnabled(b.Key); v.ArrowHandle = b.Key; }
                }
                if (bestGap == int.MaxValue)
                {
                    best.Left = v.PrintRect.Left - 26; best.Right = v.PrintRect.Left - 2; best.Top = v.PrintRect.Top; best.Bottom = v.PrintRect.Bottom; v.ArrowEnabled = true; v.ArrowHandle = IntPtr.Zero;
                }
                v.ArrowRect = best;
            }
            return v;
        }

        private static OfficialView RefreshOfficial(int pid)
        {
            IntPtr main = FindMainWindow(pid);
            if (main == IntPtr.Zero || !Native.IsWindow(main) || !Native.IsWindowEnabled(main)) return null;
            return CaptureOfficial(main);
        }

        private static string WaitOfficialDialog(int pid, IntPtr main, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                Thread.Sleep(150);
                List<string> found = new List<string>();
                foreach (IntPtr h in TopWindowsOf(pid, true))
                {
                    if (h == main) continue;
                    Native.RECT r = Native.Box(h);
                    if (r.Width < 200 || r.Height < 70) continue;
                    string t = Native.Text(h);
                    if (Native.Cls(h) == "wxWindowNR" && t == "panel") continue; // ignore side popup
                    found.Add((Native.Cls(h) + ":" + t + " " + r.Width + "x" + r.Height));
                }
                if (found.Count > 0) return string.Join(" | ", found.ToArray());
                if (!Native.IsWindowEnabled(main)) return "main-disabled";
            }
            return "";
        }

        // Find a specific row in the official build's borderless print popup.
        // The popup is a separate top-level wxWindowNR "panel" owned by the official pid.
        private static Target FindOfficialRow(int pid, IntPtr main, Native.RECT printRect, string action, int timeoutMs, out IntPtr popupHwnd)
        {
            popupHwnd = IntPtr.Zero;
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                foreach (IntPtr top in TopWindowsOf(pid, true))
                {
                    if (top == main || Native.Cls(top) != "wxWindowNR" || Native.Text(top) != "panel") continue;
                    Native.RECT pr = Native.Box(top);
                    if (pr.Top < printRect.Bottom - 4 || pr.Top > printRect.Bottom + 30 || pr.Width < 80) continue;
                    Target found = null;
                    Native.EnumChildWindows(top, delegate(IntPtr ch, IntPtr l)
                    {
                        if (!Native.IsWindowVisible(ch) || !Native.IsWindowEnabled(ch) || Native.Cls(ch) != "wxWindowNR") return true;
                        if (CleanLabel(Native.Text(ch)) == action)
                        {
                            Native.RECT cr = Native.Box(ch);
                            if (cr.Width >= 40 && cr.Height >= 15) { found = new Target { Action = action, Rect = cr, Hwnd = ch }; return false; }
                        }
                        return true;
                    }, IntPtr.Zero);
                    if (found != null) { popupHwnd = top; return found; }
                }
                Thread.Sleep(90);
            }
            return null;
        }

        private static bool WaitOfficialLabel(int pid, string action, IntPtr popup, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                OfficialView now = RefreshOfficial(pid);
                if (now != null && now.PrintLabel == action && now.PrintEnabled && (popup == IntPtr.Zero || !Native.IsWindowVisible(popup))) return true;
                Thread.Sleep(90);
            }
            return false;
        }

        private bool InvokeOfficialAction(int pid, string action)
        {
            activeKind = 1; // the signed instance must be on screen before we wait for/press its controls
            EnsureOfficialPreviewForAction(pid);
            if (!WaitOfficialInteractive(pid, 10000))
            {
                Log("原版 pid=" + pid + " 尚未处于可交互的预览状态（可能有启动提示或仍在加载）");
                return false;
            }
            OfficialView v = RefreshOfficial(pid);
            if (v == null || !v.HasPrint) { Log("原版 pid=" + pid + " 的预览工具栏不可用"); return false; }
            IntPtr main = v.Main;
            activeKind = 1;
            if (!ActivateWindow(main)) Log("警告：原版未成为唯一前台，仍尝试操作其窗口");
            // The freshly launched official build can still be painting its preview. Let input settle.
            Thread.Sleep(700);
            SweepOfficialNags(pid);
            v = RefreshOfficial(pid);
            if (v == null) { Log("原版窗口在稳定等待后不可用"); return false; }

            if (v.PrintLabel != action)
            {
                bool selected = false;
                Target row = null; IntPtr popup = IntPtr.Zero;
                for (int openTry = 1; openTry <= 3 && !selected; openTry++)
                {
                    v = RefreshOfficial(pid);
                    if (v == null || !v.HasPrint) { Log("原版下拉前窗口不可用"); return false; }
                    if (!v.ArrowEnabled) { Log("原版下拉箭头不可用，无法选择「" + action + "」"); return false; }
                    int ax = (v.ArrowRect.Left + v.ArrowRect.Right) / 2, ay = (v.ArrowRect.Top + v.ArrowRect.Bottom) / 2;
                    if (v.ArrowHandle == IntPtr.Zero) { Log("原版下拉箭头没有可定向发送消息的控件句柄，停止自动操作"); return false; }
                    Log("程序化打开原版打印下拉菜单 hwnd=0x" + v.ArrowHandle.ToInt64().ToString("X") + "（当前主按钮「" + v.PrintLabel + "」，第 " + openTry + " 次，无全局鼠标输入）");
                    ClickControl(v.ArrowHandle);
                    row = FindOfficialRow(pid, main, v.PrintRect, action, 2800, out popup);
                    if (row == null)
                    {
                        Log("第 " + openTry + " 次未在原版下拉菜单定位到可用的「" + action + "」，稍后重试");
                        Thread.Sleep(550);
                        continue;
                    }
                    Log("原版下拉菜单定位「" + action + "」hwnd=0x" + popup.ToInt64().ToString("X") + " rect=[" + row.Rect.Left + "," + row.Rect.Top + "," + row.Rect.Right + "," + row.Rect.Bottom + "]");
                    for (int rowTry = 1; rowTry <= 2 && !selected; rowTry++)
                    {
                        ClickControl(row.Hwnd);
                        selected = WaitOfficialLabel(pid, action, popup, 2600);
                        if (!selected)
                        {
                            Log("原版下拉项「" + action + "」第 " + rowTry + " 次点击尚未生效");
                            Thread.Sleep(350);
                            Target again = FindOfficialRow(pid, main, v.PrintRect, action, 500, out popup);
                            if (again != null) { row = again; }
                            else
                            {
                                OfficialView now = RefreshOfficial(pid);
                                if (now != null && now.PrintLabel == action) { selected = true; break; }
                                break; // popup vanished unexpectedly; reopen with the outer loop
                            }
                        }
                    }
                }
                if (!selected) { Log("原版选择「" + action + "」失败，未切到同名主按钮"); return false; }
                v = RefreshOfficial(pid);
                Log("原版主按钮已切换到「" + v.PrintLabel + "」");
            }
            else Log("原版主按钮当前已是「" + action + "」");

            v = RefreshOfficial(pid);
            if (v == null || v.PrintLabel != action || !v.PrintEnabled) { Log("原版「" + action + "」按钮不可用"); return false; }
            int x = (v.PrintRect.Left + v.PrintRect.Right) / 2, y = (v.PrintRect.Top + v.PrintRect.Bottom) / 2;
            string dialog = "";
            for (int clickTry = 1; clickTry <= 3; clickTry++)
            {
                v = RefreshOfficial(pid);
                if (v == null)
                {
                    dialog = WaitOfficialDialog(pid, main, 1200);
                    if (dialog.Length > 0) break;
                    Log("原版主按钮点击后窗口暂不可用，稍后重试");
                    Thread.Sleep(600); continue;
                }
                if (v.PrintLabel != action || !v.PrintEnabled) { Log("原版「" + action + "」按钮在点击前变为不可用"); return false; }
                x = (v.PrintRect.Left + v.PrintRect.Right) / 2; y = (v.PrintRect.Top + v.PrintRect.Bottom) / 2;
                if (v.PrintHandle == IntPtr.Zero) { Log("原版主按钮缺少定向消息句柄，停止自动操作"); return false; }
                Log("程序化触发原版绿色主按钮「" + v.PrintLabel + "」hwnd=0x" + v.PrintHandle.ToInt64().ToString("X") + "（第 " + clickTry + " 次，无全局鼠标输入）");
                ClickControl(v.PrintHandle);
                dialog = WaitOfficialDialog(pid, main, 3800);
                if (dialog.Length > 0) break;
                Log("原版「" + action + "」第 " + clickTry + " 次点击后尚未检测到对话窗，稍后重试");
                Thread.Sleep(600);
            }
            if (dialog.Length > 0) Log("原版响应：" + dialog);
            else Log("警告：点击原版「" + action + "」后未检测到其对话窗，请查看屏幕");
            return dialog.Length > 0;
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length > 0 && args[0] == "--export-once")
            {
                AutoHandoffContext diag = new AutoHandoffContext();
                List<Process> diagFeature = AutoHandoffContext.FindProcesses(AutoHandoffContext.FeatureExecutable);
                string p = diag.ExportCurrentSlice(diagFeature.Count > 0 ? diagFeature[0].Id : 0);
                diag.Log("诊断 --export-once 结果：" + (p ?? "失败"));
                return p == null ? 1 : 0;
            }
            bool created = false;
            Mutex mutex = new Mutex(true, "Local\\BrickBite.Shell.v1", out created);
            if (!created)
            {
                try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "brickbite_shell.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " 已有 BrickBite.Shell 实例在运行，本次启动忽略\r\n", new UTF8Encoding(false)); } catch { }
                return 0;
            }
            AutoHandoffContext ctx = new AutoHandoffContext();
            try { ctx.Start(); Application.Run(new ApplicationContext()); }
            finally { ctx.Dispose(); try { mutex.ReleaseMutex(); } catch { } }
            return 0;
        }
    }
}
