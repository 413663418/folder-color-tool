import ctypes
import os
import threading
import time
import unittest

from folderheat import folder_picker


def _find_dialogs(process_id):
    user32 = ctypes.windll.user32
    hits = []

    @ctypes.WINFUNCTYPE(ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p)
    def callback(hwnd, _lparam):
        owner = ctypes.c_ulong()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
        if owner.value == process_id:
            name = ctypes.create_unicode_buffer(64)
            user32.GetClassNameW(hwnd, name, 64)
            if name.value == "#32770":
                hits.append(hwnd)
        return True

    user32.EnumWindows(callback, 0)
    return hits


@unittest.skipUnless(os.name == "nt", "仅 Windows 支持原生对话框")
class FolderPickerTests(unittest.TestCase):
    def test_dialog_can_be_created_and_configured(self):
        ole32 = ctypes.windll.ole32
        ole32.CoInitializeEx(None, 2)
        try:
            dialog = folder_picker._create_dialog()
            try:
                folder_picker._configure(dialog, "配置测试")
            finally:
                folder_picker._release(dialog)
        finally:
            ole32.CoUninitialize()

    def test_cancel_returns_empty_list(self):
        process_id = ctypes.windll.kernel32.GetCurrentProcessId()
        user32 = ctypes.windll.user32

        def close_dialog():
            time.sleep(1.5)
            for _ in range(30):
                hits = _find_dialogs(process_id)
                if hits:
                    for hwnd in hits:
                        user32.PostMessageW(hwnd, 0x0010, 0, 0)
                    return
                time.sleep(0.5)

        threading.Thread(target=close_dialog, daemon=True).start()

        self.assertEqual(folder_picker.pick_folders(0, "取消测试", None), [])


if __name__ == "__main__":
    unittest.main()
