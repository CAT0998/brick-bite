// BrickBite Shell — genuine two-process, bidirectional project synchronization.
//
// Both signed official and unsigned feature processes stay alive for the whole session.
// The router only chooses which top-level window is visible. Data crosses between them
// through native project files and each application's own single-instance file handoff:
//   official -> feature : official "Save project as" -> project-sync\*.3mf -> feature loads in place
//   feature  -> official: feature Ctrl+G slice -> auto\*.gcode.3mf -> official loads in place
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace BrickBite.Shell
{
    internal sealed partial class AutoHandoffContext
    {
        private volatile bool syncBusy = false;
        private volatile bool sliceImportInFlight = false;
        private volatile string syncedOfficialTitle = "";
        private string autoWatchedOfficialTitle = "";
        private DateTime autoWatchedSince = DateTime.MinValue;

        private static string CleanWindowTitle(string s) { return (s ?? "").Trim(); }

        // UI thread: decide whether switching back to our Prepare/Preview needs fresh official data.
        private bool TryStartOfficialToFeature(string targetTab)
        {
            if (syncBusy) { Log("反向同步正在进行，忽略重复界面切换请求"); return true; }
            RefreshRouterWindows();
            if (routerOfficialPid == 0 || routerOfficial == IntPtr.Zero)
            {
                Log("反向同步跳过：官方实例窗口不可用");
                return false;
            }
            string title = CleanWindowTitle(Native.Text(routerOfficial));
            string baseline = syncedOfficialTitle;
            if (baseline.Length == 0)
            {
                // A pristine unnamed official home has no project to import yet.
                if (title == "未命名 - BambuStudio") { syncedOfficialTitle = title; return false; }
            }
            else if (title == baseline)
            {
                Log("工程已同步（官方标题未变化）：" + title);
                return false;
            }
            syncBusy = true;
            lock (sync) { jobs.Enqueue(new Job { Kind = "tofeature", Action = targetTab, FeaturePid = routerFeaturePid }); }
            jobReady.Set();
            Log("检测到官方工程需要同步到功能版：官方标题「" + title + "」，目标标签「" + targetTab + "」");
            return true;
        }

        private void RunOfficialToFeature(Job job)
        {
            string target = job.Action ?? "准备";
            int featurePid = job.FeaturePid;
            bool ok = false;
            try
            {
                string officialTitle;
                string snapshot = CaptureOfficialProject(out officialTitle);
                if (snapshot == null) { Log("反向同步失败：未能从官方版采集当前工程"); return; }
                Log("官方→功能版 [2/3] 已由原生“项目另存为”取得并校验工程快照：" + snapshot + " (" + new FileInfo(snapshot).Length + " 字节)");
                if (!LoadProjectIntoFeature(featurePid, snapshot))
                {
                    Log("反向同步失败：功能版未确认载入该工程快照");
                    return;
                }
                ok = true;
                syncedOfficialTitle = officialTitle;
                lock (sync) { latestExport = null; latestExportGen = -1; officialLoadedPath = null; }
                Log("官方→功能版 [3/3] 同步完成：官方与功能版现在打开同一工程快照「" + Path.GetFileName(snapshot) + "」");
            }
            catch (Exception ex) { Log("反向同步异常：" + ex.ToString()); }
            finally
            {
                if (ok)
                {
                    // Let the UI router present the feature window, then select the tab the user clicked.
                    activeKind = 2;
                    syncBusy = false;
                    IntPtr fm = IntPtr.Zero;
                    Stopwatch present = Stopwatch.StartNew();
                    while (present.ElapsedMilliseconds < 2500)
                    {
                        Thread.Sleep(100);
                        fm = FindMainWindow(featurePid);
                        if (fm != IntPtr.Zero && Native.IsWindowVisible(fm)) break;
                    }
                    bool tabbed = fm != IntPtr.Zero && ClickRouterTab(fm, target);
                    Log("反向同步后切换到功能版「" + target + "」" + (tabbed ? "" : "（标签未命中）"));
                }
                else
                {
                    syncBusy = false;
                }
            }
        }

        // Drives the official app's own File > Save Project As to export its live document.
        private string CaptureOfficialProject(out string cleanTitle)
        {
            cleanTitle = "";
            int pid; IntPtr main;
            lock (sync) { pid = managedOfficialPid; }
            if (pid == 0 || !IsOfficialAlive(pid)) { Log("反向同步：托管官方实例不在运行"); return null; }
            main = FindMainWindow(pid);
            if (main == IntPtr.Zero) { Log("反向同步：找不到官方主窗体"); return null; }
            BeginInternalDialogSuppression(pid, 35000);
            try {
            if (!ActivateWindow(main)) Log("反向同步：警告，官方未成为唯一前台，仍尝试其保存快捷键");
            DismissFeaturePopup(pid); // no-op for official; leave any feature menu alone
            string dest = Path.Combine(projectSyncDir, "official_to_feature_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".3mf");
            int n = 1;
            while (File.Exists(dest)) dest = Path.Combine(projectSyncDir, "official_to_feature_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_" + (++n) + ".3mf");

            IntPtr dlg = IntPtr.Zero;
            for (int attempt = 1; attempt <= 2 && dlg == IntPtr.Zero; attempt++)
            {
                ActivateWindow(main);
                Thread.Sleep(180);
                // Ctrl+Shift+S = File > Save Project As. (Ctrl+S may silently overwrite a user's original.)
                Native.keybd_event(0x11, 0, 0, UIntPtr.Zero);
                Native.keybd_event(0x10, 0, 0, UIntPtr.Zero);
                Thread.Sleep(70);
                Native.keybd_event(0x53, 0, 0, UIntPtr.Zero);
                Thread.Sleep(80);
                Native.keybd_event(0x53, 0, 2, UIntPtr.Zero);
                Native.keybd_event(0x10, 0, 2, UIntPtr.Zero);
                Native.keybd_event(0x11, 0, 2, UIntPtr.Zero);
                Stopwatch waitDlg = Stopwatch.StartNew();
                while (waitDlg.ElapsedMilliseconds < 5500)
                {
                    Thread.Sleep(5);
                    foreach (IntPtr h in TopWindowsOf(pid, false))
                    {
                        if (Native.Cls(h) != "#32770" || !Native.IsWindowEnabled(h)) continue;
                        string t = Native.Text(h);
                        if (t.Contains("另存为") || t.ToLowerInvariant().Contains("save as")) { dlg = h; break; }
                    }
                    if (dlg != IntPtr.Zero) break;
                }
                if (dlg == IntPtr.Zero) { Log("反向同步：官方另存为窗口未出现（尝试 " + attempt + "）"); TapKey(0x1B, 0x01); Thread.Sleep(350); }
            }
            if (dlg == IntPtr.Zero) return null;
            Log("官方另存为对话框 hwnd=0x" + dlg.ToInt64().ToString("X") + " title=" + Native.Text(dlg));

            IntPtr edit = IntPtr.Zero, saveBtn = IntPtr.Zero;
            Stopwatch controlWait = Stopwatch.StartNew();
            while (controlWait.ElapsedMilliseconds < 6000)
            {
                Native.ShowWindow(dlg, 0); // Windows common dialog may re-show itself briefly while creating controls; keep it invisible
                edit = IntPtr.Zero; saveBtn = IntPtr.Zero;
                Native.EnumChildWindows(dlg, delegate(IntPtr c, IntPtr l)
                {
                    if (!Native.SelfVisible(c)) return true;
                    string cls = Native.Cls(c);
                    if (cls == "Edit" && Native.GetDlgCtrlID(c) == 1001 && edit == IntPtr.Zero) edit = c;
                    if (cls == "Button" && Native.GetDlgCtrlID(c) == 1 && Native.IsWindowEnabled(c))
                    {
                        string bt = Native.Text(c);
                        if (bt.Contains("保存") || bt.ToLowerInvariant().Contains("save")) saveBtn = c;
                    }
                    return true;
                }, IntPtr.Zero);
                if (edit != IntPtr.Zero && saveBtn != IntPtr.Zero) break;
                Thread.Sleep(15);
            }
            if (edit == IntPtr.Zero || saveBtn == IntPtr.Zero)
            {
                Log("反向同步：官方另存为窗口缺少文件名输入框/保存按钮 edit=" + edit + " save=" + saveBtn);
                return null;
            }
            Native.ShowWindow(dlg, 0);
            ActivateWindow(main);
            IntPtr result;
            Native.SendMessageTimeoutStr(edit, 0x000C /* WM_SETTEXT */, IntPtr.Zero, dest, 0x0002, 2500, out result);
            Thread.Sleep(220);
            if (!Native.PostMessage(saveBtn, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero))
                Native.SendMessageTimeout(saveBtn, 0x00F5, IntPtr.Zero, IntPtr.Zero, 0x0002, 1500, out result);
            Log("官方→功能版：正在另存主工程为 " + dest);

            Stopwatch sw = Stopwatch.StartNew();
            long lastSize = -1; DateTime stableSince = DateTime.MinValue; string why = "";
            HashSet<IntPtr> exportAnswered = new HashSet<IntPtr>();
            while (sw.ElapsedMilliseconds < 25000)
            {
                Thread.Sleep(8); // detect and hide internal prompts before a paint frame becomes visible
                HandleTransferDialogs(pid, "官方→功能版导出快照", false, exportAnswered);
                if (File.Exists(dest))
                {
                    long len = new FileInfo(dest).Length;
                    if (len > 0 && len == lastSize) { if (stableSince == DateTime.MinValue) stableSince = DateTime.UtcNow; }
                    else { stableSince = DateTime.MinValue; lastSize = len; }
                    bool gone = !Native.IsWindow(dlg) || !Native.IsWindowVisible(dlg);
                    if (gone && stableSince != DateTime.MinValue && (DateTime.UtcNow - stableSince).TotalMilliseconds > 350)
                    {
                        if (ValidateProjectSnapshot(dest, out why)) break;
                        Log("反向同步：官方工程快照校验失败 " + why); return null;
                    }
                }
            }
            if (sw.ElapsedMilliseconds >= 25000) { Log("反向同步：等待官方工程快照落盘超时"); return null; }
            // Let the official title drop its dirty marker; this is the exact document baseline.
            cleanTitle = "";
            Stopwatch settle = Stopwatch.StartNew();
            while (settle.ElapsedMilliseconds < 5000)
            {
                string t = CleanWindowTitle(Native.Text(main));
                if (t.Length > 0 && !t.StartsWith("*") && Native.IsWindowEnabled(main)) { cleanTitle = t; break; }
                Thread.Sleep(120);
            }
            if (cleanTitle.Length == 0)
            {
                Log("反向同步：官方保存后标题仍带未保存标记，暂不导入旧状态");
                return null;
            }
            Log("官方→功能版 [1/3] 官方工程已落盘并稳定，标题「" + cleanTitle + "」");
            return dest;
            } finally { EndInternalDialogSuppression(pid); }
        }

        private static bool ValidateProjectSnapshot(string path, out string why)
        {
            why = "";
            try
            {
                using (ZipArchive z = ZipFile.OpenRead(path))
                {
                    bool model = false, settings = false;
                    foreach (ZipArchiveEntry e in z.Entries)
                    {
                        if (e.FullName == "3D/3dmodel.model") model = true;
                        if (e.FullName == "Metadata/project_settings.config") settings = true;
                    }
                    if (!model) { why = "缺少 3D/3dmodel.model"; return false; }
                    if (!settings) { why = "缺少 Metadata/project_settings.config"; return false; }
                    return true;
                }
            }
            catch (Exception ex) { why = ex.Message; return false; }
        }

        private Process StartForwarder(string exe, string path, string what)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exe;
            psi.Arguments = "\"" + path + "\"";
            psi.WorkingDirectory = Path.GetDirectoryName(exe);
            psi.UseShellExecute = false;
            Process p = Process.Start(psi);
            if (p != null) Log(what + "单实例转发进程 pid=" + p.Id + "（它只负责投递，原应用进程保持常驻）");
            return p;
        }

        // Ask the already-running feature process to load the official snapshot via its native handler.
        private bool LoadProjectIntoFeature(int featurePid, string path)
        {
            if (featurePid == 0 || !IsProcessAlive(featurePid)) { Log("反向同步：功能版进程不在运行 pid=" + featurePid); return false; }
            string stem = Path.GetFileNameWithoutExtension(path);
            IntPtr main = FindMainWindow(featurePid);
            if (main == IntPtr.Zero) { Log("反向同步：找不到功能版主窗口"); return false; }
            string before = Native.Text(main);
            BeginInternalDialogSuppression(featurePid, 65000);
            try {
            Process sender = StartForwarder(FeatureExe, path, "功能版");
            if (sender == null) { Log("反向同步：无法启动功能版单实例转发"); return false; }
            Stopwatch sw = Stopwatch.StartNew();
            DateTime goodSince = DateTime.MinValue;
            HashSet<IntPtr> answered = new HashSet<IntPtr>();
            while (sw.ElapsedMilliseconds < 60000)
            {
                Thread.Sleep(8);
                if (!IsProcessAlive(featurePid)) { Log("反向同步：功能版进程在导入时退出"); return false; }
                int handledNow = HandleTransferDialogs(featurePid, "官方→功能版导入", true, answered);
                if (handledNow > 0) goodSince = DateTime.MinValue;
                IntPtr nowMain = FindMainWindow(featurePid);
                string title = nowMain == IntPtr.Zero ? "" : CleanWindowTitle(Native.Text(nowMain));
                if (title.IndexOf(stem, StringComparison.OrdinalIgnoreCase) >= 0 && !title.StartsWith("*") && Native.IsWindowEnabled(nowMain))
                {
                    if (goodSince == DateTime.MinValue) goodSince = DateTime.UtcNow;
                    if ((DateTime.UtcNow - goodSince).TotalMilliseconds >= 350)
                    {
                        Log("官方→功能版：同一功能进程 pid=" + featurePid + " 已载入工程。之前标题「" + before + "」→ 现在「" + title + "」" + (answered.Count > 0 ? "（已监督/处理 " + answered.Count + " 个原生导入提示）" : ""));
                        return true;
                    }
                }
                else goodSince = DateTime.MinValue;
            }
            LogTransferTimeout("官方→功能版导入", featurePid, "等待功能版载入工程超时");
            return false;
            } finally { EndInternalDialogSuppression(featurePid); }
        }

        private static bool IsProcessAlive(int pid)
        {
            try { using (Process p = Process.GetProcessById(pid)) return !p.HasExited; }
            catch { return false; }
        }

        // A cached slice may be reused for a send/print click while the official process is
        // currently showing Devices, Home, etc. Bring its native Preview tab forward before
        // looking for the green toolbar action; no re-import and no process restart is needed.
        private void EnsureOfficialPreviewForAction(int pid)
        {
            IntPtr main = IntPtr.Zero;
            Stopwatch present = Stopwatch.StartNew();
            while (present.ElapsedMilliseconds < 3200)
            {
                main = FindMainWindow(pid);
                if (main != IntPtr.Zero && Native.IsWindowVisible(main) && Native.IsWindowEnabled(main)) break;
                Thread.Sleep(90);
            }
            if (main == IntPtr.Zero) return;
            OfficialView v = CaptureOfficial(main);
            if (v != null && v.HasPrint) return;
            bool clicked = ClickRouterTab(main, "预览");
            Log("转交前官方不在预览工作区；已切到官方「预览」标签" + (clicked ? "" : "（未命中）"));
            Thread.Sleep(650);
            ActivateWindow(main);
            Thread.Sleep(250);
        }

        // Slice result -> the SAME managed official process via its own single-instance handler.
        private int ImportSliceInPlace(string path, bool revealOfficial)
        {
            sliceImportInFlight = true;
            try
            {
                string why;
                if (!ValidateSlicedFile(path, out why)) { Log("同进程导入失败：导出文件校验失败 " + why); return 0; }
                int pid; lock (sync) pid = managedOfficialPid;
                if (pid == 0 || !IsOfficialAlive(pid))
                {
                    pid = LaunchOfficialDaemon();
                    if (pid == 0) { Log("同进程导入失败：官方实例无法启动"); return 0; }
                }
                IntPtr main = FindMainWindow(pid);
                if (main == IntPtr.Zero) { Log("同进程导入失败：找不到官方主窗口 pid=" + pid); return 0; }
                string before = CleanWindowTitle(Native.Text(main));
                BeginInternalDialogSuppression(pid, 65000);
                try {
                if (revealOfficial)
                {
                    activeKind = 1; // only an explicit send/print click deliberately presents the signed UI
                    Thread.Sleep(180);
                }
                else Log("后台交接：官方 pid=" + pid + " 保持隐藏，前台继续显示功能版预览");
                Process sender = StartForwarder(OfficialExe, path, "官方版");
                if (sender == null) { Log("同进程导入失败：无法启动单实例转发"); return 0; }
                string stem = Path.GetFileNameWithoutExtension(path);
                Stopwatch sw = Stopwatch.StartNew();
                DateTime goodSince = DateTime.MinValue;
                HashSet<IntPtr> answered = new HashSet<IntPtr>();
            while (sw.ElapsedMilliseconds < 60000)
            {
                Thread.Sleep(8);
                    if (!IsOfficialAlive(pid)) { Log("同进程导入失败：官方进程在导入时退出"); return 0; }
                    // Loading a new slice into a dirty official project can raise a native save prompt.
                    // Incoming slice is authoritative here; choose No/discard, confirm benign import notices,
                    // and log any unknown dialog with its buttons instead of blocking forever.
                    HandleTransferDialogs(pid, "功能版→官方版导入", true, answered);
                IntPtr now = FindMainWindow(pid);
                    if (now == IntPtr.Zero) continue;
                    string title = CleanWindowTitle(Native.Text(now));
                    if (title.IndexOf(stem, StringComparison.OrdinalIgnoreCase) >= 0 && !title.StartsWith("*") && Native.IsWindowEnabled(now))
                    {
                        if (goodSince == DateTime.MinValue) goodSince = DateTime.UtcNow;
                        if ((DateTime.UtcNow - goodSince).TotalMilliseconds >= 420)
                        {
                            string shown = revealOfficial || activeKind == 1 ? "官方预览可见" : "后台完成，显示仍保持功能版";
                            syncedOfficialTitle = title;
                            lock (sync) { managedOfficialPid = pid; officialLoadedPath = path; }
                            Log("功能版→官方版：同一官方进程 pid=" + pid + " 已原地载入切片。之前标题「" + before + "」→ 现在「" + title + "」（进程未重启；" + shown + "）");
                            return pid;
                        }
                    }
                    else goodSince = DateTime.MinValue;
                }
                LogTransferTimeout("功能版→官方版导入", pid, "等待官方原地载入切片超时");
                return 0;
                } finally { EndInternalDialogSuppression(pid); }
            }
            finally { sliceImportInFlight = false; }
        }

        // Only used if the official instance disappeared unexpectedly; normal flow never restarts it.
        private int LaunchOfficialDaemon()
        {
            try
            {
                Process p = StartApp(OfficialExe, "官方签名版 02.09.02.65（恢复常驻实例）");
                if (p == null) return 0;
                lock (sync) { managedOfficialPid = p.Id; officialLoadedPath = null; }
                activeKind = 1;
                Stopwatch sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 45000)
                {
                    Thread.Sleep(250);
                    SweepOfficialNags(p.Id);
                    IntPtr main = FindMainWindow(p.Id);
                    if (main != IntPtr.Zero && Native.IsWindowVisible(main) && Native.IsWindowEnabled(main))
                    {
                        string t = CleanWindowTitle(Native.Text(main));
                        if (!t.StartsWith("新版本") && t.IndexOf("BambuStudio", StringComparison.OrdinalIgnoreCase) >= 0) { syncedOfficialTitle = ""; return p.Id; }
                    }
                }
            }
            catch (Exception ex) { Log("恢复官方实例失败 " + ex.Message); }
            return 0;
        }
    }
}
