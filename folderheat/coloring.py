import configparser
import ctypes
import io
import os
from pathlib import Path


PALETTE = {
    "red": {"label": "红", "hex": "#e5484d"},
    "orange": {"label": "橙", "hex": "#f76b15"},
    "yellow": {"label": "黄", "hex": "#f5d90a"},
    "green": {"label": "绿", "hex": "#30a46c"},
    "blue": {"label": "蓝", "hex": "#3e63dd"},
    "purple": {"label": "紫", "hex": "#8e4ec6"},
    "pink": {"label": "粉", "hex": "#d6409f"},
    "gray": {"label": "灰", "hex": "#8b8d98"},
}

COLOR_ORDER = list(PALETTE)


def color_label(name):
    return PALETTE.get(name, {}).get("label", "—")


def notify_shell(path=None):
    if os.name != "nt":
        return
    if path is None:
        ctypes.windll.shell32.SHChangeNotify(0x08000000, 0x1000, None, None)
    else:
        ctypes.windll.shell32.SHChangeNotify(
            0x00002000, 0x0005, ctypes.c_wchar_p(str(path)), None
        )


def _get_attributes(path):
    if os.name != "nt":
        return None
    value = ctypes.windll.kernel32.GetFileAttributesW(str(path))
    if value == 0xFFFFFFFF:
        raise OSError(f"无法读取文件属性：{path}")
    return value


def _set_attributes(path, attributes):
    if os.name != "nt" or attributes is None:
        return
    if _get_attributes(path) == int(attributes):
        return
    if not ctypes.windll.kernel32.SetFileAttributesW(str(path), int(attributes)):
        raise OSError(f"无法设置文件属性：{path}")


def _decode_ini(content):
    for encoding in ("utf-8-sig", "utf-16", "mbcs"):
        try:
            return content.decode(encoding)
        except UnicodeError:
            continue
    return content.decode("utf-8", errors="replace")


def ensure_icons(directory):
    from PIL import Image, ImageDraw

    directory = Path(directory)
    directory.mkdir(parents=True, exist_ok=True)
    icons = {}
    for name, palette in PALETTE.items():
        icon_path = directory / f"{name}.ico"
        icons[name] = icon_path
        if icon_path.exists():
            continue
        color = palette["hex"]
        line = "#ffffff" if name != "yellow" else "#8a6d00"
        image = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
        draw = ImageDraw.Draw(image)
        draw.polygon(
            [(32, 58), (100, 58), (124, 84), (224, 84), (224, 122), (32, 122)],
            fill=color,
        )
        draw.rounded_rectangle((24, 80, 232, 216), radius=20, fill=color)
        draw.line((46, 108, 208, 108), fill=line, width=6)
        image.save(
            icon_path,
            format="ICO",
            sizes=[(16, 16), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)],
        )
    return icons


class Colorizer:
    """通过写入 desktop.ini 给文件夹换图标，并支持完整还原。"""

    def __init__(self, store, icon_directory):
        self.store = store
        self.icon_directory = Path(icon_directory)

    def apply(self, folders, color):
        if color not in PALETTE:
            raise ValueError(f"不支持的颜色：{color}")
        icons = ensure_icons(self.icon_directory)
        errors = []
        for folder in folders:
            try:
                self._apply_one(Path(folder), icons[color], color)
                notify_shell(str(folder))
            except (OSError, configparser.Error) as error:
                errors.append(f"{folder}：{error}")
        notify_shell()
        return errors

    def _apply_one(self, folder, icon_path, color):
        if not folder.is_dir():
            raise OSError("文件夹不存在")
        ini_path = folder / "desktop.ini"
        ini_existed = ini_path.exists()

        # 首次着色时记录真实原始状态；之后重复换色不再覆盖
        if self.store.backup(folder) is None:
            self.store.save_backup(
                folder,
                ini_existed,
                ini_path.read_bytes() if ini_existed else None,
                _get_attributes(ini_path) if ini_existed else None,
                _get_attributes(folder),
            )

        current_content = ini_path.read_bytes() if ini_existed else None
        parser = configparser.RawConfigParser()
        parser.optionxform = str
        if current_content:
            try:
                parser.read_string(_decode_ini(current_content))
            except configparser.Error:
                parser = configparser.RawConfigParser()
                parser.optionxform = str
        if not parser.has_section(".ShellClassInfo"):
            parser.add_section(".ShellClassInfo")
        parser.set(".ShellClassInfo", "IconResource", f"{icon_path.resolve()},0")
        output = io.StringIO()
        parser.write(output, space_around_delimiters=False)

        if ini_existed:
            _set_attributes(ini_path, (_get_attributes(ini_path) or 0) & ~0x7)
        ini_path.write_text(output.getvalue(), encoding="utf-16")
        _set_attributes(folder, (_get_attributes(folder) or 0) | 0x1)
        _set_attributes(ini_path, 0x2 | 0x4 | 0x20)
        self.store.set_color(folder, color)

    def clear(self, folders):
        errors = []
        for folder in folders:
            record = self.store.backup(folder)
            if record is None:
                continue
            try:
                self._restore(Path(folder), record)
                notify_shell(str(folder))
            except OSError as error:
                errors.append(f"{folder}：{error}")
        notify_shell()
        return errors

    def clear_all(self):
        errors = []
        for record in self.store.list_backups():
            folder = Path(record["display_path"])
            try:
                self._restore(folder, record)
                notify_shell(str(folder))
            except OSError as error:
                errors.append(f"{folder}：{error}")
        notify_shell()
        return errors

    def _restore(self, folder, record):
        if not folder.is_dir():
            self.store.delete_backup(folder)
            return
        ini_path = folder / "desktop.ini"
        if record["ini_existed"] and record["ini_content"] is not None:
            if ini_path.exists():
                _set_attributes(ini_path, (_get_attributes(ini_path) or 0) & ~0x7)
            ini_path.write_bytes(record["ini_content"])
            _set_attributes(ini_path, record["ini_attributes"])
        elif ini_path.exists():
            _set_attributes(ini_path, (_get_attributes(ini_path) or 0) & ~0x7)
            ini_path.unlink()
        _set_attributes(folder, record["folder_attributes"])
        self.store.delete_backup(folder)
