# 文件夹配色工具

Windows 下给文件夹换图标颜色的小工具：选中文件夹、点一下色块即可上色，也能一键还原成系统默认样式。

## 功能

- **多选文件夹**：添加时调用 Windows 原生文件夹对话框，按住 Ctrl / Shift 可一次多选
- **框选**：在列表中按住左键拖出方框即可框选多行，也支持 Ctrl 点选、Shift 连选、Ctrl + A 全选
- **8 种颜色**：红、橙、黄、绿、蓝、紫、粉、灰
- **单个 / 批量清除**：可只还原选中的文件夹，也可一次还原全部
- **精确还原**：着色前记录原始 `desktop.ini` 内容与文件夹属性，清除时逐字节写回；原本没有的则直接删除
- **图标路径自动修复**：工具移动或改名后，启动时会自动把已着色文件夹的图标路径改到当前图标目录，不覆盖原始备份

## 使用

直接双击 `文件夹配色工具.exe`（便携版，无需安装 Python）。

从源码运行：

```powershell
python -m pip install -r requirements.txt
python -m folderheat
```

不打开界面，直接修复已着色文件夹的图标路径：

```powershell
python -m folderheat --repair-icons
```

也可以通过 `--icons` 指定其他图标目录；`--data` 可指定其他清单文件。命令执行成功时退出码为 `0`，有修复失败项时为 `1`。

## 图标保存位置

Windows 下默认图标目录为 `%LOCALAPPDATA%\FolderHeat\icons`（例如 `C:\Users\用户名\AppData\Local\FolderHeat\icons`），不再随项目或 exe 移动。非 Windows 环境回退到项目的 `data/icons`。

文件夹清单与原始备份仍保存在 `data/colored-folders.json`：源码运行时位于项目目录，打包后位于 exe 同级目录，两者不是同一份数据。迁移项目不会丢失图标，但迁移打包版时需一并复制其 `data` 目录；换电脑后颜色会在下次启动时自动重建。

## 实现原理

Windows 资源管理器的文件夹图标来自文件夹内的 `desktop.ini`：

```ini
[.ShellClassInfo]
IconResource=D:\path\to\icons\red.ico,0
```

程序生成一组彩色文件夹图标，把 `IconResource` 指向对应图标，并将文件夹标记为只读、给 `desktop.ini` 设置隐藏与系统属性，使资源管理器读取该配置。清除时按备份恢复原状。

## 代码结构

| 文件 | 作用 |
|---|---|
| `folderheat/ui.py` | Tkinter 界面：列表、框选、调色板 |
| `folderheat/coloring.py` | 调色板定义、写入 / 还原文件夹图标、读取与修复图标路径 |
| `folderheat/folder_picker.py` | 调用系统 `IFileOpenDialog` 实现原生多选文件夹 |
| `folderheat/store.py` | JSON 存储文件夹清单与原始图标备份 |
| `folderheat/__main__.py` | 启动入口，支持 `--clear-all` 清除与 `--repair-icons` 路径修复；GUI 启动时自动修复 |

## 测试

需要 Python 3.10 或更高版本，且环境包含 Pillow 与 tkinter（Windows 官方 Python 通常自带 tkinter）：

```powershell
python -m pip install -r requirements.txt
python -m unittest discover -s tests -v
```

## 打包

```powershell
python -m pip install pyinstaller
python -m PyInstaller --noconfirm --clean --onefile --windowed --name "文件夹配色工具" `
  --icon "data\icons\blue.ico" folderheat\__main__.py
```

## 许可证

MIT
