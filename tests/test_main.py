import io
import unittest
from contextlib import redirect_stderr, redirect_stdout
from unittest.mock import Mock

from folderheat.__main__ import build_parser, repair_icons


class CommandLineTests(unittest.TestCase):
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


if __name__ == "__main__":
    unittest.main()
