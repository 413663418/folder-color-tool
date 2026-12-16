# 文件夹配色工具

在 Windows 资源管理器中右键单个文件夹，展开 **文件夹配色**，选择红、橙、黄、绿、蓝、紫、粉、灰，或清除颜色。也可以在主窗口批量操作。

[下载 Windows 便携版](https://github.com/413663418/folder-color-tool/releases/latest) · [MIT 许可证](LICENSE)

## 快速开始

1. 下载发行版中的 Windows ZIP，解压到有写入权限的固定目录，双击 **文件夹配色工具.exe**。无需安装 Python。
2. 点击 **添加文件夹**，按住 Ctrl 或 Shift 可以多选。在列表中选中目标，点击色块。
3. 要恢复原图标，选中目标后点击 **清除所选颜色**。从列表移除不会清除颜色。

## 右键菜单

点击主窗口的 **添加到右键菜单**，仅为当前账户注册。Windows 11 可在 **显示更多选项** 中查找。也可以通过 **发送到 → 文件夹配色 (FolderHeat)** 打开小色板。该快捷方式仅向本地程序传入路径。

如果当前账户的菜单没有显示，可以安装系统级菜单。它会将程序和图标复制到 Program Files 下的 FolderHeat 目录，并为所有账户注册经典右键菜单。在解压目录打开管理员 PowerShell，按需执行其中一条命令。

```powershell
# 安装或更新系统菜单
Start-Process '.\文件夹配色工具.exe' -ArgumentList '--system-menu install' -Wait

# 卸载系统菜单
Start-Process '.\文件夹配色工具.exe' -ArgumentList '--system-menu remove' -Wait
```

安装后，用日常账户运行便携版并点一次 **添加到右键菜单**，让右键与主窗口共用备份。主窗口的 **移除右键菜单** 只移除当前用户入口。卸载系统菜单前，如需恢复所有图标，请先在各自账户清除配色。

## 数据与还原

- 程序通过 Windows Shell 自定义文件夹图标，写入隐藏的 `desktop.ini`，设置文件夹属性并通知资源管理器。仅刷新显示目标的视图。
- 首次上色时，程序把原有配置和属性备份到便携版旁的 `data/colored-folders.json`。清除时恢复这份备份。着色期间手动修改的 `desktop.ini` 可能会被覆盖。
- 图标存放在 `%LOCALAPPDATA%\FolderHeat\icons`。系统菜单未关联便携版时，使用当前账户的 `%LOCALAPPDATA%\FolderHeat\colored-folders.json`。
- 迁移便携版时请一同保留 `data` 目录，再重新注册菜单。备份包含本地路径，请勿公开分享。移动已着色的文件夹前建议先清除颜色。
- 目标文件夹须可写。右键配色以当前用户权限执行。建议先在普通本地文件夹试用。

## 从源码运行

Windows、Python 3.10 或更新版本，需包含 Tkinter。以下命令在仓库根目录运行。

```powershell
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
.\.venv\Scripts\python.exe -m folderheat
.\.venv\Scripts\python.exe -m folderheat --help
```

## 测试与打包

```powershell
.\.venv\Scripts\python.exe -m unittest discover -v
.\.venv\Scripts\python.exe -m pip install pyinstaller
.\.venv\Scripts\python.exe package_windows.py
```

打包脚本使用内置的多尺寸图标，向 `dist` 输出单文件程序和便携版 ZIP。压缩包只包含程序、README 和许可证。系统级菜单安装需要使用打包版。
