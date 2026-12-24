// BrickBite Shell — single-taskbar two-process UI router.
// Our v1.3.2 build is shown ONLY for the native Prepare/Preview tabs.
// Every other UI lives in the official signed Bambu Studio instance.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace BrickBite.Shell
{
    internal static class RouteNative
    {
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Native.RECT r);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int n);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int n, IntPtr v);
        public delegate void WinEventDelegate(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint threadId, uint time);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventDelegate callback, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageNameW(IntPtr h, uint flags, StringBuilder name, ref uint size);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PROCESSENTRY32W
        {
            public uint dwSize, cntUsage, th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID, cntThreads, th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
        }
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool Process32FirstW(IntPtr h, ref PROCESSENTRY32W e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool Process32NextW(IntPtr h, ref PROCESSENTRY32W e);
        [DllImport("psapi.dll", SetLastError = true)] private static extern bool EnumProcesses([Out] uint[] pids, uint bytes, out uint needed);

        public static List<int> PidsByName(string exeName)
        {
            List<int> pids = new List<int>();
            uint[] buf = new uint[8192];
            uint needed;
            if (!EnumProcesses(buf, (uint)(buf.Length * 4), out needed)) return pids;
            int count = (int)Math.Min((uint)buf.Length, needed / 4);
            for (int i = 0; i < count; i++)
            {
                int pid = (int)buf[i];
                if (pid <= 4) continue;
                string path = ImagePath(pid);
                if (path.Length == 0) continue;
                try { if (string.Equals(Path.GetFileName(path), exeName, StringComparison.OrdinalIgnoreCase)) pids.Add(pid); }
                catch { }
            }
            return pids;
        }

        public static string ImagePath(int pid)
        {
            IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
            if (h == IntPtr.Zero) return "";
            try
            {
                StringBuilder sb = new StringBuilder(2048);
                uint n = (uint)sb.Capacity;
                return QueryFullProcessImageNameW(h, 0, sb, ref n) ? sb.ToString(0, (int)n) : "";
            }
            finally { CloseHandle(h); }
        }
        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_TOOLWINDOW = 0x80L, WS_EX_APPWINDOW = 0x40000L;
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20;
    }

    internal sealed partial class AutoHandoffContext
    {
        private static readonly string[] RouterTabs = { "准备", "预览", "设备", "项目", "校准", "耗材管理", "首页" };
        private readonly List<ShellHotspot> routerSpots = new List<ShellHotspot>();
        private volatile int activeKind = 2; // 1 = official signed build, 2 = Brick Bite v1.3.2 feature build
        private IntPtr routerOfficial = IntPtr.Zero, routerFeature = IntPtr.Zero;
        private int routerOfficialPid = 0, routerFeaturePid = 0;
        private bool routerReady = false, routerEverSwitched = false;
        private int routerShownKind = 0; // last kind actually presented by the router
        private string routerLastState = "";

        private sealed class ShellHotspot : Form
        {
            public Action<string> Clicked;
            public ShellHotspot(string title)
            {
                Text = "BBSHELL|" + title;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                TopMost = true;
                StartPosition = FormStartPosition.Manual;
                BackColor = Color.Black;
                Opacity = 0.01;
                Size = new Size(40, 36);
                MouseUp += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left && Clicked != null) Clicked(Text.Substring(8)); };
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | (int)RouteNative.WS_EX_TOOLWINDOW; return cp; }
            }
        }

        private void InitializeRouter()
        {
            if (routerReady) return;
            routerReady = true;
            foreach (string title in RouterTabs)
            {
                ShellHotspot f = new ShellHotspot(title);
                f.Clicked = OnRouterHotspot;
                routerSpots.Add(f);
            }
            LaunchMissingApps();
            Log("套壳路由已初始化：准备/预览→功能版；设备/项目/校准/耗材管理→官方签名 02.09.02.65");
        }

        private Process StartApp(string exe, string why)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exe;
            psi.WorkingDirectory = Path.GetDirectoryName(exe);
            psi.UseShellExecute = false;
            Process p = Process.Start(psi);
            Log("套壳启动" + why + " pid=" + (p == null ? 0 : p.Id));
            return p;
        }

        private void LaunchMissingApps()
        {
            try
            {
                List<Process> offs = FindProcesses(OfficialExe);
                if (offs.Count == 0)
                {
                    Process p = StartApp(OfficialExe, "官方签名版 02.09.02.65");
                    if (p != null) { lock (sync) { if (managedOfficialPid == 0) managedOfficialPid = p.Id; } }
                }
                else { lock (sync) { if (managedOfficialPid == 0) managedOfficialPid = offs[0].Id; } }
                List<Process> feats = FindProcesses(FeatureExe);
                if (feats.Count == 0) StartApp(FeatureExe, "Brick Bite 增强工作区 " + EnhancedVersion + " 功能版");
            }
            catch (Exception ex) { Log("套壳启动组件失败 " + ex.Message); }
        }

        private void ShutdownRouter()
        {
            routerReady = false;
            HideRouterSpots();
            foreach (ShellHotspot f in routerSpots) { try { f.Close(); } catch { } }
            routerSpots.Clear();
            // Never leave the user with a hidden-only pair after the shell itself exits.
            IntPtr a = activeKind == 1 ? routerOfficial : routerFeature;
            if (a != IntPtr.Zero && Native.IsWindow(a)) { SetRouterToolWindow(a, false); Native.ShowWindow(a, 5); }
        }

        private static bool IsFeatureTab(string title)
        {
            return FeatureRegistry.OwnsWorkspace(title);
        }

        private static void SetRouterToolWindow(IntPtr h, bool on)
        {
            long ex = RouteNative.GetWindowLongPtr(h, RouteNative.GWL_EXSTYLE).ToInt64();
            long n = on ? (ex | RouteNative.WS_EX_TOOLWINDOW) & ~RouteNative.WS_EX_APPWINDOW
                        : (ex & ~RouteNative.WS_EX_TOOLWINDOW) | RouteNative.WS_EX_APPWINDOW;
            if (n != ex)
            {
                RouteNative.SetWindowLongPtr(h, RouteNative.GWL_EXSTYLE, new IntPtr(n));
                RouteNative.SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, RouteNative.SWP_NOMOVE | RouteNative.SWP_NOSIZE | RouteNative.SWP_NOZORDER | RouteNative.SWP_NOACTIVATE | RouteNative.SWP_FRAMECHANGED);
            }
        }

        private IntPtr FindRouterTab(IntPtr main, string name)
        {
            if (name == "首页")
            {
                // The home/online-models button is the icon-only wxWindow at the far left of the tab bar.
                IntPtr home = IntPtr.Zero;
                Native.RECT mr = Native.Box(main);
                Native.EnumChildWindows(main, delegate(IntPtr ch, IntPtr l)
                {
                    if (home != IntPtr.Zero) return false;
                    if (!Native.IsWindowVisible(ch) || Native.Cls(ch) != "wxWindow" || Native.Text(ch).Length != 0) return true;
                    Native.RECT r = Native.Box(ch);
                    if (r.Width >= 24 && r.Width <= 80 && r.Height >= 24 && r.Height <= 55 && r.Left <= mr.Left + 100 && r.Top >= mr.Top + 24 && r.Top <= mr.Top + 45)
                    { home = ch; return false; }
                    return true;
                }, IntPtr.Zero);
                return home;
            }
            IntPtr found = IntPtr.Zero;
            Native.EnumChildWindows(main, delegate(IntPtr ch, IntPtr l)
            {
                if (found != IntPtr.Zero) return false;
                if (!Native.IsWindowVisible(ch) || Native.Cls(ch) != "wxWindow") return true;
                if (Native.Text(ch).Trim() == name) { found = ch; return false; }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private bool ClickRouterTab(IntPtr main, string name)
        {
            IntPtr tab = main == IntPtr.Zero ? IntPtr.Zero : FindRouterTab(main, name);
            if (tab == IntPtr.Zero) return false;
            Native.RECT r = Native.Box(tab);
            int cx = (r.R - r.L) / 2, cy = (r.B - r.T) / 2;
            IntPtr lp = (IntPtr)((cy << 16) | (cx & 0xFFFF));
            Native.PostMessage(tab, 0x0200, IntPtr.Zero, lp);
            Native.PostMessage(tab, 0x0201, (IntPtr)1, lp);
            Native.PostMessage(tab, 0x0202, IntPtr.Zero, lp);
            return true;
        }

        private void DoRouterSwitch()
        {
            routerShownKind = activeKind;
            IntPtr A = activeKind == 1 ? routerOfficial : routerFeature; // visible
            IntPtr B = activeKind == 1 ? routerFeature : routerOfficial; // hidden
            if (A == IntPtr.Zero || !Native.IsWindow(A)) return;
            if (B != IntPtr.Zero && Native.IsWindow(B)) { Native.ShowWindow(B, 0); SetRouterToolWindow(B, true); }
            SetRouterToolWindow(A, false);
            if (Native.IsIconic(A)) Native.ShowWindow(A, 9); else Native.ShowWindow(A, 5);
            RouteNative.SetWindowPos(A, IntPtr.Zero, 0, 0, 0, 0, RouteNative.SWP_NOMOVE | RouteNative.SWP_NOSIZE | RouteNative.SWP_NOZORDER | RouteNative.SWP_NOACTIVATE);
            SyncRouterGeometry(A, B);
            ActivateWindow(A); // thread-input attachment if needed; no global mouse/keyboard events
        }

        private static void SyncRouterGeometry(IntPtr source, IntPtr target)
        {
            if (source == IntPtr.Zero || target == IntPtr.Zero || !Native.IsWindow(source) || !Native.IsWindow(target)) return;
            Native.RECT ra, rb;
            if (Native.GetWindowRect(source, out ra) && Native.GetWindowRect(target, out rb))
            {
                if (ra.L < -3000 || ra.T < -3000 || ra.W < 400 || ra.H < 300) return;
                if (ra.L != rb.L || ra.T != rb.T || ra.R != rb.R || ra.B != rb.B)
                    RouteNative.SetWindowPos(target, IntPtr.Zero, ra.L, ra.T, ra.Width, ra.Height, RouteNative.SWP_NOZORDER | RouteNative.SWP_NOACTIVATE);
            }
        }

        private void OnRouterHotspot(string title)
        {
            int target = IsFeatureTab(title) ? 2 : 1;
            // Prepare/Preview are owned by the feature process, but it must first receive the
            // official instance's current project. Snapshot+import runs in the worker; stay on
            // the signed UI until the feature process confirms it loaded that exact snapshot.
            if (target == 2 && activeKind == 1 && TryStartOfficialToFeature(title))
            {
                routerLastState = "";
                return;
            }
            activeKind = target;
            RefreshRouterWindows();
            DoRouterSwitch();
            IntPtr w = target == 2 ? routerFeature : routerOfficial;
            bool clicked = ClickRouterTab(w, title);
            Log("套壳切换：" + title + " → " + (target == 1 ? "官方签名版" : "功能版") + (clicked ? "" : "（标签未命中）"));
            routerLastState = "";
        }

        private void ShowFeatureTab(string title)
        {
            if (!IsFeatureTab(title)) title = "准备";
            Log("托盘请求：功能版 " + title);
            OnRouterHotspot(title);
        }

        private void ShowOfficialTab(string title)
        {
            if (IsFeatureTab(title)) title = "设备";
            activeKind = 1; RefreshRouterWindows(); DoRouterSwitch(); ClickRouterTab(routerOfficial, title);
            Log("托盘请求：官方版 " + title);
        }

        private void RefreshRouterWindows()
        {
            List<Process> offs = FindProcesses(OfficialExe);
            List<Process> feats = FindProcesses(FeatureExe);
            routerOfficialPid = offs.Count == 0 ? 0 : offs[0].Id;
            routerFeaturePid = feats.Count == 0 ? 0 : feats[0].Id;
            routerOfficial = routerOfficialPid == 0 ? IntPtr.Zero : FindMainWindow(routerOfficialPid);
            routerFeature = routerFeaturePid == 0 ? IntPtr.Zero : FindMainWindow(routerFeaturePid);
        }

        private void HideRouterSpots()
        {
            foreach (ShellHotspot f in routerSpots) { try { if (f.Visible) f.Hide(); } catch { } }
        }

        private void UpdateRouterSpots(IntPtr A)
        {
            if (syncBusy) { HideRouterSpots(); return; }
            IntPtr fg = Native.GetForegroundWindow();
            IntPtr other = activeKind == 1 ? routerFeature : routerOfficial;
            bool fgIsA = fg != IntPtr.Zero && (fg == A || RouteNative.GetAncestor(fg, 2) == A || fg == other
                || Native.Text(fg).StartsWith("BBSHELL|") || Native.Cls(fg).StartsWith("WindowsForms10"));
            if (!fgIsA || Native.IsIconic(A) || !Native.IsWindowVisible(A)) { HideRouterSpots(); return; }
            foreach (ShellHotspot f in routerSpots)
            {
                string title = f.Text.Substring(8);
                bool show = activeKind == 1 ? IsFeatureTab(title) : !IsFeatureTab(title);
                if (!show) { if (f.Visible) f.Hide(); continue; }
                IntPtr tab = FindRouterTab(A, title);
                if (tab == IntPtr.Zero) { if (f.Visible) f.Hide(); continue; }
                Native.RECT r = Native.Box(tab);
                if (r.Width < 20 || r.Height < 10 || r.L < -100) { if (f.Visible) f.Hide(); continue; }
                Rectangle want = new Rectangle(r.L - 3, r.T - 3, r.Width + 6, r.Height + 6);
                if (f.Bounds != want) f.Bounds = want;
                if (!f.Visible) f.Show();
            }
        }

        // Called from the UI timer every 80 ms. Also closes late startup notices on both instances.
        private void RouterTick()
        {
            if (!routerReady || stopping) return;
            RefreshRouterWindows();
            if (routerFeaturePid != 0) DismissFeatureStartupRecovery(routerFeaturePid);
            // The interactive prompt is tied to the enhanced window only; when that process has
            // exited or official is active it must vanish (no topmost left-over over other apps).
            UpdateEnhancedPrompt(activeKind == 2 ? routerFeature : IntPtr.Zero);
            if (!routerEverSwitched && ShouldHoldNativeWindowsForStartup())
            {
                // Keep both native main windows unexposed while the opaque launch cover is up.
                // They are shown only by DoRouterSwitch after the cover has been destroyed.
                if (routerOfficial != IntPtr.Zero && Native.IsWindowVisible(routerOfficial)) Native.ShowWindow(routerOfficial, 0);
                if (routerFeature != IntPtr.Zero && Native.IsWindowVisible(routerFeature)) Native.ShowWindow(routerFeature, 0);
            }
            if (routerOfficialPid == 0 || routerFeaturePid == 0) return;
            SweepOfficialNags(routerOfficialPid);
            SweepOfficialNags(routerFeaturePid);
            if (routerOfficial == IntPtr.Zero || routerFeature == IntPtr.Zero) return;
            IntPtr A = activeKind == 1 ? routerOfficial : routerFeature;
            IntPtr B = activeKind == 1 ? routerFeature : routerOfficial;
            if (!routerEverSwitched)
            {
                routerEverSwitched = true;
                // Requirement: launch cover must be gone BEFORE the native main window opens.
                CloseStartupCoverBeforeReveal();
                // 原版是主程序：启动先显示官方首页/在线模型。增强版常驻后台，只有进入砖砌工作区才显示。
                activeKind = 1;
                A = routerOfficial; B = routerFeature;
                DoRouterSwitch();
                Log("启动显示官方原版首页；已启用 Brick Bite 插件的增强工作区在后台待命");
            }
            // A worker can request the signed UI (activeKind=1) before it starts waiting for that
            // window. Present the requested side here; merely setting the field is not enough when
            // the official instance was previously hidden by the router (cached-file handoff).
            if (routerShownKind != activeKind) DoRouterSwitch();
            if (Native.IsWindowVisible(B)) { Native.ShowWindow(B, 0); SetRouterToolWindow(B, true); }
            SetRouterToolWindow(A, false);
            if (Native.IsIconic(A) || !Native.IsWindowVisible(A)) { HideRouterSpots(); return; }
            SyncRouterGeometry(A, B);
            MaintainEnhancedIdentity();
            UpdateStartupNotice();
            UpdateRouterSpots(A);
            PollOfficialProjectForAutoImport();
            string state = "active=" + (activeKind == 1 ? "official" : "feature") + " officialPid=" + routerOfficialPid + " featurePid=" + routerFeaturePid
                + " rect=[" + Native.Box(A).L + "," + Native.Box(A).T + " " + Native.Box(A).Width + "x" + Native.Box(A).Height + "] spots=" + routerSpots.FindAll(delegate(ShellHotspot f) { return f.Visible; }).Count;
            if (state != routerLastState) { routerLastState = state; Log("套壳状态 " + state); }
        }
    }
}
