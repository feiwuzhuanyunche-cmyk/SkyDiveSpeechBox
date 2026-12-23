# SPDX-License-Identifier: MIT
"""Optional Windows adapter. No write unless a preview code is explicitly supplied."""
import argparse
import hashlib
import os
from pathlib import Path
import plistlib
import re
import subprocess
import tempfile

KEY = "skydive.prompt"
MARK = "[SkyDiveSpeechBox/v1"
TEMPLATE = (Path(__file__).resolve().parents[1] / "src/rule.txt").read_text(encoding="utf-8-sig").strip()


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def block(letter, existed):
    require(re.fullmatch("[A-Z]", letter), "快捷键必须是 A 到 Z")
    return f"{MARK} {letter} {int(existed)}]\n" + TEMPLATE.replace("{KEY}", letter) + "\n[/SkyDiveSpeechBox]"


def managed(s):
    match = re.search(re.escape(MARK) + r" ([A-Z]) ([01])\]", s)
    if not match:
        require("SkyDiveSpeechBox" not in s, "发现手动或其他版本的规则，停止")
        return None
    letter, existed = match[1], match[2] == "1"
    suffix = block(letter, existed)
    require(s.count(MARK) == 1 and s.endswith(suffix), "规则已变化或后面追加了内容，请手工核对")
    prefix = s[:-len(suffix)]
    require(not prefix or (existed and prefix.endswith("\n\n")), "原指令分隔符已变化")
    return letter, existed, prefix[:-2]


def discover(folder, tasks):
    candidates = []
    for p in folder.glob("com.openai.skydive.*.plist"):
        if (tasks / p.stem).is_dir():
            require(p.is_file() and not p.is_symlink() and p.resolve().parent == folder.resolve(),
                    "配置路径异常")
            candidates.append(p)
    require(len(candidates) == 1, f"检测到 {len(candidates)} 份关联配置，无法唯一定位，请用设置界面")
    return candidates[0]


def plan(p, action, letter):
    raw = p.read_bytes()
    fmt = plistlib.FMT_BINARY if raw.startswith(b"bplist00") else plistlib.FMT_XML
    data = plistlib.loads(raw)
    require(isinstance(data, dict) and data.get("skydive.bundledSetupComplete") is True,
            "配置版本不兼容或未完成初始化")
    s = data.get(KEY, "")
    require(isinstance(s, str), "自定义指令类型异常")
    saved = managed(s)
    if action == "remove":
        require(saved, "未发现工具安装的规则")
        if saved[1]:
            data[KEY] = saved[2]
        else:
            del data[KEY]
    else:
        if saved:
            require(letter == saved[0], "已有其他快捷键，请先卸载原规则")
            return raw, raw
        require(not re.search(r"语音投递|朗读|播报|Ctrl\s*\+\s*Alt|text.to.speech|\bTTS\b", s, re.I),
                "检测到既有朗读或快捷键指令，请改用设置界面")
        data[KEY] = s + ("\n\n" if s else "") + block(letter, KEY in data)
        require(len(data[KEY].encode()) < 32768, "指令过长")
    out = plistlib.dumps(data, fmt=fmt, sort_keys=False)
    require(plistlib.loads(out) == data, "配置无法无损转换")
    return raw, out


def closed():
    exe = Path(os.environ["SystemRoot"]) / "System32/tasklist.exe"
    result = subprocess.check_output([str(exe), "/fo", "csv", "/nh"], timeout=15)
    require(b'.exe"' in result.lower(), "无法核对进程")
    require(not re.search(rb'^"(?:chatgpt[^"]*|skydive|codex)\.exe"', result, re.I | re.M),
            "请完全退出 ChatGPT、Skydive 和 Codex 后重试")


def update(folder, tasks, backups, action, letter, confirm=None):
    p = discover(folder, tasks)
    raw, out = plan(p, action, letter)
    if raw == out:
        print("规则已存在，未写入。")
        return None
    code = hashlib.sha256(str(p).encode() + raw + out).hexdigest()[:12]
    if confirm is None:
        print("预览，未写入。", action, code)
        if action == "install":
            print(TEMPLATE.replace("{KEY}", letter))
        return code
    require(confirm == code, "配置或操作已变化，请重新预览")
    closed()
    backups.mkdir(parents=True, exist_ok=True)
    backup = backups / (code + ".plist")
    if not backup.exists():
        with backup.open("xb") as f:
            f.write(raw)
    require(backup.read_bytes() == raw, "备份校验失败")
    with tempfile.NamedTemporaryFile(dir=p.parent, prefix="sdsb-", delete=False) as f:
        tmp = Path(f.name)
    try:
        tmp.write_bytes(out)
        closed()
        require(discover(folder, tasks) == p and p.read_bytes() == raw, "配置已变化，取消写入")
        os.replace(tmp, p)
        require(p.read_bytes() == out, "写后校验失败，请检查本地备份")
    finally:
        tmp.unlink(missing_ok=True)
    print("已写入并验证文件。请重开客户端测试。备份编号", code)


def main():
    cli = argparse.ArgumentParser()
    cli.add_argument("action", choices=["install", "remove"])
    cli.add_argument("--key", default="J", type=str.upper)
    cli.add_argument("--apply", metavar="PREVIEW_CODE")
    args = cli.parse_args()
    base = Path(os.environ["LOCALAPPDATA"])
    folder = base / "Packages/OpenAI.Codex_2p2nqsd0c76g0/LocalCache/Local"
    update(folder, Path.home() / ".codex/skydive/tasks", base / "SkyDiveSpeechBox/backups",
           args.action, args.key, args.apply)


if __name__ == "__main__":
    try:
        main()
    except ValueError as e:
        raise SystemExit(str(e))
    except Exception as e:
        raise SystemExit("操作未完成，请检查配置和备份。错误类型 " + type(e).__name__)
