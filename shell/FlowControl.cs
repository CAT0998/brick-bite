// BrickBite Shell — workflow visibility and native dialog supervision.
// Rules: the signed original is the host/default UI; visibility is driven by user intent and
// workflow milestones, never by a background data-copy completing. Import/export helpers log,
// classify and answer known file workflow prompts, with bounded waits and no busy-loop hang.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace BrickBite.Shell
{
    internal sealed partial class AutoHandoffContext
    {
        private RouteNative.WinEventDelegate dialogCurtainProc;
        private IntPtr dialogCurtainHook = IntPtr.Zero;
        private volatile int dialogGuardPid = 0;
        private long dialogGuardUntilTicks = 0;

        // WinEvent curtain: internal transfer windows are hidden on their SHOW event, before paint.
        // Only the pid explicitly guarded by the worker is affected, and only while its transfer runs.
        private void InitializeDialogCurtain()
        {
            try
            {
                dialogCurtainProc = new RouteNative.WinEventDelegate(DialogCurtainCallback);
                dialogCurtainHook = RouteNative.SetWinEventHook(0x8002 /* EVENT_OBJECT_SHOW */, 0x8002, IntPtr.Zero, dialogCurtainProc, 0, 0, 0x0000 | 0x0002 /* OUTOFCONTEXT | SKIPOWNPROCESS */);
                Log(dialogCurtainHook == IntPtr.Zero ? "弹窗幕布注册失败；仍由有界轮询隐藏内部对话框" : "弹窗幕布已安装：内部导入/导出期间对受控 pid 的对话窗在显示事件中立即隐藏");
            }
            catch (Exception ex) { Log("弹窗幕布初始化异常：" + ex.Message); }
        }

        private void BeginInternalDialogSuppression(int pid, int durationMs)
        {
            Interlocked.Exchange(ref dialogGuardUntilTicks, DateTime.UtcNow.AddMilliseconds(durationMs).Ticks);
            dialogGuardPid = pid;
            Thread.MemoryBarrier();
        }

        private void EndInternalDialogSuppression(int pid)
        {
            if (dialogGuardPid == pid) { dialogGuardPid = 0; Thread.MemoryBarrier(); }
        }

        private void DialogCurtainCallback(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint threadId, uint time)
        {
            try
            {
                if (hwnd == IntPtr.Zero || idObject != 0) return;
                int guarded = dialogGuardPid;
                if (guarded == 0 || Native.PidOf(hwnd) != guarded) return;
                if (DateTime.UtcNow.Ticks > Interlocked.Read(ref dialogGuardUntilTicks)) { dialogGuardPid = 0; return; }
                if (Native.Cls(hwnd) == "#32770") Native.ShowWindow(hwnd, 0);
            }
            catch { }
        }

        private void ShutdownDialogCurtain()
        {
            dialogGuardPid = 0;
            try { if (dialogCurtainHook != IntPtr.Zero) RouteNative.UnhookWinEvent(dialogCurtainHook); } catch { }
            dialogCurtainHook = IntPtr.Zero;
        }

        private sealed class TransferDialog
        {
            public IntPtr Handle;
            public string Title = "", Body = "";
            public readonly List<KeyValuePair<IntPtr, string>> Buttons = new List<KeyValuePair<IntPtr, string>>();
            public string Signature { get { List<string> a = new List<string> { Title }; foreach (var b in Buttons) a.Add(b.Value); return Title + "|" + string.Join(",", a.ToArray()); } }
        }

        private static string ButtonCore(string raw)
        {
            return (raw ?? "").Replace("&", "").Trim();
        }

        private static bool IsSendOwnedDialog(string title)
        {
            string t = title ?? "";
            return t.Contains("发送打印") || t.Contains("发送到打印机") || t.Contains("发送任务") || t.ToLowerInvariant().Contains("send to printer") || t.ToLowerInvariant().Contains("print options");
        }

        private List<TransferDialog> CollectTransferDialogs(int pid)
        {
            List<TransferDialog> result = new List<TransferDialog>();
            foreach (IntPtr h in TopWindowsOf(pid, false))
            {
                if (Native.Cls(h) != "#32770" || !Native.IsWindowEnabled(h)) continue;
                string title = Native.Text(h);
                if (title.Length == 0 || title == "Import SLA archive" || title == "BambuStudio - 设置" || title == "BambuStudio - Preferences") continue; // parked wx resource templates, not active prompts
                if (IsNagTitle(title) || IsSendOwnedDialog(title)) continue;
                string lowTitle = title.ToLowerInvariant();
                bool confirmSaveAsTitle = title == "确认另存为" || title == "Confirm Save As";
                // The confirmation is a separate #32770 from the path picker. Keep it visible to this
                // supervisor (though hidden by the curtain) so it can never block the main window silently.
                if (!confirmSaveAsTitle && (title.Contains("另存为") || lowTitle.Contains("save as") || lowTitle.Contains("save sliced") || lowTitle.Contains("save file"))) continue;
                TransferDialog d = new TransferDialog { Handle = h, Title = title };
                StringBuilder body = new StringBuilder();
                Native.EnumChildWindows(h, delegate(IntPtr ch, IntPtr l)
                {
                    if (!Native.SelfVisible(ch)) return true;
                    string cls = Native.Cls(ch);
                    if (cls != "Static" && cls != "Button" && !cls.StartsWith("wxWindow")) return true;
                    string txt = Native.Text(ch).Trim();
                    if (cls.StartsWith("wxWindow") && (txt.Length == 0 || txt == "panel")) return true;
                    if (cls == "Static") { if (txt.Length > 0) { if (body.Length > 0) body.Append(" / "); body.Append(txt); } return true; }
                    if (txt.Length > 0 && txt.Length <= 40) d.Buttons.Add(new KeyValuePair<IntPtr, string>(ch, txt));
                    return true;
                }, IntPtr.Zero);
                d.Body = body.ToString();
                result.Add(d);
            }
            return result;
        }

        private static string DescribeDialogs(List<TransferDialog> dialogs)
        {
            List<string> parts = new List<string>();
            foreach (TransferDialog d in dialogs)
            {
                List<string> bs = new List<string>();
                foreach (var b in d.Buttons) bs.Add(ButtonCore(b.Value));
                parts.Add("「" + d.Title + "」" + (d.Body.Length > 0 ? "正文：" + d.Body + " " : "") + "按钮：[" + string.Join("|", bs.ToArray()) + "]");
            }
            return string.Join(" ; ", parts.ToArray());
        }

        private bool ClickDialogButton(TransferDialog d, string rawText, IntPtr buttonHandle)
        {
            // Programmatic only: BM_CLICK for native Button, targeted wxWindow mouse messages otherwise.
            return ClickControl(buttonHandle);
        }

        private bool TryAnswerDialog(TransferDialog d, string[] choices, out string chosen)
        {
            foreach (string want in choices)
            {
                foreach (var b in d.Buttons)
                {
                    string core = ButtonCore(b.Value);
                    if (core == want || core.StartsWith(want + "(") || core.StartsWith(want + "（") || core.StartsWith(want + "...") || core.StartsWith(want + "…"))
                    {
                        chosen = core;
                        return ClickDialogButton(d, b.Value, b.Key);
                    }
                }
            }
            chosen = "";
            return false;
        }

        private static string ReadControlText(IntPtr h)
        {
            if (h == IntPtr.Zero || !Native.IsWindow(h)) return "";
            StringBuilder sb = new StringBuilder(4096);
            IntPtr result;
            Native.SendMessageTimeoutText(h, 0x000D /* WM_GETTEXT */, (IntPtr)sb.Capacity, sb, 0x0002, 1200, out result);
            return sb.ToString();
        }

        private static bool FindSaveControls(IntPtr dlg, out IntPtr edit, out IntPtr saveBtn)
        {
            IntPtr foundEdit = IntPtr.Zero, foundSave = IntPtr.Zero;
            Native.EnumChildWindows(dlg, delegate(IntPtr c, IntPtr l)
            {
                if (!Native.SelfVisible(c)) return true;
                string cls = Native.Cls(c);
                if (cls == "Edit" && Native.GetDlgCtrlID(c) == 1001 && foundEdit == IntPtr.Zero) foundEdit = c;
                if (cls == "Button" && Native.GetDlgCtrlID(c) == 1 && Native.IsWindowEnabled(c))
                {
                    string bt = Native.Text(c);
                    if (bt.Contains("保存") || bt.ToLowerInvariant().Contains("save")) foundSave = c;
                }
                return true;
            }, IntPtr.Zero);
            edit = foundEdit; saveBtn = foundSave;
            return edit != IntPtr.Zero && saveBtn != IntPtr.Zero;
        }

        // A freshly shown common Save dialog may still be initializing and overwrite WM_SETTEXT with
        // its default filename (e.g. a model already present in Downloads). Clicking Save then opens
        // an overwrite prompt for the user's file. Fill, read back with WM_GETTEXT, and require the
        // exact worker-owned destination to remain stable before pressing Save.
        private bool FillSaveDialogVerified(IntPtr dlg, string dest, out IntPtr edit, out IntPtr saveBtn, out string actual)
        {
            edit = IntPtr.Zero; saveBtn = IntPtr.Zero; actual = "";
            Stopwatch wait = Stopwatch.StartNew();
            while (wait.ElapsedMilliseconds < 5000)
            {
                Native.ShowWindow(dlg, 0);
                IntPtr e, b;
                if (!FindSaveControls(dlg, out e, out b)) { Thread.Sleep(20); continue; }
                edit = e; saveBtn = b;
                IntPtr result;
                Native.SendMessageTimeoutStr(edit, 0x000C /* WM_SETTEXT */, IntPtr.Zero, dest, 0x0002, 1500, out result);
                Thread.Sleep(45);
                actual = ReadControlText(edit);
                if (actual == dest)
                {
                    bool stable = true;
                    Stopwatch hold = Stopwatch.StartNew();
                    while (hold.ElapsedMilliseconds < 220)
                    {
                        Thread.Sleep(25);
                        if (!Native.IsWindow(edit) || ReadControlText(edit) != dest) { stable = false; break; }
                    }
                    if (stable && FindSaveControls(dlg, out edit, out saveBtn)) return true;
                }
                Thread.Sleep(25);
            }
            return false;
        }

        private static bool IsSaveAsConfirmation(string title, List<KeyValuePair<IntPtr, string>> buttons)
        {
            if (!(title == "确认另存为" || title == "Confirm Save As")) return false;
            bool yes = false, no = false;
            foreach (var b in buttons)
            {
                string c = ButtonCore(b.Value);
                if (c == "是" || c.StartsWith("是(") || c.StartsWith("是（") || c == "Yes") yes = true;
                if (c == "否" || c.StartsWith("否(") || c.StartsWith("否（") || c == "No") no = true;
            }
            return yes && no;
        }

        private static bool IsPrinterConfigMigrationPrompt(TransferDialog d)
        {
            string title = d.Title ?? "";
            if (!IsPrinterConfigDialogTitle(title)) return false;
            return d.Buttons.Exists(delegate(KeyValuePair<IntPtr, string> b) { string c = ButtonCore(b.Value); return c == "迁移" || c == "Migrate"; })
                && d.Buttons.Exists(delegate(KeyValuePair<IntPtr, string> b) { string c = ButtonCore(b.Value); return c == "取消" || c == "Cancel"; });
        }

        private static bool IsPrinterConfigDialogTitle(string title)
        {
            string t = (title ?? "").ToLowerInvariant();
            return title.Contains("同步打印机") || t.Contains("sync printer") || t.Contains("synchronize printer");
        }

        private static bool IsPresetSaveDiscardPrompt(TransferDialog d)
        {
            string t = (d.Title ?? "").ToLowerInvariant();
            return (d.Title ?? "").Contains("保存或丢弃修改值") || t.Contains("save or discard") || (d.Body ?? "").Contains("是否想保存修改后的值");
        }

        // Returns the number of dialogs answered on this poll. Each native HWND is answered once.
        private int HandleTransferDialogs(int pid, string phase, bool discardDirty, HashSet<IntPtr> answered)
        {
            List<TransferDialog> dialogs = CollectTransferDialogs(pid);
            int acted = 0;
            foreach (TransferDialog d in dialogs)
            {
                if (answered.Contains(d.Handle)) continue;
                string lower = d.Title.ToLowerInvariant();
                bool savePrompt = d.Title.StartsWith("Bambu Studio - 保存") || d.Title.StartsWith("Bambu Studio - Save") || ((d.Title.Contains("保存") || lower.Contains("save")) && d.Body.Contains("未保存"));
                string chosen;
                if (IsSaveAsConfirmation(d.Title, d.Buttons))
                {
                    answered.Add(d.Handle);
                    Native.ShowWindow(d.Handle, 0);
                    if (TryAnswerDialog(d, new[] { "否", "不覆盖", "No", "Don't overwrite" }, out chosen))
                    {
                        Log(phase + " 隐藏的另存确认[" + d.Title + "]按钮[" + DescribeDialogs(new List<TransferDialog> { d }) + "] → 安全选择「" + chosen + "」不覆盖非受控文件；回到保存框重新校验目标路径");
                        acted++; continue;
                    }
                    Log(phase + " 另存确认缺少安全的「否」按钮，不自动确认；" + DescribeDialogs(new List<TransferDialog> { d }));
                    continue;
                }
                if (d.Title.Contains("载入中") || lower.Contains("loading") || (d.Body.Contains("载入") && d.Buttons.Exists(delegate(KeyValuePair<IntPtr, string> b) { return ButtonCore(b.Value) == "取消"; })))
                {
                    answered.Add(d.Handle);
                    Native.ShowWindow(d.Handle, 0); // internal progress window: never cover the user's active UI
                    Log(phase + " 原生进度窗[" + d.Title + "]：" + d.Body + "；这是正在读取的进度提示，不点「取消」，继续有界等待");
                    continue;
                }
                if (savePrompt && discardDirty)
                {
                    Native.ShowWindow(d.Handle, 0); // suppress first; then drive its controls only by handle messages
                    if (TryAnswerDialog(d, new[] { "否", "不保存", "No", "Don't Save", "Discard" }, out chosen))
                    {
                        answered.Add(d.Handle);
                        Log(phase + " 弹窗[" + d.Title + "]正文[" + d.Body + "] → 选择「" + chosen + "」丢弃隐藏旧视图，不阻塞导入手动确认");
                        acted++; continue;
                    }
                }
                if (IsPresetSaveDiscardPrompt(d))
                {
                    // wxWidgets creates the text first and the self-drawn buttons a moment later.
                    // Never mark the dialog handled while its controls are not created yet.
                    if (d.Buttons.Count == 0) continue;
                    if (discardDirty && TryAnswerDialog(d, new[] { "丢弃修改值", "丢弃", "不保存", "Discard", "Don't Save" }, out chosen))
                    {
                        answered.Add(d.Handle);
                        Native.ShowWindow(d.Handle, 0);
                        Log(phase + " 隐藏的旧预设修改提示 → 选择「" + chosen + "」丢弃旧视图临时修改，不写入用户预设、不阻塞导入");
                        acted++; continue;
                    }
                }
                if (IsPrinterConfigDialogTitle(d.Title) && d.Buttons.Count == 0)
                {
                    // Do not cache as answered yet: the native dialog's buttons appear slightly later.
                    continue;
                }
                if (IsPrinterConfigDialogTitle(d.Title) && d.Buttons.Count > 0)
                {
                    answered.Add(d.Handle);
                    Native.ShowWindow(d.Handle, 0);
                    if (TryAnswerDialog(d, new[] { "取消", "Cancel" }, out chosen))
                    {
                        Log(phase + " 检测到隐藏的「" + d.Title + "」（3MF与当前连接机型/喷嘴不一致）→ 程序化选择「" + chosen + "」不迁移、不改写工程配置，保留导入内容继续进入增强工作区");
                        acted++; continue;
                    }
                    Log(phase + " 机型/喷嘴配置提示未找到安全「取消」按钮；保留并记录，不迁移 " + DescribeDialogs(new List<TransferDialog> { d }));
                    continue;
                }
                if (phase.Contains("导入") || phase.Contains("导出"))
                {
                    // The target process is replacing its hidden view with a project/slice produced from
                    // the other side. Confirm ordinary compatibility / informational / continue prompts,
                    // but never a final send/print prompt (filtered above) and never an explicit overwrite.
                    if (d.Buttons.Exists(delegate(KeyValuePair<IntPtr, string> b) { return ButtonCore(b.Value).Contains("覆盖"); }))
                    {
                        answered.Add(d.Handle);
                        Log(phase + " 弹窗[" + d.Title + "]涉及覆盖，保留给用户处理；正文[" + d.Body + "]");
                        continue;
                    }
                    if (TryAnswerDialog(d, new[] { "继续", "确定", "确认", "是", "OK", "Ok", "Yes", "Continue" }, out chosen))
                    {
                        answered.Add(d.Handle);
                        Native.ShowWindow(d.Handle, 0);
                        Log(phase + " 弹窗[" + d.Title + "]正文[" + d.Body + "] → 自动点「" + chosen + "」继续导入");
                        acted++; continue;
                    }
                }
                answered.Add(d.Handle);
                Log(phase + " 发现未自动处理的弹窗 " + DescribeDialogs(new List<TransferDialog> { d }) + "，不自动关闭，受等待超时保护");
            }
            return acted;
        }

        private void LogTransferTimeout(string phase, int pid, string prefix)
        {
            IntPtr main = FindMainWindow(pid);
            string title = main == IntPtr.Zero ? "(无主窗)" : Native.Text(main);
            Log(prefix + "：phase=" + phase + " pid=" + pid + " 主窗标题「" + title + "」");
            List<TransferDialog> left = CollectTransferDialogs(pid);
            if (left.Count > 0) Log(prefix + "：仍有弹窗 " + DescribeDialogs(left) + "；套壳本身保持响应，未无限等待");
            else Log(prefix + "：无可见对话窗；请检查被导入应用日志/耗时");
        }

        // The rolled-back feature build can reopen an autosaved draft after an unclean shutdown.
        // That hidden process must not block startup or flash a recovery dialog over the original.
        // Decline only this known recovery prompt programmatically so a clean host session starts.
        private bool DismissFeatureStartupRecovery(int featurePid)
        {
            if (featurePid == 0) return false;
            bool handled = false;
            foreach (IntPtr h in TopWindowsOf(featurePid, true))
            {
                if (Native.Cls(h) != "#32770") continue;
                string title = Native.Text(h);
                if (!(title.StartsWith("Bambu Studio - 恢复") || title.StartsWith("Bambu Studio - Recover") || title.StartsWith("Bambu Studio - Recovery"))) continue;
                List<KeyValuePair<IntPtr, string>> buttons = new List<KeyValuePair<IntPtr, string>>();
                Native.EnumChildWindows(h, delegate(IntPtr ch, IntPtr l)
                {
                    string cls = Native.Cls(ch);
                    if ((cls == "Button" || cls == "wxWindow") && Native.IsWindowVisible(ch) && Native.IsWindowEnabled(ch)) { string tx = Native.Text(ch).Trim(); if (tx.Length > 0 && tx.Length < 30) buttons.Add(new KeyValuePair<IntPtr, string>(ch, tx)); }
                    return true;
                }, IntPtr.Zero);
                foreach (var b in buttons)
                {
                    string core = ButtonCore(b.Value);
                    if (core == "取消" || core.StartsWith("取消(") || core == "Cancel" || core.StartsWith("Cancel("))
                    {
                        Native.ShowWindow(h, 0); // collect control handles first, then suppress and activate by targeted message
                        ClickControl(b.Key);
                        Log("功能版启动恢复提示（不可靠上次退出遗留的自动草稿）已隐藏并程序化选择「" + core + "」，不恢复旧草稿、不阻塞官方界面");
                        handled = true; break;
                    }
                }
            }
            return handled;
        }

        private static string AutoNormalizeDocTitle(string title)
        {
            string t = CleanWindowTitle(title);
            while (t.StartsWith("*")) t = t.Substring(1).TrimStart();
            return t;
        }

        // UI thread: detects that the signed original finished opening a NEW project (online download,
        // local open, command-line handoff). A mere dirty-star change on an existing project is not
        // stolen from the original; that is synced only when user chooses our Prepare/Preview.
        private void PollOfficialProjectForAutoImport()
        {
            if (!routerReady || !routerEverSwitched || syncBusy || sliceImportInFlight) return;
            IntPtr om = routerOfficial;
            if (activeKind != 1 || om == IntPtr.Zero || !Native.IsWindowVisible(om) || !Native.IsWindowEnabled(om)) { autoWatchedOfficialTitle = ""; autoWatchedSince = DateTime.MinValue; return; }
            string title = CleanWindowTitle(Native.Text(om));
            if (title.Length == 0 || title == " - BambuStudio" || title == "BambuStudio - 设置") { autoWatchedOfficialTitle = ""; autoWatchedSince = DateTime.MinValue; return; }
            string baseline = syncedOfficialTitle;
            if (baseline.Length == 0)
            {
                if (title == "未命名 - BambuStudio") { syncedOfficialTitle = title; Log("原版启动基线：空白首页（不导入空工程）"); autoWatchedOfficialTitle = ""; autoWatchedSince = DateTime.MinValue; return; }
            }
            string norm = AutoNormalizeDocTitle(title), baseNorm = AutoNormalizeDocTitle(baseline);
            if (autoSyncFailedTitle.Length > 0)
            {
                if (title == autoSyncFailedTitle) { autoWatchedOfficialTitle = ""; autoWatchedSince = DateTime.MinValue; return; }
                autoSyncFailedTitle = "";
            }
            bool newDocument = baseline.Length == 0 || (baseNorm.Length > 0 && norm != baseNorm);
            // First object imported into pristine unnamed home: title changes from clean "未命名" to "* 未命名".
            bool wasPristineHome = baseline == "未命名 - BambuStudio";
            if (!newDocument && wasPristineHome && title.StartsWith("*")) newDocument = true;
            if (!newDocument) { autoWatchedOfficialTitle = ""; autoWatchedSince = DateTime.MinValue; return; }
            if (CollectTransferDialogs(routerOfficialPid).Count > 0) { autoWatchedOfficialTitle = ""; autoWatchedSince = DateTime.MinValue; return; }
            if (title != autoWatchedOfficialTitle) { autoWatchedOfficialTitle = title; autoWatchedSince = DateTime.UtcNow; return; }
            if ((DateTime.UtcNow - autoWatchedSince).TotalMilliseconds < 1700) return;
            autoWatchedOfficialTitle = ""; autoWatchedSince = DateTime.MinValue;
            Log("自动流程：原版已稳定载入新工程，标题「" + title + "」；旧同步基线「" + baseline + "」→ 自动导入功能版并进入准备页");
            TryStartOfficialToFeature("准备");
        }

        // After an explicit feature-build send/print click we deliberately show the official modal.
        // If user closes/cancels it and the original is still on its normal preview, restore our preview.
        // If it leaves preview (e.g. a real submission moves to device/progress), keep official visible.
        private static void PauseForModalSettled() { Thread.Sleep(180); }
        private void MonitorOfficialActionView(int pid, int featurePid, string action)
        {
            Stopwatch total = Stopwatch.StartNew();
            bool sawModal = false;
            DateTime goneSince = DateTime.MinValue;
            string lastSig = "";
            while (!stopping && total.ElapsedMilliseconds < 900000)
            {
                PauseForModalSettled();
                if (!IsOfficialAlive(pid)) break;
                List<TransferDialog> modals = new List<TransferDialog>();
                foreach (IntPtr h in TopWindowsOf(pid, true)) if (Native.Cls(h) == "#32770" && Native.IsWindowEnabled(h)) modals.Add(new TransferDialog { Handle = h, Title = Native.Text(h) });
                if (modals.Count > 0)
                {
                    sawModal = true; goneSince = DateTime.MinValue;
                    List<string> ns = new List<string>(); foreach (var m in modals) ns.Add(m.Title);
                    string sig = string.Join("|", ns.ToArray());
                    if (sig != lastSig) { lastSig = sig; Log("等待用户在官方确认「" + action + "」：弹窗 [" + sig + "]（套壳不改写发送窗内容）"); }
                    continue;
                }
                if (!sawModal && total.ElapsedMilliseconds < 3500) continue;
                IntPtr main = FindMainWindow(pid);
                if (main == IntPtr.Zero || !Native.IsWindowEnabled(main)) { goneSince = DateTime.MinValue; continue; }
                if (goneSince == DateTime.MinValue) goneSince = DateTime.UtcNow;
                if ((DateTime.UtcNow - goneSince).TotalMilliseconds < 520) continue;
                OfficialView v = CaptureOfficial(main);
                if (v != null && v.HasPrint && v.PrintEnabled)
                {
                    activeKind = 2;
                    Log("官方「" + action + "」确认窗已关闭并回到原版预览（取消/关闭，未提交）→ 自动返回功能版预览");
                }
                else Log("官方已离开普通预览（可能已确认发送，进入官方任务/进度界面）→ 保持显示官方");
                break;
            }
        }
    }
}
