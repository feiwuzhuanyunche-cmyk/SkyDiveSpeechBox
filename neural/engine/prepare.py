"""Build the same conditioning and training features from the operator's own WAVs."""
import csv
import hashlib
import json
from pathlib import Path
import re

from paths import BERT, MODELS, STYLES, VQ, environment, write_config

def manifest(filename):
    filename = Path(filename).resolve()
    rows, seen = [], set()
    with filename.open(encoding="utf-8-sig", newline="") as f:
        for i, item in enumerate(csv.DictReader(f), 2):
            if None in item or None in item.values() or set(item) != {"file","text","split","style"}:
                raise ValueError(f"CSV 第 {i} 行格式错误，请检查列名与英文逗号。")
            if Path(item["file"]).anchor:
                raise ValueError(f"第 {i} 行只接受相对路径")
            path = (filename.parent / item["file"]).resolve()
            text = (item["text"] or "").strip()
            split = (item["split"] or "").strip()
            style = (item["style"] or "").strip()
            if not path.is_relative_to(filename.parent) or path.suffix.lower() != ".wav" or not path.is_file():
                raise ValueError(f"第 {i} 行需要 CSV 目录中的 WAV")
            if not re.search("[一-鿿]", text) or re.search("[A-Za-zぁ-ヿ]", text) or len(text)>150:
                raise ValueError(f"第 {i} 行使用准确的普通话汉字转写，最多 150 字")
            if split not in ("train", "val") or (style and (style not in STYLES or split=="val")):
                raise ValueError(f"第 {i} 行 split 或 style 错误。验证集不可用作音色参考。")
            with path.open("rb") as wav:
                digest = hashlib.file_digest(wav,"sha256").digest()
            if digest in seen:
                raise ValueError(f"第 {i} 行录音重复")
            seen.add(digest)
            rows.append(dict(i=i-1, path=path, text=text, kind=split, style=style))
    if not any(r["kind"]=="train" for r in rows):
        raise ValueError("至少需要一条 train 录音")
    return rows

def presets(rows):
    first = next(r["i"] for r in rows if r["kind"]=="train")
    default = [r["i"] for r in rows if r["style"]=="日常"][:3] or [first]
    return {s:[r["i"] for r in rows if r["style"]==s][:3] or default for s in STYLES}

def prepare(dest, filename):
    rows = manifest(filename)
    environment()
    import soundfile as sf
    import numpy as np
    import torch
    import torchaudio
    from transformers import BertForMaskedLM, BertTokenizerFast, HubertModel
    from module.models import SynthesizerTrn
    from module.mel_processing import spectrogram_torch
    from text import chinese, cleaned_text_to_sequence
    torch.set_num_threads(4)
    tokenizer = BertTokenizerFast(tokenizer_file=str(BERT/"tokenizer.json"))
    bert = BertForMaskedLM.from_pretrained(BERT,local_files_only=True).eval()
    hubert = HubertModel.from_pretrained(MODELS/"chinese-hubert-base",local_files_only=True).eval()
    base = torch.load(VQ,map_location="cpu",weights_only=True)
    c = base["config"]
    d = c["data"]
    c["model"].update(version="v2",semantic_frame_rate="25hz",freeze_quantizer=True)
    vq = SynthesizerTrn(d["filter_length"]//2+1,32,n_speakers=d["n_speakers"],**c["model"])
    vq.load_state_dict(base["weight"])
    vq.eval()
    del base
    features = dest/"features"
    features.mkdir(parents=True,exist_ok=False)
    with torch.no_grad():
        for row in rows:
            idx = row["i"]
            wav = row.pop("path")
            info = sf.info(wav)
            if not 1.0 <= info.duration <= 12 or info.samplerate < 16000:
                raise ValueError(f"第 {idx+1} 行要求 1 到 12 秒，采样率至少 16 kHz")
            raw,sr = sf.read(wav,dtype="float32",always_2d=True)
            raw = raw.mean(axis=1)
            if not np.isfinite(raw).all() or np.abs(raw).max()<.005:
                raise ValueError(f"第 {idx+1} 行静音或数值异常")
            y = torchaudio.functional.resample(torch.from_numpy(raw)[None,:],sr,32000)
            y = torch.nn.functional.pad(y*(.88/y.abs().max()),(1280,2560))
            y = y[:,:y.size(1)//1280*1280]
            spec = spectrogram_torch(y,2048,32000,640,2048,center=False)
            ref = torchaudio.functional.resample(y,32000,16000)
            ssl = hubert(torch.nn.functional.pad(ref,(0,80))).last_hidden_state.transpose(1,2).contiguous()
            codes = vq.extract_latent(ssl)[:,0].long()
            text = chinese.text_normalize(row["text"])
            ph,counts = chinese.g2p(text)
            ids = torch.LongTensor(cleaned_text_to_sequence(ph,"v2"))
            hidden = bert(**tokenizer(text,return_tensors="pt"),output_hidden_states=True).hidden_states[-3][0,1:-1]
            feat = torch.repeat_interleave(hidden,torch.tensor(counts),dim=0).T
            if ssl.size(2)!=spec.size(2) or ids.numel()!=feat.shape[1] or ids.numel()<2:
                raise ValueError(f"第 {idx+1} 行对齐失败")
            torch.save(dict(spec=spec,wav=y.unsqueeze(1),ssl=ssl,codes=codes,ids=ids[None],feat=feat[None]),features/f"{idx}.pt")
            print(f"{idx}/{len(rows)}",flush=True)
    write_config(dest,dict(rows=rows,refs=presets(rows),speed=1.0,temperature=.84,run=None))
