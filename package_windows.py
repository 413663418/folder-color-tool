"""在 Windows 上生成程序和不含用户数据的便携包。"""

import os
import subprocess
import sys
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

from folderheat import __version__
from folderheat.coloring import ensure_icons


def main():
    if sys.platform != "win32":
        raise SystemExit("请在 Windows 上打包。")
    os.chdir(Path(__file__).resolve().parent)
    icon = ensure_icons(Path("build/icons"))["blue"].resolve()
    name = "文件夹配色工具"
    subprocess.run(
        [
            sys.executable,
            "-m",
            "PyInstaller",
            "--noconfirm",
            "--clean",
            "--onefile",
            "--windowed",
            "--name",
            name,
            "--specpath",
            "build",
            "--icon",
            str(icon),
            str(Path("folderheat_launcher.py").resolve()),
        ],
        check=True,
    )
    archive = Path("dist") / f"folder-color-tool-v{__version__}-windows.zip"
    with ZipFile(archive, "w", compression=ZIP_DEFLATED) as package:
        for file in (Path("dist") / f"{name}.exe", Path("README.md"), Path("LICENSE")):
            package.write(file, file.name)
    print(archive)


if __name__ == "__main__":
    main()
