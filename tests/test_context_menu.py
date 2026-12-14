import unittest

from folderheat.coloring import COLOR_ORDER
from folderheat.context_menu import CLEAR_LABEL, MENU_TITLE, menu_structure


class ContextMenuTests(unittest.TestCase):
    def test_menu_structure_contains_colors_and_clear(self):
        prefix = ["python", "-m", "folderheat"]

        items = menu_structure(prefix)

        self.assertEqual(len(items), 9)
        self.assertEqual([item["name"] for item in items[:8]], COLOR_ORDER)
        self.assertEqual(items[-1]["name"], "clear")
        self.assertEqual(items[-1]["label"], CLEAR_LABEL)
        self.assertEqual(MENU_TITLE, "文件夹配色")

    def test_commands_end_with_folder_placeholder(self):
        prefix = ["C:\\Python310\\python.exe", "-m", "folderheat"]

        items = menu_structure(prefix)

        for item in items:
            self.assertTrue(item["command"].endswith('"%1"'))

    def test_color_command_contains_color_and_action(self):
        prefix = ["python", "-m", "folderheat"]

        red = menu_structure(prefix)[0]

        self.assertIn("--quick-color red", red["command"])
        self.assertEqual(red["label"], "红")

    def test_clear_command_contains_action(self):
        prefix = ["python", "-m", "folderheat"]

        clear = menu_structure(prefix)[-1]

        self.assertIn("--quick-clear", clear["command"])


if __name__ == "__main__":
    unittest.main()
