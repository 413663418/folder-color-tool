"""文件夹配色工具：通过图标为文件夹上色，并可一键还原。"""

from pathlib import Path

__version__ = "0.3.1"
APP_ICON = Path(__file__).with_name("app.ico")


def set_window_icon(window):
    """同时设置当前窗口和后续 Tk 窗口的标题栏图标。"""
    window.iconbitmap(default=str(APP_ICON))
    window.iconbitmap(str(APP_ICON))
