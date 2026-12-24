# -*- coding: utf-8 -*-
"""Brick Bite Shell setup core (stdlib only).

Shared by the PySide6 wizard, the silent command line, and the copied Uninstall.exe.
No network access and no modification of Bambu binaries, signatures, TLS or system clock.
"""
from __future__ import annotations

import base64
import ctypes
import datetime as _dt
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
import threading
import time
import uuid
import zipfile
from dataclasses import dataclass, field
from pathlib import Path
from typing import Callable, Iterable, Optional

INSTALLER_VERSION = "1.6.2"
PRODUCT_NAME = "Brick Bite Shell"
APP_TITLE = "Brick Bite 砖砌套壳"
PUBLISHER = "Brick Bite"
REG_KEY_NAME = "BrickBiteShellFormal"
MARKER_NAME = ".brickbite-shell-install.json"
DEFAULT_FOLDER_NAME = "BrickBite\\ShellFormal"
PAYLOAD_FILE = "payload.zip"
COMPONENTS = ("feature-install", "official-2.9.2.65", "network-plugins")
PLUGIN_FILES = (
    "agora_rtc_sdk.dll", "BambuSource.dll", "bambu_networking.dll", "libagora-ffmpeg.dll",
    "libagora-soundtouch.dll", "libaosl.dll", "live555.dll",
)
CHUNK = 1024 * 1024
CREATE_NO_WINDOW = getattr(subprocess, "CREATE_NO_WINDOW", 0)


class InstallError(RuntimeError):
    pass


class InstallCancelled(InstallError):
    pass


def utc_now() -> str:
    return _dt.datetime.now(_dt.timezone.utc).isoformat(timespec="seconds")


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        while True:
            b = f.read(CHUNK)
            if not b:
                break
            h.update(b)
    return h.hexdigest()


class Logger:
    def __init__(self, path: Optional[Path] = None, echo: Optional[Callable[[str], None]] = None):
        self.path = Path(path) if path else None
        self.echo = echo
        self.lines: list[str] = []
        self._fh = None
        if self.path:
            self.path.parent.mkdir(parents=True, exist_ok=True)
            self._fh = open(self.path, "a", encoding="utf-8", newline="\n")

    def __call__(self, msg: str):
        line = f"{time.strftime('%Y-%m-%d %H:%M:%S')} {msg}"
        self.lines.append(line)
        try:
            if self.echo:
                self.echo(line)
        except Exception:
            pass
        if self._fh:
            self._fh.write(line + "\n")
            self._fh.flush()

    def close(self):
        if self._fh:
            try:
                self._fh.close()
            except Exception:
                pass
            self._fh = None


@dataclass
class Callbacks:
    log: Optional[Callable[[str], None]] = None
    progress: Optional[Callable[[int, int, str], None]] = None
    cancel: threading.Event = field(default_factory=threading.Event)


@dataclass
class Environment:
    install_dir: Path
    start_menu_root: Path
    desktop_dir: Path
    plugin_profile_roots: list[Path]
    registry_json: Optional[Path] = None
    test_root: Optional[Path] = None


def _known_folder(guid: str, fallback: Path) -> Path:
    if os.name != "nt":
        return fallback
    try:
        from ctypes import wintypes

        class GUID(ctypes.Structure):
            _fields_ = [("Data1", wintypes.DWORD), ("Data2", wintypes.WORD), ("Data3", wintypes.WORD), ("Data4", ctypes.c_ubyte * 8)]

        g = GUID.from_buffer_copy(uuid.UUID(guid).bytes_le)
        shell32 = ctypes.windll.shell32
        ole32 = ctypes.windll.ole32
        p = ctypes.c_wchar_p()
        shell32.SHGetKnownFolderPath.argtypes = [ctypes.POINTER(GUID), wintypes.DWORD, wintypes.HANDLE, ctypes.POINTER(ctypes.c_wchar_p)]
        shell32.SHGetKnownFolderPath.restype = ctypes.c_long
        hr = shell32.SHGetKnownFolderPath(ctypes.byref(g), 0, None, ctypes.byref(p))
        try:
            if hr == 0 and p.value:
                return Path(p.value)
        finally:
            if p:
                ole32.CoTaskMemFree(p)
    except Exception:
        pass
    return fallback


def default_install_dir() -> Path:
    base = os.environ.get("LOCALAPPDATA") or str(Path.home() / "AppData" / "Local")
    return Path(base) / "BrickBite" / "ShellFormal"


def make_environment(install_dir: Path, test_root: Optional[Path] = None, appdata_root: Optional[Path] = None) -> Environment:
    install_dir = Path(install_dir)
    if test_root:
        tr = Path(test_root)
        appdata = Path(appdata_root) if appdata_root else tr / "AppData" / "Roaming"
        return Environment(
            install_dir=install_dir,
            start_menu_root=tr / "StartMenu" / "Programs",
            desktop_dir=tr / "Desktop",
            plugin_profile_roots=[appdata / "BambuStudio" / "plugins", appdata / "BambuStudioInternal" / "plugins"],
            registry_json=tr / "registry" / "uninstall.json",
            test_root=tr,
        )
    userprofile = Path(os.environ.get("USERPROFILE") or str(Path.home()))
    appdata = Path(os.environ.get("APPDATA") or str(userprofile / "AppData" / "Roaming"))
    programs = _known_folder("{A77F5D77-2E2B-44C3-A6A2-ABA601054A51}", Path(os.environ.get("ProgramData", str(userprofile))) / "Microsoft" / "Windows" / "Start Menu" / "Programs")
    desktop = _known_folder("{B4BFCC3A-DB2C-424C-B029-7FE99A87C641}", userprofile / "Desktop")
    roots_base = Path(appdata_root) if appdata_root else appdata
    return Environment(
        install_dir=install_dir,
        start_menu_root=programs,
        desktop_dir=desktop,
        plugin_profile_roots=[roots_base / "BambuStudio" / "plugins", roots_base / "BambuStudioInternal" / "plugins"],
        registry_json=None,
        test_root=None,
    )


def validate_install_dir(raw: str, marker_name: str = MARKER_NAME) -> Path:
    if not raw or not str(raw).strip():
        raise InstallError("安装路径不能为空。")
    raw = os.path.expandvars(os.path.expanduser(str(raw).strip().strip('"')))
    p = Path(os.path.abspath(raw))
    try:
        str(p).encode("ascii")
    except UnicodeEncodeError:
        raise InstallError("为保证 Bambu Studio 工具链正常启动，安装路径请使用纯 ASCII 字符（空格可用）。")
    if not p.is_absolute() or p.anchor.strip() == "":
        raise InstallError("安装路径必须是绝对路径。")
    if len(p.parts) < 3:
        raise InstallError("不能直接安装到磁盘根目录或顶层目录，请使用独立子目录。")
    for ch in '<>"|?*%&^':
        if ch in str(p):
            raise InstallError(f"安装路径不能包含字符 {ch} 。")
    if len(str(p)) > 180:
        raise InstallError("安装路径过长，请选择较短的目录（建议不超过 180 字符）。")
    if p.exists():
        if not p.is_dir():
            raise InstallError("所选路径已经存在且不是目录。")
        try:
            nonempty = next(p.iterdir(), None) is not None
        except OSError as e:
            raise InstallError(f"无法检查安装路径：{e}")
        if nonempty and not (p / marker_name).is_file():
            raise InstallError("所选目录非空且不是 Brick Bite Shell 安装目录。请选择新的独立目录，避免覆盖已有文件。")
    return p


def _tasklist_names() -> list[str]:
    try:
        cp = subprocess.run(["tasklist", "/NH", "/FO", "CSV"], capture_output=True, timeout=15, creationflags=CREATE_NO_WINDOW)
        txt = cp.stdout.decode("mbcs", "replace")
        names = []
        for line in txt.splitlines():
            if line.startswith('"'):
                names.append(line.split('"')[1].lower())
        return names
    except Exception:
        return []


def running_related_processes() -> list[str]:
    names = _tasklist_names()
    wanted = ("brickbite.shell.exe", "bambu-studio.exe", "brickbite.trial.exe")
    return sorted(set(n for n in names if n in wanted))


def _ps_quote(s: str) -> str:
    return "'" + s.replace("'", "''") + "'"


def create_shortcut(lnk: Path, target: Path, arguments: str = "", workdir: Optional[Path] = None, icon: Optional[Path] = None, description: str = "") -> None:
    lnk.parent.mkdir(parents=True, exist_ok=True)
    script = [
        "$ErrorActionPreference='Stop'",
        "$ws=New-Object -ComObject WScript.Shell",
        f"$s=$ws.CreateShortcut({_ps_quote(str(lnk))})",
        f"$s.TargetPath={_ps_quote(str(target))}",
        f"$s.Arguments={_ps_quote(arguments)}",
        f"$s.WorkingDirectory={_ps_quote(str(workdir or target.parent))}",
        f"$s.Description={_ps_quote(description)}",
    ]
    if icon:
        script.append(f"$s.IconLocation={_ps_quote(str(icon) + ',0')}")
    script.append("$s.Save()")
    ps = str(Path(os.environ.get("SystemRoot", r"C:\Windows")) / "System32" / "WindowsPowerShell" / "v1.0" / "powershell.exe")
    enc = base64.b64encode(("\n".join(script)).encode("utf-16le")).decode("ascii")
    cp = subprocess.run([ps, "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand", enc], capture_output=True, timeout=30, creationflags=CREATE_NO_WINDOW)
    if cp.returncode != 0 or not lnk.is_file():
        raise InstallError("创建快捷方式失败：" + cp.stderr.decode("mbcs", "replace")[:300])


def shortcut_locations(env: Environment) -> dict[str, Path]:
    folder = env.start_menu_root / "Brick Bite Shell"
    return {
        "start_app": folder / "Brick Bite Shell.lnk",
        "start_uninstall": folder / "卸载 Brick Bite Shell.lnk",
        "desktop_app": env.desktop_dir / "Brick Bite Shell.lnk",
    }


def create_shortcuts(env: Environment, install_dir: Path, desktop: bool, target_exe_name: str = "BrickBite.Shell.exe") -> dict[str, str]:
    loc = shortcut_locations(env)
    exe = install_dir / target_exe_name
    uninstaller = install_dir / "Uninstall.exe"
    icon = install_dir / "BrickBite.Shell.ico"
    if not exe.is_file():
        raise InstallError("安装后的 BrickBite.Shell.exe 不存在，无法创建快捷方式。")
    create_shortcut(loc["start_app"], exe, "", install_dir, icon if icon.is_file() else None, "启动 Brick Bite Shell（已启用插件版本按设置）")
    result = {"start_app": str(loc["start_app"])}
    if uninstaller.is_file():
        create_shortcut(loc["start_uninstall"], uninstaller, "", install_dir, icon if icon.is_file() else None, "卸载 Brick Bite Shell")
        result["start_uninstall"] = str(loc["start_uninstall"])
    if desktop:
        create_shortcut(loc["desktop_app"], exe, "", install_dir, icon if icon.is_file() else None, "Brick Bite Shell")
        result["desktop_app"] = str(loc["desktop_app"])
    return result


def remove_shortcuts(env: Environment, log: Logger) -> list[str]:
    removed = []
    loc = shortcut_locations(env)
    for key, p in loc.items():
        if key == "desktop_app" and p.exists():
            try:
                p.unlink()
                removed.append(str(p))
            except OSError as e:
                log(f"警告：无法删除快捷方式 {p}: {e}")
    folder = loc["start_app"].parent
    if folder.exists():
        try:
            shutil.rmtree(folder)
            removed.append(str(folder))
        except OSError as e:
            log(f"警告：无法删除开始菜单目录 {folder}: {e}")
    return removed


def write_uninstall_registration(env: Environment, install_dir: Path, app_hash: str, estimated_kb: int, log: Logger) -> None:
    exe = install_dir / "BrickBite.Shell.exe"
    un = install_dir / "Uninstall.exe"
    icon = install_dir / "BrickBite.Shell.ico"
    data = {
        "DisplayName": "Brick Bite Shell（砖砌增强套壳）正式版",
        "DisplayVersion": INSTALLER_VERSION,
        "Publisher": PUBLISHER,
        "InstallLocation": str(install_dir),
        "DisplayIcon": str(icon if icon.is_file() else exe),
        "UninstallString": f'"{un}"',
        "QuietUninstallString": f'"{un}" --silent',
        "InstallDate": time.strftime("%Y%m%d"),
        "EstimatedSizeDWORD": int(max(1, estimated_kb)),
        "NoModify": 1,
        "NoRepair": 1,
        "ApplicationSHA256": app_hash,
        "RegistryKey": r"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall" + "\\" + REG_KEY_NAME,
    }
    if env.registry_json is not None:
        env.registry_json.parent.mkdir(parents=True, exist_ok=True)
        env.registry_json.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")
        log(f"[TEST-ROOT] 已写入模拟卸载注册项 {env.registry_json}")
        return
    if os.name != "nt":
        return
    import winreg
    key = winreg.CreateKeyEx(winreg.HKEY_CURRENT_USER, "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + REG_KEY_NAME, 0, winreg.KEY_WRITE)
    try:
        for name in ("DisplayName", "DisplayVersion", "Publisher", "InstallLocation", "DisplayIcon", "UninstallString", "QuietUninstallString", "InstallDate"):
            winreg.SetValueEx(key, name, 0, winreg.REG_SZ, str(data[name]))
        for name in ("EstimatedSize",):
            winreg.SetValueEx(key, name, 0, winreg.REG_DWORD, int(data["EstimatedSizeDWORD"]))
        winreg.SetValueEx(key, "NoModify", 0, winreg.REG_DWORD, 1)
        winreg.SetValueEx(key, "NoRepair", 0, winreg.REG_DWORD, 1)
    finally:
        winreg.CloseKey(key)
    log("已写入 HKCU 卸载注册项 " + REG_KEY_NAME)


def remove_uninstall_registration(env: Environment, log: Logger) -> None:
    if env.registry_json is not None:
        try:
            if env.registry_json.exists():
                env.registry_json.unlink()
                log(f"[TEST-ROOT] 已删除模拟卸载注册项 {env.registry_json}")
        except OSError as e:
            log(f"警告：无法删除模拟注册项：{e}")
        return
    if os.name != "nt":
        return
    import winreg
    try:
        winreg.DeleteKey(winreg.HKEY_CURRENT_USER, "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + REG_KEY_NAME)
        log("已删除 HKCU 卸载注册项 " + REG_KEY_NAME)
    except FileNotFoundError:
        pass
    except OSError as e:
        log(f"警告：无法删除卸载注册项：{e}")


def resource_dir(override: Optional[str] = None) -> Path:
    if override:
        return Path(override)
    if getattr(sys, "_MEIPASS", None):
        return Path(sys._MEIPASS) / "embedded"
    return Path(__file__).resolve().parent / "_embedded"


def load_manifest(embedded: Path) -> dict:
    p = embedded / "manifest.json"
    if not p.is_file():
        raise InstallError(f"安装器内嵌清单缺失：{p}")
    try:
        m = json.loads(p.read_text(encoding="utf-8"))
    except Exception as e:
        raise InstallError(f"安装器内嵌清单损坏：{e}")
    if m.get("format") != 1 or not isinstance(m.get("embedded"), list) or not isinstance(m.get("files"), list):
        raise InstallError("安装器内嵌清单格式不受支持。")
    return m


def _safe_member(name: str) -> str:
    n = name.replace("\\", "/")
    if n.startswith("/") or (len(n) > 1 and n[1] == ":") or ".." in n.split("/") or "\x00" in n:
        raise InstallError(f"payload 含不安全路径：{name}")
    parts = [p for p in n.split("/") if p]
    if not parts or any(p in (".", "..") for p in parts):
        raise InstallError(f"payload 含无效路径：{name}")
    return "/".join(parts)


class Progress:
    def __init__(self, total: int, cb: Callbacks):
        self.total = max(1, total)
        self.done = 0
        self.cb = cb
        self._last_t = 0.0

    def add(self, n: int, label: str, force: bool = False):
        self.done += n
        now = time.time()
        if self.cb.progress and (force or now - self._last_t > 0.08):
            self._last_t = now
            self.cb.progress(min(self.done, self.total), self.total, label)
        if self.cb.cancel.is_set():
            raise InstallCancelled("用户已取消安装。")


def _copy_hash(src: Path, dst: Path, prog: Progress, label: str) -> str:
    dst.parent.mkdir(parents=True, exist_ok=True)
    h = hashlib.sha256()
    with open(src, "rb") as r, open(dst, "wb") as w:
        while True:
            b = r.read(CHUNK)
            if not b:
                break
            w.write(b)
            h.update(b)
            prog.add(len(b), label)
    return h.hexdigest()


def _format_ini(install_dir: Path) -> str:
    official = install_dir / "official-2.9.2.65" / "bambu-studio.exe"
    feature = install_dir / "feature-install" / "bambu-studio.exe"
    return (
        "# Brick Bite Shell — generated by the official installer\r\n"
        "# Paths are ASCII absolute paths inside this installation directory.\r\n"
        "# EnablePluginVersion=false starts the signed original only (stock mode).\r\n"
        "EnablePluginVersion=true\r\n"
        f"OfficialExe={official}\r\n"
        f"FeatureExe={feature}\r\n"
    )


def _copy_plugins(staging_plugins: Path, env: Environment, log: Logger) -> list[dict]:
    results = []
    for name in PLUGIN_FILES:
        src = staging_plugins / name
        if not src.is_file():
            raise InstallError(f"payload 中缺少必需的网络插件 {name}")
    for root in env.plugin_profile_roots:
        root.mkdir(parents=True, exist_ok=True)
        for name in PLUGIN_FILES:
            src = staging_plugins / name
            dst = root / name
            sh = sha256_file(src)
            item = {"profile": str(root.parent.name), "name": name, "sha256": sh, "action": "copy"}
            if dst.is_file():
                try:
                    if sha256_file(dst) == sh:
                        item["action"] = "already-present-identical"
                        results.append(item)
                        continue
                except OSError:
                    pass
                bak = dst.with_name(dst.name + ".before-brickbite-installer")
                try:
                    shutil.copy2(dst, bak)
                    item["backup"] = str(bak)
                except OSError as e:
                    log(f"警告：插件 {dst} 存在且无法备份（将由系统覆盖）：{e}")
            tmp = dst.with_name(dst.name + f".install-{os.getpid()}.tmp")
            try:
                shutil.copyfile(src, tmp)
                os.replace(tmp, dst)
                if sha256_file(dst) != sh:
                    raise InstallError(f"插件部署校验失败：{dst}")
            finally:
                try:
                    if tmp.exists():
                        tmp.unlink()
                except OSError:
                    pass
            results.append(item)
        log(f"网络插件（官方 Authenticode 原件）已部署到 {root}：{len(PLUGIN_FILES)} 个文件")
    return results


def install_shell(
    payload_zip: Path,
    embedded_dir: Path,
    env: Environment,
    desktop_shortcut: bool = True,
    create_links: bool = True,
    callbacks: Optional[Callbacks] = None,
    log_path: Optional[Path] = None,
    running_exe: Optional[Path] = None,
) -> dict:
    cb = callbacks or Callbacks()
    log = Logger(log_path, cb.log)
    staging: Optional[Path] = None
    backup: Optional[Path] = None
    final_moved = False
    try:
        manifest = load_manifest(embedded_dir)
        payload_zip = Path(payload_zip)
        if not payload_zip.is_file():
            raise InstallError(f"找不到同目录的 payload 文件：{payload_zip}。请将安装器和 payload.zip 保持在同一文件夹。")
        log(f"{PRODUCT_NAME} 安装器 v{INSTALLER_VERSION} 开始安装 {utc_now()}")
        target = env.install_dir
        log(f"目标安装目录：{target}")
        # Preflight embedded app files.
        embedded = []
        for e in manifest["embedded"]:
            dest_name = _safe_member(e["dest"])
            if "/" in dest_name and not (dest_name.startswith("docs/") and dest_name.count("/") == 1):
                raise InstallError("内嵌文件目标名无效。")
            src = embedded_dir / e["name"]
            if not src.is_file():
                raise InstallError(f"安装器内嵌文件缺失：{src}")
            h = sha256_file(src)
            if h.lower() != str(e["sha256"]).lower() or src.stat().st_size != int(e["size"]):
                raise InstallError(f"安装器内嵌文件校验失败：{e['name']}")
            embedded.append((src, Path(dest_name), h, int(e["size"])))
        # Preflight payload identity and members.
        pmeta = manifest["payload"]
        if sha256_file(payload_zip).lower() != str(pmeta["sha256"]).lower() or payload_zip.stat().st_size != int(pmeta["size"]):
            raise InstallError("payload.zip 与安装器不匹配（大小或 SHA-256 不同）。请重新下载同一发布包。")
        files = manifest["files"]
        total_files = len(files)
        total_bytes = sum(int(x["size"]) for x in files) + sum(x[3] for x in embedded)
        if env.test_root is None:
            running = running_related_processes()
            if running:
                raise InstallError("检测到 Brick Bite / Bambu Studio 正在运行（" + ", ".join(running) + "）。请先完全退出这些程序，再运行安装器，避免覆盖正在使用的文件。")
        if env.install_dir.exists():
            marker = env.install_dir / MARKER_NAME
            if not marker.is_file():
                raise InstallError("目标目录不是由 Brick Bite Shell 安装器创建的，拒绝覆盖。")
            log("检测到已有 Brick Bite Shell 安装，将在全部校验完成后原子替换旧程序文件。")
        parent = target.parent
        parent.mkdir(parents=True, exist_ok=True)
        need = total_bytes + 32 * 1024 * 1024
        free = shutil.disk_usage(parent).free
        if free < need:
            raise InstallError(f"目标磁盘空间不足：需要约 {need/1048576:.0f} MiB，可用 {free/1048576:.0f} MiB。")
        staging = parent / f".{target.name}.brickbite-staging-{os.getpid()}-{int(time.time())}"
        if staging.exists():
            shutil.rmtree(staging)
        staging.mkdir(parents=True)
        prog = Progress(total_bytes, cb)
        log(f"开始校验并流式写入：{total_files} 个组件文件，解压后 {total_bytes/1048576:.1f} MiB（payload SHA-256 {pmeta['sha256']}）")
        z = zipfile.ZipFile(payload_zip, "r")
        try:
            infos = set(z.namelist())
            for x in files:
                rel = _safe_member(x["path"])
                if rel not in infos:
                    raise InstallError(f"payload 缺少清单文件：{rel}")
            # 1) Embedded app docs/config binary.
            for src, dest_rel, expected_hash, size in embedded:
                dst = staging / dest_rel
                h = _copy_hash(src, dst, prog, f"写入 {dest_rel}")
                if h.lower() != expected_hash.lower():
                    raise InstallError(f"内嵌文件写入校验失败：{dest_rel}")
            # 2) Stream payload members; hash while extracting, no temp full archive copy.
            label_step = max(1, total_files // 30)
            for idx, x in enumerate(files):
                rel = _safe_member(x["path"])
                if not (rel.startswith("feature-install/") or rel.startswith("official-2.9.2.65/") or rel.startswith("network-plugins/")):
                    raise InstallError(f"payload 清单含未知组件路径：{rel}")
                dst = staging / rel
                dst.parent.mkdir(parents=True, exist_ok=True)
                h = hashlib.sha256()
                written = 0
                info = z.getinfo(rel)
                with z.open(info, "r") as src, open(dst, "wb") as out:
                    while True:
                        b = src.read(CHUNK)
                        if not b:
                            break
                        out.write(b)
                        h.update(b)
                        written += len(b)
                        prog.add(len(b), f"安装 {rel}" if idx % label_step == 0 else f"安装组件 {idx+1}/{total_files}")
                if written != int(x["size"]) or h.hexdigest().lower() != str(x["sha256"]).lower():
                    raise InstallError(f"文件写入校验不一致：{rel}")
                try:
                    ts = time.mktime(tuple(info.date_time) + (0, 0, -1))
                    os.utime(dst, (ts, ts))
                except Exception:
                    pass
        finally:
            z.close()
        # 3) Generated default INI pointing inside the installed directory.
        ini_path = staging / "BrickBite.Shell.ini"
        ini_path.write_bytes(_format_ini(target).encode("utf-8"))
        # 4) Uninstaller is a copy of this tested one-file installer (basename switches mode).
        src_installer = running_exe or Path(sys.executable)
        if src_installer.name.lower() in ("python.exe", "pythonw.exe"):
            log("开发模式：未复制 Uninstall.exe（实际发布版由打包后的 EXE 复制自身）。")
        else:
            shutil.copyfile(src_installer, staging / "Uninstall.exe")
        estimated_kb = int(((total_bytes + (src_installer.stat().st_size if src_installer.exists() else 0)) / 1024) + 0.999)
        app_hash = next((h for src, dest, h, size in embedded if dest.name.lower() == "brickbite.shell.exe"), "")
        marker_data = {
            "product": PRODUCT_NAME,
            "installer_version": INSTALLER_VERSION,
            "installed_at": utc_now(),
            "install_dir": str(target),
            "app_sha256": app_hash,
            "payload_sha256": pmeta["sha256"],
            "payload_size": pmeta["size"],
            "component_files": total_files,
            "component_bytes": sum(int(x["size"]) for x in files),
            "desktop_shortcut": bool(desktop_shortcut and create_links),
            "create_shortcuts": bool(create_links),
            "shared_network_plugins_note": "Official signed network plugins are shared user data and are retained on uninstall.",
        }
        (staging / MARKER_NAME).write_text(json.dumps(marker_data, ensure_ascii=False, indent=2), encoding="utf-8")
        # 5) Swap staged tree into final location only after every file passed validation.
        if target.exists():
            backup = parent / f".{target.name}.brickbite-backup-{os.getpid()}"
            if backup.exists():
                shutil.rmtree(backup)
            try:
                os.replace(target, backup)
            except PermissionError as e:
                # Explorer's open-folder/directory handles block renaming the root even when
                # no executable is running. Update program files in place and never touch
                # runtime user data; a locked executable was already rejected before staging.
                log(f"旧目录可写但不能整体改名（通常由资源管理器目录句柄占用，{e.winerror}）；采用保留用户数据的原地文件更新")
                for item in list(staging.iterdir()):
                    dst = target / item.name
                    if item.name in ("auto", "project-sync", "brickbite_shell.log"):
                        continue
                    if dst.is_dir():
                        shutil.rmtree(dst)
                    elif dst.exists():
                        os.unlink(dst)
                    shutil.move(str(item), str(dst))
                staging.rmdir()
                staging = None
                final_moved = True
                backup = None
                log("原地更新完成：新程序文件和文档已就位，原有 auto/project-sync/log 未移动未删除")
        if staging is not None:
            try:
                os.replace(staging, target)
                staging = None
                final_moved = True
            except Exception:
                if backup is not None and backup.exists() and not target.exists():
                    os.replace(backup, target)
                    backup = None
                raise
        if backup is not None and backup.exists():
            # Upgrading an installer-managed directory replaces only program files. Keep the
            # user's generated slice handoff files, project snapshots and shell log instead of
            # deleting them together with the previous program tree.
            for runtime_name in ("auto", "project-sync", "brickbite_shell.log"):
                carry = backup / runtime_name
                destination = target / runtime_name
                if carry.exists() and not destination.exists():
                    shutil.move(str(carry), str(destination))
                    log(f"升级保留用户运行数据：{destination}")
            shutil.rmtree(backup, ignore_errors=True)
            backup = None
        log("全部文件已通过 SHA-256 校验并写入安装目录。")
        # 6) Deploy signed network plugins to the two official/feature profile locations.
        plugin_results = _copy_plugins(target / "network-plugins", env, log)
        # 7) Shortcuts and Apps & features registration.
        shortcuts = create_shortcuts(env, target, bool(desktop_shortcut), "BrickBite.Shell.exe") if create_links else {}
        if create_links:
            log("已创建快捷方式：" + "；".join(shortcuts.values()))
        write_uninstall_registration(env, target, app_hash, estimated_kb, log)
        marker_data["plugin_deployments"] = plugin_results
        marker_data["shortcuts"] = shortcuts
        marker_data["installed_size_kb"] = estimated_kb
        (target / MARKER_NAME).write_text(json.dumps(marker_data, ensure_ascii=False, indent=2), encoding="utf-8")
        log(f"安装完成：{target}；Shell SHA-256={app_hash}")
        prog.add(0, "安装完成", force=True)
        cb.progress and cb.progress(prog.total, prog.total, "安装完成")
        return marker_data
    except InstallCancelled:
        log("安装已取消，清理暂存目录。正式安装目录未被改动。")
        raise
    except Exception as e:
        log("安装失败：" + str(e))
        if final_moved and env.install_dir.exists():
            shutil.rmtree(env.install_dir, ignore_errors=True)
            log("已回滚本次安装目录。")
        if backup is not None and backup.exists() and not env.install_dir.exists():
            try:
                os.replace(backup, env.install_dir)
                log("已恢复安装前的旧版本目录。")
            except Exception as ex:
                log(f"恢复旧目录失败：{ex}")
        if isinstance(e, InstallError):
            raise
        raise InstallError(str(e)) from e
    finally:
        try:
            if staging is not None and staging.exists():
                shutil.rmtree(staging, ignore_errors=True)
        except Exception:
            pass
        log.close()


def uninstall_shell(env: Environment, callbacks: Optional[Callbacks] = None, log_path: Optional[Path] = None, scheduled_self_delete: bool = True) -> dict:
    cb = callbacks or Callbacks()
    log = Logger(log_path, cb.log)
    target = env.install_dir
    try:
        marker_path = target / MARKER_NAME
        if not marker_path.is_file():
            raise InstallError(f"找不到安装标记 {marker_path}，拒绝删除非安装器管理的目录。")
        marker = json.loads(marker_path.read_text(encoding="utf-8"))
        log(f"{PRODUCT_NAME} 卸载开始 {utc_now()}，目录 {target}")
        if env.test_root is None:
            running = running_related_processes()
            if running:
                raise InstallError("检测到 Brick Bite / Bambu Studio 正在运行（" + ", ".join(running) + "）。请先退出程序再卸载。")
        me = Path(sys.executable).resolve()
        installed_uninstaller = (target / "Uninstall.exe").resolve()
        is_installed_copy = (me == installed_uninstaller) or me.name.lower() == "uninstall.exe"
        removed_links = remove_shortcuts(env, log)
        remove_uninstall_registration(env, log)
        removed_files = 0
        errors = []
        for root, dirs, files in os.walk(target, topdown=False):
            for name in files:
                p = Path(root) / name
                if p.resolve() == me:
                    continue
                try:
                    os.chmod(p, 0o666)
                    p.unlink()
                    removed_files += 1
                except OSError as e:
                    errors.append(f"{p}: {e}")
            for name in dirs:
                p = Path(root) / name
                try:
                    p.rmdir()
                except OSError as e:
                    errors.append(f"{p}: {e}")
        log(f"已删除安装文件 {removed_files} 个，快捷方式/目录 {len(removed_links)} 项，卸载注册项。")
        log("官方签名网络插件属于共享用户数据，保留在 Bambu 用户配置目录，以免破坏其它已安装的 Bambu Studio。")
        if errors:
            for x in errors[:8]:
                log("清理警告：" + x)
        self_path = target / "Uninstall.exe"
        if scheduled_self_delete and is_installed_copy and self_path.exists():
            # The running EXE cannot delete itself. Use a small detached TEMP batch (robust quoting)
            # that waits until this process exits, deletes Uninstall.exe and removes the empty tree.
            batch = Path(tempfile.gettempdir()) / f"brickbite_uninstall_cleanup_{os.getpid()}.cmd"
            text = "@echo off\r\nping -n 4 127.0.0.1 >nul\r\n" + f'del /f /q "{self_path}"\r\nrmdir /s /q "{target}"\r\ndel /f /q "%~f0"\r\n'
            batch.write_bytes(text.encode("mbcs"))
            subprocess.Popen(["cmd.exe", "/d", "/c", str(batch)], creationflags=0x00000008 | 0x00000200, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, close_fds=True)
            log("已安排卸载器退出后删除自身并移除安装目录。")
        elif is_installed_copy:
            log("已保留正在运行的 Uninstall.exe；退出后请手动删除安装目录。" if errors else "安装目录已清空。")
        else:
            # Development invocation: Uninstall.exe was removed as a normal file.
            try:
                if target.exists() and not any(target.iterdir()):
                    target.rmdir()
            except OSError:
                pass
        log("卸载完成。")
        marker["removed_files"] = removed_files
        marker["shortcut_items_removed"] = len(removed_links)
        return marker
    except Exception as e:
        if isinstance(e, InstallError):
            log("卸载失败：" + str(e))
            raise
        log("卸载失败：" + str(e))
        raise InstallError(str(e)) from e
    finally:
        log.close()
