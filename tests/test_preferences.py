# SPDX-License-Identifier: MIT
import contextlib
import io
import plistlib
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
from tools import preferences as pref


class Profiles(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        root = Path(tmp.name)
        self.locations = root, root / "tasks", root / "backup"
        self.path = root / "com.openai.skydive.fake.plist"
        (root / "tasks" / self.path.stem).mkdir(parents=True)
        self.base = {"skydive.bundledSetupComplete": True, "misc": [True, b"123", 7]}
        self.path.write_bytes(plistlib.dumps(self.base))
        mock = patch.object(pref, "closed")
        self.closed = mock.start()
        self.addCleanup(mock.stop)

    def run_action(self, action="install", code=None, letter="J"):
        with contextlib.redirect_stdout(io.StringIO()):
            return pref.update(*self.locations, action, letter, code)

    def test_restart_and_remove(self):
        for fmt in (plistlib.FMT_XML, plistlib.FMT_BINARY):
            for original in (None, "", "保留原设置\n\n"):
                data = dict(self.base)
                if original is not None:
                    data[pref.KEY] = original
                raw = plistlib.dumps(data, fmt=fmt)
                self.path.write_bytes(raw)
                code = self.run_action()
                self.assertEqual(self.path.read_bytes(), raw)
                self.run_action(code=code)
                self.assertEqual((self.locations[2] / (code + ".plist")).read_bytes(), raw)
                saved = plistlib.loads(self.path.read_bytes())
                self.assertEqual(saved[pref.KEY].count("Ctrl+Alt+J"), 1)
                self.assertEqual(saved["misc"], data["misc"])
                self.assertIsNone(self.run_action())
                with self.assertRaises(ValueError):
                    self.run_action(letter="K")
                self.run_action("remove", self.run_action("remove"))
                self.assertEqual(plistlib.loads(self.path.read_bytes()), data)

    def test_multiple(self):
        other = self.path.with_name("com.openai.skydive.second.plist")
        other.write_bytes(self.path.read_bytes())
        (self.locations[1] / other.stem).mkdir()
        with self.assertRaises(ValueError):
            self.run_action()
        self.assertFalse(self.locations[2].exists())

    def test_refuse(self):
        for old in ("Ctrl + Alt + L", "语音投递", "朗读", 3, "x" * 32766, "SkyDiveSpeechBox"):
            raw = plistlib.dumps({**self.base, pref.KEY: old})
            self.path.write_bytes(raw)
            with self.assertRaises(ValueError):
                self.run_action()
            self.assertEqual(self.path.read_bytes(), raw)

    def test_concurrent(self):
        code = self.run_action()
        changed = plistlib.dumps({**self.base, "new": 42})
        self.path.write_bytes(changed)
        with self.assertRaises(ValueError):
            self.run_action(code=code)
        self.assertEqual(self.path.read_bytes(), changed)
        def modify():
            self.path.write_bytes(changed + b"\n")
        self.closed.side_effect = modify
        with self.assertRaises(ValueError):
            self.run_action(code=self.run_action())
        self.assertEqual(self.path.read_bytes(), changed + b"\n")

    def test_edited_rule(self):
        self.run_action(code=self.run_action())
        data = plistlib.loads(self.path.read_bytes())
        data[pref.KEY] += "新内容"
        self.path.write_bytes(plistlib.dumps(data))
        with self.assertRaises(ValueError):
            self.run_action("remove")

    def test_running(self):
        self.closed.side_effect = ValueError("busy")
        with self.assertRaises(ValueError):
            self.run_action(code=self.run_action())
        self.assertFalse(self.locations[2].exists())

