import unittest
from pathlib import Path
from unittest.mock import patch

from folderheat.__main__ import main
from folderheat.coloring import COLOR_ORDER
from folderheat.context_menu import register_context_menu


class ContextMenuTests(unittest.TestCase):
    def test_register_command(self):
        with (
            patch(
                "folderheat.context_menu.winreg.OpenKey", side_effect=FileNotFoundError
            ),
            patch("folderheat.context_menu._send_to"),
            patch("folderheat.context_menu._remove_all") as remove,
            patch(
                "folderheat.context_menu.ensure_icons",
                return_value={c: Path(c + ".ico") for c in COLOR_ORDER},
            ),
            patch("folderheat.context_menu.winreg.CreateKey") as create,
            patch("folderheat.context_menu.winreg.SetValueEx") as write,
            patch("folderheat.context_menu.notify_shell"),
        ):
            register_context_menu(Path("icons"))
        remove.assert_called_once()
        self.assertEqual(create.call_count, 19)
        self.assertEqual(create.call_args.args[1], "command")
        commands = [c.args[-1] for c in write.call_args_list if c.args[1] is None]
        self.assertEqual(len(commands), 9)
        for cmd, color in zip(commands, COLOR_ORDER):
            self.assertTrue(cmd.endswith(f' --quick-color {color} "%1"'))
        self.assertTrue(commands[-1].endswith(' --quick-clear "%1"'))

    def test_store_pointer(self):
        import tempfile

        from folderheat.context_menu import menu_store

        with tempfile.TemporaryDirectory() as directory:
            pointer = Path(directory) / "portable-store.txt"
            with patch("folderheat.context_menu._store_pointer", return_value=pointer):
                self.assertEqual(
                    menu_store(), pointer.with_name("colored-folders.json")
                )
                data = Path(directory) / "便携版" / "colored-folders.json"
                pointer.write_text(str(data), encoding="utf-8")
                self.assertEqual(menu_store(), data)

    def test_system_actions_use_user_store(self):
        with (
            patch("folderheat.__main__.menu_store", return_value=Path("account.json")),
            patch("folderheat.__main__.FolderStore") as store,
            patch("folderheat.__main__.Colorizer") as colorizer,
        ):
            colorizer.return_value.clear.return_value = []
            self.assertEqual(main(["--system-action", "--quick-clear", "sample"]), 0)
            store.assert_called_once_with(Path("account.json"))

    def run_picker(self, choice):
        with (
            patch.object(Path, "is_dir", return_value=True),
            patch("folderheat.__main__.choose_color", return_value=choice),
            patch("folderheat.__main__.Colorizer") as cls,
        ):
            obj = cls.return_value
            obj.apply.return_value = obj.clear.return_value = []
            self.assertEqual(main(["--pick-color", "中文 测试"]), 0)
            return obj

    def test_cancel(self):
        obj = self.run_picker(None)
        obj.apply.assert_not_called()
        obj.clear.assert_not_called()

    def test_colors(self):
        for color in COLOR_ORDER:
            self.run_picker(color).apply.assert_called_once_with(
                [Path("中文 测试")], color
            )

    def test_clear(self):
        self.run_picker("clear").clear.assert_called_once_with([Path("中文 测试")])
