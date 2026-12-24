using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace FolderHeat
{
    internal static class Menus
    {
        const string Root = @"Software\Classes\Directory\shell\FolderHeatPalette";
        const string Machine = Root + "Machine";
        const string Saved = @"SOFTWARE\FolderHeatSharp\PreviousMenu";
        const string Marker = "FolderHeatCSharp";
        static readonly string DirectoryName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "FolderHeatSharp");
        internal static readonly string Installed = Path.Combine(DirectoryName, "FolderHeat.CSharp.exe");
        static readonly string Link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "文件夹配色 (FolderHeat).lnk");
        static readonly string[] RuntimeFiles =
        {
            "FolderHeat.CSharp.exe.config", "Microsoft.ML.OnnxRuntime.dll", "System.Buffers.dll",
            "System.Memory.dll", "System.Numerics.Vectors.dll", "System.Runtime.CompilerServices.Unsafe.dll",
            @"cutout\U2Net-LICENSE.txt", @"cutout\ONNXRuntime-LICENSE.txt", @"cutout\ONNXRuntime-ThirdPartyNotices.txt",
            @"cutout\win-x64\onnxruntime.dll", @"cutout\win-x64\onnxruntime_providers_shared.dll",
            @"cutout\win-arm64\onnxruntime.dll", @"cutout\win-arm64\onnxruntime_providers_shared.dll",
        };

        static string PreviousLink => Path.Combine(Paths.Home, "python-sendto.lnk");

        internal sealed class MenuState
        {
            public string User, System;
            public bool Managed, SystemPresent, UserPresent, SendTo, ForeignUser;
        }

        internal static MenuState Inspect()
        {
            var state = new MenuState();
            using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var key = machine.OpenSubKey(Machine))
            {
                state.SystemPresent = key != null;
                state.Managed = key?.GetValue(Marker) != null;
                state.System = !state.SystemPresent ? "未安装" : !state.Managed ? "已注册其他版本" :
                    !File.Exists(Installed) ? "程序缺失，请更新" : "已启用  ·  v" + FileVersionInfo.GetVersionInfo(Installed).ProductVersion.Split('+')[0];
            }
            using (var key = Registry.CurrentUser.OpenSubKey(Root))
            {
                state.UserPresent = key != null;
                state.ForeignUser = state.UserPresent && key.GetValue(Marker) == null;
            }
            if (File.Exists(Link))
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
                dynamic shortcut = shell.CreateShortcut(Link);
                string target = shortcut.TargetPath;
                state.SendTo = string.Equals(Path.GetFileName(target), Path.GetFileName(Installed), StringComparison.OrdinalIgnoreCase)
                    && File.Exists(target) && (string)shortcut.Arguments == "--pick-color";
            }
            state.User = (state.ForeignUser ? "其他版本" : state.UserPresent ? "已注册" :
                state.SystemPresent ? "使用系统菜单" : "未注册") + "  ·  发送到" + (state.SendTo ? "已启用" : "未关联");
            return state;
        }

        static void RestoreLink()
        {
            if (!File.Exists(PreviousLink)) return;
            File.Copy(PreviousLink, Link, true);
            File.Delete(PreviousLink);
        }

        static void Write(RegistryKey root, string path, string exe, bool system)
        {
            using (var key = root.CreateSubKey(path))
            {
                key.SetValue(Marker, 1);
                key.SetValue("MUIVerb", "文件夹配色");
                key.SetValue("Position", "Top");
                key.SetValue("Icon", exe + ",0");
                key.SetValue("SubCommands", "");
                for (int i = 0; i <= Palette.Names.Length + 2; i++)
                {
                    bool clear = i == Palette.Names.Length;
                    bool picture = i == Palette.Names.Length + 1;
                    bool custom = i == Palette.Names.Length + 2;
                    string name = custom ? "custom" : picture ? "picture" : clear ? "clear" : Palette.Names[i];
                    string action = custom ? "--custom-color" : picture ? "--pick-image" : clear ? "--quick-clear" : "--quick-color " + name;
                    // Sort before 00_red even on shells that ignore Position.
                    string verb = clear ? "00_clear" : i.ToString("00") + "_" + name;
                    using (var item = key.CreateSubKey(@"shell\" + verb))
                    {
                        item.SetValue("MUIVerb", custom ? "自定义颜色…" : picture ? "选择图片…" : clear ? "还原图标" : Palette.Labels[i] + "色");
                        item.SetValue("MultiSelectModel", "Single");
                        if (clear) item.SetValue("Position", "Top");
                        if (!custom && !clear && !picture) item.SetValue("Icon", Palette.IconFile(name, system ? DirectoryName : null));
                        using (var command = item.CreateSubKey("command"))
                            command.SetValue("", Quote(exe) + (system ? " --system-action " : " ") + action + " \"%1\"");
                    }
                }
                key.DeleteSubKeyTree(@"shell\08_clear", false);
            }
        }

        static string Quote(string s) => "\"" + s + "\"";

        public static void User(bool enable)
        {
            var root = Registry.CurrentUser;
            if (!enable)
            {
                root.DeleteSubKeyTree(Root, false);
                if (File.Exists(PreviousLink)) RestoreLink();
                else File.Delete(Link);
            }
            else
            {
                Directory.CreateDirectory(Paths.Home);
                File.WriteAllText(Paths.Pointer, Paths.Data, new UTF8Encoding(false));
                using (var system = Registry.LocalMachine.OpenSubKey(Machine))
                {
                    if (system == null) Write(root, Root, Paths.Exe, false);
                    else root.DeleteSubKeyTree(Root, false);
                }
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
                dynamic shortcut = shell.CreateShortcut(Link);
                if (File.Exists(Link) && !File.Exists(PreviousLink) &&
                    !String.Equals((string)shortcut.TargetPath, Paths.Exe, StringComparison.OrdinalIgnoreCase))
                    File.Copy(Link, PreviousLink);
                shortcut.TargetPath = Paths.Exe;
                shortcut.Arguments = "--pick-color";
                shortcut.IconLocation = Paths.Exe + ",0";
                shortcut.Save();
            }
            Shell.MenuChanged();
        }

        static void CopyTree(RegistryKey source, RegistryKey target)
        {
            foreach (string name in source.GetValueNames())
                target.SetValue(name, source.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames), source.GetValueKind(name));
            foreach (string name in source.GetSubKeyNames())
                using (var from = source.OpenSubKey(name))
                using (var to = target.CreateSubKey(name)) CopyTree(from, to);
        }

        static void RestorePrevious(RegistryKey root)
        {
            root.DeleteSubKeyTree(Machine, false);
            using (var backup = root.OpenSubKey(Saved))
            {
                if (backup == null) return;
                using (var target = root.CreateSubKey(Machine)) CopyTree(backup, target);
            }
            root.DeleteSubKeyTree(Saved, false);
        }

        static void CheckInstallPath(string path)
        {
            if ((File.Exists(path) || Directory.Exists(path)) &&
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("安装路径不能是链接。");
        }

        static void InstallFiles(string source, string destination)
        {
            var names = RuntimeFiles.Concat(new[] { Path.GetFileName(Installed) }).ToArray();
            foreach (var name in names)
                if (!File.Exists(Path.Combine(source, name)))
                    throw new IOException("安装文件不完整，请先完整解压新版 ZIP。");

            foreach (var name in names)
            {
                string from = Path.Combine(source, name);
                string to = Path.Combine(destination, name);
                string directory = Path.GetDirectoryName(to);
                for (var parent = directory; parent != destination; parent = Path.GetDirectoryName(parent))
                    CheckInstallPath(parent);
                CheckInstallPath(to);
                var bytes = File.ReadAllBytes(from);
                if (File.Exists(to) && File.ReadAllBytes(to).SequenceEqual(bytes)) continue;
                Directory.CreateDirectory(directory);
                string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    File.WriteAllBytes(temp, bytes);
                    if (File.Exists(to)) File.Replace(temp, to, null);
                    else File.Move(temp, to);
                }
                finally { File.Delete(temp); }
            }
        }

        static void RemoveRuntimeFiles(string destination)
        {
            var directories = new[] { @"cutout\win-x64", @"cutout\win-arm64", "cutout" };
            foreach (var name in directories) CheckInstallPath(Path.Combine(destination, name));
            foreach (var name in RuntimeFiles) File.Delete(Path.Combine(destination, name));
            foreach (var name in directories)
            {
                string directory = Path.Combine(destination, name);
                if (Directory.Exists(directory) && Directory.GetFileSystemEntries(directory).Length == 0)
                    Directory.Delete(directory);
            }
        }

        public static void SystemMenu(bool install)
        {
            using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                CheckInstallPath(DirectoryName);
                bool ours;
                using (var current = root.OpenSubKey(Machine))
                    ours = current?.GetValue(Marker) != null;
                if (install)
                {
                    Directory.CreateDirectory(DirectoryName);
                    if (!Paths.Exe.Equals(Installed, StringComparison.OrdinalIgnoreCase))
                        InstallFiles(Path.GetDirectoryName(Paths.Exe), DirectoryName);
                    if (!ours)
                    {
                        using (var old = root.OpenSubKey(Machine))
                            if (old != null)
                            {
                                using (var backup = root.CreateSubKey(Saved)) CopyTree(old, backup);
                            }
                    }
                    try { Write(root, Machine, Installed, true); }
                    catch { if (!ours) RestorePrevious(root); throw; }
                }
                else if (ours)
                {
                    RestorePrevious(root);
                    foreach (var name in Palette.Names) File.Delete(Path.Combine(DirectoryName, name + ".ico"));
                    if (!Paths.Exe.Equals(Installed, StringComparison.OrdinalIgnoreCase))
                    {
                        RemoveRuntimeFiles(DirectoryName);
                        File.Delete(Installed);
                    }
                    if (Directory.Exists(DirectoryName) && Directory.GetFileSystemEntries(DirectoryName).Length == 0)
                        Directory.Delete(DirectoryName);
                }
            }
            Shell.MenuChanged();
        }

        public static void RequestSystem(bool install)
        {
            var start = new ProcessStartInfo(Paths.Exe, "--system-menu " + (install ? "install" : "remove"))
            { Verb = "runas", UseShellExecute = true };
            using (var p = Process.Start(start))
            {
                p.WaitForExit();
                if (p.ExitCode != 0) throw new IOException("未完成系统菜单设置。");
            }
            if (install) User(true); else RestoreLink();
        }
    }
}
