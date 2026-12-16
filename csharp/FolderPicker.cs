using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FolderHeat
{
    internal static class FolderPicker
    {
        // The unused slots keep the native IFileOpenDialog vtable layout.
        [ComImport, Guid("D57C7288-D4AD-4768-BE02-9D969532D960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IOpen
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(); void SetFileTypeIndex(); void GetFileTypeIndex();
            void Advise(); void Unadvise();
            void SetOptions(uint flags); void GetOptions(out uint flags);
            void SetDefaultFolder(); void SetFolder(); void GetFolder(); void GetCurrentSelection();
            void SetFileName(); void GetFileName();
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel(); void SetFileNameLabel(); void GetResult(); void AddPlace();
            void SetDefaultExtension(); void Close(); void SetClientGuid(); void ClearClientData(); void SetFilter();
            void GetResults(out IItems items);
        }
        [ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IItems
        {
            void BindToHandler(); void GetPropertyStore(); void GetPropertyDescriptionList(); void GetAttributes();
            void GetCount(out uint count); void GetItemAt(uint index, out IItem item);
        }
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IItem
        {
            void BindToHandler(); void GetParent();
            void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string path);
        }

        public static List<string> Select(Form owner)
        {
            var result = new List<string>();
            try
            {
                var clsid = new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7");
                var dialog = (IOpen)Activator.CreateInstance(Type.GetTypeFromCLSID(clsid, true));
                try
                {
                    dialog.GetOptions(out uint flags);
                    dialog.SetOptions(flags | 0x20 | 0x40 | 0x200);
                    dialog.SetTitle("添加文件夹（按住 Ctrl 或 Shift 可多选）");
                    int hr = dialog.Show(owner.Handle);
                    if (hr == unchecked((int)0x800704C7)) return result;
                    Marshal.ThrowExceptionForHR(hr);
                    dialog.GetResults(out IItems items);
                    items.GetCount(out uint count);
                    for (uint i = 0; i < count; i++)
                    {
                        items.GetItemAt(i, out IItem item);
                        item.GetDisplayName(0x80058000, out string path);
                        result.Add(path);
                        Marshal.ReleaseComObject(item);
                    }
                    Marshal.ReleaseComObject(items);
                }
                finally { Marshal.ReleaseComObject(dialog); }
            }
            catch (COMException)
            {
                using (var fallback = new FolderBrowserDialog())
                    if (fallback.ShowDialog(owner) == DialogResult.OK) result.Add(fallback.SelectedPath);
            }
            return result;
        }
    }
}
