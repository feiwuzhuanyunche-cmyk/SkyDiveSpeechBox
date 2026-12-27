"""No live user preferences, audio devices, model weights or network access needed."""
import contextlib
import io
from pathlib import Path
import plistlib
import sys
import tempfile
import unittest
from unittest.mock import patch

HERE = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(HERE), str(HERE / "engine")]
import connect
import paths
from prepare import manifest, presets


class Profiles(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.csv = self.root / "clips.csv"
        for i in range(1, 6):
            (self.root / f"{i:02}.wav").write_bytes(bytes([i]))

    def test_styles(self):
        self.csv.write_bytes((HERE / "clips.example.csv").read_bytes())
        rows = manifest(self.csv)
        self.assertEqual(presets(rows)["活泼"], [4])
        self.assertEqual(presets(rows[:1])["轻快"], [1])

    def test_invalid_rows(self):
        first = "file,text,split,style\n01.wav,你好,train,日常\n"
        for row in ("01.wav,重复,train,", "02.wav,错用,前缀,", "03.wav,串集,val,日常",
                    "04.wav,hello,train,", "../05.wav,越界,train,", "05.wav,缺列"):
            self.csv.write_text(first + row, encoding="utf8")
            with self.subTest(row=row), self.assertRaises(ValueError):
                manifest(self.csv)

    def test_names(self):
        with patch.object(paths, "DATA", self.root):
            for name in ("..", "../private", "CON", "aux", "a/b", "", "C:foo"):
                with self.assertRaises(ValueError):
                    paths.profile(name)
            self.assertEqual(paths.profile("晴天_1").name, "晴天_1")

    def test_install_remove(self):
        p = connect.adapter()
        f = self.root / "com.openai.skydive.demo.plist"
        (self.root / "tasks" / f.stem).mkdir(parents=True)
        original = {"skydive.bundledSetupComplete": True, p.KEY: "保留原始偏好", "other": 42}
        f.write_bytes(plistlib.dumps(original, fmt=plistlib.FMT_BINARY))
        args = (self.root, self.root / "tasks", self.root / "backups")
        with patch.object(p, "closed"), contextlib.redirect_stdout(io.StringIO()):
            for action in ("install", "remove"):
                before = f.read_bytes()
                code = p.update(*args, action, "L")
                self.assertEqual(before, f.read_bytes())
                with self.assertRaises(ValueError):
                    p.update(*args, action, "L", "wrong")
                p.update(*args, action, "L", code)
                self.assertEqual((args[2] / (code + ".plist")).read_bytes(), before)
                if action == "install":
                    s = plistlib.loads(f.read_bytes())[p.KEY]
                    self.assertIn("Ctrl+Alt+L", s)
                    self.assertEqual(p.managed(s), ("L", True, original[p.KEY]))
            self.assertEqual(plistlib.loads(f.read_bytes()), original)
        with self.assertRaises(ValueError):
            p.managed("[SkyDiveSpeechBox/v1 J 0]")


if __name__ == "__main__":
    unittest.main()
