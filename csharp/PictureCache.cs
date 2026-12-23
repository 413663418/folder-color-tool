using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;

namespace FolderHeat
{
    internal static class PictureCache
    {
        sealed class Report
        {
            public long Total, Available, Removed;
            public int Count, Recycled;
            public string Reason;
            public readonly HashSet<string> Candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        // Match identifiers even in ANSI or UTF-16 desktop.ini files and IconFile entries.
        internal static IEnumerable<string> References(byte[] bytes)
        {
            string text = Encoding.ASCII.GetString(bytes).Replace("\0", "");
            foreach (Match m in Regex.Matches(text, @"img-[a-fA-F0-9]{64}", RegexOptions.IgnoreCase))
                yield return m.Value.ToLowerInvariant();
        }

        public static bool WasApplied(Backup previous) =>
            previous.ini_existed && References(Convert.FromBase64String(previous.ini_content))
                .Contains(previous.color, StringComparer.OrdinalIgnoreCase);

        public static void ProtectRestored(Store store, Backup backup)
        {
            if (!backup.ini_existed || backup.ini_content == null) return;
            foreach (string id in References(Convert.FromBase64String(backup.ini_content)))
                if (!store.restored_pictures.Contains(id)) store.restored_pictures.Add(id);
        }

        static HashSet<string> InUse(Store store)
        {
            var used = new HashSet<string>(store.restored_pictures, StringComparer.OrdinalIgnoreCase);
            foreach (var record in store.backups.Values)
            {
                if (PictureIcon.IsPicture(record.color)) used.Add(record.color);
                else if (!Palette.Names.Contains(record.color))
                    throw new InvalidDataException("有未完成或无法识别的图标记录。");
                if (record.ini_existed)
                    used.UnionWith(References(Convert.FromBase64String(record.ini_content)));
            }
            var folders = store.folders.Concat(store.backups.Values.Select(b => b.display_path));
            foreach (var folder in folders.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(folder)) throw new IOException("有文件夹离线或无法访问。");
                try { used.UnionWith(References(File.ReadAllBytes(Path.Combine(folder, "desktop.ini")))); }
                catch (FileNotFoundException) { }
            }
            return used;
        }

        internal static bool Matches(FileInfo file, string id)
        {
            if (file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.IsReadOnly) return false;
            using (var sha = SHA256.Create())
            using (var stream = file.OpenRead())
                return id.Equals("img-" + BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""),
                    StringComparison.OrdinalIgnoreCase);
        }

        // A null selection is a preview. Never expand a confirmed selection on rescan.
        static Report Scan(HashSet<string> selection)
        {
            var report = new Report();
            try
            {
                var dir = new DirectoryInfo(PictureIcon.DirectoryPath);
                if (!dir.Exists) return report;
                if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("图片目录是链接。");
                var files = dir.GetFiles("*.ico");
                report.Count = files.Length;
                report.Total = files.Sum(f => f.Length);
                if (!File.Exists(Paths.Data) || dir.Parent.GetFiles("*.json").Length != 1)
                    throw new IOException("配色记录缺失或存在多个数据文件。");
                // Prevent another writer from replacing the record during collection.
                using (var guard = File.Open(Paths.Data, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Inspect(Store.Read(), selection, files, report);
                }
            }
            catch (Exception ex) { report.Reason = "已暂停清理。" + ex.Message; }
            return report;
        }

        static void Inspect(Store store, HashSet<string> selection, FileInfo[] files, Report report)
        {
            var used = InUse(store);
            foreach (var file in files)
            {
                string id = Path.GetFileNameWithoutExtension(file.Name);
                if (!PictureIcon.IsPicture(id) || used.Contains(id) ||
                    (selection != null && !selection.Contains(id)) || !Matches(file, id)) continue;
                report.Candidates.Add(id);
                report.Available += file.Length;
                if (selection == null) continue;
                long size = file.Length;
                FileSystem.DeleteFile(file.FullName, UIOption.OnlyErrorDialogs,
                    RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
                report.Recycled++;
                report.Removed += size;
            }
        }

        public static void Collect(HashSet<string> released)
        {
            Scan(released);
        }

        static string Size(long size) => size < 1024 ? size + " B" :
            size < 1048576 ? $"{size / 1024d:F1} KB" : $"{size / 1048576d:F2} MB";

        public static void Manage(Form owner)
        {
            Report view = null;
            Store.Edit(store => view = Scan(null));
            string summary = $"图片图标共 {view.Count} 个，占用 {Size(view.Total)}。\n" +
                $"可清理 {view.Candidates.Count} 个，合计 {Size(view.Available)}。\n\n";
            if (view.Reason != null || view.Candidates.Count == 0)
            {
                MessageBox.Show(owner, summary + (view.Reason ?? "没有可清理的图片。正在使用或无法核实的图标已保留。"), "图片缓存");
                return;
            }
            string prompt = summary + "将重新核对配色记录和已知文件夹。手动复制到其他文件夹的引用无法检测。\n\n确认将这些未引用的图标移到回收站吗？";
            if (MessageBox.Show(owner, prompt, "图片缓存", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Report result = null;
            Store.Edit(store => result = Scan(view.Candidates));
            MessageBox.Show(owner, $"已移到回收站 {result.Recycled} 个，共 {Size(result.Removed)}。\n" +
                result.Reason, "图片缓存");
        }
    }
}
