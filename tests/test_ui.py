import tempfile
import tkinter as tk
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

from folderheat.coloring import Colorizer
from folderheat.store import FolderStore
from folderheat.ui import FolderColorApp


class UIColoringTests(unittest.TestCase):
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
        refresher = patch("folderheat.coloring.refresh_icon_cache")
        refresher.start()
        self.addCleanup(refresher.stop)
        self.window = tk.Tk()
        self.window.withdraw()
        self.app = FolderColorApp(self.window, self.store, self.colorizer)

    def tearDown(self):
        try:
            self.window.destroy()
        except tk.TclError:
            pass
        self.temp.cleanup()

    def test_rows_show_each_added_folder(self):
        self.store.add_folders([self.folder_a, self.folder_b])
        self.app.reload()

        self.assertEqual(len(self.app.tree.get_children()), 2)

    def test_palette_click_applies_color_to_selected_rows(self):
        self.store.add_folders([self.folder_a, self.folder_b])
        self.app.reload()
        self.app.tree.selection_set([str(self.folder_a), str(self.folder_b)])

        self.app.apply_color("red")

        self.assertEqual(self.store.color_of(self.folder_a), "red")
        self.assertEqual(self.store.color_of(self.folder_b), "red")
        self.assertEqual(self.app.tree.set(str(self.folder_a), "state"), "已着色")

    def test_clear_selected_and_clear_all(self):
        self.store.add_folders([self.folder_a, self.folder_b])
        self.app.reload()
        self.app.tree.selection_set([str(self.folder_a)])
        self.app.apply_color("blue")

        self.app.clear_selected()
        self.assertIsNone(self.store.color_of(self.folder_a))

        self.app.tree.selection_set([str(self.folder_b)])
        self.app.apply_color("green")
        with patch("folderheat.ui.messagebox.askyesno", return_value=True):
            self.app.clear_all()

        self.assertEqual(self.store.list_backups(), [])
        self.assertEqual(self.app.tree.set(str(self.folder_b), "state"), "未着色")

    def test_marquee_selects_rows_inside_drag_area(self):
        folders = []
        for index in range(4):
            folder = Path(self.temp.name) / f"F{index}"
            folder.mkdir()
            folders.append(folder)
        self.store.add_folders(folders)
        self.app.reload()
        rows = {
            str(folder): (0, index * 24, 200, 24)
            for index, folder in enumerate(folders)
        }

        with patch.object(self.app.tree, "bbox", side_effect=lambda iid: rows.get(iid)):
            with patch.object(self.app.tree, "identify_region", return_value="cell"):
                self.app._marquee_start(SimpleNamespace(x=10, y=30))
                self.app._marquee_drag(SimpleNamespace(x=40, y=60))
                self.app._marquee_end()

        self.assertEqual(
            set(self.app.tree.selection()), {str(folders[1]), str(folders[2])}
        )

    def test_clear_with_empty_selection_does_nothing(self):
        self.store.add_folders([self.folder_a])
        self.app.reload()

        with patch("folderheat.ui.messagebox.showinfo") as showinfo:
            self.app.clear_selected()

        showinfo.assert_called_once()


if __name__ == "__main__":
    unittest.main()
