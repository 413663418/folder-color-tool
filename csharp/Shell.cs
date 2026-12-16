using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace FolderHeat
{
    internal static class Shell
    {
        // SHFOLDERCUSTOMSETTINGS, pack 8. Keep pointer-sized fields on both x86 and x64.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Settings
        {
            public uint size, mask;
            public IntPtr view, template;
            public uint templateLength;
            public IntPtr version, tip;
            public uint tipLength;
            public IntPtr clsid;
            public uint flags;
            [MarshalAs(UnmanagedType.LPWStr)] public string icon;
            public uint iconLength;
            public int index;
            public IntPtr logo;
            public uint logoLength;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int SHGetSetFolderCustomSettings(ref Settings settings, string path, uint mode);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern void SHChangeNotify(int code, uint flags, string path, IntPtr other);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern uint GetPrivateProfileString(string section, string key, string fallback,
            StringBuilder value, uint length, string file);

        internal static string Resource(string folder)
        {
            var value = new StringBuilder(32768);
            GetPrivateProfileString(".ShellClassInfo", "IconResource", "", value,
                (uint)value.Capacity, Path.Combine(folder, "desktop.ini"));
            return value.ToString();
        }

        internal static void SetIcon(string path, string icon)
        {
            var settings = new Settings
            {
                size = (uint)Marshal.SizeOf(typeof(Settings)),
                mask = 0x10, // FCSM_ICONFILE
                icon = icon,
                iconLength = (uint)icon.Length + 1
            };
            Marshal.ThrowExceptionForHR(SHGetSetFolderCustomSettings(ref settings, path, 2)); // FCS_FORCEWRITE
        }

        internal static void MenuChanged() => SHChangeNotify(0x08000000, 0x1000, null, IntPtr.Zero);

        internal static void Changed(string folder)
        {
            const uint pathAndFlush = 0x0005 | 0x1000; // SHCNF_PATHW | SHCNF_FLUSH
            SHChangeNotify(0x800, pathAndFlush, folder, IntPtr.Zero);
            SHChangeNotify(0x2000, pathAndFlush, folder, IntPtr.Zero);
            string parent = Path.GetDirectoryName(folder);
            if (parent != null) SHChangeNotify(0x1000, pathAndFlush, parent, IntPtr.Zero);
        }

        // Explorer may close a tab while the collection is being enumerated.
        internal static void Refresh(HashSet<string> parents)
        {
            if (parents.Count == 0) return;
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true));
                foreach (dynamic window in shell.Windows())
                {
                    try
                    {
                        if (!String.Equals(Path.GetFileName((string)window.FullName), "explorer.exe",
                            StringComparison.OrdinalIgnoreCase)) continue;
                        string path = window.Document.Folder.Self.Path;
                        if (path != null && parents.Contains(Paths.Full(path))) window.Refresh();
                    }
                    catch (Exception ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
                }
            }
            catch (Exception ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }
}
