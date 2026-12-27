"""One install, multiple local voice profiles. No absolute paths in profiles."""
import json
import os
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "local"
MODELS = Path(os.environ.get("SDSB_MODELS", DATA / "models")).resolve()
GSV = Path(os.environ.get("SDSB_GSV", DATA / "GPT-SoVITS")).resolve()
BASE = MODELS / "gsv-v2final-pretrained"
GPT = BASE / "s1bert25hz-5kh-longer-epoch=12-step=369668.ckpt"
VQ = BASE / "s2G2333k.pth"
DISC = BASE / "s2D2333k.pth"
BERT = MODELS / "chinese-roberta-wwm-ext-large"
STYLES = ("日常", "轻快", "轻柔", "活泼")
ACTIVE = DATA / "active.txt"

def profile(name):
    if not re.fullmatch(r"[\w-]{1,48}", name) or re.fullmatch(r"CON|PRN|AUX|NUL|COM\d|LPT\d", name, re.I):
        raise ValueError("音色名仅限中文、字母、数字、下划线和短横线，最多 48 字。")
    base = (DATA / "profiles").resolve()
    path = (base / name).resolve()
    if path.parent != base:
        raise ValueError("音色目录越界")
    return path

def active_profile():
    name = os.environ.get("SDSB_PROFILE") or ACTIVE.read_text(encoding="utf-8").strip()
    return profile(name)

def read_config(p):
    return json.loads((p / "profile.json").read_text(encoding="utf-8"))

def atomic(path, text):
    tmp = path.with_suffix(path.suffix + ".tmp")
    tmp.write_text(text, encoding="utf-8")
    tmp.replace(path)

def write_config(p, cfg):
    atomic(p / "profile.json", json.dumps(cfg, ensure_ascii=False, indent=2))

def environment():
    os.environ.update(HF_HOME=str(DATA / "hf"), TORCH_HOME=str(DATA / "torch"),
                      HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1",
                      NUMBA_CACHE_DIR=str(DATA / "numba"), TQDM_DISABLE="1",
                      TOKENIZERS_PARALLELISM="false", PYTHONUTF8="1")
    sys.path[:0] = [str(GSV), str(GSV / "GPT_SoVITS")]
    import jieba
    import jieba.posseg
    sys.modules["jieba_fast"] = jieba
    sys.modules["jieba_fast.posseg"] = jieba.posseg
