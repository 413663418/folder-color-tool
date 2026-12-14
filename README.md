# 文件夹配色工具

Windows 下给文件夹换图标颜色的小工具：选中文件夹、点一下色块即可上色，也能一键还原成系统默认样式。

## 功能

- **多选文件夹**：添加时调用 Windows 原生文件夹对话框，按住 Ctrl / Shift 可一次多选
- **框选**：在列表中按住左键拖出方框即可框选多行，也支持 Ctrl 点选、Shift 连选、Ctrl + A 全选
- **8 种颜色**：红、橙、黄、绿、蓝、紫、粉、灰
- **单个 / 批量清除**：可只还原选中的文件夹，也可一次还原全部
- **精确还原**：着色前记录原始 `desktop.ini` 内容与文件夹属性，清除时逐字节写回；原本没有的则直接删除

## 使用

直接双击 `文件夹配色工具.exe`（便携版，无需安装 Python）。

从源码运行：

```powershell
python -m pip install -r requirements.txt
python -m folderheat
```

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
| `folderheat/coloring.py` | 调色板定义、写入与还原文件夹图标 |
| `folderheat/folder_picker.py` | 调用系统 `IFileOpenDialog` 实现原生多选文件夹 |
| `folderheat/store.py` | JSON 存储文件夹清单与原始图标备份 |
| `folderheat/__main__.py` | 启动入口，支持 `--clear-all` 命令行清除 |

## 测试

```powershell
python -m unittest discover -s tests
```

## 打包

```powershell
python -m pip install pyinstaller
python -m PyInstaller --noconfirm --clean --onefile --windowed --name "文件夹配色工具" `
  --icon "data\icons\blue.ico" folderheat\__main__.py
```

## 许可证

MIT
