import tempfile
import unittest
from pathlib import Path

from folderheat.store import FolderStore


class StoreTests(unittest.TestCase):
    def setUp(self):
        artifact_root = Path(__file__).resolve().parents[1] / "artifacts" / "tests"
        artifact_root.mkdir(parents=True, exist_ok=True)
        self.temp = tempfile.TemporaryDirectory(dir=artifact_root)
        self.path = Path(self.temp.name) / "colored-folders.json"
        self.store = FolderStore(self.path)
        self.root = Path(self.temp.name) / "Root"
        self.root.mkdir()

    def tearDown(self):
        self.temp.cleanup()

    def test_window_preserves_menu_backup(self):
        menu = FolderStore(self.path)
        menu.save_backup(self.root, True, b"original", 6, 16)
        menu.set_color(self.root, "red")
        self.store.add_folders([self.root])
        self.assertEqual(self.store.color_of(self.root), "red")
        self.assertEqual(menu.backup(self.root)["ini_content"], b"original")

    def test_added_folders_are_deduplicated_and_persisted(self):
        first = self.root / "A"
        second = self.root / "B"
        first.mkdir()
        second.mkdir()

        self.assertEqual(len(self.store.add_folders([first, second, first])), 2)

        reopened = FolderStore(self.path)
        self.assertEqual(len(reopened.folders()), 2)

    def test_removed_folder_leaves_backup_untouched(self):
        folder = self.root / "A"
        folder.mkdir()
        self.store.add_folders([folder])
        self.store.save_backup(folder, False, None, None, 16)

        self.store.remove_folders([folder])

        self.assertEqual(self.store.folders(), [])
        self.assertIsNotNone(self.store.backup(folder))

    def test_backup_is_written_only_once(self):
        folder = self.root / "A"
        folder.mkdir()
        self.assertTrue(self.store.save_backup(folder, True, b"original", 32, 16))
        self.assertFalse(self.store.save_backup(folder, False, None, None, 0))

        record = self.store.backup(folder)
        self.assertEqual(record["ini_content"], b"original")
        self.assertTrue(record["ini_existed"])

    def test_color_is_stored_and_cleared(self):
        folder = self.root / "A"
        folder.mkdir()
        self.store.save_backup(folder, False, None, None, 16)

        self.store.set_color(folder, "red")
        self.assertEqual(self.store.color_of(folder), "red")

        self.store.delete_backup(folder)
        self.assertIsNone(self.store.color_of(folder))
        self.assertEqual(self.store.list_backups(), [])


if __name__ == "__main__":
    unittest.main()
