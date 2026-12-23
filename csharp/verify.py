"""Windows integration checks. Run after building."""

import json
import os
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

from PIL import Image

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
    assert json.loads(data.read_text("utf8"))["folders"] == [str(target)]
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
    photo = base / "透明 图片.png"
    Image.new("RGBA", (320, 160), (20, 100, 60, 128)).save(photo)
    run("--quick-color", "red", target)
    run("--quick-image", photo, target)
    run("--quick-image", photo, other)
    assert json.loads(data.read_text("utf8"))["folders"] == [str(target), str(other)]
    photo.unlink()
    icon, = (base / "pictures").glob("*.ico")
    with Image.open(icon) as image:
        assert len(image.ico.sizes()) == 8
        assert image.size == (256, 256)
        assert image.getpixel((128, 0))[3] == 0
        assert image.getpixel((128, 128))[3] == 128
    archive = base / "portable.zip"
    run("--export", archive)
    with zipfile.ZipFile(archive) as z:
        assert z.testzip() is None
        assert "pictures/" + icon.name in z.namelist()
    original_data, original_icons = data, icons
    data = base / "imported" / "test.json"
    icons = base / "imported" / "icons"
    run("--import", archive)
    assert (data.parent / "pictures" / icon.name).read_bytes() == icon.read_bytes()
    imported = json.loads(data.read_text("utf8"))
    assert len(imported["backups"]) == 2
    imported["backups"][os.path.normcase(target)]["color"] = "green"
    data.write_text(json.dumps(imported), encoding="utf8")
    before = ini.read_bytes()
    run("--import", archive)
    assert json.loads(data.read_text("utf8")) == imported
    assert ini.read_bytes() == before
    data, icons = original_data, original_icons
    print("ZIP export + import + conflict protection OK", flush=True)
    ini.unlink()
    run("--repair-icons")
    assert icon.name in ini.read_text("utf16")
    run("--quick-clear", other)
    assert icon.exists(), "shared icon was removed"
    run("--quick-color", "blue", target)
    assert not icon.exists(), "unused icon was retained"
    run("--quick-clear", target)
    assert ini.read_bytes() == original
    for ext in ("jpg", "bmp", "gif", "ico"):
        source = photo.with_suffix("." + ext)
        Image.new("RGB", (256, 256), "orange").save(source)
        run("--quick-image", source, target)
        assert "img-" in ini.read_text("utf16")
    run("--quick-clear", target)
    assert ini.read_bytes() == original
    print("pictures + repair + restore OK", flush=True)
    run("--quick-image", source, target)
    cache = base / "pictures"
    shared, = cache.glob("*.ico")
    saved = ini.read_bytes()
    other_ini = other / "desktop.ini"
    other_ini.write_bytes(saved)
    run("--quick-color", "red", other)
    run("--quick-clear", target)
    assert shared.exists(), "original desktop.ini reference was lost"
    run("--quick-clear", other)
    run("--quick-image", source, target)
    run("--quick-clear", target)
    assert shared.exists(), "restored icon was removed"
    other_ini.unlink()
    Image.new("RGB", (128, 128), "purple").save(photo)
    run("--quick-image", photo, target)
    moved = base / "moved"
    target.rename(moved)
    run("--quick-image", photo, other)
    run("--quick-clear", other)
    assert len(list(cache.glob("*.ico"))) == 2
    moved.rename(target)
    unknown = cache / ("img-" + "0" * 64 + ".ico")
    unknown.write_bytes(b"foreign file")
    run("--quick-clear", target)
    assert unknown.exists() and shared.exists()
    print("shared + offline + protected references OK", flush=True)
    run("--quick-color", "green", target)
    run("--quick-color", "pink", other)
    ini.unlink()
    run("--repair-icons")
    assert "green.ico" in ini.read_text("utf16")
    run("--clear-all")
    assert ini.read_bytes() == original and not (other / "desktop.ini").exists()
    assert not json.loads(data.read_text("utf8"))["backups"]
    print("repair + clear all OK")
    snapshots = list((base / "backups").glob("auto-*.zip"))
    assert len(snapshots) == 10
    for path in snapshots:
        with zipfile.ZipFile(path) as z:
            assert z.testzip() is None
            assert json.loads(z.read("colored-folders.json"))["version"] == 1
    print("10 rotating snapshots OK")
