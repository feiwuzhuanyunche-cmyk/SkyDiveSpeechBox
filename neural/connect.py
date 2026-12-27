"""Optional Windows integration. Reuse the classic tool's guarded, reversible write."""
import argparse
import importlib.util
import os
from pathlib import Path

HERE = Path(__file__).resolve().parent


def adapter():
    spec = importlib.util.spec_from_file_location("sdsb_preferences", HERE.parent / "tools/preferences.py")
    prefs = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(prefs)
    prefs.MARK = "[SkyDiveSpeechBox/neural-v2"
    prefs.TEMPLATE = (HERE / "rule.txt").read_text(encoding="utf-8-sig").strip()
    return prefs


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["install", "remove"])
    parser.add_argument("--apply", metavar="PREVIEW_CODE")
    args = parser.parse_args()
    base = Path(os.environ["LOCALAPPDATA"])
    folder = base / "Packages/OpenAI.Codex_2p2nqsd0c76g0/LocalCache/Local"
    adapter().update(folder, Path.home() / ".codex/skydive/tasks",
                     base / "SkyDiveSpeechBox/backups", args.action, "L", args.apply)


if __name__ == "__main__":
    try:
        main()
    except ValueError as exc:
        raise SystemExit(str(exc))
    except Exception as exc:
        raise SystemExit("请检查本地配置与备份，操作未完成 " + type(exc).__name__)
