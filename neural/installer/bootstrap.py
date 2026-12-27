"""Private Windows runtime bootstrap. Never imports from the user's working directory."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import urllib.request
import zipfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
LOCAL = ROOT / "local"
PYTHON = ROOT / ".venv/Scripts/python.exe"
GSV = LOCAL / "GPT-SoVITS"
DIRECT = urllib.request.build_opener(urllib.request.ProxyHandler({}))


def direct_environment():
    for key in list(os.environ):
        if key.upper().startswith(("PIP_", "SDSB_")) or key.upper().endswith("_PROXY"):
            del os.environ[key]
    os.environ.update(NO_PROXY="*", PIP_CONFIG_FILE=os.devnull,
                      PYTHONUTF8="1", PYTHONNOUSERSITE="1",
                      PIP_DISABLE_PIP_VERSION_CHECK="1", PIP_NO_INPUT="1")


def matches(p, digest):
    if not p.is_file():
        return False
    with p.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest() == digest


def fetch(url, output, limit):
    with DIRECT.open(url, timeout=120) as response, output.open("wb") as out:
        if not response.url.startswith("https://"):
            raise ValueError("拒绝非 HTTPS 下载")
        size = 0
        while block := response.read(1024 * 1024):
            size += len(block)
            if size > limit:
                raise ValueError("下载文件超过预期大小")
            out.write(block)
            if size % (32 * 1024 * 1024) == 0:
                print("已接收", size // (1024 * 1024), "MiB", flush=True)


def extract(archive, dest, manifest):
    prefix = "GPT-SoVITS-" + manifest["revision"] + "/"
    with zipfile.ZipFile(archive) as z:
        for name, digest in manifest["files"].items():
            entry = z.getinfo(prefix + name)
            target = (dest / name).resolve()
            if not target.is_relative_to(dest.resolve()) or entry.file_size > 8 * 1024 * 1024:
                raise ValueError("上游文件异常")
            data = z.read(entry)
            if hashlib.sha256(data).hexdigest() != digest:
                raise ValueError("上游源码校验失败 " + name)
            target.parent.mkdir(exist_ok=True, parents=True)
            target.write_bytes(data)


def upstream():
    manifest = json.loads((HERE / "upstream.json").read_text(encoding="utf8"))
    if GSV.exists():
        for name, digest in manifest["files"].items():
            if not matches(GSV / name, digest):
                raise ValueError("上游源码有变动，请先移走 " + str(GSV))
        return
    with tempfile.TemporaryDirectory(dir=LOCAL) as tmp:
        archive = Path(tmp) / "source.zip"
        fetch("https://codeload.github.com/RVC-Boss/GPT-SoVITS/zip/" + manifest["revision"],
              archive, 128 * 1024 * 1024)
        extract(archive, Path(tmp) / "src", manifest)
        (Path(tmp) / "src").rename(GSV)


def models(source=None):
    spec = json.loads((ROOT / "models.json").read_text(encoding="utf8"))
    for name, digest in spec["files"].items():
        dest = LOCAL / "models" / name
        print("校验", name, flush=True)
        if matches(dest, digest):
            continue
        if dest.exists():
            raise ValueError("已有模型校验失败，请先移走 " + str(dest))
        dest.parent.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=dest.parent) as tmp:
            part = Path(tmp) / "file"
            if source:
                if not matches(source / name, digest):
                    raise ValueError("本地模型缺失或校验失败，未回退到联网下载 " + name)
                shutil.copyfile(source / name, part)
            else:
                url = "https://huggingface.co/{repo}/resolve/{revision}/".format(**spec)
                fetch(url + name, part, 1024 * 1024 * 1024)
            if not matches(part, digest):
                raise ValueError("模型校验失败 " + name)
            part.rename(dest)


def run(*args):
    subprocess.run([str(PYTHON), "-X", "utf8", "-u", *args], cwd=ROOT, check=True)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("backend", choices=["cpu", "cuda"])
    parser.add_argument("--models", type=Path)
    args = parser.parse_args()
    direct_environment()
    LOCAL.mkdir(exist_ok=True)
    print("2/6  创建独立 Python 环境")
    if not PYTHON.exists():
        subprocess.run([sys.executable, "-I", "-m", "venv", ROOT / ".venv"], check=True)
    print("3/6  校验 GPT-SoVITS 源码")
    upstream()
    print("4/6  安装 PyTorch 和音频依赖，首次需下载数 GB")
    index = "cu124" if args.backend == "cuda" else "cpu"
    pip = ("-m", "pip", "install", "--timeout", "120", "--progress-bar", "off")
    run(*pip, "--index-url", "https://download.pytorch.org/whl/" + index,
        "torch==2.6.0+" + index, "torchaudio==2.6.0+" + index)
    run(*pip, "--index-url", "https://pypi.org/simple", "-r", "requirements.txt")
    run("-m", "pip", "check")
    print("5/6  导入并校验基础模型" if args.models else "5/6  直连下载并校验基础模型")
    models(args.models)
    print("6/6  验证语音和训练组件")
    run("engine/voice.py", "verify")
    run("-c", "import sys;sys.path.insert(0,'engine');from paths import environment;"
        "environment();import torch,torchaudio,soundfile;from text import chinese;"
        "from transformers import HubertModel,BertForMaskedLM;"
        "from module.models import SynthesizerTrn,MultiPeriodDiscriminator;"
        "from AR.models.t2s_model import Text2SemanticDecoder;"
        "print('GPU 可用' if torch.cuda.is_available() else '使用 CPU 推理，无法训练')")
    if args.backend == "cuda":
        run("-c", "import torch,sys;sys.exit(0 if torch.cuda.is_available() else "
            "'未检测到可用 CUDA，请检查 NVIDIA 驱动或选择 CPU 重新安装')")
    (LOCAL / "backend.txt").write_text(args.backend, encoding="ascii")


if __name__ == "__main__":
    try:
        main()
    except Exception as exc:
        print("安装未完成", type(exc).__name__, str(exc))
        sys.exit(1)
