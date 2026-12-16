import io
import json
import sys
import tempfile
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path
from unittest.mock import Mock, patch

from folderheat.__main__ import build_parser, main, repair_icons, report_errors
from folderheat.coloring import _decode_ini
from folderheat.paths import canonical_path


class CommandLineTests(unittest.TestCase):
    def test_register_menu(self):
        with patch("folderheat.__main__.register_context_menu") as register:
            self.assertEqual(main(["--register-menu", "--icons", "icons"]), 0)
            register.assert_called_once_with(Path("icons"))

    def test_help_formats_environment_variable_percent_signs(self):
        help_text = build_parser().format_help()

        self.assertIn("%LOCALAPPDATA%", help_text)
        self.assertIn("--repair-icons", help_text)

    def test_repair_icons_reports_success(self):
        colorizer = Mock()
        colorizer.repair_icon_paths.return_value = (2, [])
        output = io.StringIO()

        with redirect_stdout(output):
            exit_code = repair_icons(colorizer)

        self.assertEqual(exit_code, 0)
        self.assertIn("修正 2 个", output.getvalue())

    def test_repair_icons_reports_failures_and_returns_nonzero(self):
        colorizer = Mock()
        colorizer.repair_icon_paths.return_value = (0, ["D:\\A：失败"])
        output = io.StringIO()
        errors = io.StringIO()

        with redirect_stdout(output), redirect_stderr(errors):
            exit_code = repair_icons(colorizer)

        self.assertEqual(exit_code, 1)
        self.assertIn("1 项失败", output.getvalue())
        self.assertIn("D:\\A：失败", errors.getvalue())

    def test_quick_color_writes_icon_without_gui(self):
        with tempfile.TemporaryDirectory() as temp:
            base = Path(temp)
            folder = base / "A"
            folder.mkdir()
            output = io.StringIO()

            with redirect_stdout(output):
                exit_code = main(
                    [
                        "--data",
                        str(base / "store.json"),
                        "--icons",
                        str(base / "icons"),
                        "--quick-color",
                        "red",
                        str(folder),
                    ]
                )

            self.assertEqual(exit_code, 0)
            ini = _decode_ini((folder / "desktop.ini").read_bytes())
            self.assertIn("red.ico", ini)
            data = json.loads((base / "store.json").read_text(encoding="utf-8"))
            key = canonical_path(folder)
            self.assertEqual(data["backups"][key]["color"], "red")

    def test_report_errors_only_pops_dialog_in_frozen_build(self):
        errors = io.StringIO()
        with patch("folderheat.__main__.show_error_dialog") as dialog:
            with redirect_stderr(errors):
                report_errors(["D:\\A：拒绝访问"])
            dialog.assert_not_called()

            with patch.object(sys, "frozen", True, create=True):
                with redirect_stderr(errors):
                    report_errors(["D:\\A：拒绝访问"])
                    report_errors([])
        dialog.assert_called_once_with("D:\\A：拒绝访问")
        self.assertIn("拒绝访问", errors.getvalue())

    def test_quick_color_reports_failure_in_frozen_build(self):
        with tempfile.TemporaryDirectory() as temp:
            base = Path(temp)
            with patch("folderheat.__main__.show_error_dialog") as dialog:
                with patch.object(sys, "frozen", True, create=True):
                    with redirect_stdout(io.StringIO()), redirect_stderr(io.StringIO()):
                        exit_code = main(
                            [
                                "--data",
                                str(base / "store.json"),
                                "--icons",
                                str(base / "icons"),
                                "--quick-color",
                                "red",
                                str(base / "Missing"),
                            ]
                        )

            self.assertEqual(exit_code, 1)
            dialog.assert_called_once()
            self.assertIn("文件夹不存在", dialog.call_args[0][0])
            self.assertFalse((base / "store.json").exists())


if __name__ == "__main__":
    unittest.main()
