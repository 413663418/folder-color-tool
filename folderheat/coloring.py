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


SHCNE_UPDATEDIR = 0x00001000
SHCNE_UPDATEITEM = 0x00002000
SHCNE_ASSOCCHANGED = 0x08000000
SHCNF_PATHW = 0x0002
SHCNF_FLUSH = 0x1000


def notify_shell(path=None):
    """通知资源管理器重读配置并发起图标缓存重建。

    传文件夹路径时，针对 desktop.ini 与目录本身各发一次更新事件；
    无论是否有具体路径，都补一次全局 SHCNE_ASSOCCHANGED。
    """
    if os.name != "nt":
        return
    shell32 = ctypes.windll.shell32
    if path is not None:
        folder = Path(path)
        flags = SHCNF_PATHW | SHCNF_FLUSH
        # 目录本身、目录的 desktop.ini、以及父目录各通知一次，
        # 只通知 desktop.ini 时已打开的资源管理器窗口往往不会重画图标
        shell32.SHChangeNotify(
            SHCNE_UPDATEITEM, flags, ctypes.c_wchar_p(str(folder / "desktop.ini")), None
        )
        shell32.SHChangeNotify(
            SHCNE_UPDATEITEM, flags, ctypes.c_wchar_p(str(folder)), None
        )
        shell32.SHChangeNotify(
            SHCNE_UPDATEDIR, flags, ctypes.c_wchar_p(str(folder)), None
        )
        shell32.SHChangeNotify(
            SHCNE_UPDATEDIR, flags, ctypes.c_wchar_p(str(folder.parent)), None
        )
    shell32.SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_FLUSH, None, None)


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


def read_icon_resource(folder):
    """读取 desktop.ini 当前的 IconResource 值；文件不存在或无法解析时返回 None。"""
    ini_path = Path(folder) / "desktop.ini"
    if not ini_path.exists():
        return None
    parser = configparser.RawConfigParser()
    parser.optionxform = str
    try:
        parser.read_string(_decode_ini(ini_path.read_bytes()))
    except (OSError, configparser.Error):
        return None
    return parser.get(".ShellClassInfo", "IconResource", fallback=None)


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
        applied = 0
        for folder in folders:
            folder = Path(folder)
            had_backup = self.store.backup(folder) is not None
            try:
                self._apply_one(folder, icons[color], color)
                notify_shell(str(folder))
                applied += 1
            except (OSError, configparser.Error) as error:
                errors.append(f"{folder}：{error}")
                # 首次着色失败时不留下「有备份、却没上色」的半条记录
                if not had_backup:
                    record = self.store.backup(folder)
                    if record is not None and record["color"] is None:
                        self.store.delete_backup(folder)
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
            # 删除后重建，等价于用户先「清除颜色」再上色：
            # 只有桌面配置文件被真正重建，资源管理器才会重新绑定图标
            _set_attributes(ini_path, (_get_attributes(ini_path) or 0) & ~0x7)
            try:
                ini_path.unlink()
            except FileNotFoundError:
                pass
        ini_path.write_text(output.getvalue(), encoding="utf-16")
        # 先清掉只读再设回：属性变化会强制资源管理器重新读取文件夹配置，
        # 否则已经打开的窗口会一直显示旧图标（换色不生效的根因）
        attributes = _get_attributes(folder) or 0
        _set_attributes(folder, attributes & ~0x1)
        _set_attributes(folder, attributes | 0x1)
        _set_attributes(ini_path, 0x2 | 0x4 | 0x20)
        # 资源管理器的文件夹图标缓存按目录时间戳判断是否失效，
        # 只改 desktop.ini 内容时它不会重画图标，这里刷新目录时间强制失效
        os.utime(folder, None)
        self.store.set_color(folder, color)

    def clear(self, folders):
        errors = []
        cleared = 0
        for folder in folders:
            record = self.store.backup(folder)
            if record is None:
                continue
            try:
                self._restore(Path(folder), record)
                notify_shell(str(folder))
                cleared += 1
            except OSError as error:
                errors.append(f"{folder}：{error}")
        notify_shell()
        return errors

    def clear_all(self):
        errors = []
        cleared = 0
        for record in self.store.list_backups():
            folder = Path(record["display_path"])
            try:
                self._restore(folder, record)
                notify_shell(str(folder))
                cleared += 1
            except OSError as error:
                errors.append(f"{folder}：{error}")
        notify_shell()
        return errors

    def repair_icon_paths(self):
        """把已着色文件夹的 IconResource 重写为当前图标目录。

        desktop.ini 里记录的是图标绝对路径，工具目录一旦移动或改名，
        已着色文件夹的图标就会集体失效。重新 apply 会沿用已有备份，
        因此不会覆盖首次着色时记录的原始状态。返回 (修正数, 错误列表)。
        """
        icons = ensure_icons(self.icon_directory)
        expected = {color: f"{icons[color].resolve()},0" for color in PALETTE}
        errors = []
        repaired = 0
        for record in self.store.list_backups():
            color = record.get("color")
            if color not in PALETTE:
                continue
            folder = Path(record["display_path"])
            if not folder.is_dir():
                continue
            if read_icon_resource(folder) == expected[color]:
                continue
            try:
                self._apply_one(folder, icons[color], color)
                notify_shell(str(folder))
                repaired += 1
            except (OSError, configparser.Error) as error:
                errors.append(f"{folder}：{error}")
        if repaired:
            notify_shell()
        return repaired, errors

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
        if record["folder_attributes"] is not None:
            current = _get_attributes(folder) or 0
            _set_attributes(folder, current ^ 0x1)
            _set_attributes(folder, record["folder_attributes"])
        os.utime(folder, None)
        self.store.delete_backup(folder)
