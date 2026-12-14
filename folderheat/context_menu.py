import subprocess
import sys
import winreg
from pathlib import Path

from .coloring import COLOR_ORDER, color_label, ensure_icons, notify_shell


MENU_KEY = r"Software\Classes\Directory\shell\FolderHeat"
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


def menu_structure(prefix):
    """返回右键菜单的静态结构，便于测试和注册表写入共用。"""
    items = []
    for color in COLOR_ORDER:
        items.append(
            {
                "name": color,
                "label": color_label(color),
                "command": _build_command(prefix, "quick-color", color),
            }
        )
    items.append(
        {
            "name": "clear",
            "label": CLEAR_LABEL,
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


def register_context_menu(icon_directory):
    """把文件夹配色工具注册到文件夹右键菜单，不需要管理员权限。"""
    icons = ensure_icons(icon_directory)
    prefix = _command_prefix()
    _delete_tree(winreg.HKEY_CURRENT_USER, MENU_KEY)

    with winreg.CreateKey(winreg.HKEY_CURRENT_USER, MENU_KEY) as menu_key:
        winreg.SetValueEx(menu_key, "MUIVerb", 0, winreg.REG_SZ, MENU_TITLE)
        winreg.SetValueEx(menu_key, "Icon", 0, winreg.REG_SZ, str(icons["blue"]))
        # 空字符串让资源管理器从本键的 shell 子键读取子命令；
        # 这比 ExtendedSubCommandsKey 在 Windows 11 下可靠，也不需要 HKLM 权限。
        winreg.SetValueEx(menu_key, "SubCommands", 0, winreg.REG_SZ, "")
        with winreg.CreateKey(menu_key, "shell") as shell_key:
            for item in menu_structure(prefix):
                with winreg.CreateKey(shell_key, item["name"]) as item_key:
                    winreg.SetValueEx(
                        item_key, None, 0, winreg.REG_SZ, item["label"]
                    )
                    winreg.SetValueEx(
                        item_key, "MUIVerb", 0, winreg.REG_SZ, item["label"]
                    )
                    icon_name = "gray" if item["name"] == "clear" else item["name"]
                    winreg.SetValueEx(
                        item_key, "Icon", 0, winreg.REG_SZ, str(icons[icon_name])
                    )
                    with winreg.CreateKey(item_key, "command") as command_key:
                        winreg.SetValueEx(
                            command_key,
                            None,
                            0,
                            winreg.REG_SZ,
                            item["command"],
                        )
    notify_shell()
    return menu_structure(prefix)


def unregister_context_menu():
    """移除文件夹右键菜单，不保留任何残留项。"""
    _delete_tree(winreg.HKEY_CURRENT_USER, MENU_KEY)
    notify_shell()
