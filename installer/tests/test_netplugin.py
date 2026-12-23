# -*- coding: utf-8 -*-
"""Isolated regression tests for the v1.3.3 network-plugin/config helpers.

Run from the repository root:  python -m unittest discover -s installer/tests -v
Only temporary directories are modified; the real %APPDATA% is never touched.
"""
import hashlib
import json
import os
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import netplugin  # noqa: E402


def make_conf(path: Path, env="2"):
    data = {"app": {"iot_environment": env, "locale": "zh_CN", "keep": [1, 2, 3]}, "other": {"值": "保留"}}
    serialized = json.dumps(data, indent=4, ensure_ascii=False)
    digest = hashlib.md5(serialized.encode("utf-8")).hexdigest().upper()
    raw = (serialized.replace("\n", "\r\n") + "\r\n# MD5 checksum " + digest + "\r\n").encode("utf-8")
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(raw)
    return raw


def read_conf(path: Path):
    raw = path.read_bytes()
    decoded = raw.decode("utf-8")
    data, _ = json.JSONDecoder().raw_decode(decoded.lstrip("\ufeff \t\r\n"))
    return data, raw, decoded


class ProductionEnvironmentTests(unittest.TestCase):
    def test_real_backup_format_is_recognised(self):
        # Regression: json.loads() rejected the trailing checksum trailer.
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            for name in ("BambuStudio", "BambuStudioInternal"):
                make_conf(root / name / "BambuStudio.conf", "2")
            with mock.patch.object(netplugin, "fetch_plugin_info", side_effect=AssertionError("network must not be used")):
                result = netplugin.ensure_production_environment(root, log=lambda m: None)
            self.assertEqual(result, "BambuStudio:fixed; BambuStudioInternal:fixed")
            for name in ("BambuStudio", "BambuStudioInternal"):
                p = root / name / "BambuStudio.conf"
                data, raw, decoded = read_conf(p)
                self.assertEqual(data["app"]["iot_environment"], "3")
                self.assertEqual(data["app"]["keep"], [1, 2, 3])
                self.assertEqual(data["other"]["值"], "保留")
                serialized = json.dumps(data, indent=4, ensure_ascii=False)
                digest = hashlib.md5(serialized.encode("utf-8")).hexdigest().upper()
                self.assertEqual(decoded, serialized.replace("\n", "\r\n") + "\r\n# MD5 checksum " + digest + "\r\n")
                bak = root / name / "BambuStudio.conf.bak-iotenv"
                self.assertTrue(bak.exists())
                self.assertEqual(read_conf(bak)[0]["app"]["iot_environment"], "2")

    def test_second_run_is_byte_stable_and_already_env3_untouched(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            data = {"app": {"iot_environment": "3", "foo": "bar"}, "keep": True}
            s = json.dumps(data, indent=4, ensure_ascii=False)
            md = hashlib.md5(s.encode()).hexdigest().upper()
            raw = (s.replace("\n", "\r\n") + "\r\n# MD5 checksum " + md + "\r\n").encode()
            p = root / "BambuStudio" / "BambuStudio.conf"
            p.parent.mkdir(parents=True)
            p.write_bytes(raw)
            self.assertEqual(netplugin.ensure_production_environment(root), "BambuStudio:already")
            self.assertEqual(p.read_bytes(), raw)
            self.assertFalse((root / "BambuStudio" / "BambuStudio.conf.bak-iotenv").exists())

            make_conf(root / "BambuStudioInternal" / "BambuStudio.conf", "2")
            self.assertEqual(netplugin.ensure_production_environment(root), "BambuStudio:already; BambuStudioInternal:fixed")
            before = {n: (root / n / "BambuStudio.conf").read_bytes() for n in ("BambuStudio", "BambuStudioInternal")}
            self.assertEqual(netplugin.ensure_production_environment(root), "BambuStudio:already; BambuStudioInternal:already")
            for n, b in before.items():
                self.assertEqual((root / n / "BambuStudio.conf").read_bytes(), b)

    def test_existing_backup_not_overwritten_and_bad_json_untouched(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            p = root / "BambuStudioInternal" / "BambuStudio.conf"
            original = make_conf(p, "2")
            bak = p.with_suffix(".conf.bak-iotenv")
            bak.write_bytes(b"older backup")
            self.assertEqual(netplugin.ensure_production_environment(root), "BambuStudioInternal:fixed")
            self.assertEqual(bak.read_bytes(), b"older backup")
            self.assertEqual(read_conf(p)[0]["app"]["iot_environment"], "3")
            q = root / "BambuStudio" / "BambuStudio.conf"
            q.parent.mkdir(parents=True)
            q.write_bytes(b"not json\r\n# MD5 checksum 0000\r\n")
            self.assertEqual(netplugin.ensure_production_environment(root), "BambuStudio:unparsable; BambuStudioInternal:already")
            self.assertEqual(q.read_bytes(), b"not json\r\n# MD5 checksum 0000\r\n")


class PluginTests(unittest.TestCase):
    def fake_app(self, root):
        app = root / "app"
        app.mkdir()
        (app / "bambu-studio.exe").write_bytes(b"MZ")
        return app

    def test_existing_primary_with_marker_is_present_and_mirrored(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            app = self.fake_app(root)
            data_root = root / "roaming"
            primary = data_root / "BambuStudio" / "plugins"
            primary.mkdir(parents=True)
            (primary / "bambu_networking.dll").write_bytes(b"plugin")
            (primary / ".brickbite_netplugin.json").write_text('{"version":"02.09.02.50"}', encoding="utf-8")
            with mock.patch.object(netplugin, "fetch_plugin_info", side_effect=AssertionError("network must not be used")):
                self.assertEqual(netplugin.ensure_network_plugin(app, data_root), "present")
            legacy = data_root / "BambuStudioInternal" / "plugins"
            self.assertEqual((legacy / "bambu_networking.dll").read_bytes(), b"plugin")
            self.assertTrue((legacy / ".brickbite_netplugin.json").exists())

    def test_official_plugin_without_marker_is_reused(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            app = self.fake_app(root)
            data_root = root / "roaming"
            primary = data_root / "BambuStudio" / "plugins"
            primary.mkdir(parents=True)
            (primary / "bambu_networking.dll").write_bytes(b"official")
            with mock.patch.object(netplugin, "fetch_plugin_info", side_effect=AssertionError("network must not be used")):
                self.assertEqual(netplugin.ensure_network_plugin(app, data_root), "present")
            self.assertEqual((primary / "bambu_networking.dll").read_bytes(), b"official")
            self.assertEqual((data_root / "BambuStudioInternal" / "plugins" / "bambu_networking.dll").read_bytes(), b"official")

    def test_upgrade_from_legacy_internal_carries_plugin_into_public_dir(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            app = self.fake_app(root)
            data_root = root / "roaming"
            legacy = data_root / "BambuStudioInternal" / "plugins"
            legacy.mkdir(parents=True)
            (legacy / "bambu_networking.dll").write_bytes(b"legacy-ok")
            (legacy / ".brickbite_netplugin.json").write_text('{"version":"02.09.02.50"}', encoding="utf-8")
            with mock.patch.object(netplugin, "fetch_plugin_info", side_effect=AssertionError("network must not be used")):
                self.assertEqual(netplugin.ensure_network_plugin(app, data_root), "present")
            primary = data_root / "BambuStudio" / "plugins"
            self.assertEqual((primary / "bambu_networking.dll").read_bytes(), b"legacy-ok")
            self.assertTrue((primary / ".brickbite_netplugin.json").exists())

    def test_new_download_installs_to_public_dir_and_mirrors_legacy(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            app = self.fake_app(root)
            data_root = root / "roaming"
            def fake_download(url, dest, **kw):
                dest.parent.mkdir(parents=True, exist_ok=True)
                with zipfile.ZipFile(dest, "w") as z:
                    z.writestr("bundle/bambu_networking.dll", b"new-net")
                    z.writestr("bundle/BambuSource.dll", b"new-src")
                    z.writestr("bundle/ignored.txt", b"x")
                return dest
            with mock.patch.object(netplugin, "app_version", return_value="02.09.02.62"), \
                 mock.patch.object(netplugin, "fetch_plugin_info", return_value={"version": "02.09.02.50", "url": "https://example.invalid/p.zip"}) as fetch, \
                 mock.patch.object(netplugin, "download_plugin", side_effect=fake_download):
                self.assertEqual(netplugin.ensure_network_plugin(app, data_root), "ok")
                self.assertEqual(netplugin.ensure_network_plugin(app, data_root), "present")
                self.assertEqual(fetch.call_count, 1)
            for name in ("BambuStudio", "BambuStudioInternal"):
                pl = data_root / name / "plugins"
                self.assertEqual((pl / "bambu_networking.dll").read_bytes(), b"new-net")
                self.assertEqual((pl / "BambuSource.dll").read_bytes(), b"new-src")
                self.assertFalse((pl / "ignored.txt").exists())
                marker = json.loads((pl / ".brickbite_netplugin.json").read_text(encoding="utf-8"))
                self.assertEqual(marker, {"version": "02.09.02.50", "source": "bambu-resource-api"})

    def test_mirror_does_not_overwrite_existing_legacy_plugin(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            app = self.fake_app(root)
            data_root = root / "roaming"
            primary = data_root / "BambuStudio" / "plugins"
            primary.mkdir(parents=True)
            (primary / "bambu_networking.dll").write_bytes(b"public-new")
            legacy = data_root / "BambuStudioInternal" / "plugins"
            legacy.mkdir(parents=True)
            (legacy / "bambu_networking.dll").write_bytes(b"legacy-old")
            self.assertEqual(netplugin.ensure_network_plugin(app, data_root), "present")
            self.assertEqual((legacy / "bambu_networking.dll").read_bytes(), b"legacy-old")

    def test_nothing_available_is_reported_without_creating_fake_plugin(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            app = self.fake_app(root)
            with mock.patch.object(netplugin, "app_version", return_value=""), \
                 mock.patch.object(netplugin, "fetch_plugin_info", side_effect=AssertionError("must not query without version")):
                self.assertEqual(netplugin.ensure_network_plugin(app, root / "roaming"), "no-source")
            self.assertFalse((root / "roaming" / "BambuStudio" / "plugins" / "bambu_networking.dll").exists())

    @unittest.skipUnless(os.path.isfile(r"E:\bambu-test\feature-install\bambu-studio.exe"), "local validated build not present")
    def test_readonly_version_from_shipped_build(self):
        self.assertEqual(netplugin.series_of(netplugin.app_version(r"E:\bambu-test\feature-install")), "02.09.02")

    def test_missing_app(self):
        with tempfile.TemporaryDirectory() as td:
            self.assertEqual(netplugin.ensure_network_plugin(Path(td), Path(td) / "roaming"), "missing-app")


if __name__ == "__main__":
    unittest.main(verbosity=2)
