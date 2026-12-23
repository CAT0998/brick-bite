# -*- coding: utf-8 -*-
"""Put the Bambu network plug-in where a Brick Bite Bambu Studio build looks for it.

v1.3.3 and later ship a public-configuration build (``BBL_RELEASE_TO_PUBLIC=1``),
which uses ``%APPDATA%\\BambuStudio`` just like the official release.  Older
internal builds used ``%APPDATA%\\BambuStudioInternal``.  The primary destination
is therefore the public directory; a copy is also placed in the legacy directory
when it has no plug-in yet, so an upgrade or downgrade keeps working.

The Bambu network plug-in (``bambu_networking.dll`` + companion DLLs) lives in
``<data dir>\\plugins``.  The installer:

1. reuses an existing plug-in in the public directory (or carries one over from
   the legacy directory after an upgrade from an internal build),
2. otherwise asks Bambu's resource API which plug-in matches the application
   version and unpacks it into the public directory,
3. mirrors a freshly obtained plug-in into the legacy directory when needed.

Running it twice is harmless: an already installed plug-in is left untouched.
"""
from __future__ import annotations

import hashlib
import json
import os
import shutil
import tempfile
import urllib.request
import zipfile
from pathlib import Path

# Current public builds and the official release share BambuStudio.  Builds up to
# v1.3.2 were internal-testing builds and used BambuStudioInternal.
DATA_DIR_NAME = "BambuStudio"
OFFICIAL_DATA_DIR_NAME = "BambuStudio"
LEGACY_DATA_DIR_NAME = "BambuStudioInternal"

API_HOSTS = ("https://api.bambulab.com", "https://api.bambulab.cn")
API_PATH = "/v1/iot-service/api/slicer/resource"
USER_AGENT = "BambuStudio/%s"
MARKER_NAME = ".brickbite_netplugin.json"
PLUGIN_DLLS = (
    "bambu_networking.dll",
    "BambuSource.dll",
    "agora_rtc_sdk.dll",
    "libagora-ffmpeg.dll",
    "libagora-soundtouch.dll",
    "libaosl.dll",
    "live555.dll",
)


def _noop(_msg):
    pass


def app_version(app_dir: Path) -> str:
    """Best-effort read of the application version (e.g. "02.09.02.62")."""
    exe = Path(app_dir) / "bambu-studio.exe"
    if not exe.exists():
        return ""
    for source in _version_candidates(exe):
        if source:
            return source
    return ""


def _version_candidates(exe: Path):
    # 1) Windows version resource, cheap and reliable for our builds
    try:
        import ctypes
        from ctypes import wintypes

        ver = ctypes.WinDLL("version")
        size = ver.GetFileVersionInfoSizeW(str(exe), None)
        if size:
            buf = ctypes.create_string_buffer(size)
            if ver.GetFileVersionInfoW(str(exe), 0, size, buf):
                r = wintypes.LPVOID()
                ln = wintypes.UINT()
                if ver.VerQueryValueW(buf, "\\", ctypes.byref(r), ctypes.byref(ln)):
                    class FixedFileInfo(ctypes.Structure):
                        _fields_ = [
                            ("dwSignature", wintypes.DWORD),
                            ("dwStrucVersion", wintypes.DWORD),
                            ("dwFileVersionMS", wintypes.DWORD),
                            ("dwFileVersionLS", wintypes.DWORD),
                            ("dwProductVersionMS", wintypes.DWORD),
                            ("dwProductVersionLS", wintypes.DWORD),
                            ("dwFileFlagsMask", wintypes.DWORD),
                            ("dwFileFlags", wintypes.DWORD),
                            ("dwFileOS", wintypes.DWORD),
                            ("dwFileType", wintypes.DWORD),
                            ("dwFileSubtype", wintypes.DWORD),
                            ("dwFileDateMS", wintypes.DWORD),
                            ("dwFileDateLS", wintypes.DWORD),
                        ]

                    ff = ctypes.cast(r, ctypes.POINTER(FixedFileInfo)).contents
                    ms, ls = ff.dwFileVersionMS, ff.dwFileVersionLS
                    yield "%02d.%02d.%02d.%02d" % (
                        (ms >> 16) & 0xFFFF,
                        ms & 0xFFFF,
                        (ls >> 16) & 0xFFFF,
                        ls & 0xFFFF,
                    )
                    return
    except Exception:
        pass
    yield ""


def series_of(version: str) -> str:
    """"02.09.02.62" -> "02.09.02" (the plug-in series the API keys on)."""
    parts = [p for p in (version or "").split(".") if p]
    if len(parts) >= 3:
        return ".".join(parts[:3])
    return ""


def fetch_plugin_info(series: str, timeout: int = 25) -> dict | None:
    """Ask the resource API which network plug-in matches this series."""
    if not series:
        return None
    query = "?slicer/plugins/cloud=%s.00" % series
    headers = {"User-Agent": USER_AGENT % (series + ".00")}
    for host in API_HOSTS:
        url = host + API_PATH + query
        try:
            req = urllib.request.Request(url, headers=headers)
            body = urllib.request.urlopen(req, timeout=timeout).read().decode("utf-8", "replace")
            data = json.loads(body)
        except Exception:
            continue
        for res in data.get("resources") or []:
            if res.get("type") == "slicer/plugins/cloud" and res.get("url"):
                return {"version": res.get("version") or series, "url": res["url"]}
    return None


def download_plugin(url: str, dest: Path, timeout: int = 60, attempts: int = 4, log=_noop) -> Path:
    """Download *url* to *dest*, resuming after a stalled or dropped connection.

    The Bambu CDN occasionally stalls mid-transfer on this network, so every
    successful chunk is kept and the next attempt asks for the remaining bytes
    with a Range header.
    """
    dest = Path(dest)
    dest.parent.mkdir(parents=True, exist_ok=True)
    last_error = None
    for attempt in range(1, attempts + 1):
        got = dest.stat().st_size if dest.exists() else 0
        headers = {"User-Agent": USER_AGENT % "02.09.02.00", "Accept": "*/*"}
        if got:
            headers["Range"] = "bytes=%d-" % got
        try:
            req = urllib.request.Request(url, headers=headers)
            with urllib.request.urlopen(req, timeout=timeout) as resp:
                if got and getattr(resp, "status", 200) == 200:
                    got = 0  # server ignored the Range header, start over
                expected = resp.headers.get("Content-Length")
                expected = int(expected) + got if expected else None
                mode = "ab" if got else "wb"
                with open(dest, mode) as f:
                    while True:
                        chunk = resp.read(1 << 20)
                        if not chunk:
                            break
                        f.write(chunk)
                        got += len(chunk)
            if expected is None or dest.stat().st_size >= expected:
                return dest
            last_error = "incomplete (%d/%s bytes)" % (dest.stat().st_size, expected)
        except Exception as exc:  # noqa: BLE001 - retried with Range
            last_error = "%s: %s" % (type(exc).__name__, exc)
            log("download attempt %d/%d failed (%s)" % (attempt, attempts, last_error))
    raise RuntimeError("could not download %s (%s)" % (url, last_error))


def _read_marker(plugins: Path) -> dict:
    try:
        return json.loads((plugins / MARKER_NAME).read_text(encoding="utf-8"))
    except Exception:
        return {}


def _install_from_zip(zip_path: Path, plugins: Path, version: str) -> int:
    plugins.mkdir(parents=True, exist_ok=True)
    written = 0
    with zipfile.ZipFile(zip_path) as z:
        names = {n.split("/")[-1].lower(): n for n in z.namelist() if not n.endswith("/")}
        for dll in PLUGIN_DLLS:
            name = names.get(dll.lower())
            if not name:
                continue
            dst = plugins / dll
            if dst.exists():
                try:
                    shutil.copy2(dst, dst.with_suffix(dst.suffix + ".brickbite.bak"))
                except OSError:
                    pass
            (plugins / dll).write_bytes(z.read(name))
            written += 1
    (plugins / MARKER_NAME).write_text(
        json.dumps({"version": version, "source": "bambu-resource-api"}, indent=1),
        encoding="utf-8",
    )
    return written


def _install_from_official(official_plugins: Path, plugins: Path, version: str) -> int:
    if not (official_plugins / "bambu_networking.dll").exists():
        return 0
    plugins.mkdir(parents=True, exist_ok=True)
    written = 0
    for dll in PLUGIN_DLLS:
        src = official_plugins / dll
        if not src.exists():
            continue
        dst = plugins / dll
        if dst.exists():
            try:
                shutil.copy2(dst, dst.with_suffix(dst.suffix + ".brickbite.bak"))
            except OSError:
                pass
        shutil.copy2(src, dst)
        written += 1
    (plugins / MARKER_NAME).write_text(
        json.dumps({"version": version or "unknown", "source": "official-installation"}, indent=1),
        encoding="utf-8",
    )
    return written


def ensure_network_plugin(app_dir: Path, data_root: Path | None = None, log=_noop) -> str:
    """Install the Bambu network plug-in for the build in *app_dir*.

    Returns one of: "ok" (installed), "present" (already there), "missing-app",
    "no-source" (nothing could be fetched), "error".
    """
    app_dir = Path(app_dir)
    if not (app_dir / "bambu-studio.exe").exists():
        return "missing-app"

    data_root = Path(data_root) if data_root else Path(os.environ.get("APPDATA", ""))
    data_dir = data_root / DATA_DIR_NAME
    plugins = data_dir / "plugins"

    version = app_version(app_dir)
    series = series_of(version)
    # Upgrade path from an internal build: its plug-in is in the legacy directory.
    # Carry it into the public directory before attempting any download.
    legacy_plugins = data_root / LEGACY_DATA_DIR_NAME / "plugins"
    if not (plugins / "bambu_networking.dll").exists() and (legacy_plugins / "bambu_networking.dll").exists():
        try:
            shutil.copytree(legacy_plugins, plugins, dirs_exist_ok=True)
            log("carried the existing network plug-in over to %s" % plugins)
        except OSError as exc:
            log("could not carry the network plug-in over to %s (%s)" % (plugins, type(exc).__name__))

    marker = _read_marker(plugins)
    if (plugins / "bambu_networking.dll").exists():
        if marker.get("version"):
            log("network plug-in already installed (%s)" % marker.get("version"))
        else:
            log("network plug-in already present in %s" % plugins)
        _mirror_plugins(plugins, data_root, log)
        return "present"

    info = fetch_plugin_info(series) if series else None
    if info:
        target_version = info["version"]
        if marker.get("version") == target_version and (plugins / "bambu_networking.dll").exists():
            return "present"
        log("downloading network plug-in %s for %s" % (target_version, version or series))
        tmpdir = Path(tempfile.mkdtemp(prefix="brickbite-netplugin-"))
        try:
            zip_path = download_plugin(info["url"], tmpdir / ("win_%s.zip" % target_version))
            count = _install_from_zip(zip_path, plugins, target_version)
        except Exception as exc:  # noqa: BLE001 - fall through to offline copy
            log("download failed (%s), trying an existing installation" % type(exc).__name__)
            count = 0
        finally:
            shutil.rmtree(tmpdir, ignore_errors=True)
        if count:
            log("network plug-in %s installed into %s" % (target_version, plugins))
            _mirror_plugins(plugins, data_root, log)
            return "ok"

    official = data_root / OFFICIAL_DATA_DIR_NAME / "plugins"
    count = _install_from_official(official, plugins, series)
    if count:
        log("copied network plug-in from the official installation into %s" % plugins)
        _mirror_plugins(plugins, data_root, log)
        return "ok"

    log("could not obtain the network plug-in (no download, no official installation)")
    return "no-source"


def _mirror_plugins(plugins: Path, data_root: Path, log=_noop) -> None:
    """Copy an installed plug-in into the *other* data directory.

    v1.3.3 and later ship a public-configuration build which uses
    ``%APPDATA%\\BambuStudio``; older builds used ``BambuStudioInternal``.  Both
    are kept in sync so an upgrade (or a downgrade) still finds the plug-in.
    """
    plugins = Path(plugins)
    if not (plugins / "bambu_networking.dll").exists():
        return
    for name in (DATA_DIR_NAME, LEGACY_DATA_DIR_NAME):
        target = Path(data_root) / name / "plugins"
        try:
            if target.resolve() == plugins.resolve():
                continue
            if (target / "bambu_networking.dll").exists():
                continue
            shutil.copytree(plugins, target, dirs_exist_ok=True)
            log("network plug-in also installed into %s" % target)
        except OSError as exc:
            log("could not mirror the plug-in into %s (%s)" % (target, type(exc).__name__))


def ensure_production_environment(data_root: Path | None = None, log=_noop) -> str:
    """Point the app at Bambu's production services.

    Internal-testing builds default ``iot_environment`` to "2" (PRE, see
    ``AppConfig.cpp``: public builds default to "3").  With "2" the app talks to
    ``api-pre.bambulab.net`` and opens the international sign-in page, so a normal
    mainland-China account cannot log in and the WeChat / phone-number login
    options never appear.  Setting it to "3" switches everything to production.

    Public builds (v1.3.3 and later) already default to "3", but the fix is kept
    and applied to both data directories so an upgrade from an internal build is
    repaired as well.  Bambu writes a ``# MD5 checksum`` trailer after the JSON
    object; plain ``json.loads`` rejects it, so parse the leading object and
    rebuild the same normalized JSON + checksum format when changing a value.
    """
    data_root = Path(data_root) if data_root else Path(os.environ.get("APPDATA", ""))
    results = []
    for name in (DATA_DIR_NAME, LEGACY_DATA_DIR_NAME):
        conf = data_root / name / "BambuStudio.conf"
        if not conf.exists():
            continue
        raw_bytes = conf.read_bytes()
        raw = raw_bytes.decode("utf-8", errors="replace")
        try:
            data, _ = json.JSONDecoder().raw_decode(raw.lstrip("\ufeff \t\r\n"))
        except Exception:
            results.append("%s:unparsable" % name)
            continue
        app = data.get("app")
        if not isinstance(app, dict):
            results.append("%s:unparsable" % name)
            continue
        if app.get("iot_environment") == "3":
            results.append("%s:already" % name)
            continue
        # keep a backup of the original config once
        bak = conf.with_suffix(".conf.bak-iotenv")
        if not bak.exists():
            try:
                bak.write_bytes(raw_bytes)
            except OSError:
                pass
        app["iot_environment"] = "3"
        serialized = json.dumps(data, indent=4, ensure_ascii=False)
        digest = hashlib.md5(serialized.encode("utf-8")).hexdigest().upper()
        conf.write_bytes((serialized.replace("\n", "\r\n") + "\r\n# MD5 checksum " + digest + "\r\n").encode("utf-8"))
        log("switched %s to Bambu's production services (iot_environment=3)" % name)
        results.append("%s:fixed" % name)
    return "; ".join(results) if results else "missing"


if __name__ == "__main__":  # manual repair: python netplugin.py <app dir>
    import sys

    target = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(".")
    print(ensure_network_plugin(target, log=lambda m: print(">", m)))
