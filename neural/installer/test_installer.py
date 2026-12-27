# SPDX-License-Identifier: MIT
import hashlib
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import zipfile

import bootstrap as b
import package


class Installer(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.base = Path(tmp.name)
        self.digest = hashlib.sha256(b"public").hexdigest()

    def test_allowlist(self):
        self.assertEqual(len(set(package.FILES)), len(package.FILES))
        for f in package.FILES:
            self.assertTrue((package.ROOT / f).is_file(), f)
            self.assertNotRegex(f.lower(), r"local/|\.venv|\.plist|\.wav|\.pth|\.pt$|\.dpapi")

    def test_source_hash_and_whitelist(self):
        arc = self.base / "src.zip"
        with zipfile.ZipFile(arc, "w") as z:
            z.writestr("GPT-SoVITS-test/one.py", b"public")
            z.writestr("GPT-SoVITS-test/other.py", b"skip")
        dest = self.base / "src"
        manifest = {"revision": "test", "files": {"one.py": self.digest}}
        b.extract(arc, dest, manifest)
        self.assertEqual([p.name for p in dest.iterdir()], ["one.py"])
        manifest["files"]["one.py"] = "bad"
        with self.assertRaises(ValueError):
            b.extract(arc, dest, manifest)

    def test_import_never_downloads(self):
        local = self.base / "local"
        source = self.base / "models"
        source.mkdir()
        (self.base / "models.json").write_text(json.dumps({"files": {"file": self.digest}}))
        with patch.object(b, "LOCAL", local), patch.object(b, "ROOT", self.base), patch.object(b, "fetch") as get:
            with self.assertRaises(ValueError):
                b.models(source)
            (source / "file").write_bytes(b"public")
            b.models(source)
            b.models(source)
            (local / "models/file").write_bytes(b"changed")
            with self.assertRaises(ValueError):
                b.models(source)
            get.assert_not_called()

    def test_network_settings_are_process_local(self):
        with patch.dict(os.environ, {"https_proxy": "example", "PIP_PROXY": "example",
                                     "PIP_EXTRA_INDEX_URL": "example", "SDSB_PROFILE": "other"}):
            b.direct_environment()
            self.assertEqual(os.environ["NO_PROXY"], "*")
            self.assertEqual(os.environ["PIP_CONFIG_FILE"], os.devnull)
            for name in ("https_proxy", "PIP_PROXY", "PIP_EXTRA_INDEX_URL", "SDSB_PROFILE"):
                self.assertNotIn(name, os.environ)
