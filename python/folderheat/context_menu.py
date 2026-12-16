import os
import shutil
import sys
import winreg
from pathlib import Path

from . import APP_ICON, set_window_icon
from .coloring import COLOR_ORDER, color_label, ensure_icons, notify_shell

SHELL_ROOT = r"Software\Classes\Directory\shell"
PARENT_KEY = SHELL_ROOT + r"\FolderHeatPalette"
SYSTEM_KEY = SHELL_ROOT + r"\FolderHeatPaletteMachine"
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


def choose_color(folder):
    """显示所选目录和色块，关闭时不改动目录。"""
    import tkinter as tk

    from .coloring import PALETTE

    window = tk.Tk()
    window.withdraw()
    set_window_icon(window)
    window.title("文件夹配色")
    window.resizable(False, False)
    window.attributes("-topmost", True)
    selected = None

    def finish(value=None):
        nonlocal selected
        selected = value
        window.destroy()

    panel = tk.Frame(window, padx=12, pady=10)
    panel.pack()
    tk.Label(panel, text=folder.name[-32:], anchor="w").grid(
        row=0, column=0, columnspan=4, sticky="ew", pady=(0, 6)
    )
    for index, color in enumerate(COLOR_ORDER):
        tk.Button(
            panel,
            text=color_label(color),
            width=7,
            pady=6,
            relief="flat",
            bg=PALETTE[color]["hex"],
            fg="#302400" if color == "yellow" else "white",
            command=lambda name=color: finish(name),
        ).grid(row=1 + index // 4, column=index % 4, padx=2, pady=2)
    tk.Button(panel, text=CLEAR_LABEL, command=lambda: finish("clear")).grid(
        row=3, column=0, columnspan=4, sticky="ew", pady=(8, 0)
    )
    window.bind("<Escape>", lambda event: finish())
    window.protocol("WM_DELETE_WINDOW", finish)
    window.update_idletasks()
    x, y = window.winfo_pointerxy()
    x = max(0, min(x, window.winfo_screenwidth() - window.winfo_reqwidth() - 20))
    y = max(32, min(y, window.winfo_screenheight() - window.winfo_reqheight() - 95))
    window.geometry(f"+{x}+{y}")
    window.deiconify()
    window.mainloop()
    return selected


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
    _delete_tree(winreg.HKEY_CURRENT_USER, SHELL_ROOT + r"\ColorWithFolderHeat")
    _delete_tree(
        winreg.HKEY_CURRENT_USER, r"Software\Classes\Folder\shell\ColorWithFolderHeat"
    )
    _delete_tree(winreg.HKEY_CURRENT_USER, SHELL_ROOT + r"\FolderHeat")
    _delete_tree(winreg.HKEY_CURRENT_USER, MENU_CLASS_ROOT)
    for name in COLOR_ORDER + ["clear"]:
        _delete_tree(winreg.HKEY_CURRENT_USER, legacy_flat_key(name))


def _send_to(install, icon=None):
    from win32com.client import Dispatch

    shell = Dispatch("WScript.Shell")
    path = Path(shell.SpecialFolders("SendTo")) / "文件夹配色 (FolderHeat).lnk"
    if not install:
        path.unlink(missing_ok=True)
        return
    link = shell.CreateShortcut(str(path))
    link.TargetPath = sys.executable
    args = (
        ""
        if getattr(sys, "frozen", False)
        else f'"{Path(__file__).resolve().parents[1] / "folderheat_launcher.py"}" '
    )
    link.Arguments = args + "--pick-color"
    link.IconLocation = str(icon.resolve()) + ",0"
    link.Save()


def register_context_menu(icon_directory):
    """在文件夹经典菜单中直接提供八种颜色和还原操作。"""
    icons = ensure_icons(icon_directory)
    _remove_all()
    try:
        with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, SYSTEM_KEY):
            pass
    except FileNotFoundError:
        write_palette(winreg.HKEY_CURRENT_USER, PARENT_KEY, icons, _launcher_prefix())
    if getattr(sys, "frozen", False):
        pointer = _store_pointer()
        pointer.parent.mkdir(parents=True, exist_ok=True)
        data = Path(sys.executable).parent / "data" / "colored-folders.json"
        pointer.write_text(str(data), encoding="utf-8")
    _send_to(True, _menu_icon())
    notify_shell()


def _menu_icon():
    # 注册表与快捷方式必须指向持久路径，不能指向 PyInstaller 临时目录。
    return Path(sys.executable) if getattr(sys, "frozen", False) else APP_ICON


def write_palette(root, path, icons, prefix, app_icon=None):
    with winreg.CreateKey(root, path) as key:
        for field, value in (
            ("MUIVerb", MENU_TITLE),
            ("Icon", str(app_icon or _menu_icon()) + ",0"),
            ("SubCommands", ""),
            ("Position", "Top"),
        ):
            winreg.SetValueEx(key, field, 0, winreg.REG_SZ, value)
        for index, name in enumerate([*COLOR_ORDER, "clear"]):
            clear = name == "clear"
            action = "--quick-clear" if clear else f"--quick-color {name}"
            with winreg.CreateKey(key, rf"shell\{index:02d}_{name}") as item:
                winreg.SetValueEx(
                    item,
                    "MUIVerb",
                    0,
                    winreg.REG_SZ,
                    CLEAR_LABEL if clear else color_label(name) + "色",
                )
                winreg.SetValueEx(item, "MultiSelectModel", 0, winreg.REG_SZ, "Single")
                if not clear:
                    winreg.SetValueEx(item, "Icon", 0, winreg.REG_SZ, str(icons[name]))
                with winreg.CreateKey(item, "command") as command:
                    winreg.SetValueEx(
                        command, None, 0, winreg.REG_SZ, f'{prefix} {action} "%1"'
                    )


def unregister_context_menu():
    """移除当前用户的菜单和发送到快捷方式。"""
    _remove_all()
    _send_to(False)
    notify_shell()


def _store_pointer():
    return Path(os.environ["LOCALAPPDATA"]) / "FolderHeat" / "portable-store.txt"


def menu_store():
    """使用当前账户登记的便携版备份，其他账户各自独立保存。"""
    pointer = _store_pointer()
    try:
        path = Path(pointer.read_text(encoding="utf-8").strip())
        if path.is_absolute() and path.name == "colored-folders.json":
            return path
    except FileNotFoundError:
        pass
    return pointer.with_name("colored-folders.json")


def system_menu(install):
    """仅由管理员从便携版执行，菜单命令以点击者权限运行。"""
    if not getattr(sys, "frozen", False):
        raise OSError("请使用打包版设置系统菜单。")
    from win32com.shell import shell, shellcon

    base = Path(shell.SHGetFolderPath(0, shellcon.CSIDL_PROGRAM_FILES, None, 0))
    directory = base / "FolderHeat"
    exe = directory / "FolderHeat.exe"
    if directory.exists() and directory.lstat().st_file_attributes & 0x400:
        raise OSError("安装位置不能是链接。")
    if directory.exists() and not exe.is_file() and any(directory.iterdir()):
        raise OSError("安装目录已被其他文件占用。")
    if install:
        directory.mkdir(exist_ok=True)
        if any(f.lstat().st_file_attributes & 0x400 for f in directory.iterdir()):
            raise OSError("安装目录中存在链接，请检查。")
        shutil.copyfile(sys.executable, exe)
        icons = ensure_icons(directory)
        write_palette(
            winreg.HKEY_LOCAL_MACHINE,
            SYSTEM_KEY,
            icons,
            f'"{exe}" --system-action',
            app_icon=exe,
        )
    else:
        _delete_tree(winreg.HKEY_LOCAL_MACHINE, SYSTEM_KEY)
        for name in ["FolderHeat.exe", *(c + ".ico" for c in COLOR_ORDER)]:
            (directory / name).unlink(missing_ok=True)
        if directory.exists() and not any(directory.iterdir()):
            directory.rmdir()
    notify_shell()
