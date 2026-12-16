# 文件夹配色工具 · C# 版

适用于 Windows 10 / 11，依赖 .NET Framework 4.8。直接运行 **FolderHeat.CSharp.exe**，无需 Python、额外 DLL 或常驻服务。

## 使用

- 拖入文件夹，或点击「添加文件夹」使用系统多选对话框。列表支持 Ctrl、Shift、Ctrl+A、框选、双击打开。点击色块批量换色。从列表移除不会改变图标。
- 「添加到右键菜单」设置当前用户的入口及「发送到」小色板。Windows 11 经典菜单可能在「显示更多选项」下。
- 如果当前账户的菜单不显示，在主窗口选择「系统 → 安装 / 更新系统菜单」，同意管理员提示。这会给所有账户添加经典菜单，日常上色仍使用普通权限。
- 右键单个文件夹，选择「文件夹配色」中的颜色。程序使用 SHGetSetFolderCustomSettings 写入图标，再发出 Shell 更新通知并定向刷新正在显示该文件夹的视图。
- 「清除所选颜色」恢复首次上色前的配置和属性。「清除全部颜色」包括已从列表移除的项目。文件夹已移动或缺失时保留备份。请先清色再移动文件夹。上色后手工修改的 desktop.ini 可能会在还原时被覆盖。

## 与 Python 版共存

两个版本放在同一个可写目录即可共用 data/colored-folders.json。备份含本地路径及原始配置，请勿分享。不要同时在两个版本发起写操作。首次启动会检查并修复已记录的图标路径。图标位于 %LOCALAPPDATA% 下的 FolderHeat/icons。

系统菜单程序安装在 Program Files 下的 FolderHeatSharp，原 Python 程序不会被覆盖。日常账户在便携版点击「添加到右键菜单」可关联备份；未关联时系统菜单使用该账户本地的 FolderHeat/colored-folders.json。移动便携版时请保留 data 并重新关联。

回退时请从便携版选择「系统 → 移除系统菜单 / 恢复原菜单」。安装时如有旧系统菜单，将恢复其命令；原有「发送到」快捷方式如已备份也会恢复。需要移除当前账户入口时使用「移除右键菜单」。如果没有旧菜单，卸载会移除系统入口。卸载本身不会清除已着色的文件夹。

## 从仓库根目录构建

需要 .NET SDK 和 .NET Framework 4.8 Developer Pack。只使用框架自带组件。

```powershell
./csharp/build.ps1
```

脚本在 `dist/` 生成单文件程序和按项目版本命名的 ZIP。压缩包只包含程序、使用说明和许可证。可单独运行 `dotnet build csharp/FolderHeat.csproj -c Release` 编译。

可选的跨版本验证需要 Python 版依赖。运行 `python csharp/verify.py`，测试程序仅在临时目录写入配置。

保留命令行参数 `--data`、`--icons`、`--quick-color red "文件夹路径"`、`--quick-clear "文件夹路径"`、`--pick-color "文件夹路径"`、`--clear-all`、`--repair-icons`、`--register-menu`、`--unregister-menu` 以及管理员命令 `--system-menu install` 和 `--system-menu remove`。升级和回退建议通过主窗口「系统」菜单完成，以同步当前用户的快捷方式。
