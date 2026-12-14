import sys
import winreg
from pathlib import Path

from .coloring import COLOR_ORDER, color_label, ensure_icons, notify_shell


SHELL_ROOT = r"Software\Classes\Directory\shell"
PARENT_KEY = SHELL_ROOT + r"\FolderHeat"
MENU_CLASS = "FolderHeat.Menu"
MENU_CLASS_ROOT = r"Software\Classes" + "\\" + MENU_CLASS
VERB_PREFIX = "FolderHeat"
MENU_TITLE = "文件夹配色"
CLEAR_LABEL = "清除颜色"


def _launcher_prefix():
    """生成命令前缀；打包后直接调用 exe，源码运行时经由启动脚本。"""
    if getattr(sys, "frozen", False):
        return f'"{Path(sys.executable)}"'
    launcher = Path(__file__).resolve().parents[1] / "folderheat_launcher.py"
    return f'"{Path(sys.executable)}" "{launcher}"'


def _build_command(action, color=None):
    """子菜单命令，末尾的 %1 由资源管理器替换成右键选中的文件夹。"""
    if action == "quick-color":
        arguments = f"--quick-color {color}"
    elif action == "quick-clear":
        arguments = "--quick-clear"
    else:
        raise ValueError(f"不支持的动作：{action}")
    return f'{_launcher_prefix()} {arguments} "%1"'


def menu_structure():
    """二级菜单结构：8 种颜色 + 清除颜色。"""
    items = []
    for color in COLOR_ORDER:
        items.append(
            {
                "name": color,
                "verb": VERB_PREFIX + color.capitalize(),
                "label": color_label(color),
                "command": _build_command("quick-color", color),
            }
        )
    items.append(
        {
            "name": "clear",
            "verb": VERB_PREFIX + "Clear",
            "label": CLEAR_LABEL,
            "command": _build_command("quick-clear"),
        }
    )
    return items


def child_key(name):
    """返回子菜单项在注册表中的完整键路径。"""
    return f"{MENU_CLASS_ROOT}\\shell\\{VERB_PREFIX}{name.capitalize()}"


def legacy_flat_key(name):
    """旧版平铺菜单项的键路径，注册时一并清理。"""
    return f"{SHELL_ROOT}\\{VERB_PREFIX}{name.capitalize()}"


def _delete_tree(root, path):
    """递归删除注册表键，便于注销菜单时清理所有子项。"""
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
    """清理级联菜单、子菜单类以及旧版平铺项，保证不留下重复菜单。"""
    _delete_tree(winreg.HKEY_CURRENT_USER, PARENT_KEY)
    _delete_tree(winreg.HKEY_CURRENT_USER, MENU_CLASS_ROOT)
    for item in menu_structure():
        _delete_tree(winreg.HKEY_CURRENT_USER, legacy_flat_key(item["name"]))


def register_context_menu(icon_directory):
    """注册二级右键菜单：右键文件夹 → 文件夹配色 → 选择颜色。全程免管理员权限。"""
    icons = ensure_icons(icon_directory)
    _remove_all()

    with winreg.CreateKey(winreg.HKEY_CURRENT_USER, PARENT_KEY) as key:
        winreg.SetValueEx(key, "MUIVerb", 0, winreg.REG_SZ, MENU_TITLE)
        winreg.SetValueEx(key, "Icon", 0, winreg.REG_SZ, str(icons["blue"]))
        winreg.SetValueEx(key, "ExtendedSubCommandsKey", 0, winreg.REG_SZ, MENU_CLASS)
        winreg.SetValueEx(key, "MultiSelectModel", 0, winreg.REG_SZ, "Player")

    for item in menu_structure():
        with winreg.CreateKey(winreg.HKEY_CURRENT_USER, child_key(item["name"])) as key:
            winreg.SetValueEx(key, "MUIVerb", 0, winreg.REG_SZ, item["label"])
            icon_name = "gray" if item["name"] == "clear" else item["name"]
            winreg.SetValueEx(key, "Icon", 0, winreg.REG_SZ, str(icons[icon_name]))
            with winreg.CreateKey(key, "command") as command_key:
                winreg.SetValueEx(command_key, None, 0, winreg.REG_SZ, item["command"])

    notify_shell()
    return menu_structure()


def unregister_context_menu():
    """移除右键菜单，不保留任何残留项。"""
    _remove_all()
    notify_shell()
