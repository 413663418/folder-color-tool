# 文件夹配色工具

在 Windows 资源管理器中右键单个文件夹，展开 **文件夹配色**，选择红、橙、黄、绿、蓝、紫、粉、灰，或清除颜色。也可以在主窗口批量操作。

## Windows 便携版

| 版本 | 下载 | 源码与说明 |
| --- | --- | --- |
| C# 1.0.0（推荐） | [下载 ZIP](https://github.com/413663418/folder-color-tool/releases/download/v1.0.0/FolderHeat-CSharp-v1.0.0.zip) | [C# 使用、构建与回退说明](csharp/README.md) |
| Python | [下载原版 v0.3.0](https://github.com/413663418/folder-color-tool/releases/tag/v0.3.0) | [Python 源码（0.3.1，更新应用图标）](python/) |

C# 版适用于装有 .NET Framework 4.8 的 Windows 10 / 11。解压到可写目录，运行 **FolderHeat.CSharp.exe**，点击 **添加到右键菜单**。若已有 Python 系统菜单，在 C# 主窗口选择 **系统 → 安装 / 更新系统菜单** 并确认管理员提示。右键换色后，程序自动更新显示该文件夹的资源管理器视图。

**从 Python 版迁移**时，把两个程序放在同一目录，保留原有的 `data` 文件夹。两个版本共用还原记录，请避免同时修改配色。系统菜单可从 C# 主窗口回退。两个版本均采用 [MIT 许可证](LICENSE)。

## 源码与构建

- [C# 版](csharp/) 和 [Python 版](python/) 各自包含源码、说明及构建脚本。按各自的说明打包后，成品分别位于 `csharp/dist/` 和 `python/dist/`。
- 克隆仓库只会获取源码和项目文件。现成的便携包可从上方下载，个人配色记录和本机链接不会随仓库同步。
- 若旧版安装使用根目录的 `dist/` 作为“发送到”或菜单回退入口，请保留原路径。若两个版本的 `dist/data` 已联接到同一目录，请保留联接并避免同时写入。构建脚本不会自动创建这些联接。
