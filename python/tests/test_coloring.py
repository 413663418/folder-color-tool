import ctypes
import os
import stat
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from folderheat.coloring import (
    SHCNE_ATTRIBUTES,
    SHCNE_UPDATEDIR,
    SHCNE_UPDATEITEM,
    Colorizer,
    _decode_ini,
    notify_shell,
    read_icon_resource,
)
from folderheat.store import FolderStore


class ColorizerTests(unittest.TestCase):
    def setUp(self):
        artifact_root = Path(__file__).resolve().parents[1] / "artifacts" / "tests"
        artifact_root.mkdir(parents=True, exist_ok=True)
        self.temp = tempfile.TemporaryDirectory(dir=artifact_root)
        base = Path(self.temp.name)
        self.store = FolderStore(base / "store.json")
        self.colorizer = Colorizer(self.store, base / "icons")
        self.folder_a = base / "A"
        self.folder_b = base / "B"
        self.folder_a.mkdir()
        self.folder_b.mkdir()

    def tearDown(self):
        self.temp.cleanup()

    @staticmethod
    def _ini_text(folder):
        return _decode_ini((folder / "desktop.ini").read_bytes())

    def test_apply_single_folder_writes_icon(self):
        errors = self.colorizer.apply([self.folder_a], "red")

        self.assertEqual(errors, [])
        self.assertIn("IconResource=", self._ini_text(self.folder_a))
        self.assertEqual(self.store.color_of(self.folder_a), "red")

    def test_apply_batch_folder_sets_each_color(self):
        errors = self.colorizer.apply([self.folder_a, self.folder_b], "blue")

        self.assertEqual(errors, [])
        self.assertEqual(self.store.color_of(self.folder_a), "blue")
        self.assertEqual(self.store.color_of(self.folder_b), "blue")
        self.assertIn("blue.ico", self._ini_text(self.folder_b))

    def test_reapply_keeps_original_backup_and_user_settings(self):
        ini = self.folder_a / "desktop.ini"
        ini.write_bytes(b"[.ShellClassInfo]\r\nInfoTip=Keep me\r\n")

        self.colorizer.apply([self.folder_a], "red")
        self.colorizer.apply([self.folder_a], "green")

        self.assertEqual(self.store.color_of(self.folder_a), "green")
        self.assertIn("InfoTip=Keep me", self._ini_text(self.folder_a))
        self.assertEqual(
            self.store.backup(self.folder_a)["ini_content"],
            b"[.ShellClassInfo]\r\nInfoTip=Keep me\r\n",
        )

    def test_clear_restores_original_desktop_ini(self):
        ini = self.folder_a / "desktop.ini"
        original = b"[.ShellClassInfo]\r\nInfoTip=Keep me\r\n"
        ini.write_bytes(original)
        self.colorizer.apply([self.folder_a], "red")

        errors = self.colorizer.clear([self.folder_a])

        self.assertEqual(errors, [])
        self.assertEqual(ini.read_bytes(), original)
        self.assertIsNone(self.store.backup(self.folder_a))

    def test_clear_removes_generated_desktop_ini(self):
        self.colorizer.apply([self.folder_a], "orange")

        errors = self.colorizer.clear([self.folder_a])

        self.assertEqual(errors, [])
        self.assertFalse((self.folder_a / "desktop.ini").exists())

    def test_clear_batch_and_clear_all(self):
        self.colorizer.apply([self.folder_a], "red")
        self.colorizer.apply([self.folder_b], "purple")

        self.assertEqual(self.colorizer.clear([self.folder_a]), [])
        self.assertIsNone(self.store.color_of(self.folder_a))
        self.assertEqual(self.store.color_of(self.folder_b), "purple")

        self.assertEqual(self.colorizer.clear_all(), [])
        self.assertIsNone(self.store.color_of(self.folder_b))
        self.assertEqual(self.store.list_backups(), [])

    def test_clear_ignores_folder_without_backup(self):
        ini = self.folder_a / "desktop.ini"
        ini.write_bytes(b"[.ShellClassInfo]\r\nInfoTip=Not ours\r\n")

        errors = self.colorizer.clear([self.folder_a])

        self.assertEqual(errors, [])
        self.assertTrue(ini.exists())

    def test_missing_folder_is_reported_and_record_dropped(self):
        errors = self.colorizer.apply([self.folder_a], "red")
        self.assertEqual(errors, [])
        (self.folder_a / "desktop.ini").unlink()
        os.chmod(self.folder_a, stat.S_IWRITE)
        self.folder_a.rmdir()

        self.assertEqual(self.colorizer.clear([self.folder_a]), [])
        self.assertIsNone(self.store.backup(self.folder_a))

        missing_errors = self.colorizer.apply([self.folder_a], "red")

        self.assertEqual(len(missing_errors), 1)
        self.assertIn("文件夹不存在", missing_errors[0])

    @unittest.skipUnless(os.name == "nt", "Windows 文件属性验证")
    def test_readonly_attribute_is_removed_after_clear(self):
        original_attributes = ctypes.windll.kernel32.GetFileAttributesW(
            str(self.folder_a)
        )

        self.colorizer.apply([self.folder_a], "green")
        self.assertTrue(
            ctypes.windll.kernel32.GetFileAttributesW(str(self.folder_a)) & 0x1
        )

        self.assertEqual(self.colorizer.clear([self.folder_a]), [])
        self.assertEqual(
            ctypes.windll.kernel32.GetFileAttributesW(str(self.folder_a)),
            original_attributes,
        )

    def test_refresh_only_matching_explorer(self):
        from unittest.mock import Mock

        from folderheat.coloring import refresh_views

        matching, other = Mock(), Mock()
        matching.FullName = other.FullName = "explorer.exe"
        matching.Document.Folder.Self.Path = str(self.folder_a.parent)
        other.Document.Folder.Self.Path = str(self.folder_a)
        with patch("win32com.client.Dispatch") as dispatch:
            dispatch.return_value.Windows.return_value = [other, matching]
            refresh_views([self.folder_a, self.folder_a])
        matching.Refresh.assert_called_once()
        other.Refresh.assert_not_called()

    def test_notify_shell_sends_path_events_with_unicode_flags(self):
        with patch(
            "folderheat.coloring.ctypes.windll.shell32.SHChangeNotify"
        ) as notify:
            notify_shell(self.folder_a)

        calls = notify.call_args_list
        self.assertEqual(
            [c.args[0] for c in calls],
            [SHCNE_ATTRIBUTES, SHCNE_UPDATEITEM, SHCNE_UPDATEDIR],
        )
        # SDK 数值独立校验，避免测试与实现共用同一个错误常量。
        self.assertEqual([c.args[1] for c in calls], [0x1005] * 3)
        self.assertEqual(
            [c.args[2].value for c in calls],
            [str(self.folder_a)] * 2 + [str(self.folder_a.parent)],
        )

    def test_apply_updates_folder_timestamp_to_invalidate_icon_cache(self):
        before = self.folder_a.stat().st_mtime

        self.colorizer.apply([self.folder_a], "red")

        self.assertGreater(self.folder_a.stat().st_mtime, before)

    def test_apply_drops_new_backup_when_write_fails(self):
        with patch(
            "folderheat.coloring._set_attributes", side_effect=OSError("denied")
        ):
            errors = self.colorizer.apply([self.folder_a], "red")

        self.assertEqual(len(errors), 1)
        self.assertIsNone(self.store.backup(self.folder_a))

    def test_apply_keeps_existing_backup_when_write_fails(self):
        self.colorizer.apply([self.folder_a], "red")

        with patch(
            "folderheat.coloring._set_attributes", side_effect=OSError("denied")
        ):
            errors = self.colorizer.apply([self.folder_a], "blue")

        self.assertEqual(len(errors), 1)
        self.assertEqual(self.store.color_of(self.folder_a), "red")

    def test_read_icon_resource_returns_none_when_unreadable(self):
        with patch.object(Path, "read_bytes", side_effect=PermissionError("denied")):
            self.assertIsNone(read_icon_resource(self.folder_a))

    def test_repair_icon_paths_rewrites_stale_path_after_move(self):
        ini = self.folder_a / "desktop.ini"
        original = b"[.ShellClassInfo]\r\nInfoTip=Keep me\r\n"
        ini.write_bytes(original)
        self.colorizer.apply([self.folder_a], "red")

        # 模拟工具目录移动：换一个图标目录重新构造 Colorizer
        moved = Colorizer(self.store, Path(self.temp.name) / "moved-icons")
        with patch("folderheat.coloring.notify_shell"):
            repaired, errors = moved.repair_icon_paths()

        self.assertEqual(errors, [])
        self.assertEqual(repaired, 1)
        self.assertIn("moved-icons", read_icon_resource(self.folder_a))
        self.assertIn("InfoTip=Keep me", self._ini_text(self.folder_a))
        self.assertEqual(self.store.backup(self.folder_a)["ini_content"], original)

    def test_repair_icon_paths_skips_folders_already_pointing_to_current_icons(self):
        self.colorizer.apply([self.folder_a], "red")

        repaired, errors = self.colorizer.repair_icon_paths()

        self.assertEqual((repaired, errors), (0, []))

    def test_windows_reads_icon_setting(self):
        with patch("folderheat.coloring.notify_shell"):
            self.colorizer.apply([self.folder_a], "pink")

        buffer = ctypes.create_unicode_buffer(2048)
        length = ctypes.windll.kernel32.GetPrivateProfileStringW(
            ".ShellClassInfo",
            "IconResource",
            "",
            buffer,
            len(buffer),
            str(self.folder_a / "desktop.ini"),
        )

        self.assertGreater(length, 0)
        self.assertTrue(buffer.value.endswith("pink.ico,0"), buffer.value)


if __name__ == "__main__":
    unittest.main()
