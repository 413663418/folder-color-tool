# 文件夹配色工具

给 Windows 文件夹换颜色或设置自定义图片。右键可以直接操作单个文件夹，主窗口支持批量处理和还原。更改后程序会通知资源管理器并更新相关视图，通常无需手动刷新。

## 下载

| 版本 | Windows 下载 | 源码与使用说明 |
| --- | --- | --- |
| C# v1.8.0 | [下载便携版 ZIP](https://github.com/413663418/folder-color-tool/releases/download/v1.8.0/FolderHeat-CSharp-v1.8.0.zip) | [C# 版](csharp/README.md) |
| Python 经典版 | [下载 v0.3.0](https://github.com/413663418/folder-color-tool/releases/tag/v0.3.0) | [Python 源码 v0.3.1](python/README.md) |

**C# 版需要 Windows 10 / 11、.NET Framework 4.8 和可写的 D 盘。** 默认数据目录为 `D:\FolderHeatData\当前用户名`。没有可写 D 盘时，主窗口不会自动改用其他磁盘。Python 经典版支持八色配色和还原，使用程序旁的 `data` 目录。

## 三步开始

1. 解压 C# 版 ZIP 到固定目录，双击 **FolderHeat.CSharp.exe**。无需安装 Python。
2. 拖入文件夹并勾选要修改的行。点击底部色点直接换色，或选 **换图片…**，预览后点 **应用**。
3. 在 **更多 → 右键菜单设置** 中选择 **添加或更新入口**。若已安装旧系统菜单，选择 **更新系统菜单** 并确认管理员提示。Windows 11 可在 **显示更多选项** 里找 **文件夹配色**。

要恢复原图标，选中目标后点 **还原所选**。从列表移除只会隐藏记录。移动已配色的文件夹前，请先还原图标。

## 图片编辑器

![图片编辑器展示探头模式、文件夹底色与三个缩略尺寸](docs/screenshots/editor.png)

探头模式让主体从文件夹中露出，贴纸模式将图片贴在正面，封面模式将图片铺在前盖上。原图模式保留整张图片。拖动预览调整位置，滚轮缩放，展开 **精细调整** 可使用滑块。

## v1.8.0 的菜单

| 更多 | 数据与备份 |
| --- | --- |
| ![更多菜单](docs/screenshots/more.png) | ![数据与备份子菜单](docs/screenshots/data.png) |

- **右键菜单设置** 分别显示当前账户、发送到和系统菜单状态。
- **数据与备份** 可检查图标、导出 ZIP 或合并旧备份。导入会保留已有记录。
- **图片缓存** 显示总占用与可清理空间，清理前会重新检查引用。

## 升级与开发

升级前先保留原程序和数据。旧版用户请先阅读 [迁移、备份和菜单回退说明](csharp/README.md)。已有图标可能仍引用旧目录，请勿直接删除旧数据或目录联接。

两个版本独立构建。参考 [C# 构建与测试](csharp/README.md#构建与测试) 和 [Python 构建与测试](python/README.md#测试与打包)。程序下载见 [GitHub Releases](https://github.com/413663418/folder-color-tool/releases)。本项目采用 [MIT 许可证](LICENSE)。
