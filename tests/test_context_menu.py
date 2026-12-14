import unittest
from pathlib import Path
from unittest.mock import MagicMock, patch

from folderheat.coloring import COLOR_ORDER
from folderheat.context_menu import (
    CLEAR_LABEL,
    MENU_CLASS_ROOT,
    MENU_TITLE,
    child_key,
    menu_structure,
    register_context_menu,
)


class ContextMenuTests(unittest.TestCase):
    def test_menu_structure_contains_colors_and_clear(self):
        items = menu_structure()

        self.assertEqual(len(items), 9)
        self.assertEqual([item["name"] for item in items[:8]], COLOR_ORDER)
        self.assertEqual(items[-1]["name"], "clear")
        self.assertEqual(items[-1]["label"], CLEAR_LABEL)
        self.assertEqual(MENU_TITLE, "文件夹配色")

    def test_commands_end_with_folder_placeholder(self):
        for item in menu_structure():
            self.assertTrue(item["command"].endswith('"%1"'), item["command"])

    def test_color_command_contains_color_and_action(self):
        red = menu_structure()[0]

        self.assertIn("--quick-color red", red["command"])
        self.assertEqual(red["label"], "红")

    def test_clear_command_contains_action(self):
        self.assertIn("--quick-clear", menu_structure()[-1]["command"])

    def test_child_verbs_live_under_menu_class(self):
        items = menu_structure()
        verbs = [item["verb"] for item in items]

        self.assertEqual(len(set(verbs)), 9)
        for item in items:
            self.assertEqual(child_key(item["name"]).split("\\")[-1], item["verb"])
            self.assertTrue(child_key(item["name"]).startswith(MENU_CLASS_ROOT))

    def test_register_creates_parent_and_nine_children(self):
        icons = {color: Path(color + ".ico") for color in COLOR_ORDER}
        icons["gray"] = Path("gray.ico")
        written = []

        with patch("folderheat.context_menu._remove_all") as remove, patch(
            "folderheat.context_menu.ensure_icons", return_value=icons
        ), patch("folderheat.context_menu.winreg.CreateKey") as create, patch(
            "folderheat.context_menu.winreg.SetValueEx",
            side_effect=lambda _key, name, *rest: written.append(name),
        ), patch("folderheat.context_menu.notify_shell"):
            create.return_value.__enter__.return_value = MagicMock()
            items = register_context_menu(Path("icons"))

        remove.assert_called_once()
        self.assertEqual(len(items), 9)
        # 1 个父菜单键 + 9 个子菜单键 + 9 个 command 子键
        self.assertEqual(create.call_count, 19)
        self.assertEqual(written.count("MUIVerb"), 10)
        self.assertEqual(written.count("Icon"), 10)
        self.assertEqual(written.count(None), 9)


if __name__ == "__main__":
    unittest.main()
