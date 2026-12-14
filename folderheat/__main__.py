import argparse
import sys
import tkinter as tk
from pathlib import Path

from folderheat.coloring import Colorizer
from folderheat.store import FolderStore
from folderheat.ui import FolderColorApp


if getattr(sys, "frozen", False):
    # 打包成 exe 后，数据目录放在 exe 同级的 data 下，便于整个文件夹拷贝
    PROJECT_ROOT = Path(sys.executable).resolve().parent
else:
    PROJECT_ROOT = Path(__file__).resolve().parent.parent


def build_parser():
    parser = argparse.ArgumentParser(description="文件夹配色工具")
    parser.add_argument(
        "--data",
        type=Path,
        default=PROJECT_ROOT / "data" / "colored-folders.json",
        help="文件夹清单与原始图标备份的保存位置",
    )
    parser.add_argument(
        "--icons",
        type=Path,
        default=PROJECT_ROOT / "data" / "icons",
        help="生成的颜色图标目录",
    )
    parser.add_argument(
        "--clear-all",
        action="store_true",
        help="不打开界面，直接清除所有已着色文件夹的颜色",
    )
    return parser


def main(argv=None):
    args = build_parser().parse_args(argv)
    store = FolderStore(args.data)
    colorizer = Colorizer(store, args.icons)

    if args.clear_all:
        errors = colorizer.clear_all()
        for error in errors:
            print(error, file=sys.stderr)
        print(f"清除完成，{len(errors)} 项失败。")
        return 1 if errors else 0

    window = tk.Tk()
    FolderColorApp(window, store, colorizer).run()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
