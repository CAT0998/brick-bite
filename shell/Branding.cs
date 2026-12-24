// BrickBite Shell — identity of the enhanced workspace. The signed original is never renamed.
// Only the rolled-back v1.3.2 feature window gets a persistent version suffix and a non-activating
// startup notice so the user can never mistake the plugin-enhanced view for the stock original.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace BrickBite.Shell
{
    internal sealed partial class AutoHandoffContext
    {
        private static readonly string PluginBadge = "【已启用 " + FeatureRegistry.EnabledNames() + " 插件】";
        private StartupOverlay startupNotice;
        private Form enhancedBadge;
        private DateTime startupNoticeUntil = DateTime.MinValue;
        private bool startupNoticeShown = false;

        private static string ReadFeatureVersion()
        {
            try
            {
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(FeatureExe);
                return string.Format("{0:D2}.{1:D2}.{2:D2}.{3:D2}", v.FileMajorPart, v.FileMinorPart, v.FileBuildPart, v.FilePrivatePart);
            }
            catch { return "02.09.02.62"; }
        }

        private static readonly string EnhancedVersion = ReadFeatureVersion();

        private sealed class ClickThroughNotice : Form
        {
            public ClickThroughNotice(string message, int width, int height, float fontSize, Color background)
            {
                Text = "BrickBite 启动说明（已启用插件）";
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                TopMost = true;
                StartPosition = FormStartPosition.Manual;
                BackColor = background;
                Size = new Size(width, height);
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(wa.Left + Math.Max(0, (wa.Width - Width) / 2), wa.Top + 30);
                Label label = new Label();
                label.Dock = DockStyle.Fill;
                label.BackColor = Color.Transparent;
                label.ForeColor = Color.White;
                label.TextAlign = ContentAlignment.MiddleCenter;
                label.Font = new Font("Microsoft YaHei UI", fontSize, FontStyle.Bold);
                label.Text = message;
                Controls.Add(label);
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x20 /* WS_EX_TRANSPARENT: mouse passes through */ | (int)RouteNative.WS_EX_TOOLWINDOW;
                    return cp;
                }
            }
        }

        // Wrapper-owned launch layer. It is shown above the official launch while both processes
        // initialize, clearly identifies our enhanced workspace, then clears to the official home.
        private sealed class StartupOverlay : Form
        {
            private readonly Label statusLabel;
            private readonly System.Windows.Forms.Timer lifetime;
            public StartupOverlay(string pluginNames, string enhancedVersion)
            {
                Text = "Brick Bite 增强工作区 · 已启用插件";
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                TopMost = true;
                StartPosition = FormStartPosition.Manual;
                BackColor = Color.FromArgb(18, 38, 32);
                Size = new Size(640, 308);
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(wa.Left + Math.Max(0, (wa.Width - Width) / 2), wa.Top + Math.Max(0, (wa.Height - Height) / 2));
                Panel accent = new Panel();
                accent.BackColor = Color.FromArgb(42, 191, 131);
                accent.SetBounds(0, 0, 8, Height);
                Controls.Add(accent);
                Label title = new Label();
                title.AutoSize = false; title.TextAlign = ContentAlignment.MiddleLeft;
                title.Font = new Font("Microsoft YaHei UI", 25f, FontStyle.Bold);
                title.ForeColor = Color.White; title.BackColor = BackColor;
                title.Text = "Brick Bite";
                title.SetBounds(38, 24, 570, 60);
                Controls.Add(title);
                Label subtitle = new Label();
                subtitle.AutoSize = false; subtitle.TextAlign = ContentAlignment.MiddleLeft;
                subtitle.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
                subtitle.ForeColor = Color.FromArgb(125, 242, 187); subtitle.BackColor = BackColor;
                subtitle.Text = "增强工作区 · 已启用 " + pluginNames + " 插件";
                subtitle.SetBounds(40, 88, 570, 34);
                Controls.Add(subtitle);
                Label versions = new Label();
                versions.AutoSize = false; versions.TextAlign = ContentAlignment.MiddleLeft;
                versions.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Regular);
                versions.ForeColor = Color.White; versions.BackColor = BackColor;
                versions.Text = "增强版本    Bambu Studio " + enhancedVersion + "  +  " + pluginNames + "\r\n官方主程序    Bambu Studio 02.09.02.65（原版保持不变）";
                versions.SetBounds(40, 132, 570, 62);
                Controls.Add(versions);
                statusLabel = new Label();
                statusLabel.AutoSize = false; statusLabel.TextAlign = ContentAlignment.MiddleLeft;
                statusLabel.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
                statusLabel.ForeColor = Color.FromArgb(215, 235, 225); statusLabel.BackColor = BackColor;
                statusLabel.Text = "正在启动官方原版与增强工作区…";
                statusLabel.SetBounds(40, 214, 570, 34);
                Controls.Add(statusLabel);
                Label footer = new Label();
                footer.AutoSize = false; footer.TextAlign = ContentAlignment.MiddleLeft;
                footer.Font = new Font("Microsoft YaHei UI", 8.7f, FontStyle.Regular);
                footer.ForeColor = Color.FromArgb(155, 185, 172); footer.BackColor = BackColor;
                footer.Text = "原版负责常规功能、设备与最终发送  ·  增强版只提供砖砌准备 / 预览";
                footer.SetBounds(40, 264, 570, 26);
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
                    cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x20 /* click-through */ | (int)RouteNative.WS_EX_TOOLWINDOW;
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
                string text = "Brick Bite 增强启动层叠在官方原版启动界面之上 · 已启用插件 · 增强版 Bambu Studio " + EnhancedVersion + " · 官方主程序 02.09.02.65";
                startupNotice = new StartupOverlay(FeatureRegistry.EnabledNames(), EnhancedVersion);
                startupNotice.Show();
                startupNoticeShown = false;
                startupNoticeUntil = DateTime.UtcNow.AddSeconds(45);
                enhancedBadge = new ClickThroughNotice("Bambu Studio " + EnhancedVersion + PluginBadge, 430, 26, 9.4f, Color.FromArgb(11, 110, 70));
                Log("启动说明：" + text);
                Log("已启用增强功能：" + FeatureRegistry.DescribeEnabled());
            }
            catch (Exception ex) { Log("显示启动说明失败：" + ex.Message); }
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
            if (enhancedBadge != null)
            {
                bool show = activeKind == 2 && Native.IsWindowVisible(h) && Native.GetForegroundWindow() == h;
                if (show)
                {
                    Native.RECT r = Native.Box(h);
                    Point want = new Point(r.Left + (r.Width - enhancedBadge.Width) / 2, Math.Max(0, r.Top + 3));
                    if (enhancedBadge.Location != want) enhancedBadge.Location = want;
                    if (!enhancedBadge.Visible) enhancedBadge.Show();
                }
                else if (enhancedBadge.Visible) enhancedBadge.Hide();
            }
        }

        private void UpdateStartupNotice()
        {
            if (startupNotice == null) return;
            if (startupNotice.IsDisposed) { startupNotice = null; return; }
            if (!startupNoticeShown)
            {
                if (routerEverSwitched)
                {
                    startupNoticeShown = true;
                    startupNoticeUntil = DateTime.UtcNow.AddMilliseconds(2600);
                    startupNotice.SetStatus("启动完成 · 已进入官方原版首页");
                    Log("两个主界面就绪；启动叠层显示完成提示 2.6 秒后关闭。增强工作区版本徽标常驻，原版窗口不加标识");
                    return;
                }
                if (DateTime.UtcNow < startupNoticeUntil) return;
                Log("启动叠层达到 45 秒上限，自动关闭；应用继续在后台初始化，不阻塞主流程");
                try { startupNotice.Hide(); startupNotice.Dispose(); } catch { }
                startupNotice = null;
                return;
            }
            if (DateTime.UtcNow < startupNoticeUntil) return;
            try { startupNotice.Hide(); startupNotice.Dispose(); } catch { }
            startupNotice = null;
        }

        private void ShutdownBranding()
        {
            try { if (startupNotice != null) startupNotice.Dispose(); } catch { }
            try { if (enhancedBadge != null) enhancedBadge.Dispose(); } catch { }
            startupNotice = null;
            enhancedBadge = null;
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
