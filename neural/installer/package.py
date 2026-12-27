"""Build with Windows x64, Python 3.11 and .NET Framework 4.8. No network or user data."""
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile
from tempfile import TemporaryDirectory
import hashlib
import os
import subprocess
import sys

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
CSC = Path(os.environ["SystemRoot"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
OUT = ROOT / "dist"
SETUP = OUT / "SkyDiveSpeechBox-Neural-v0.2.0-beta-Windows-x64.exe"
FILES = [
    "LICENSE", "DEPENDENCIES.md", "tools/preferences.py", "src/rule.txt",
    "neural/README.md", "neural/requirements.txt", "neural/clips.example.csv",
    "neural/voice.cmd", "neural/train.cmd", "neural/start.cmd", "neural/connect.py",
    "neural/rule.txt", "neural/models.json", "neural/installer/bootstrap.py",
    "neural/installer/upstream.json", "neural/installer/README.md",
] + ["neural/engine/" + name + ".py" for name in (
    "duck ear fastvoice finetune hum lingua melody paths phon pitch polyengine prepare streamvoice voice"
).split()]


def build(temp):
    def compile_cs(*args):
        subprocess.run([CSC, "/nologo", "/codepage:65001", "/platform:x64", "/optimize+", *args],
                       cwd=temp, check=True)
    (temp / "bin").mkdir()
    compile_cs("/out:brand.exe", ROOT / "src/Brand.cs")
    subprocess.run([temp / "brand.exe"], cwd=temp, check=True)
    flags = ["/target:winexe", "/win32icon:bin/voice.ico", "/r:System.Windows.Forms.dll",
             "/r:System.Drawing.dll", "/r:System.Security.dll"]
    compile_cs(*flags, "/out:tray.exe", "/resource:" + str(ROOT / "neural/rule.txt") + ",rule.txt",
               ROOT / "neural/src/Tray.cs")
    with ZipFile(temp / "payload.zip", "w", ZIP_DEFLATED) as archive:
        for f in FILES:
            src = ROOT / f
            if src.is_symlink() or not src.resolve().is_relative_to(ROOT):
                raise ValueError(f)
            archive.write(src, f)
        archive.write(temp / "tray.exe", "neural/bin/SkyDiveNeural.exe")
    compile_cs(*flags, "/win32manifest:" + str(HERE / "app.manifest"),
               "/r:System.IO.Compression.dll", "/r:Microsoft.CSharp.dll",
               "/resource:payload.zip,payload", "/out:" + str(SETUP), HERE / "Setup.cs")


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    with TemporaryDirectory(dir=OUT) as d:
        build(Path(d))
    if "--test" in sys.argv:
        subprocess.run([SETUP, "--self-test"], check=True, timeout=60)
    digest = hashlib.sha256(SETUP.read_bytes()).hexdigest()
    (OUT / "SHA256SUMS.txt").write_text(digest + "  " + SETUP.name + "\n", encoding="ascii")
    print(SETUP.name, SETUP.stat().st_size, digest)
