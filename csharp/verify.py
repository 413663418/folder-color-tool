"""Windows integration checks. Run after building."""

import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

project = Path(__file__).resolve().parent
exe = project / "bin/Release/net48/FolderHeat.CSharp.exe"
assert exe.exists()
with tempfile.TemporaryDirectory() as temp:
    base = Path(temp)
    target = base / "中文 路径"
    target.mkdir()
    other = base / "second"
    other.mkdir()
    ini = target / "desktop.ini"
    data = base / "test.json"
    icons = base / "icons"

    def run(*args, python=False):
        cmd = [sys.executable, "-m", "folderheat"] if python else [base / "app.exe"]
        subprocess.run(
            [*cmd, "--data", data, "--icons", icons, *args],
            cwd=project.parent / "python" if python else base,
            check=True,
            timeout=12,
        )

    (base / "app.exe").write_bytes(exe.read_bytes())
    for color in ["red", "blue", "orange", "yellow", "green", "purple", "pink", "gray"]:
        run("--quick-color", color, target)
        assert color + ".ico,0" in ini.read_text("utf16")
        assert (
            json.loads(data.read_text("utf8"))["backups"][os.path.normcase(target)][
                "color"
            ]
            == color
        )
    run("--quick-clear", target)
    assert not ini.exists()
    print("8 colors + clear OK", flush=True)
    original = "[.ShellClassInfo]\r\nInfoTip=保留\r\n".encode("utf16")
    ini.write_bytes(original)
    attrs = ini.stat().st_file_attributes, target.stat().st_file_attributes
    for first in (True, False):
        run("--quick-color", "red", target, python=first)
        run("--quick-color", "blue", target, python=not first)
        assert "InfoTip=保留" in ini.read_text("utf16")
        run("--quick-clear", target, python=not first)
        assert ini.read_bytes() == original
        assert attrs == (
            ini.stat().st_file_attributes,
            target.stat().st_file_attributes,
        )
    print("Python <-> C# OK", flush=True)
    run("--quick-color", "green", target)
    run("--quick-color", "pink", other)
    ini.unlink()
    run("--repair-icons")
    assert "green.ico" in ini.read_text("utf16")
    run("--clear-all")
    assert ini.read_bytes() == original and not (other / "desktop.ini").exists()
    assert not json.loads(data.read_text("utf8"))["backups"]
    print("repair + clear all OK")
