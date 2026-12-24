# -*- coding: utf-8 -*-
"""Brick Bite Shell Setup / Uninstaller entry point.

Normal double-click: PySide6 wizard.
Silent install:  Setup.exe --silent --dir "D:\\Apps\\BrickBiteShell" [--desktop|--no-desktop] [--no-launch] [--log path]
Silent uninstall: Uninstall.exe --silent [--log path]
Testing isolation: --test-root <dir> redirects shortcuts/registry/plugin profiles, never real user data.
The installed Uninstall.exe is a copy of the same packaged EXE; its basename selects uninstall mode.
"""
from __future__ import annotations

import json
import os
import subprocess
import sys
import tempfile
import threading
import time
from pathlib import Path
from typing import Optional

# PyInstaller onefile child can import sibling core module.
_HERE = Path(__file__).resolve().parent
if str(_HERE) not in sys.path:
    sys.path.insert(0, str(_HERE))
import core


def _parse(argv: list[str]) -> tuple[dict, list[str]]:
    opts = {
        "silent": False, "uninstall": False, "desktop": True, "shortcuts": True, "launch": False,
        "dir": None, "payload": None, "embedded_dir": None, "test_root": None, "appdata_root": None,
        "log": None, "result_json": None, "ui_smoke": False, "force_launch": False,
    }
    unknown = []
    i = 0
    while i < len(argv):
        a = argv[i]
        key = a.lower()
        if key.startswith("/"):
            key = "--" + key[1:]
        if key in ("--silent", "--quiet", "-s", "--uninstall", "-u", "--no-desktop", "--desktop", "--no-shortcuts",
                   "--shortcuts", "--launch", "--no-launch", "--ui-smoke", "--version", "--help", "-h"):
            if key in ("--silent", "--quiet", "-s"): opts["silent"] = True
            elif key in ("--uninstall", "-u"): opts["uninstall"] = True
            elif key == "--no-desktop": opts["desktop"] = False
            elif key == "--desktop": opts["desktop"] = True
            elif key == "--no-shortcuts": opts["shortcuts"] = False
            elif key == "--shortcuts": opts["shortcuts"] = True
            elif key == "--launch": opts["force_launch"] = True
            elif key == "--no-launch": opts["force_launch"] = False; opts["launch"] = False
            elif key == "--ui-smoke": opts["ui_smoke"] = True
            elif key == "--version":
                print("Brick Bite Shell Setup " + core.INSTALLER_VERSION); raise SystemExit(0)
            elif key in ("--help", "-h"):
                print(__doc__); raise SystemExit(0)
        elif key.startswith("--"):
            name = key[2:].replace("-", "_")
            if name not in opts or name in ("silent", "uninstall", "desktop", "shortcuts", "ui_smoke"):
                unknown.append(a); i += 1; continue
            if i + 1 >= len(argv):
                raise core.InstallError(f"选项 {a} 缺少参数。")
            opts[name] = argv[i + 1]
            i += 1
        else:
            unknown.append(a)
        i += 1
    return opts, unknown


def _mode(opts: dict) -> str:
    if opts["uninstall"]:
        return "uninstall"
    exe = Path(sys.executable)
    if exe.name.lower() in ("uninstall.exe", "uninst.exe"):
        return "uninstall"
    if opts["silent"]:
        return "install"
    return "gui_install"


def _temp_log(prefix: str) -> Path:
    return Path(tempfile.gettempdir()) / (prefix + "_" + time.strftime("%Y%m%d_%H%M%S") + ".log")


def _write_result(path: Optional[str], data: dict) -> None:
    if path:
        p = Path(path)
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")


def _silent(opts: dict, mode: str) -> int:
    log_path = Path(opts["log"]) if opts["log"] else _temp_log("BrickBiteShell_Uninstall" if mode == "uninstall" else "BrickBiteShell_Setup")
    try:
        if opts["dir"]:
            target = Path(os.path.abspath(os.path.expandvars(os.path.expanduser(opts["dir"]))))
        else:
            target = core.default_install_dir()
        if mode == "uninstall":
            if Path(sys.executable).name.lower() == "uninstall.exe":
                target = Path(sys.executable).resolve().parent
            env = core.make_environment(target, Path(opts["test_root"]) if opts["test_root"] else None, Path(opts["appdata_root"]) if opts["appdata_root"] else None)
            cb = core.Callbacks(log=None, progress=None)
            result = core.uninstall_shell(env, cb, log_path)
            result["mode"] = "uninstall-silent"; result["ok"] = True; result["log"] = str(log_path)
            _write_result(opts["result_json"], result)
            return 0
        target = core.validate_install_dir(str(target))
        env = core.make_environment(target, Path(opts["test_root"]) if opts["test_root"] else None, Path(opts["appdata_root"]) if opts["appdata_root"] else None)
        payload = Path(opts["payload"]) if opts["payload"] else Path(sys.executable).resolve().parent / core.PAYLOAD_FILE
        embedded = core.resource_dir(opts["embedded_dir"])
        cb = core.Callbacks(log=None, progress=None)
        result = core.install_shell(payload, embedded, env, desktop_shortcut=bool(opts["desktop"]), create_links=bool(opts["shortcuts"]), callbacks=cb, log_path=log_path)
        result["mode"] = "install-silent"; result["ok"] = True; result["log"] = str(log_path)
        _write_result(opts["result_json"], result)
        if opts["force_launch"]:
            exe = target / "BrickBite.Shell.exe"
            subprocess.Popen([str(exe)], cwd=str(target), creationflags=0x00000008 | 0x00000200)
        return 0
    except core.InstallCancelled as e:
        _write_result(opts["result_json"], {"ok": False, "cancelled": True, "error": str(e), "log": str(log_path)})
        return 4
    except Exception as e:
        try:
            with open(log_path, "a", encoding="utf-8") as f:
                f.write(f"FATAL: {e}\n")
        except Exception:
            pass
        _write_result(opts["result_json"], {"ok": False, "error": str(e), "log": str(log_path)})
        return 3


# ----------------------------- PySide6 GUI -----------------------------

def _run_gui(opts: dict, mode: str) -> int:
    from PySide6.QtCore import Qt, QThread, QTimer, Signal, QSize
    from PySide6.QtGui import QFont, QIcon, QPixmap
    from PySide6.QtWidgets import (
        QApplication, QMainWindow, QWidget, QVBoxLayout, QHBoxLayout, QLabel, QLineEdit,
        QPushButton, QCheckBox, QFileDialog, QMessageBox, QStackedWidget, QProgressBar,
        QPlainTextEdit, QFrame, QSpacerItem, QSizePolicy,
    )

    app = QApplication(sys.argv)
    app.setApplicationName(core.PRODUCT_NAME + " Setup")
    app.setStyle("Fusion")
    app.setStyleSheet("""
        QMainWindow,QWidget#root{background:#f4f7f6;color:#18232d;font-family:'Microsoft YaHei UI';font-size:10.5pt;}
        QLabel#heroTitle{font-size:24pt;font-weight:700;color:#0b5c3b;}
        QLabel#heroSub{font-size:11pt;color:#52616b;}
        QFrame#card{background:white;border:1px solid #d8e4dd;border-radius:12px;}
        QLabel#section{font-size:12pt;font-weight:700;color:#143b2b;}
        QLabel#muted{color:#5c6b73;}
        QLabel#banner{background:#0b6e46;color:white;padding:9px 12px;border-radius:7px;font-weight:700;}
        QLabel#warning{background:#fff4db;color:#725400;border:1px solid #f0d58a;border-radius:7px;padding:8px;}
        QLineEdit{background:white;border:1px solid #9fb7ab;border-radius:6px;padding:7px;selection-background-color:#0b6e46;}
        QPushButton{background:#e8efeb;border:1px solid #aac4b5;border-radius:6px;padding:8px 18px;color:#143b2b;font-weight:600;}
        QPushButton:hover{background:#d7e7dd;}
        QPushButton#primary{background:#0b6e46;color:white;border-color:#0b6e46;}
        QPushButton#primary:hover{background:#095b3a;}
        QPushButton:disabled{background:#dce4df;color:#8b9890;border-color:#c7d3cb;}
        QProgressBar{border:1px solid #aac4b5;border-radius:6px;background:white;text-align:center;height:22px;}
        QProgressBar::chunk{background:#0b8b57;border-radius:5px;}
        QPlainTextEdit{background:#10231a;color:#bdecd1;border:1px solid #284939;border-radius:7px;font-family:Consolas;font-size:9pt;}
        QCheckBox{spacing:8px;}
    """)
    ico = core.resource_dir(opts["embedded_dir"]) / "app.ico"
    if ico.is_file():
        app.setWindowIcon(QIcon(str(ico)))

    class Worker(QThread):
        log = Signal(str)
        progress = Signal(int, int, str)
        finished_result = Signal(bool, object)

        def __init__(self, fn, args, kwargs, cancel_event):
            super().__init__()
            self.fn, self.args, self.kwargs, self.cancel_event = fn, args, kwargs, cancel_event

        def run(self):
            cb = core.Callbacks(log=lambda s: self.log.emit(s), progress=lambda d, t, l: self.progress.emit(d, t, l), cancel=self.cancel_event)
            self.kwargs["callbacks"] = cb
            try:
                res = self.fn(*self.args, **self.kwargs)
                self.finished_result.emit(True, res)
            except Exception as e:
                self.finished_result.emit(False, str(e))

    def header(title: str, subtitle: str) -> QWidget:
        w = QWidget(); lay = QVBoxLayout(w); lay.setContentsMargins(0, 0, 0, 6)
        t = QLabel(title); t.setObjectName("heroTitle"); s = QLabel(subtitle); s.setObjectName("heroSub"); s.setWordWrap(True)
        lay.addWidget(t); lay.addWidget(s); return w

    class Installer(QMainWindow):
        def __init__(self):
            super().__init__()
            self.setWindowTitle(core.PRODUCT_NAME + " 安装向导")
            self.resize(850, 650); self.setMinimumSize(760, 590)
            self.worker = None; self.cancel_event = threading.Event(); self.result = None; self.last_page = 0
            self.log_path = Path(opts["log"]) if opts["log"] else _temp_log("BrickBiteShell_Setup_UI")
            root = QWidget(); root.setObjectName("root"); self.setCentralWidget(root)
            outer = QVBoxLayout(root); outer.setContentsMargins(26, 22, 26, 20); outer.setSpacing(12)
            self.stack = QStackedWidget(); outer.addWidget(self.stack, 1)
            # Page 0 welcome
            p0 = QWidget(); l0 = QVBoxLayout(p0); l0.setSpacing(14)
            l0.addWidget(header("Brick Bite Shell", "独立安装向导 · 官方签名原版继续负责登录、设备、联网和发送"))
            card = QFrame(); card.setObjectName("card"); c = QVBoxLayout(card); c.setContentsMargins(22, 18, 22, 18); c.setSpacing(11)
            for txt in (
                "• 官方 Bambu Studio 02.09.02.65（Authenticode 签名原样保留）负责全部通用功能与最终发送。",
                "• Brick Bite v1.3.2 砖砌增强版仅用于“准备 / 预览”的插件设置与切片；仅增加新功能。",
                "• 启动后可随时在托盘切换是否启用插件版本；关闭则为纯原版模式。",
                "• 安装到独立目录，不修改系统时间、证书、TLS 或已签名二进制。",
            ):
                q = QLabel(txt); q.setWordWrap(True); c.addWidget(q)
            l0.addWidget(card)
            l0.addWidget(header("安装内容", "回滚的 Brick Bite 功能版 · 官方 02.09.02.65 · 套壳 · 官方签名网络插件 · 文档与卸载入口"))
            l0.addStretch(1)
            row = QHBoxLayout(); row.addStretch(); btn = QPushButton("开始安装  →"); btn.setObjectName("primary"); btn.clicked.connect(lambda: self.show_page(1)); row.addWidget(btn); l0.addLayout(row)
            self.stack.addWidget(p0)
            # Page 1 options
            p1 = QWidget(); l1 = QVBoxLayout(p1); l1.setSpacing(12)
            l1.addWidget(header("选择安装位置", "推荐使用当前用户的 LOCALAPPDATA，独立于你正在试用的目录"))
            init = opts["dir"] or str(core.default_install_dir())
            self.path_edit = QLineEdit(str(init)); self.path_edit.setMinimumHeight(36)
            row = QHBoxLayout(); row.addWidget(QLabel("安装目录：")); row.addWidget(self.path_edit, 1)
            browse = QPushButton("浏览…"); browse.clicked.connect(self.browse); row.addWidget(browse); l1.addLayout(row)
            warn = QLabel("路径请使用纯 ASCII 字符（空格可用），不要直接指向磁盘根目录或已有目录；程序约需 1.7 GB 空间。升级安装只允许 Brick Bite Shell 自己创建的目录。"); warn.setObjectName("warning"); warn.setWordWrap(True); l1.addWidget(warn)
            self.desktop_cb = QCheckBox("在桌面创建 Brick Bite Shell 快捷方式（可选）"); self.desktop_cb.setChecked(bool(opts["desktop"])); l1.addWidget(self.desktop_cb)
            l1.addWidget(QLabel("同时会创建开始菜单快捷方式、卸载入口，并在当前用户的“应用和功能”中登记。官方签名网络插件将部署到 Bambu 用户配置目录。"))
            l1.addStretch(1)
            row = QHBoxLayout(); back = QPushButton("← 返回"); back.clicked.connect(lambda: self.show_page(0)); row.addWidget(back); row.addStretch(); go = QPushButton("安装"); go.setObjectName("primary"); go.clicked.connect(self.start_install); row.addWidget(go); l1.addLayout(row)
            self.stack.addWidget(p1)
            # Page 2 progress
            p2 = QWidget(); l2 = QVBoxLayout(p2); l2.addWidget(header("正在安装", "正在校验并流式解压组件；后台自动处理，无需其他操作"))
            self.plabel = QLabel("准备安装…"); self.plabel.setWordWrap(True); l2.addWidget(self.plabel)
            self.pbar = QProgressBar(); self.pbar.setRange(0, 1000); l2.addWidget(self.pbar)
            self.plog = QPlainTextEdit(); self.plog.setReadOnly(True); self.plog.setMaximumBlockCount(500); l2.addWidget(self.plog, 1)
            row = QHBoxLayout(); row.addStretch(); self.cancel_btn = QPushButton("取消安装"); self.cancel_btn.clicked.connect(self.cancel); row.addWidget(self.cancel_btn); l2.addLayout(row)
            self.stack.addWidget(p2)
            # Page 3 finish
            p3 = QWidget(); l3 = QVBoxLayout(p3); l3.addWidget(header("安装完成", "Brick Bite Shell 已安装到独立目录，未覆盖试用版或其它 Bambu Studio 安装"))
            card = QFrame(); card.setObjectName("card"); cf = QVBoxLayout(card); cf.setContentsMargins(20, 18, 20, 18)
            self.done_label = QLabel(""); self.done_label.setWordWrap(True); self.done_label.setTextInteractionFlags(Qt.TextSelectableByMouse); cf.addWidget(self.done_label); l3.addWidget(card)
            self.run_cb = QCheckBox("完成后启动 Brick Bite Shell"); self.run_cb.setChecked(not opts["force_launch"] is False and opts["force_launch"] if opts["force_launch"] else True); l3.addWidget(self.run_cb)
            l3.addStretch(1)
            row = QHBoxLayout(); row.addStretch(); fin = QPushButton("完成"); fin.setObjectName("primary"); fin.clicked.connect(self.finish); row.addWidget(fin); l3.addLayout(row)
            self.stack.addWidget(p3)
            self.stack.setCurrentIndex(0)

        def show_page(self, i):
            self.last_page = i; self.stack.setCurrentIndex(i)

        def browse(self):
            d = QFileDialog.getExistingDirectory(self, "选择安装位置（建议选择上级目录后手动补一个新文件夹名）", str(Path(self.path_edit.text()).parent))
            if d:
                chosen = Path(d)
                if chosen.name.lower() != "shellformal" and not (chosen / "BrickBite.Shell.exe").exists():
                    chosen = chosen / "ShellFormal"
                self.path_edit.setText(str(chosen))

        def start_install(self):
            try:
                target = core.validate_install_dir(self.path_edit.text())
                if opts["test_root"] is None:
                    run = core.running_related_processes()
                    if run:
                        raise core.InstallError("检测到 Brick Bite / Bambu Studio 正在运行（" + ", ".join(run) + "）。请先从托盘退出套壳和所有 Bambu Studio 窗口后再安装。")
            except Exception as e:
                QMessageBox.warning(self, "安装位置/环境检查", str(e)); return
            self.cancel_event.clear(); self.plog.clear(); self.pbar.setValue(0); self.plabel.setText("准备安装…"); self.show_page(2); self.cancel_btn.setEnabled(True); self.cancel_btn.setText("取消安装")
            env = core.make_environment(target, Path(opts["test_root"]) if opts["test_root"] else None, Path(opts["appdata_root"]) if opts["appdata_root"] else None)
            payload = Path(opts["payload"]) if opts["payload"] else Path(sys.executable).resolve().parent / core.PAYLOAD_FILE
            self.worker = Worker(core.install_shell, (payload, core.resource_dir(opts["embedded_dir"]), env), {"desktop_shortcut": self.desktop_cb.isChecked(), "create_links": bool(opts["shortcuts"]), "log_path": self.log_path}, self.cancel_event)
            self.worker.log.connect(lambda s: self.plog.appendPlainText(s))
            self.worker.progress.connect(self.on_progress)
            self.worker.finished_result.connect(self.on_done)
            self.worker.start()

        def on_progress(self, done, total, label):
            self.pbar.setValue(max(0, min(1000, int(done * 1000 / max(1, total)))))
            self.plabel.setText(label[:180])

        def cancel(self):
            self.cancel_event.set(); self.cancel_btn.setEnabled(False); self.plabel.setText("正在取消并回滚暂存文件…")

        def on_done(self, ok, data):
            self.cancel_btn.setEnabled(False)
            if ok:
                self.result = data; self.pbar.setValue(1000); self.plabel.setText("安装完成")
                self.done_label.setText(f"安装目录：<br><b>{str(data['install_dir'])}</b><br><br>Shell 程序 SHA-256：<br><code>{data['app_sha256']}</code><br><br>组件文件：{data['component_files']} 个，{data['component_bytes']/1048576:.1f} MiB，全部通过 SHA-256 校验。<br>开始菜单和卸载入口已创建；桌面快捷方式：{'已创建' if data.get('desktop_shortcut') else '未创建'}。<br><br>日志：{self.log_path}")
                self.show_page(3)
            else:
                QMessageBox.critical(self, "安装未完成", str(data))
                self.show_page(1)

        def closeEvent(self, ev):
            if self.worker is not None and self.worker.isRunning():
                self.cancel_event.set(); self.worker.wait(8000)
            ev.accept()

        def finish(self):
            want = self.run_cb.isChecked()
            target = Path(self.result["install_dir"]) if self.result else None
            self.close()
            if want and target:
                exe = target / "BrickBite.Shell.exe"
                if exe.is_file():
                    subprocess.Popen([str(exe)], cwd=str(target), creationflags=0x00000008 | 0x00000200)

    class Uninstaller(QMainWindow):
        def __init__(self):
            super().__init__(); self.setWindowTitle("Brick Bite Shell 卸载"); self.resize(720, 450)
            root = QWidget(); root.setObjectName("root"); self.setCentralWidget(root); lay = QVBoxLayout(root); lay.setContentsMargins(26, 22, 26, 20)
            lay.addWidget(header("卸载 Brick Bite Shell", "将移除此独立安装目录、快捷方式和卸载登记；不会删除官方签名网络插件缓存或你的工程文件"))
            self.label = QLabel("正在准备卸载…"); lay.addWidget(self.label); self.plog = QPlainTextEdit(); self.plog.setReadOnly(True); lay.addWidget(self.plog, 1)
            self.log_path = Path(opts["log"]) if opts["log"] else _temp_log("BrickBiteShell_Uninstall_UI")
            target = Path(opts["dir"]) if opts["dir"] else (Path(sys.executable).resolve().parent if Path(sys.executable).name.lower() == "uninstall.exe" else core.default_install_dir())
            self.target = target
            env = core.make_environment(target, Path(opts["test_root"]) if opts["test_root"] else None, Path(opts["appdata_root"]) if opts["appdata_root"] else None)
            self.worker = Worker(core.uninstall_shell, (env,), {"log_path": self.log_path}, threading.Event()); self.worker.log.connect(self.plog.appendPlainText)
            self.worker.finished_result.connect(self.done); self.worker.start()

        def done(self, ok, data):
            if ok:
                self.label.setText("卸载完成。"); QMessageBox.information(self, "Brick Bite Shell", "已卸载 Brick Bite Shell。\n\n安装目录和快捷方式已清理；安装器复制在目录中的 Uninstall.exe 会在约 2 秒后自动删除自身。\n官方签名网络插件缓存与工程文件已保留。")
                self.close()
            else:
                self.label.setText("卸载未完成。"); QMessageBox.critical(self, "卸载失败", str(data))

    if mode == "uninstall":
        if not opts["silent"]:
            msg = QMessageBox(); msg.setWindowTitle("卸载 Brick Bite Shell"); msg.setText("确定要卸载 Brick Bite Shell 吗？"); msg.setInformativeText("会移除安装目录、开始菜单/桌面快捷方式和卸载登记。Bambu 用户目录中的网络插件缓存与工程文件不会删除。"); msg.setStandardButtons(QMessageBox.Yes | QMessageBox.No); msg.setDefaultButton(QMessageBox.No)
            if msg.exec() != QMessageBox.Yes:
                return 0
        w = Uninstaller(); w.show(); app.aboutToQuit.connect(lambda: None); return app.exec()
    w = Installer(); w.show()
    if opts["ui_smoke"]:
        QTimer.singleShot(800, app.quit)
    return app.exec()


def main() -> int:
    try:
        opts, unknown = _parse(sys.argv[1:])
    except core.InstallError as e:
        try:
            import ctypes
            ctypes.windll.user32.MessageBoxW(0, str(e), core.PRODUCT_NAME + " Setup", 0x10)
        except Exception:
            pass
        return 2
    mode = _mode(opts)
    if unknown and opts["silent"]:
        return _silent({"result_json": opts.get("result_json"), "log": opts.get("log"), "__unknown__": True, "dir": None}, "install") if False else 2
    if opts["silent"]:
        return _silent(opts, "uninstall" if mode == "uninstall" else "install")
    try:
        return _run_gui(opts, mode)
    except Exception as e:
        try:
            with open(_temp_log("BrickBiteShell_GuiError"), "w", encoding="utf-8") as f:
                import traceback; traceback.print_exc(file=f)
        except Exception:
            pass
        try:
            from PySide6.QtWidgets import QApplication, QMessageBox
            app = QApplication.instance() or QApplication(sys.argv)
            QMessageBox.critical(None, core.PRODUCT_NAME + " Setup", "安装器界面无法启动：\n" + str(e))
        except Exception:
            pass
        return 3


if __name__ == "__main__":
    raise SystemExit(main())
