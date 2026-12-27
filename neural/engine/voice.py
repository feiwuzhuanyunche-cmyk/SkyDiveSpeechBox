"""Local voice management. Only 'download' makes network requests."""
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

from paths import (ACTIVE, DATA, MODELS, ROOT, STYLES, atomic, profile, read_config,
                   write_config, GSV)

def matches(path, expected):
    if not path.is_file():
        return False
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest() == expected

def assets(download=False):
    manifest = json.loads((ROOT/"models.json").read_text(encoding="utf8"))
    for rel, digest in manifest["files"].items():
        dest = MODELS / rel
        if matches(dest, digest):
            continue
        if not download:
            raise ValueError("模型缺失或校验不符 " + rel)
        if dest.exists():
            raise ValueError("请移走校验失败的文件后重试 " + str(dest))
        dest.parent.mkdir(parents=True, exist_ok=True)
        url = "https://huggingface.co/{repo}/resolve/{revision}/".format(**manifest) + rel
        print("下载",rel,flush=True)
        temp = dest.with_suffix(dest.suffix + ".partial")
        try:
            with urllib.request.urlopen(url, timeout=120) as response, temp.open("wb") as out:
                shutil.copyfileobj(response, out)
            if not matches(temp, digest):
                raise ValueError("下载校验失败 " + rel)
            temp.replace(dest)
        finally:
            temp.unlink(missing_ok=True)
    print("模型 SHA-256 校验通过")

def activate(name):
    folder = profile(name)
    cfg = read_config(folder)
    for refs in cfg["refs"].values():
        for i in refs:
            if not (folder/"features"/f"{int(i)}.pt").is_file():
                raise ValueError("缺失参考特征")
    atomic(ACTIVE, name)
    print("已选用",name,"请退出并重启语音托盘以加载。")

def main():
    ap = argparse.ArgumentParser()
    subs = ap.add_subparsers(dest="cmd",required=True)
    for key in ("download","verify","list"):
        subs.add_parser(key)
    for key in ("prepare","use","speak","tune","select"):
        p = subs.add_parser(key)
        p.add_argument("name")
        if key == "prepare":
            p.add_argument("csv",type=Path)
        if key == "speak":
            p.add_argument("text")
            p.add_argument("--style",choices=STYLES,default="日常")
        if key == "tune":
            p.add_argument("--speed",type=float)
            p.add_argument("--temperature",type=float)
        if key == "select":
            p.add_argument("run",help="base or run-YYYYMMDD-HHMMSS")
    args=ap.parse_args()
    if args.cmd in ("download","verify"):
        assets(args.cmd=="download")
        if not (GSV/"GPT_SoVITS/module/models.py").is_file():
            raise ValueError("缺少 GPT-SoVITS 源码，请先运行 setup.cmd")
        return
    if args.cmd=="list":
        for f in sorted((DATA/"profiles").glob("*/profile.json")):
            cfg=read_config(f.parent)
            print(f.parent.name, cfg["run"] or "base", len(cfg["rows"]), [p.name for p in f.parent.glob("run-*")])
        return
    folder=profile(args.name)
    if args.cmd=="prepare":
        from prepare import prepare
        if folder.exists():
            raise ValueError("音色已存在，请换一个新名称，避免覆盖训练成果")
        folder.parent.mkdir(parents=True,exist_ok=True)
        tmp=Path(tempfile.mkdtemp(prefix=".prepare-",dir=folder.parent))
        try:
            prepare(tmp,args.csv)
            tmp.rename(folder)
        finally:
            if tmp.exists():
                shutil.rmtree(tmp)
        activate(args.name)
    elif args.cmd=="use":
        activate(args.name)
    elif args.cmd=="speak":
        import numpy as np
        import soundfile as sf
        from polyengine import Engine
        from streamvoice import clean, phrases
        os.environ["SDSB_PROFILE"]=args.name
        import torch
        parts=list(phrases(clean(args.text)))
        if not parts:
            raise ValueError("请使用简短的中文、英文或日语假名")
        model=Engine()
        with torch.no_grad():
            chunks=[model.segment(t,args.style,1.0,135+i) for i,t in enumerate(parts)]
        out=folder/"preview.wav"
        sf.write(out,np.concatenate([np.pad(x,(0,3500)) for x in chunks]),32000,subtype="PCM_16")
        print(out)
    else:
        cfg=read_config(folder)
        if args.cmd=="select":
            if args.run!="base":
                import re
                if not re.fullmatch(r"run-\d{8}-\d{6}",args.run) or not all(
                    (folder/args.run/f"{part}.pt").is_file() for part in ("gpt","sovits")
                ):
                    raise ValueError("训练目录无效或不完整")
            cfg["run"]=None if args.run=="base" else args.run
        else:
            for key,low,high in [("speed",.65,1.5),("temperature",.1,1.5)]:
                value=getattr(args,key)
                if value is not None:
                    if not low<=value<=high:
                        raise ValueError(f"{key} 取值范围 {low} 到 {high}")
                    cfg[key]=value
        write_config(folder,cfg)
        print(args.name, cfg["run"] or "base",cfg["speed"],cfg["temperature"])

if __name__=="__main__":
    try:
        main()
    except (OSError,ValueError) as exc:
        raise SystemExit(str(exc))
