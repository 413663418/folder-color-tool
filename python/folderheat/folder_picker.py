"""调用 Windows 原生文件夹选择框，并支持一次多选。"""

import ctypes
import os
from ctypes import POINTER, byref, c_long, c_uint32, c_void_p, c_wchar_p

HRESULT = c_long

FOS_PICKFOLDERS = 0x20
FOS_FORCEFILESYSTEM = 0x40
FOS_ALLOWMULTISELECT = 0x200
SIGDN_FILESYSPATH = 0x80058000
CLSCTX_INPROC_SERVER = 0x1
COINIT_APARTMENTTHREADED = 0x2

CLSID_FILE_OPEN_DIALOG = "{DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7}"
IID_FILE_OPEN_DIALOG = "{d57c7288-d4ad-4768-be02-9d969532d960}"
IID_SHELL_ITEM = "{43826d1e-e718-42ee-bc55-a1e261c37bfe}"


class GUID(ctypes.Structure):
    _fields_ = [
        ("Data1", ctypes.c_ulong),
        ("Data2", ctypes.c_ushort),
        ("Data3", ctypes.c_ushort),
        ("Data4", ctypes.c_ubyte * 8),
    ]


def _guid(text):
    guard = ctypes.windll.ole32.CLSIDFromString
    guard.argtypes = [c_wchar_p, POINTER(GUID)]
    guard.restype = HRESULT
    guid = GUID()
    if guard(text, byref(guid)) < 0:
        raise OSError(f"GUID 解析失败：{text}")
    return guid


def _method(pointer, index, restype, *argtypes):
    table = ctypes.cast(pointer, POINTER(POINTER(c_void_p))).contents
    entry = table[index]
    address = entry if isinstance(entry, int) else ctypes.cast(entry, c_void_p).value
    return ctypes.WINFUNCTYPE(restype, c_void_p, *argtypes)(address)


def _release(pointer):
    if pointer:
        _method(pointer, 2, ctypes.c_ulong)(pointer)


def _check(result, action):
    if result < 0:
        raise OSError(f"{action}失败（HRESULT=0x{result & 0xFFFFFFFF:08X}）")


def _create_dialog():
    ole32 = ctypes.windll.ole32
    ole32.CoCreateInstance.argtypes = [
        POINTER(GUID),
        c_void_p,
        c_uint32,
        POINTER(GUID),
        POINTER(c_void_p),
    ]
    ole32.CoCreateInstance.restype = HRESULT
    dialog = c_void_p()
    hr = ole32.CoCreateInstance(
        byref(_guid(CLSID_FILE_OPEN_DIALOG)),
        None,
        CLSCTX_INPROC_SERVER,
        byref(_guid(IID_FILE_OPEN_DIALOG)),
        byref(dialog),
    )
    _check(hr, "创建文件夹选择对话框")
    return dialog


def _configure(dialog, title):
    options = c_uint32()
    _check(
        _method(dialog, 10, HRESULT, POINTER(c_uint32))(dialog, byref(options)),
        "读取选项",
    )
    _check(
        _method(dialog, 9, HRESULT, c_uint32)(
            dialog,
            options.value
            | FOS_PICKFOLDERS
            | FOS_ALLOWMULTISELECT
            | FOS_FORCEFILESYSTEM,
        ),
        "设置选项",
    )
    _check(_method(dialog, 17, HRESULT, c_wchar_p)(dialog, title), "设置标题")


def _set_initial_folder(dialog, path):
    shell32 = ctypes.windll.shell32
    shell32.SHCreateItemFromParsingName.argtypes = [
        c_wchar_p,
        c_void_p,
        POINTER(GUID),
        POINTER(c_void_p),
    ]
    shell32.SHCreateItemFromParsingName.restype = HRESULT
    item = c_void_p()
    hr = shell32.SHCreateItemFromParsingName(
        str(path), None, byref(_guid(IID_SHELL_ITEM)), byref(item)
    )
    if hr < 0 or not item:
        return
    try:
        _method(dialog, 12, HRESULT, c_void_p)(dialog, item)
    finally:
        _release(item)


def _collect_paths(dialog):
    array = c_void_p()
    try:
        _check(
            _method(dialog, 27, HRESULT, POINTER(c_void_p))(dialog, byref(array)),
            "读取选择结果",
        )
        count = c_uint32()
        _check(
            _method(array, 7, HRESULT, POINTER(c_uint32))(array, byref(count)),
            "统计结果数量",
        )
        get_item = _method(array, 8, HRESULT, c_uint32, POINTER(c_void_p))
        paths = []
        for index in range(count.value):
            item = c_void_p()
            if get_item(array, index, byref(item)) < 0 or not item:
                continue
            try:
                name = c_wchar_p()
                display = _method(item, 5, HRESULT, c_uint32, POINTER(c_wchar_p))
                if display(item, SIGDN_FILESYSPATH, byref(name)) >= 0 and name.value:
                    paths.append(name.value)
            finally:
                _release(item)
        return paths
    finally:
        _release(array)


def pick_folders(owner=0, title="选择文件夹（可多选）", initial_dir=None):
    """弹出系统原生文件夹对话框，返回所选的多个文件夹路径。"""
    if os.name != "nt":
        raise OSError("仅支持 Windows")
    ole32 = ctypes.windll.ole32
    ole32.CoInitializeEx.argtypes = [c_void_p, c_uint32]
    ole32.CoInitializeEx.restype = HRESULT
    initialized = ole32.CoInitializeEx(None, COINIT_APARTMENTTHREADED) >= 0
    dialog = c_void_p()
    try:
        dialog = _create_dialog()
        _configure(dialog, title)
        if initial_dir and os.path.isdir(initial_dir):
            _set_initial_folder(dialog, initial_dir)
        result = _method(dialog, 3, HRESULT, c_void_p)(
            dialog, c_void_p(int(owner or 0))
        )
        if result < 0:
            return []
        return _collect_paths(dialog)
    finally:
        _release(dialog)
        if initialized:
            ole32.CoUninitialize()
