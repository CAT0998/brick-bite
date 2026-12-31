#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""Reproducible packager for Brick Bite Shell formal Windows installer.

Uses the PySide6/PyInstaller interpreter:
  C:\\Users\\Administrator\\bin\\python.exe installer\\shell_packager.py all --expected-shell-sha256 <sha>

Outputs (default installer_dist\\shell_formal):
  payload.zip                              compressed verified component tree + SHA256 manifest
  BrickBite.Shell-Setup-<version>.exe          standalone PySide6 one-file wizard/uninstaller
  BrickBite.Shell-v<version>-Windows-x64.zip   release archive: installer EXE + side-by-side payload.zip
  release_manifest.json / SHA256SUMS.txt   hashes and build provenance
Only writes installer_dist\\shell_formal and transient files under installer\\shell\\_pack_work.
"""
from __future__ import annotations

import argparse
import datetime as dt
import hashlib
import json
import os
import shutil
import subprocess
import sys
import time
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
INSTALLER_SRC = HERE / "shell"
VERSION = "1.7.1"
PRODUCT = "Brick Bite Shell"
DEFAULT_OUT = Path(r"E:\Workspaces\CAD_Workspace\11_installer\installer_dist\shell_formal")
DEFAULT_FEATURE = Path(r"E:\bambu-v65-build\install-v65")
DEFAULT_OFFICIAL = Path(r"E:\bambu-official-2.9.2.65")
DEFAULT_SHELL = Path(r"E:\Workspaces\CAD_Workspace\10_opensource\shell\dist\BrickBite.Shell.exe")
DEFAULT_SHELL_DOCS = Path(r"E:\Workspaces\CAD_Workspace\10_opensource\shell")
DEFAULT_PLUGINS = Path(os.environ.get("APPDATA", r"C:\Users\Administrator\AppData\Roaming")) / "BambuStudio" / "plugins"
PLUGIN_FILES = ("agora_rtc_sdk.dll", "BambuSource.dll", "bambu_networking.dll", "libagora-ffmpeg.dll", "libagora-soundtouch.dll", "libaosl.dll", "live555.dll")
INSTALLER_NAME = f"BrickBite.Shell-Setup-{VERSION}.exe"
RELEASE_ZIP = f"BrickBite.Shell-v{VERSION}-Windows-x64.zip"


class Tee:
    def __init__(self, log_path: Path | None):
        self.f = None
        if log_path:
            log_path.parent.mkdir(parents=True, exist_ok=True)
            self.f = open(log_path, "a", encoding="utf-8", newline="\n")
        self.t0 = time.time()

    def __call__(self, *a):
        msg = " ".join(str(x) for x in a)
        print(msg, flush=True)
        if self.f:
            self.f.write(f"[{time.time()-self.t0:8.1f}s] {msg}\n")
            self.f.flush()

    def close(self):
        if self.f:
            self.f.close()


def sha256_file(path: Path, tee=None, label="") -> str:
    h = hashlib.sha256()
    total = path.stat().st_size
    done = 0
    last = 0.0
    with open(path, "rb") as f:
        while True:
            b = f.read(1024 * 1024)
            if not b:
                break
            h.update(b); done += len(b)
            if tee and time.time() - last > 2.0:
                last = time.time(); tee(f"  hash {label or path.name}: {done/1048576:.1f}/{total/1048576:.1f} MiB")
    return h.hexdigest()


def write_json(path: Path, obj):
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_suffix(path.suffix + ".tmp")
    tmp.write_text(json.dumps(obj, ensure_ascii=False, indent=1), encoding="utf-8", newline="\n")
    os.replace(tmp, path)


def collect_plugins(src: Path, tee) -> list[tuple[Path, str]]:
    out = []
    for name in sorted(PLUGIN_FILES):
        p = src / name
        if not p.is_file():
            raise SystemExit(f"missing official signed network plugin: {p}")
        out.append((p, "network-plugins/" + name))
    tee(f"network plugins source: {src} ({len(out)} files)")
    return out


def build_payload(args, tee) -> dict:
    out = Path(args.output); out.mkdir(parents=True, exist_ok=True)
    work = Path(args.work); work.mkdir(parents=True, exist_ok=True)
    final_zip = out / "payload.zip"
    tmp_zip = work / f"payload.building-{os.getpid()}.zip"
    if tmp_zip.exists(): tmp_zip.unlink()
    feature, official = Path(args.feature_src), Path(args.official_src)
    for d in (feature, official):
        if not d.is_dir() or not (d / "bambu-studio.exe").is_file():
            raise SystemExit(f"invalid component source: {d}")
    records = []
    comp_stats = {}
    stored_ext = {".png", ".jpg", ".jpeg", ".webp", ".gif", ".mp4", ".webm", ".mp3", ".ogg", ".zip", ".gz", ".7z", ".rar", ".avif", ".jxr", ".ico", ".woff", ".woff2", ".ttf", ".otf", ".glb", ".3mf"}
    sources = [("feature-install", feature), ("official-2.9.2.65", official)]
    # Deterministic ordering: components, then sorted POSIX relative paths.
    all_items: list[tuple[str, Path, str]] = []
    for comp, base in sources:
        files = []
        for root, dirs, names in os.walk(base):
            dirs.sort(); names.sort()
            for nm in names:
                p = Path(root) / nm
                if p.is_file():
                    files.append((p.relative_to(base).as_posix(), p))
        files.sort(key=lambda x: x[0])
        comp_stats[comp] = {"files": len(files), "bytes": sum(p.stat().st_size for _, p in files)}
        tee(f"{comp}: {len(files)} files, {comp_stats[comp]['bytes']/1048576:.1f} MiB")
        for rel, p in files:
            all_items.append((f"{comp}/{rel}", p, comp))
    plugin_stats = {"files": 0, "bytes": 0}
    for p, arc in collect_plugins(Path(args.plugins_src), tee):
        all_items.append((arc, p, "network-plugins")); plugin_stats["files"] += 1; plugin_stats["bytes"] += p.stat().st_size
    comp_stats["network-plugins"] = plugin_stats
    total_bytes = sum(p.stat().st_size for _, p, _ in all_items)
    tee(f"building {tmp_zip.name}: {len(all_items)} files, {total_bytes/1048576:.1f} MiB uncompressed")
    started = time.time()
    with zipfile.ZipFile(tmp_zip, "w", compression=zipfile.ZIP_DEFLATED, allowZip64=True, compresslevel=6) as z:
        for idx, (arc, p, comp) in enumerate(all_items, 1):
            h = hashlib.sha256(); size = 0
            ext = p.suffix.lower()
            ctype = zipfile.ZIP_STORED if ext in stored_ext else zipfile.ZIP_DEFLATED
            zi = zipfile.ZipInfo.from_file(p, arcname=arc)
            zi.compress_type = ctype
            zi.external_attr = 0o100644 << 16
            zi.flag_bits |= 0x800  # UTF-8 member names (Chinese bat files / docs)
            zi.file_size = p.stat().st_size
            # Stream hash + compression in one pass. ZipFile.write would re-open raw file, so use open('w') on ZipInfo.
            with open(p, "rb") as src, z.open(zi, "w", force_zip64=zi.file_size > 0x7fffffff) as dst:
                while True:
                    b = src.read(1024 * 1024)
                    if not b: break
                    dst.write(b); h.update(b); size += len(b)
            records.append({"path": arc, "size": size, "sha256": h.hexdigest(), "component": comp})
            if idx % 500 == 0 or idx == len(all_items):
                el = time.time() - started
                tee(f"  packed {idx}/{len(all_items)} files; {sum(r['size'] for r in records)/1048576:.1f} MiB input; archive {tmp_zip.stat().st_size/1048576:.1f} MiB; {el:.1f}s")
    tee("finalizing payload zip atomically…")
    os.replace(tmp_zip, final_zip)
    payload_sha = sha256_file(final_zip, tee, "payload.zip")
    manifest = {
        "format": 1, "product": PRODUCT, "version": VERSION, "created_at": dt.datetime.now(dt.timezone.utc).isoformat(timespec="seconds"),
        "payload_file": "payload.zip", "payload_sha256": payload_sha, "payload_size": final_zip.stat().st_size,
        "components": comp_stats, "total_files": len(records), "total_bytes": total_bytes, "files": records,
    }
    write_json(out / "payload_manifest.json", manifest)
    tee(f"payload.zip complete: size={final_zip.stat().st_size} sha256={payload_sha}")
    return manifest


def verify_payload(args, tee) -> dict:
    out = Path(args.output)
    payload = out / "payload.zip"
    manifest = json.loads((out / "payload_manifest.json").read_text(encoding="utf-8"))
    if sha256_file(payload) != manifest["payload_sha256"]:
        raise SystemExit("payload.zip hash mismatch")
    with zipfile.ZipFile(payload) as z:
        bad = z.testzip()
        if bad: raise SystemExit("payload CRC failure: " + bad)
        names = set(z.namelist())
        missing = [r["path"] for r in manifest["files"] if r["path"] not in names]
        if missing: raise SystemExit("payload missing: " + str(missing[:5]))
        extra = names - {r["path"] for r in manifest["files"]}
        if extra: raise SystemExit("payload unexpected members: " + str(list(extra)[:5]))
    tee(f"payload verify OK: CRC all members, {len(manifest['files'])} files, SHA256 matches {manifest['payload_sha256']}")
    return manifest


def stage_embedded(args, payload_manifest, tee) -> tuple[Path, dict]:
    work = Path(args.work) / "embedded"
    if work.exists(): shutil.rmtree(work)
    work.mkdir(parents=True)
    shell = Path(args.shell_exe)
    if not shell.is_file(): raise SystemExit(f"missing formal shell exe: {shell}")
    sha = sha256_file(shell); size = shell.stat().st_size
    if args.expected_shell_sha256 and sha.lower() != args.expected_shell_sha256.lower():
        raise SystemExit(f"formal shell hash mismatch: expected {args.expected_shell_sha256}, got {sha}")
    if not args.expected_shell_sha256 and not args.allow_any_shell:
        raise SystemExit("Refuse to package without --expected-shell-sha256 (or explicit --allow-any-shell for a non-release smoke build).")
    # Refuse the known obsolete one-way preview accidentally if no explicit allow flag.
    old_hashes = {"2cd9b80f26a615d2b125d01e0539e526d054860c12f4e70c5e1349eac0c72e89", "4fb5166344198e157f673abbac7dd4cd93b0efd42e9115d73b0e209587cc7fac"}
    if not args.allow_any_shell and sha.lower() in old_hashes:
        raise SystemExit("The selected shell is a known preview/trial build, not the tested formal exe: " + sha)
    embedded_files = []
    def add(src: Path, source_name: str, dest: str, optional=False):
        if not src.is_file():
            if optional: return
            raise SystemExit(f"missing embedded source: {src}")
        dst = work / source_name
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(src, dst)
        embedded_files.append({"name": source_name, "dest": dest, "size": dst.stat().st_size, "sha256": sha256_file(dst)})
    add(shell, "BrickBite.Shell.exe", "BrickBite.Shell.exe")
    readme = Path(args.shell_docs_dir) / "README.md"
    stale_markers = ("v1.5.0-dual-sync-preview", "v1.4.0-preview", "v1.3.0-preview", "开发预览")
    if readme.is_file():
        rtext = readme.read_text(encoding="utf-8", errors="replace")
        if any(m in rtext for m in stale_markers):
            tee(f"skip stale upstream README (preview wording present): {readme}; formal installer ships formally reviewed docs + 使用说明.md")
        else:
            add(readme, "README.md", "README.md")
            add(readme, "docs/README.md", "docs/README.md")
    add(INSTALLER_SRC / "使用说明.md", "使用说明.md", "使用说明.md")
    add(INSTALLER_SRC / "使用说明.md", "docs/使用说明.md", "docs/使用说明.md")
    add(INSTALLER_SRC / "assets" / "app.ico", "app.ico", "BrickBite.Shell.ico")
    docs_dir = Path(args.shell_docs_dir).parent / "docs"
    release_notes = Path(args.shell_docs_dir).parent / ("release_notes_v" + VERSION + ".md")
    if release_notes.is_file():
        add(release_notes, "docs/release_notes_v" + VERSION + ".md", "docs/release_notes_v" + VERSION + ".md")
    for doc_name in ("SHELL_ARCHITECTURE.md", "OFFICIAL_UPGRADES.md", "EXTENDING_FEATURES.md", "KNOWN-ISSUES.md"):
        docs_extra = docs_dir / doc_name
        if docs_extra.is_file(): add(docs_extra, "docs/" + doc_name, "docs/" + doc_name, optional=True)
    manifest = {
        "format": 1, "product": PRODUCT, "installer_version": VERSION,
        "built_at": dt.datetime.now(dt.timezone.utc).isoformat(timespec="seconds"),
        "embedded": embedded_files,
        "payload": {"filename": "payload.zip", "sha256": payload_manifest["payload_sha256"], "size": payload_manifest["payload_size"], "total_files": payload_manifest["total_files"], "total_bytes": payload_manifest["total_bytes"], "components": payload_manifest["components"]},
        "files": payload_manifest["files"],
    }
    write_json(work / "manifest.json", manifest)
    tee(f"embedded app/document resources staged: " + ", ".join(f"{e['dest']} ({e['size']} B, {e['sha256'][:16]}…)" for e in embedded_files))
    return work, manifest


def build_installer(args, embedded: Path, tee) -> dict:
    out = Path(args.output); out.mkdir(parents=True, exist_ok=True)
    work = Path(args.work) / "pyinstaller"
    dist = work / "dist"; build = work / "build"; spec = work / "spec"; cache = work / "cache"
    for d in (dist, build, spec, cache): d.mkdir(parents=True, exist_ok=True)
    env = os.environ.copy(); env["PYINSTALLER_CONFIG_DIR"] = str(cache); env["PYTHONUTF8"] = "1"
    cmd = [sys.executable, "-m", "PyInstaller", "--noconfirm", "--clean", "--onefile", "--windowed", "--log-level", "INFO",
           "--name", f"BrickBite.Shell-Setup-{VERSION}", "--icon", str(INSTALLER_SRC / "assets" / "app.ico"),
           "--distpath", str(dist), "--workpath", str(build), "--specpath", str(spec),
           "--paths", str(INSTALLER_SRC), "--add-data", f"{embedded}{os.pathsep}embedded",
           "--hidden-import", "PySide6.QtCore", "--hidden-import", "PySide6.QtGui", "--hidden-import", "PySide6.QtWidgets",
           str(INSTALLER_SRC / "main.py")]
    tee("PyInstaller command: " + " ".join(cmd))
    cp = subprocess.run(cmd, cwd=str(HERE), env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
    (work / "pyinstaller.log").write_text(cp.stdout, encoding="utf-8")
    for line in cp.stdout.splitlines():
        if any(k in line for k in ("ERROR", "WARNING", "Building EXE", "completed successfully", "Appending")):
            tee("  pyinstaller: " + line[:300])
    if cp.returncode != 0:
        raise SystemExit(f"PyInstaller failed ({cp.returncode}); see {work/'pyinstaller.log'}")
    built = dist / f"{INSTALLER_NAME}"
    if not built.is_file() or built.stat().st_size < 1_000_000:
        raise SystemExit("PyInstaller did not produce expected installer exe")
    final = out / INSTALLER_NAME
    tmp = out / (INSTALLER_NAME + ".tmp")
    shutil.copyfile(built, tmp); os.replace(tmp, final)
    sha = sha256_file(final, tee, INSTALLER_NAME)
    tee(f"installer EXE built: {final} size={final.stat().st_size} sha256={sha}")
    return {"path": str(final), "name": INSTALLER_NAME, "size": final.stat().st_size, "sha256": sha}


def make_release_zip(args, tee) -> dict:
    out = Path(args.output); final = out / RELEASE_ZIP; tmp = out / (RELEASE_ZIP + ".building")
    if tmp.exists(): tmp.unlink()
    inst = out / INSTALLER_NAME; payload = out / "payload.zip"
    tee(f"building release archive {RELEASE_ZIP} (installer EXE + payload.zip; payload stored without recompression)")
    with zipfile.ZipFile(tmp, "w", allowZip64=True) as z:
        for p, ctype, level in ((payload, zipfile.ZIP_STORED, None), (inst, zipfile.ZIP_DEFLATED, 6)):
            zi = zipfile.ZipInfo.from_file(p, arcname=p.name); zi.compress_type = ctype; zi.external_attr = 0o100644 << 16
            if level is not None: zi._compresslevel = level
            with open(p, "rb") as src, z.open(zi, "w", force_zip64=p.stat().st_size > 0x7fffffff) as dst:
                shutil.copyfileobj(src, dst, 4 * 1024 * 1024)
            tee(f"  archived {p.name}: {p.stat().st_size} B")
    os.replace(tmp, final)
    sha = sha256_file(final, tee, RELEASE_ZIP)
    tee(f"release ZIP complete: {final} size={final.stat().st_size} sha256={sha}")
    return {"path": str(final), "name": RELEASE_ZIP, "size": final.stat().st_size, "sha256": sha}


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("action", choices=["payload", "verify-payload", "installer", "release-zip", "all"])
    ap.add_argument("--output", default=str(DEFAULT_OUT)); ap.add_argument("--work", default=str(DEFAULT_OUT / "build_work"))
    ap.add_argument("--feature-src", default=str(DEFAULT_FEATURE)); ap.add_argument("--official-src", default=str(DEFAULT_OFFICIAL)); ap.add_argument("--plugins-src", default=str(DEFAULT_PLUGINS))
    ap.add_argument("--shell-exe", default=str(DEFAULT_SHELL)); ap.add_argument("--shell-docs-dir", default=str(DEFAULT_SHELL_DOCS))
    ap.add_argument("--expected-shell-sha256", default=""); ap.add_argument("--allow-any-shell", action="store_true")
    ap.add_argument("--log", default="")
    args = ap.parse_args()
    out = Path(args.output); out.mkdir(parents=True, exist_ok=True)
    log_path = Path(args.log) if args.log else out / "build_logs" / ("packager_" + time.strftime("%Y%m%d_%H%M%S") + ".log")
    tee = Tee(log_path)
    try:
        tee(f"=== BrickBite Shell formal packager {VERSION} action={args.action} python={sys.executable} ===")
        tee(f"feature={args.feature_src} official={args.official_src} shell={args.shell_exe} plugins={args.plugins_src}")
        payload_manifest = None; embedded = None; manifest = None
        if args.action in ("payload", "all"):
            payload_manifest = build_payload(args, tee)
        if args.action in ("verify-payload", "all"):
            payload_manifest = verify_payload(args, tee)
        if args.action in ("installer", "all"):
            if payload_manifest is None:
                payload_manifest = json.loads((out / "payload_manifest.json").read_text(encoding="utf-8"))
            embedded, manifest = stage_embedded(args, payload_manifest, tee)
            # Save a human-auditable copy of the exact embedded manifest outside transient work.
            write_json(out / "build_logs" / "embedded_manifest.json", manifest)
            inst = build_installer(args, embedded, tee)
            write_json(out / "installer_build_meta.json", inst)
        if args.action in ("release-zip", "all"):
            zipmeta = make_release_zip(args, tee)
            if manifest is None:
                manifest = json.loads((out / "build_logs" / "embedded_manifest.json").read_text(encoding="utf-8"))
            if payload_manifest is None:
                payload_manifest = json.loads((out / "payload_manifest.json").read_text(encoding="utf-8"))
            imeta = json.loads((out / "installer_build_meta.json").read_text(encoding="utf-8"))
            app = next(e for e in manifest["embedded"] if e["dest"] == "BrickBite.Shell.exe")
            rel = {
                "format": 1, "product": PRODUCT, "version": VERSION, "built_at": dt.datetime.now(dt.timezone.utc).isoformat(timespec="seconds"),
                "platform": "Windows x64", "python": sys.version.split()[0], "installer": imeta,
                "payload": {"name": "payload.zip", "sha256": payload_manifest["payload_sha256"], "size": payload_manifest["payload_size"], "total_files": payload_manifest["total_files"], "total_bytes": payload_manifest["total_bytes"], "components": payload_manifest["components"]},
                "shell_app": {"name": "BrickBite.Shell.exe", "sha256": app["sha256"], "size": app["size"]},
                "embedded_docs": [e["dest"] for e in manifest["embedded"] if e["dest"] != "BrickBite.Shell.exe"],
                "release_zip": zipmeta,
                "installer_bundled": "PySide6 wizard + stdlib core; payload verified per-file SHA-256; official signatures untouched",
                "log": str(log_path),
            }
            write_json(out / "release_manifest.json", rel)
            sums = [f"{imeta['sha256']}  {imeta['name']}", f"{payload_manifest['payload_sha256']}  payload.zip", f"{zipmeta['sha256']}  {zipmeta['name']}", f"{app['sha256']}  BrickBite.Shell.exe"]
            (out / "SHA256SUMS.txt").write_text("\n".join(sums) + "\n", encoding="utf-8")
            tee("release manifest and SHA256SUMS written")
            tee(f"RESULT installer_sha256={imeta['sha256']} payload_sha256={payload_manifest['payload_sha256']} release_zip_sha256={zipmeta['sha256']} shell_sha256={app['sha256']}")
        tee("PACKAGER_OK")
        return 0
    except SystemExit as e:
        tee("PACKAGER_FAILED: " + str(e)); raise
    except Exception as e:
        import traceback; tee("PACKAGER_EXCEPTION: " + traceback.format_exc()); raise
    finally:
        tee.close()


if __name__ == "__main__":
    raise SystemExit(main())
