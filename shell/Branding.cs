// BrickBite Shell — identity of the enhanced workspace. The signed original is never renamed.
// The startup cover owns the whole primary screen until both native windows are ready and is
// removed before the official main window is revealed. Only the enhanced window gets a version
// suffix and an interactive prompt bar owned by that native window (never a global topmost ghost).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace BrickBite.Shell
{
    internal sealed partial class AutoHandoffContext
    {
        private static readonly string PluginBadge = "【已启用 " + FeatureRegistry.EnabledNames() + " 插件】";
        private StartupOverlay startupNotice;
        private PluginPromptBar enhancedPrompt;
        private DateTime startupNoticeUntil = DateTime.MinValue;
        private bool startupNoticeShown = false;
        private bool promptOwnerFailureLogged = false;

        private static string ReadExeVersion(string exe, string fallback)
        {
            try
            {
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(exe);
                return string.Format("{0:D2}.{1:D2}.{2:D2}.{3:D2}", v.FileMajorPart, v.FileMinorPart, v.FileBuildPart, v.FilePrivatePart);
            }
            catch { return fallback; }
        }

        private static readonly string EnhancedVersion = ReadExeVersion(FeatureExe, "02.09.02.65");
        private static readonly string OfficialVersion = ReadExeVersion(OfficialExe, "02.09.02.65");

        // Clickable bar that is a native owned window of the enhanced main window. It stays above
        // that window while it is active, follows its rectangle, minimizes/hides with it, and can
        // never float over unrelated applications. The right-hand switch persists the next-start
        // plugin enablement and stays in sync with the tray menu.
        private sealed class PluginPromptBar : Form
        {
            private readonly string caption;
            public Action<bool> Toggled;
            public bool OwnerAttached;
            private Rectangle SwitchRect { get { return new Rectangle(Width - 58, 6, 44, 20); } }
            private Rectangle ToggleHit { get { return new Rectangle(Width - 188, 0, 188, Height); } }

            public PluginPromptBar(string enhancedVersion)
            {
                caption = "● Brick Bite 已启用插件  ·  增强版 " + enhancedVersion;
                Text = "Brick Bite 插件提示与开关";
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                TopMost = false;
                StartPosition = FormStartPosition.Manual;
                Size = new Size(650, 32);
                BackColor = Color.FromArgb(10, 96, 66);
                DoubleBuffered = true;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }
            public void SetNextStart(bool enabled) { Invalidate(); }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    // Not WS_EX_TRANSPARENT: this is a real interactive switch, but it never takes focus.
                    cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | (int)RouteNative.WS_EX_TOOLWINDOW;
                    return cp;
                }
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                Cursor = ToggleHit.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
                base.OnMouseMove(e);
            }
            protected override void OnMouseUp(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && ToggleHit.Contains(e.Location))
                {
                    bool next = !ShellConfig.Bool("EnablePluginVersion", true);
                    Action<bool> cb = Toggled;
                    if (cb != null) cb(next);
                    Invalidate();
                }
                base.OnMouseUp(e);
            }
            protected override void OnMouseLeave(EventArgs e) { Cursor = Cursors.Default; base.OnMouseLeave(e); }
            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                bool nextEnabled = ShellConfig.Bool("EnablePluginVersion", true);
                Color bg = nextEnabled ? Color.FromArgb(10, 96, 66) : Color.FromArgb(59, 75, 69);
                using (SolidBrush b = new SolidBrush(bg)) g.FillRectangle(b, ClientRectangle);
                using (Font f = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold))
                using (SolidBrush white = new SolidBrush(Color.White))
                {
                    StringFormat left = new StringFormat(); left.Alignment = StringAlignment.Near; left.LineAlignment = StringAlignment.Center;
                    g.DrawString(caption, f, white, new RectangleF(12, 0, Width - 202, Height), left);
                    string right = nextEnabled ? "下次启动：启用" : "下次启动：仅原版";
                    StringFormat rf = new StringFormat(); rf.Alignment = StringAlignment.Far; rf.LineAlignment = StringAlignment.Center;
                    g.DrawString(right, f, white, new RectangleF(Width - 214, 0, 148, Height), rf);
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        Rectangle p = SwitchRect; int d = p.Height;
                        path.AddArc(p.X, p.Y, d, d, 90, 180);
                        path.AddArc(p.Right - d, p.Y, d, d, -90, 180);
                        path.CloseFigure();
                        using (SolidBrush track = new SolidBrush(nextEnabled ? Color.FromArgb(80, 224, 157) : Color.FromArgb(145, 154, 151))) g.FillPath(track, path);
                        int kr = 7; int kx = nextEnabled ? p.Right - 3 - kr : p.X + 3 + kr; int ky = p.Y + p.Height / 2;
                        using (SolidBrush knob = new SolidBrush(Color.White)) g.FillEllipse(knob, kx - kr, ky - kr, kr * 2, kr * 2);
                    }
                }
            }
        }

        // Opaque full-primary-screen launch cover. It is created before either component starts,
        // so the native splash can never leak around a small card behind it. It is disposed only
        // after both native windows are discovered and before the router reveals official main.
        private sealed class StartupOverlay : Form
        {
            private readonly Label statusLabel;
            private readonly System.Windows.Forms.Timer lifetime;
            public StartupOverlay(string pluginNames, string enhancedVersion, string officialVersion)
            {
                Text = "Brick Bite 增强工作区 · 已启用插件";
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                TopMost = true;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                BackColor = Color.FromArgb(16, 34, 29);
                Rectangle screen = Screen.PrimaryScreen.Bounds;
                Bounds = screen;
                int ox = Math.Max(0, (screen.Width - 640) / 2), oy = Math.Max(0, (screen.Height - 320) / 2);
                Panel accent = new Panel();
                accent.BackColor = Color.FromArgb(42, 191, 131);
                accent.SetBounds(ox, oy, 8, 308);
                Controls.Add(accent);
                Label title = new Label();
                title.AutoSize = false; title.TextAlign = ContentAlignment.MiddleLeft;
                title.Font = new Font("Microsoft YaHei UI", 27f, FontStyle.Bold);
                title.ForeColor = Color.White; title.BackColor = BackColor;
                title.Text = "Brick Bite";
                title.SetBounds(ox + 38, oy + 20, 570, 64);
                Controls.Add(title);
                Label subtitle = new Label();
                subtitle.AutoSize = false; subtitle.TextAlign = ContentAlignment.MiddleLeft;
                subtitle.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
                subtitle.ForeColor = Color.FromArgb(125, 242, 187); subtitle.BackColor = BackColor;
                subtitle.Text = "增强工作区 · 已启用 " + pluginNames + " 插件";
                subtitle.SetBounds(ox + 40, oy + 88, 570, 34);
                Controls.Add(subtitle);
                Label versions = new Label();
                versions.AutoSize = false; versions.TextAlign = ContentAlignment.MiddleLeft;
                versions.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Regular);
                versions.ForeColor = Color.White; versions.BackColor = BackColor;
                versions.Text = "增强版本    Bambu Studio " + enhancedVersion + "  +  " + pluginNames + "\r\n官方主程序    Bambu Studio " + officialVersion + "（原版保持不变）";
                versions.SetBounds(ox + 40, oy + 132, 570, 62);
                Controls.Add(versions);
                statusLabel = new Label();
                statusLabel.AutoSize = false; statusLabel.TextAlign = ContentAlignment.MiddleLeft;
                statusLabel.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
                statusLabel.ForeColor = Color.FromArgb(215, 235, 225); statusLabel.BackColor = BackColor;
                statusLabel.Text = "正在启动官方原版与增强工作区…";
                statusLabel.SetBounds(ox + 40, oy + 214, 570, 34);
                Controls.Add(statusLabel);
                Label footer = new Label();
                footer.AutoSize = false; footer.TextAlign = ContentAlignment.MiddleLeft;
                footer.Font = new Font("Microsoft YaHei UI", 8.7f, FontStyle.Regular);
                footer.ForeColor = Color.FromArgb(155, 185, 172); footer.BackColor = BackColor;
                footer.Text = "原版负责常规功能、设备与最终发送  ·  增强版只提供砖砌准备 / 预览";
                footer.SetBounds(ox + 40, oy + 264, 570, 26);
                Controls.Add(footer);
                lifetime = new System.Windows.Forms.Timer();
                lifetime.Interval = 45000;
                lifetime.Tick += delegate { try { lifetime.Stop(); Close(); } catch { } };
                lifetime.Start();
            }
            public void SetStatus(string text) { try { if (!IsDisposed) statusLabel.Text = text; } catch { } }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x20 /* click-through launch cover */ | (int)RouteNative.WS_EX_TOOLWINDOW;
                    return cp;
                }
            }
            protected override void Dispose(bool disposing)
            {
                if (disposing) { try { lifetime.Stop(); lifetime.Dispose(); } catch { } }
                base.Dispose(disposing);
            }
        }

        private void InitializeBranding()
        {
            try
            {
                if (enhancedFeatureEnabled)
                {
                    // Must exist before InitializeRouter starts either native process.
                    startupNotice = new StartupOverlay(FeatureRegistry.EnabledNames(), EnhancedVersion, OfficialVersion);
                    startupNotice.Show();
                    startupNoticeShown = false;
                    startupNoticeUntil = DateTime.UtcNow.AddSeconds(45);
                    string text = "Brick Bite 不透明全屏启动覆盖层已先显示 · 已启用插件 · 增强版 Bambu Studio " + EnhancedVersion + " · 官方主程序 " + OfficialVersion + "；两个主窗就绪后先关闭覆盖层再显示官方首页";
                    Log("启动说明：" + text);
                }
                enhancedPrompt = new PluginPromptBar(EnhancedVersion);
                enhancedPrompt.Toggled += delegate(bool next)
                {
                    ShellConfig.PersistBool("EnablePluginVersion", next);
                    if (pluginToggleItem != null) pluginToggleItem.Checked = next;
                    if (routerFeature != IntPtr.Zero && Native.IsWindow(routerFeature) && Native.IsWindowVisible(routerFeature))
                        ActivateWindow(routerFeature); // clicking the switch must not steal keyboard focus from the slicer
                    Log("增强提示条开关：EnablePluginVersion=" + (next ? "true" : "false") + "；已保存，下次干净启动生效，本次运行保持不变");
                    try { tray.ShowBalloonTip(3200, "Brick Bite 插件版本开关", next ? "已切换到：下次启动启用增强版。本次运行保持不变。" : "已切换到：下次启动仅运行官方原版。本次运行保持不变。", ToolTipIcon.Info); } catch { }
                };
                Log("已启用增强功能：" + FeatureRegistry.DescribeEnabled());
            }
            catch (Exception ex) { Log("初始化启动标识/插件提示失败：" + ex.Message); }
        }

        private bool ShouldHoldNativeWindowsForStartup()
        {
            return startupNotice != null && !startupNotice.IsDisposed && !startupNoticeShown;
        }

        // Called synchronously by the router immediately before it reveals official main.
        private void CloseStartupCoverBeforeReveal()
        {
            startupNoticeShown = true;
            StartupOverlay s = startupNotice;
            startupNotice = null;
            if (s != null)
            {
                try { s.Hide(); s.Dispose(); } catch { }
                Log("两个主界面已就绪：启动覆盖层已先关闭，随后才显示官方原版主窗口（不再在打开后叠留）");
            }
        }

        // Keeps the enhanced window title honest while letting Bambu update the project name.
        private void MaintainEnhancedIdentity()
        {
            IntPtr h = routerFeature;
            if (h == IntPtr.Zero || !Native.IsWindow(h)) return;
            string t = Native.Text(h);
            if (t.Length == 0 || t == "BambuStudio - 设置") return;
            if (t.IndexOf(PluginBadge, StringComparison.Ordinal) < 0)
            {
                string decorated = t + " " + EnhancedVersion + PluginBadge;
                Native.SetWindowTextW(h, decorated);
            }
        }

        private void AttachPromptOwner(IntPtr nativeTarget)
        {
            if (enhancedPrompt == null || !enhancedPrompt.IsHandleCreated || nativeTarget == IntPtr.Zero) return;
            try
            {
                long got = RouteNative.GetWindowLongPtr(enhancedPrompt.Handle, -8 /* GWLP_HWNDPARENT */).ToInt64();
                if (got != nativeTarget.ToInt64())
                {
                    RouteNative.SetWindowLongPtr(enhancedPrompt.Handle, -8, nativeTarget);
                    got = RouteNative.GetWindowLongPtr(enhancedPrompt.Handle, -8).ToInt64();
                }
                enhancedPrompt.OwnerAttached = got == nativeTarget.ToInt64();
                if (!enhancedPrompt.OwnerAttached && !promptOwnerFailureLogged)
                {
                    promptOwnerFailureLogged = true;
                    Log("增强提示条无法登记原生 owner（将以前台可见性门控作为回退，不置顶到其它程序之上）");
                }
            }
            catch { }
        }

        // Updates the interactive bar every UI tick, including when the enhanced process vanished.
        private static bool IsEnhancedForeground(IntPtr featureMain)
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == featureMain) return true;
            if (fg == IntPtr.Zero) return false;
            string cls = Native.Cls(fg), tx = Native.Text(fg);
            // Our own no-activate transparent tab hotspots / this prompt may hold foreground while
            // the enhanced window is the visible owner. Any unrelated application returns false.
            return cls.StartsWith("WindowsForms10") && (tx.StartsWith("BBSHELL|") || tx == "Brick Bite 插件提示与开关");
        }

        private void UpdateEnhancedPrompt(IntPtr featureMain)
        {
            PluginPromptBar bar = enhancedPrompt;
            if (bar == null || bar.IsDisposed) return;
            bool show = activeKind == 2 && featureMain != IntPtr.Zero && Native.IsWindow(featureMain)
                && Native.IsWindowVisible(featureMain) && !Native.IsIconic(featureMain)
                && IsEnhancedForeground(featureMain);
            if (!show) { if (bar.Visible) bar.Hide(); return; }
            Native.RECT r = Native.Box(featureMain);
            if (r.Width < 360 || r.Height < 160) { if (bar.Visible) bar.Hide(); return; }
            int w = Math.Min(650, Math.Max(540, r.Width - 260));
            if (bar.Width != w) bar.Size = new Size(w, 32);
            Point want = new Point(r.Left + (r.Width - w) / 2, r.Top + 3);
            if (bar.Bounds.X != want.X || bar.Bounds.Y != want.Y) bar.Location = want;
            if (!bar.Visible)
            {
                bar.Show();
                AttachPromptOwner(featureMain);
            }
            else if (!bar.OwnerAttached) AttachPromptOwner(featureMain);
            // Cross-process ownership registers correctly but may leave the bar just behind the
            // owner. Insert it directly above the enhanced window and below whatever precedes
            // that owner. Never use HWND_TOPMOST: unrelated applications remain above it.
            IntPtr above = RouteNative.GetWindow(featureMain, 3 /* GW_HWNDPREV */);
            RouteNative.SetWindowPos(bar.Handle, above, 0, 0, 0, 0,
                RouteNative.SWP_NOMOVE | RouteNative.SWP_NOSIZE | RouteNative.SWP_NOACTIVATE);
        }

        private void UpdateStartupNotice()
        {
            if (startupNotice == null) return;
            if (startupNotice.IsDisposed) { startupNotice = null; return; }
            if (startupNoticeShown) return;
            if (DateTime.UtcNow < startupNoticeUntil) return;
            Log("启动覆盖层达到 45 秒上限，自动关闭；不无限遮挡桌面");
            try { startupNotice.Hide(); startupNotice.Dispose(); } catch { }
            startupNotice = null;
        }

        private void ShutdownBranding()
        {
            try { if (startupNotice != null) startupNotice.Dispose(); } catch { }
            try { if (enhancedPrompt != null) enhancedPrompt.Dispose(); } catch { }
            startupNotice = null;
            enhancedPrompt = null;
        }

        private void StartStockOfficialOnly()
        {
            try
            {
                List<Process> existing = FindProcesses(OfficialExe);
                if (existing.Count > 0) Log("纯原版模式复用已运行的官方实例 pid=" + existing[0].Id);
                else
                {
                    Process p = StartApp(OfficialExe, "官方签名原版（纯原版模式，不启动功能版）");
                    if (p != null) Log("纯原版模式已启动官方 pid=" + p.Id + "；Brick Bite 增强版未启动");
                }
            }
            catch (Exception ex) { Log("纯原版模式启动官方失败：" + ex.Message); }
        }
    }
}
