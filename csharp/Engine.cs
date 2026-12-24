using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;
using System.Web.Script.Serialization;

namespace FolderHeat
{
    internal static class Paths
    {
        public static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FolderHeat");
        public static readonly string Exe = Assembly.GetExecutingAssembly().Location;
        public static readonly string Pointer = Path.Combine(Home, "portable-store.txt");
        public static readonly string Fixed = Path.Combine(@"D:\FolderHeatData", Environment.UserName);
        public static string Icons = Path.Combine(Fixed, "icons");
        public static string Data = Path.Combine(Fixed, DataFiles.Name);
        public static string Full(string input)
        {
            var path = Path.GetFullPath(input);
            return path == Path.GetPathRoot(path) ? path : path.TrimEnd('\\', '/');
        }
        public static string Key(string path) => Full(path).ToLowerInvariant();

        public static string SystemData()
        {
            if (File.Exists(Pointer))
            {
                string path = File.ReadAllText(Pointer).Trim();
                if (Path.IsPathRooted(path) && Path.GetFileName(path) == "colored-folders.json") return path;
            }
            return Path.Combine(Home, "colored-folders.json");
        }
    }

    internal static class Palette
    {
        public static readonly string[] Names = { "red", "orange", "yellow", "green", "blue", "purple", "pink", "gray" };
        public static readonly string[] Labels = { "红", "橙", "黄", "绿", "蓝", "紫", "粉", "灰" };
        public static readonly int[] Colors = { 0xe5484d, 0xf76b15, 0xf5d90a, 0x30a46c, 0x3e63dd, 0x8e4ec6, 0xd6409f, 0x6b7280 };

        public static bool Custom(string name) => name != null && name.Length == 10 &&
            name.StartsWith("rgb-", StringComparison.Ordinal) && name.Skip(4).All(Uri.IsHexDigit);
        public static bool IsColor(string name) => Names.Contains(name) || Custom(name);

        public static string IconFile(string name, string directory = null)
        {
            if (!IsColor(name)) throw new ArgumentException("不支持的颜色：" + name);
            directory = directory ?? Paths.Icons;
            Directory.CreateDirectory(directory);
            string file = Path.Combine(directory, name + ".ico");
            if (Custom(name))
            {
                if (File.Exists(file)) return file;
                string temp = file + "." + Guid.NewGuid().ToString("N");
                try
                {
                    File.WriteAllBytes(temp, FolderArt.SolidIcon(name));
                    try { File.Move(temp, file); }
                    catch (IOException) when (File.Exists(file)) { }
                }
                finally { File.Delete(temp); }
                return file;
            }
            if (!File.Exists(file))
            {
                using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream(name + ".ico"))
                using (var target = File.Open(file, FileMode.CreateNew, FileAccess.Write)) source.CopyTo(target);
            }
            return file;
        }
    }

    // Field names and base64 encoding are shared with the Python version.
    internal sealed class Backup
    {
        public string display_path { get; set; }
        public string color { get; set; }
        public bool hidden_from_list { get; set; }
        public bool ini_existed { get; set; }
        public string ini_content { get; set; }
        public int? ini_attributes { get; set; }
        public int? folder_attributes { get; set; }

        public static Backup Capture(string path)
        {
            string ini = Path.Combine(path, "desktop.ini");
            bool exists = File.Exists(ini);
            if (exists && (File.GetAttributes(ini) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("不支持链接形式的 desktop.ini。");
            return new Backup
            {
                display_path = path,
                folder_attributes = (int)File.GetAttributes(path),
                ini_existed = exists,
                ini_attributes = exists ? (int?)File.GetAttributes(ini) : null,
                ini_content = exists ? Convert.ToBase64String(File.ReadAllBytes(ini)) : null
            };
        }

        public void Restore(string path)
        {
            var file = Path.Combine(path, "desktop.ini");
            var content = ini_existed ? Convert.FromBase64String(ini_content ?? "") : null;
            if (File.Exists(file))
            {
                File.SetAttributes(file, FileAttributes.Normal);
                try { Shell.SetIcon(path, ""); } catch (System.Runtime.InteropServices.COMException) { }
                if (File.Exists(file)) File.SetAttributes(file, FileAttributes.Normal);
            }
            if (ini_existed)
            {
                File.WriteAllBytes(file, content);
                File.SetAttributes(file, (FileAttributes)(ini_attributes ?? (int)FileAttributes.Normal));
            }
            else File.Delete(file);
            if (folder_attributes.HasValue) File.SetAttributes(path, (FileAttributes)folder_attributes.Value);
        }
    }

    internal sealed class Store
    {
        public List<string> restored_pictures { get; set; } = new List<string>();
        public int version { get; set; } = 1;
        public List<string> folders { get; set; } = new List<string>();
        public Dictionary<string, Backup> backups { get; set; } = new Dictionary<string, Backup>();
        static JavaScriptSerializer Json() => new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static Store Read()
        {
            if (!File.Exists(Paths.Data)) return new Store();
            using (var stream = File.Open(Paths.Data, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            using (var reader = new StreamReader(stream))
                return Parse(reader.ReadToEnd());
        }
        public static Store Parse(string text)
        {
            var store = Json().Deserialize<Store>(text);
            if (store == null || store.version != 1 || store.backups == null || store.folders == null || store.restored_pictures == null)
                throw new InvalidDataException("无法读取备份文件：" + Paths.Data);
            return store;
        }
        // Older menu versions only wrote backups. Merge once, respecting explicit removals.
        bool IncludeRecordedFolders()
        {
            var seen = new HashSet<string>(folders.Select(Paths.Key), StringComparer.OrdinalIgnoreCase);
            int before = folders.Count;
            foreach (var record in backups.Values)
                if (!record.hidden_from_list && record.color != null && seen.Add(Paths.Key(record.display_path)))
                    folders.Add(record.display_path);
            return folders.Count != before;
        }

        public static Store ForDisplay()
        {
            var snapshot = Read();
            if (!snapshot.IncludeRecordedFolders()) return snapshot;
            Edit(latest =>
            {
                if (latest.IncludeRecordedFolders()) latest.Save();
                snapshot = latest;
            });
            return snapshot;
        }

        public static void Edit(Action<Store> action)
        {
            using (var mutex = new Mutex(false, @"Local\FolderHeat.CSharp.Store"))
            {
                try { if (!mutex.WaitOne(15000)) throw new IOException("配色记录正在使用中。"); }
                catch (AbandonedMutexException) { }
                try { action(Read()); }
                finally { mutex.ReleaseMutex(); }
            }
        }
        bool snapshotTaken;
        public void BeforeChange()
        {
            if (snapshotTaken) return;
            DataFiles.Snapshot();
            snapshotTaken = true;
        }
        public void Save()
        {
            BeforeChange();
            Directory.CreateDirectory(Path.GetDirectoryName(Paths.Data));
            string tmp = Paths.Data + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, Json().Serialize(this), new UTF8Encoding(false));
                if (File.Exists(Paths.Data)) File.Replace(tmp, Paths.Data, null);
                else File.Move(tmp, Paths.Data);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
    }

    internal static class Engine
    {
        static void Apply(string folder, string icon)
        {
            string file = Path.Combine(folder, "desktop.ini");
            byte[] bytes = File.Exists(file) ? File.ReadAllBytes(file) : new byte[0];
            if (File.Exists(file)) File.SetAttributes(file, FileAttributes.Normal);
            if (bytes.Length < 2 || bytes[0] != 255 || bytes[1] != 254)
            {
                string text;
                try { text = new UTF8Encoding(false, true).GetString(bytes); }
                catch (DecoderFallbackException) { text = Encoding.Default.GetString(bytes); }
                File.WriteAllText(file, text.TrimStart('\uFEFF'), Encoding.Unicode);
            }
            Shell.SetIcon(folder, icon);
            if (!String.Equals(Shell.Resource(folder), icon + ",0", StringComparison.OrdinalIgnoreCase))
                throw new IOException("系统没有保存指定图标。");
            File.SetAttributes(folder, File.GetAttributes(folder) | FileAttributes.ReadOnly);
            File.SetAttributes(file, FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive);
        }

        public static int Change(IEnumerable<string> paths, string color, bool repair = false, byte[] picture = null)
        {
            var errors = new List<string>();
            var parents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int count = 0;
            Store.Edit(store =>
            {
                // Import and collect under the same lock as the folder update.
                if (picture != null)
                {
                    store.BeforeChange();
                    color = PictureIcon.Import(picture);
                }
                var released = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var targets = paths ?? store.backups.Values.Select(b => b.display_path).ToArray();
                foreach (var input in targets.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        string path = Paths.Full(input), key = Paths.Key(path);
                        store.backups.TryGetValue(key, out Backup original);
                        string selected = repair ? original?.color : color;
                        if (repair && (selected == null || !Directory.Exists(path))) continue;
                        if (selected == null && original == null) continue;
                        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("文件夹不存在，已保留备份。");
                        string icon = selected == null ? null :
                            PictureIcon.IsPicture(selected) ? PictureIcon.Resolve(selected) : Palette.IconFile(selected);
                        if (repair && String.Equals(Shell.Resource(path), icon + ",0", StringComparison.OrdinalIgnoreCase)) continue;
                        store.BeforeChange();
                        var previous = Backup.Capture(path);
                        previous.color = original?.color;
                        bool wasHidden = original?.hidden_from_list ?? false;
                        bool appended = false;
                        if (original == null)
                        {
                            store.backups[key] = previous;
                            try { store.Save(); } // Persist before changing the folder.
                            catch { store.backups.Remove(key); throw; }
                        }
                        try
                        {
                            if (selected == null)
                            {
                                original.Restore(path);
                                PictureCache.ProtectRestored(store, original);
                                store.backups.Remove(key);
                            }
                            else
                            {
                                Apply(path, icon);
                                store.backups[key].color = selected;
                                if (!repair)
                                {
                                    store.backups[key].hidden_from_list = false;
                                    appended = !store.folders.Contains(path, StringComparer.OrdinalIgnoreCase);
                                    if (appended) store.folders.Add(path);
                                }
                            }
                            store.Save();
                        }
                        catch
                        {
                            if (appended) store.folders.RemoveAt(store.folders.Count - 1);
                            if (original != null) original.hidden_from_list = wasHidden;
                            store.backups[key] = original ?? previous;
                            previous.Restore(path);
                            if (original == null) store.backups.Remove(key);
                            else original.color = previous.color;
                            store.Save();
                            throw;
                        }
                        if (PictureIcon.IsPicture(previous.color) && previous.color != selected &&
                            PictureCache.WasApplied(previous))
                            released.Add(previous.color);
                        Shell.Changed(path);
                        var parent = Path.GetDirectoryName(path);
                        if (parent != null) parents.Add(parent);
                        count++;
                    }
                    catch (Exception e) { errors.Add(input + "：" + e.Message); }
                }
                if (errors.Count == 0 && released.Count > 0)
                    PictureCache.Collect(released);
            });
            Shell.Refresh(parents);
            if (errors.Count > 0) throw new IOException(string.Join(Environment.NewLine, errors));
            return count;
        }
    }
}
