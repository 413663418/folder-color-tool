import subprocess
import sys
import winreg
from pathlib import Path

from .coloring import COLOR_ORDER, color_label, ensure_icons, notify_shell


SHELL_ROOT = r"Software\Classes\Directory\shell"
VERB_PREFIX = "FolderHeat"
LEGACY_MENU_KEY = SHELL_ROOT + r"\FolderHeat"  # 旧版伪级联结构，注册时清理
MENU_TITLE = "文件夹配色"
CLEAR_LABEL = "清除颜色"


def _command_prefix():
    """根据运行方式生成命令前缀。

    打包后直接调用 exe；源码运行时通过根目录的 folderheat_launcher.py 启动，
    这样右键菜单在工作目录任意的情况下也能正常运行。
    """
    if getattr(sys, "frozen", False):
        return [sys.executable]
    launcher = Path(__file__).resolve().parents[1] / "folderheat_launcher.py"
    return [sys.executable, str(launcher)]


def _build_command(prefix, action, color=None):
    """生成注册表里的 command 值，末尾的 %1 由资源管理器替换成文件夹路径。"""
    if action == "quick-color":
        arguments = prefix + ["--quick-color", color]
    elif action == "quick-clear":
        arguments = prefix + ["--quick-clear"]
    else:
        raise ValueError(f"不支持的动作：{action}")
    return subprocess.list2cmdline(arguments) + ' "%1"'


def verb_key(name):
    """返回某个菜单项在注册表中的完整键路径。"""
    return f"{SHELL_ROOT}\\{VERB_PREFIX}{name.capitalize()}"


def menu_structure(prefix):
    """返回右键菜单的静态结构，便于测试和注册表写入共用。

    采用平铺的顶层静态谓词：每个颜色都是独立的 Directory\\shell 子项，
    自带 command，资源管理器会把 %1 准确替换成右键的那个文件夹。
    """
    items = []
    for color in COLOR_ORDER:
        items.append(
            {
                "name": color,
                "verb": VERB_PREFIX + color.capitalize(),
                "label": color_label(color),
                "title": f"{MENU_TITLE} · {color_label(color)}",
                "command": _build_command(prefix, "quick-color", color),
            }
        )
    items.append(
        {
            "name": "clear",
            "verb": VERB_PREFIX + "Clear",
            "label": CLEAR_LABEL,
            "title": f"{MENU_TITLE} · {CLEAR_LABEL}",
            "command": _build_command(prefix, "quick-clear"),
        }
    )
    return items


def _delete_tree(root, path):
    """递归删除注册表键，便于注销右键菜单时清理所有子项。"""
    try:
        with winreg.OpenKey(root, path, 0, winreg.KEY_ALL_ACCESS) as key:
            subkeys = [
                winreg.EnumKey(key, index)
                for index in range(winreg.QueryInfoKey(key)[0])
            ]
    except FileNotFoundError:
        return
    for subkey in subkeys:
        _delete_tree(root, f"{path}\\{subkey}")
    winreg.DeleteKey(root, path)


def _remove_all():
    """清掉旧级联结构与所有平铺项。"""
    _delete_tree(winreg.HKEY_CURRENT_USER, LEGACY_MENU_KEY)
    for item in menu_structure([]):
        _delete_tree(winreg.HKEY_CURRENT_USER, verb_key(item["name"]))


def register_context_menu(icon_directory):
    """把文件夹配色工具注册到文件夹右键菜单，不需要管理员权限。"""
    icons = ensure_icons(icon_directory)
    prefix = _command_prefix()
    _remove_all()

    for item in menu_structure(prefix):
        with winreg.CreateKey(winreg.HKEY_CURRENT_USER, verb_key(item["name"])) as key:
            winreg.SetValueEx(key, "MUIVerb", 0, winreg.REG_SZ, item["title"])
            icon_name = "gray" if item["name"] == "clear" else item["name"]
            winreg.SetValueEx(key, "Icon", 0, winreg.REG_SZ, str(icons[icon_name]))
            with winreg.CreateKey(key, "command") as command_key:
                winreg.SetValueEx(command_key, None, 0, winreg.REG_SZ, item["command"])
    notify_shell()
    return menu_structure(prefix)


def unregister_context_menu():
    """移除文件夹右键菜单，不保留任何残留项。"""
    _remove_all()
    notify_shell()
