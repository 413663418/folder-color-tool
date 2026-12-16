import argparse
import os
import sys
import tkinter as tk
from pathlib import Path

from folderheat.coloring import COLOR_ORDER, Colorizer
from folderheat.context_menu import (
    choose_color,
    menu_store,
    register_context_menu,
    system_menu,
    unregister_context_menu,
)
from folderheat.store import FolderStore
from folderheat.ui import FolderColorApp

if getattr(sys, "frozen", False):
    # 打包成 exe 后，数据目录放在 exe 同级的 data 下，便于整个文件夹拷贝
    PROJECT_ROOT = Path(sys.executable).resolve().parent
else:
    PROJECT_ROOT = Path(__file__).resolve().parent.parent


def default_icons_directory():
    """图标目录放在不随项目移动的位置。

    desktop.ini 里写入的是图标绝对路径，工具目录一旦移动或改名，
    已着色文件夹的图标就会集体失效，所以图标不跟随项目目录。
    """
    if os.name == "nt":
        base = os.environ.get("LOCALAPPDATA")
        if base:
            return Path(base) / "FolderHeat" / "icons"
    return PROJECT_ROOT / "data" / "icons"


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
        default=default_icons_directory(),
        help="生成的颜色图标目录（默认在 %%LOCALAPPDATA%%\\FolderHeat\\icons）",
    )
    parser.add_argument(
        "--clear-all",
        action="store_true",
        help="不打开界面，直接清除所有已着色文件夹的颜色",
    )
    parser.add_argument(
        "--repair-icons",
        action="store_true",
        help="不打开界面，把已着色文件夹失效的图标路径重写为当前图标目录",
    )
    parser.add_argument(
        "--quick-color",
        nargs=2,
        metavar=("COLOR", "FOLDER"),
        help="不打开界面，直接把指定文件夹设为某个颜色，例如：--quick-color red D:\\Test",
    )
    parser.add_argument(
        "--quick-clear",
        nargs=1,
        metavar="FOLDER",
        help="不打开界面，直接清除指定文件夹的颜色",
    )
    parser.add_argument(
        "--register-menu",
        action="store_true",
        help="把文件夹配色工具注册到文件夹右键菜单",
    )
    parser.add_argument(
        "--unregister-menu",
        action="store_true",
        help="从文件夹右键菜单移除文件夹配色工具",
    )
    parser.add_argument("--pick-color", type=Path, help="为单个文件夹弹出配色菜单")
    parser.add_argument("--system-action", action="store_true", help=argparse.SUPPRESS)
    parser.add_argument(
        "--system-menu",
        choices=("install", "remove"),
        help="安装或移除所有账户的配色菜单",
    )
    return parser


def show_error_dialog(message):
    """打包成无控制台窗口时，用系统弹窗把错误显示给用户。"""
    if os.name != "nt":
        return
    import ctypes

    ctypes.windll.user32.MessageBoxW(0, message, "文件夹配色工具", 0x10)


def report_errors(errors):
    """输出错误；右键菜单调用的无控制台程序额外弹窗，避免静默失败。"""
    for error in errors:
        print(error, file=sys.stderr)
    if errors and getattr(sys, "frozen", False):
        show_error_dialog("\n".join(errors))


def repair_icons(colorizer):
    repaired, errors = colorizer.repair_icon_paths()
    for error in errors:
        print(error, file=sys.stderr)
    print(f"图标路径修正完成：修正 {repaired} 个，{len(errors)} 项失败。")
    return 1 if errors else 0


def main(argv=None):
    args = build_parser().parse_args(argv)

    if args.system_menu:
        try:
            system_menu(args.system_menu == "install")
        except OSError as error:
            show_error_dialog(str(error))
            return 1
        return 0

    if args.system_action:
        args.data = menu_store()

    if args.register_menu:
        register_context_menu(args.icons)
        print("右键菜单已添加。")
        return 0

    if args.unregister_menu:
        unregister_context_menu()
        print("右键菜单已移除。")
        return 0

    store = FolderStore(args.data)
    colorizer = Colorizer(store, args.icons)

    if args.pick_color:
        if not args.pick_color.is_dir():
            show_error_dialog("请选择单个文件夹。")
            return 1
        selected = choose_color(args.pick_color)
        if not selected:
            return 0
        if selected == "clear":
            args.quick_clear = [args.pick_color]
        else:
            args.quick_color = [selected, args.pick_color]

    if args.quick_color:
        color, folder = args.quick_color
        if color not in COLOR_ORDER:
            print(f"不支持的颜色：{color}", file=sys.stderr)
            return 2
        errors = colorizer.apply([Path(folder)], color)
        report_errors(errors)
        print(f"上色完成，{len(errors)} 项失败。")
        return 1 if errors else 0

    if args.quick_clear:
        folder = args.quick_clear[0]
        errors = colorizer.clear([Path(folder)])
        report_errors(errors)
        print(f"清除完成，{len(errors)} 项失败。")
        return 1 if errors else 0

    if args.clear_all:
        errors = colorizer.clear_all()
        for error in errors:
            print(error, file=sys.stderr)
        print(f"清除完成，{len(errors)} 项失败。")
        return 1 if errors else 0

    if args.repair_icons:
        return repair_icons(colorizer)

    # 迁移历史版本留下的失效图标路径。
    repaired, errors = colorizer.repair_icon_paths()

    window = tk.Tk()
    app = FolderColorApp(window, store, colorizer)
    if repaired or errors:
        message = f"已自动修正 {repaired} 个文件夹的图标路径"
        app.status.set(
            f"{message}，{len(errors)} 项失败。" if errors else f"{message}。"
        )
    app.run()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
