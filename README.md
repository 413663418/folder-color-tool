# 文件夹配色工具

Windows 下给文件夹换图标颜色的小工具：选中文件夹、点一下色块即可上色，也能一键还原成系统默认样式。

## 功能

- **多选文件夹**：添加时调用 Windows 原生文件夹对话框，按住 Ctrl / Shift 可一次多选
- **框选**：在列表中按住左键拖出方框即可框选多行，也支持 Ctrl 点选、Shift 连选、Ctrl + A 全选
- **8 种颜色**：红、橙、黄、绿、蓝、紫、粉、灰
- **单个 / 批量清除**：可只还原选中的文件夹，也可一次还原全部
- **精确还原**：着色前记录原始 `desktop.ini` 内容与文件夹属性，清除时逐字节写回；原本没有的则直接删除
- **图标路径自动修复**：工具移动或改名后，启动时会自动把已着色文件夹的图标路径改到当前图标目录，不覆盖原始备份
- **右键菜单**：可把 9 个「文件夹配色 · 颜色」项注册到文件夹右键菜单中，直接选 8 种颜色或清除颜色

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

## 右键菜单

把工具注册到文件夹右键菜单（只在右键文件夹时出现，不需要管理员权限）：

```powershell
python -m folderheat --register-menu
```

移除右键菜单：

```powershell
python -m folderheat --unregister-menu
```

注册后，右键文件夹会出现 9 个平铺的顶层项：「文件夹配色 · 红」到「文件夹配色 · 灰」，以及「文件夹配色 · 清除颜色」。

说明：
- 采用 HKCU 下 9 个独立的静态谓词（`Directory\shell\FolderHeat*`），每项自带 `command`，资源管理器会把 `%1` 准确替换成右键的那个文件夹，不需要管理员权限
- 曾尝试过二级子菜单（`ExtendedSubCommandsKey` / 空 `SubCommands`），在 Windows 11 新式菜单下会出现「命令落到别的文件夹」的传参错乱，因此改用最稳妥的平铺写法
- 推荐用打包版 `dist\文件夹配色工具.exe --register-menu` 注册，这样菜单会直接指向 exe，后续不依赖 Python 环境
- 源码版注册时会指向 `folderheat_launcher.py`，适合开发调试，但要求本机保留对应 Python 环境
- Windows 11 的新式右键菜单里，这类静态菜单会出现在「显示更多选项」中
- 只支持单选文件夹，不支持一次框选多个
- 打包版和源码版都可以注册；注册时会记录当前程序路径，若以后移动 exe 或项目目录，需要重新注册一次
- 若资源管理器仍显示旧菜单，可重新运行 `--register-menu`，或重启资源管理器刷新菜单缓存（改过菜单结构后建议重启一次）
- **受保护目录无法上色**：若文件夹的 ACL 只给普通用户「读取和执行」（例如某些程序安装目录），程序无法写入 `desktop.ini`。打包版会弹窗显示具体错误，且不会在清单里留下半条备份记录；需要给这类目录上色时，请以管理员身份运行图形界面版
- 右键菜单由资源管理器以普通权限启动，即使当前账户属于管理员组也不会自动提权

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

写入后会针对 `desktop.ini` 与文件夹发出 Shell 更新通知，并调用系统自带的 `ie4uinit.exe -show` 重建图标缓存。若某个已打开的资源管理器窗口仍显示旧图标，按 `F5`，或在任务管理器里重启「Windows 资源管理器」；`desktop.ini` 与清单记录可用来确认颜色其实已经写入。

## 代码结构

| 文件 | 作用 |
|---|---|
| `folderheat/ui.py` | Tkinter 界面：列表、框选、调色板 |
| `folderheat/coloring.py` | 调色板定义、写入 / 还原文件夹图标、读取与修复图标路径、Shell 通知与图标缓存刷新 |
| `folderheat/context_menu.py` | 注册 / 注销文件夹右键菜单，生成 9 个平铺静态谓词 |
| `folderheat/folder_picker.py` | 调用系统 `IFileOpenDialog` 实现原生多选文件夹 |
| `folderheat/store.py` | JSON 存储文件夹清单与原始图标备份 |
| `folderheat/__main__.py` | 启动入口，支持 `--clear-all`、`--repair-icons`、菜单注册与 `--quick-color` / `--quick-clear`；无控制台版失败时弹窗报错 |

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
