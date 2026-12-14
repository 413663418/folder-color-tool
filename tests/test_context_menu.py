import unittest
from pathlib import Path
from unittest.mock import MagicMock, patch

from folderheat.coloring import COLOR_ORDER
from folderheat.context_menu import (
    CLEAR_LABEL,
    MENU_TITLE,
    VERB_PREFIX,
    menu_structure,
    register_context_menu,
    verb_key,
)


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

    def test_flat_verbs_are_unique_and_live_under_directory_shell(self):
        prefix = ["python", "-m", "folderheat"]

        items = menu_structure(prefix)

        verbs = [item["verb"] for item in items]
        self.assertEqual(len(set(verbs)), 9)
        for item in items:
            self.assertTrue(item["verb"].startswith(VERB_PREFIX))
            self.assertEqual(verb_key(item["name"]).split("\\")[-1], item["verb"])
            self.assertTrue(
                verb_key(item["name"]).startswith(r"Software\Classes\Directory\shell")
            )
            self.assertIn('"%1"', item["command"])
            self.assertTrue(item["title"].startswith(MENU_TITLE))

    def test_register_creates_one_command_per_flat_verb(self):
        icons = {color: Path(color + ".ico") for color in COLOR_ORDER}
        with patch("folderheat.context_menu._remove_all") as remove, patch(
            "folderheat.context_menu.ensure_icons", return_value=icons
        ), patch("folderheat.context_menu.winreg.CreateKey") as create, patch(
            "folderheat.context_menu.winreg.SetValueEx"
        ) as set_value, patch("folderheat.context_menu.notify_shell"):
            key = MagicMock()
            create.return_value.__enter__.return_value = key
            items = register_context_menu(Path("icons"))

        remove.assert_called_once()
        self.assertEqual(len(items), 9)
        # 9 个顶层谓词键 + 9 个 command 子键
        self.assertEqual(create.call_count, 18)
        # 每个谓词写入 MUIVerb 与 Icon，每个 command 写入默认值
        self.assertEqual(set_value.call_count, 27)


if __name__ == "__main__":
    unittest.main()
