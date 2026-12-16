import base64
import json
import os
import threading
from contextlib import contextmanager
from pathlib import Path

from .paths import canonical_path, display_path


class FolderStore:
    """用 JSON 保存文件夹清单和着色前的原始图标状态。"""

    def __init__(self, path):
        self.path = Path(path)
        self._lock = threading.RLock()

    @contextmanager
    def _current_data(self):
        # 主窗口与右键进程共享备份，读取或修改前先获取最新版本。
        with self._lock:
            self._data = self._load()
            yield

    def _load(self):
        if not self.path.exists():
            return {"version": 1, "folders": [], "backups": {}}
        try:
            data = json.loads(self.path.read_text(encoding="utf-8"))
        except (OSError, json.JSONDecodeError):
            return {"version": 1, "folders": [], "backups": {}}
        data.setdefault("version", 1)
        data.setdefault("folders", [])
        data.setdefault("backups", {})
        return data

    def _save(self):
        self.path.parent.mkdir(parents=True, exist_ok=True)
        temporary = self.path.with_name(self.path.name + ".tmp")
        temporary.write_text(
            json.dumps(self._data, ensure_ascii=False, indent=2), encoding="utf-8"
        )
        os.replace(temporary, self.path)

    # ---------- 文件夹清单 ----------

    def folders(self):
        with self._current_data():
            return list(self._data["folders"])

    def add_folders(self, paths):
        added = []
        with self._current_data():
            existing = {canonical_path(path) for path in self._data["folders"]}
            for path in paths:
                shown = display_path(path)
                key = canonical_path(shown)
                if key in existing:
                    continue
                self._data["folders"].append(shown)
                existing.add(key)
                added.append(shown)
            if added:
                self._save()
        return added

    def remove_folders(self, paths):
        keys = {canonical_path(path) for path in paths}
        with self._current_data():
            remaining = [
                path
                for path in self._data["folders"]
                if canonical_path(path) not in keys
            ]
            if len(remaining) != len(self._data["folders"]):
                self._data["folders"] = remaining
                self._save()

    # ---------- 原始图标备份 ----------

    def backup(self, path):
        with self._current_data():
            record = self._data["backups"].get(canonical_path(path))
            return self._decode(record) if record else None

    def save_backup(
        self, path, ini_existed, ini_content, ini_attributes, folder_attributes
    ):
        """只在首次着色时记录原始状态，重复着色不会覆盖真实原貌。"""
        with self._current_data():
            key = canonical_path(path)
            if key in self._data["backups"]:
                return False
            self._data["backups"][key] = {
                "display_path": display_path(path),
                "color": None,
                "ini_existed": bool(ini_existed),
                "ini_content": base64.b64encode(ini_content).decode("ascii")
                if ini_content is not None
                else None,
                "ini_attributes": ini_attributes,
                "folder_attributes": folder_attributes,
            }
            self._save()
            return True

    def set_color(self, path, color):
        with self._current_data():
            record = self._data["backups"].get(canonical_path(path))
            if record is None:
                return
            record["color"] = color
            self._save()

    def color_of(self, path):
        record = self.backup(path)
        return record["color"] if record else None

    def list_backups(self):
        with self._current_data():
            items = []
            for key, record in self._data["backups"].items():
                item = self._decode(record)
                item["path"] = record["display_path"]
                item["key"] = key
                items.append(item)
            return items

    def delete_backup(self, path):
        with self._current_data():
            key = canonical_path(path)
            if key in self._data["backups"]:
                del self._data["backups"][key]
                self._save()

    @staticmethod
    def _decode(record):
        item = dict(record)
        content = item.get("ini_content")
        item["ini_content"] = base64.b64decode(content) if content else None
        return item
