using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace FolderHeat
{
    internal static class DataFiles
    {
        public const string Name = "colored-folders.json";
        public static string Root => Path.GetDirectoryName(Paths.Data);
        static string History => Path.Combine(Root, "backups");
        static string Version => typeof(Store).Assembly.GetName().Version.ToString(3);
        static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;

        public static void Initialize(bool importing = false)
        {
            Directory.CreateDirectory(Root);
            if ((File.GetAttributes(Root) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("固定数据目录不能是链接。");
            Store.Edit(db =>
            {
                string marker = Path.Combine(Root, "app-version.txt");
                if (importing && !File.Exists(Paths.Data)) return;
                if (File.Exists(marker) && !File.Exists(Paths.Data))
                    throw new IOException("记录文件缺失，请从 backups 中恢复后重试。");
                if (File.Exists(marker) && File.ReadAllText(marker) == Version) return;
                if (File.Exists(Paths.Data))
                {
                    Directory.CreateDirectory(History);
                    Archive(Path.Combine(History, "upgrade-" + Version + "-" + Guid.NewGuid().ToString("N") + ".zip"));
                }
                var legacy = new[] { Paths.SystemData(),
                    Path.Combine(Path.GetDirectoryName(Paths.Exe), "data", Name), Path.Combine(Paths.Home, Name) };
                foreach (var path in legacy.Distinct(IgnoreCase))
                {
                    if (IgnoreCase.Equals(path, Paths.Data) || !File.Exists(path)) continue;
                    var old = Store.Parse(File.ReadAllText(path));
                    Merge(db, old, true, Path.GetDirectoryName(path));
                }
                if (!File.Exists(Paths.Data)) db.Save();
                File.WriteAllText(marker, Version);
            });
        }

        public static void Snapshot()
        {
            if (!File.Exists(Paths.Data)) return;
            Directory.CreateDirectory(History);
            var slots = Enumerable.Range(0, 10).Select(i => Path.Combine(History, "auto-" + i + ".zip"));
            Archive(slots.OrderBy(File.GetLastWriteTimeUtc).First());
        }

        static void Archive(string destination)
        {
            string temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                using (var zip = new ZipArchive(output, ZipArchiveMode.Create))
                {
                    Add(zip, Paths.Data, Name);
                    if (Directory.Exists(PictureIcon.DirectoryPath))
                        foreach (string file in Directory.GetFiles(PictureIcon.DirectoryPath, "img-*.ico"))
                            if (PictureIcon.IsPicture(Path.GetFileNameWithoutExtension(file)))
                                Add(zip, file, "pictures/" + Path.GetFileName(file));
                }
                if (File.Exists(destination)) File.Replace(temp, destination, null);
                else File.Move(temp, destination);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        static void Add(ZipArchive zip, string path, string name)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("无法备份链接文件：" + path);
            using (var src = File.OpenRead(path))
            using (var dst = zip.CreateEntry(name, CompressionLevel.Fastest).Open()) src.CopyTo(dst);
        }

        public static void Export(string path)
        {
            if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) throw new IOException("请选择 ZIP 文件。");
            Store.Edit(db => Archive(path));
        }

        static byte[] ReadEntry(ZipArchiveEntry entry, int limit)
        {
            if (entry == null || entry.Length > limit) throw new InvalidDataException("备份内容不完整或过大。");
            using (var input = entry.Open())
            {
                byte[] bytes = new byte[(int)entry.Length];
                int offset = 0;
                while (offset < bytes.Length)
                {
                    int n = input.Read(bytes, offset, bytes.Length - offset);
                    if (n == 0) throw new InvalidDataException("备份已截断。");
                    offset += n;
                }
                if (input.ReadByte() != -1) throw new InvalidDataException("备份大小不符。");
                return bytes;
            }
        }

        static void SavePicture(string id, byte[] bytes)
        {
            using (var sha = SHA256.Create())
                if (!IgnoreCase.Equals(id, "img-" + BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "")))
                    throw new InvalidDataException("图片校验失败：" + id);
            Directory.CreateDirectory(PictureIcon.DirectoryPath);
            string dest = Path.Combine(PictureIcon.DirectoryPath, id + ".ico");
            if (File.Exists(dest))
            {
                if (!File.ReadAllBytes(dest).SequenceEqual(bytes)) throw new IOException("同名图片内容不同，已保留当前文件。");
                return;
            }
            using (var stream = File.Open(dest, FileMode.CreateNew, FileAccess.Write))
                stream.Write(bytes, 0, bytes.Length);
        }

        public static int Import(string path)
        {
            int count = 0;
            Store.Edit(db =>
            {
                using (var stream = File.OpenRead(path))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    var source = Store.Parse(Encoding.UTF8.GetString(ReadEntry(zip.GetEntry(Name), 64 << 20)).TrimStart('\uFEFF'));
                    Validate(source);
                    db.BeforeChange();
                    var ids = source.backups.Values.Select(b => b.color).Concat(source.restored_pictures)
                        .Concat(source.backups.Values.Where(b => b.ini_existed)
                            .SelectMany(b => PictureCache.References(Convert.FromBase64String(b.ini_content))));
                    foreach (var id in ids.Where(PictureIcon.IsPicture).Distinct(IgnoreCase))
                    {
                        var entry = zip.GetEntry("pictures/" + id + ".ico");
                        if (entry != null) SavePicture(id, ReadEntry(entry, 2 << 20));
                        else if (source.backups.Values.Any(b => b.color == id)) PictureIcon.Resolve(id);
                    }
                    count = Merge(db, source, false, null);
                    if (!File.Exists(Paths.Data)) db.Save();
                }
            });
            return count;
        }

        static void Validate(Store source)
        {
            foreach (var path in source.folders.Concat(source.backups.Values.Select(b => b.display_path)))
                if (string.IsNullOrWhiteSpace(path) || path.Length < 4 || path[1] != ':' || path[2] != '\\' ||
                    !IgnoreCase.Equals(Paths.Full(path), path.TrimEnd('\\')))
                    throw new InvalidDataException("导入仅支持本地绝对文件夹路径。");
            foreach (var pair in source.backups)
            {
                var b = pair.Value;
                if (!IgnoreCase.Equals(pair.Key, Paths.Key(b.display_path)) ||
                    !(Palette.Names.Contains(b.color) || PictureIcon.IsPicture(b.color)))
                    throw new InvalidDataException("备份路径或图标编号无效。");
                if (b.ini_existed) Convert.FromBase64String(b.ini_content);
            }
        }

        // Never apply an icon as part of a merge. Existing restore points take precedence.
        static int Merge(Store db, Store source, bool legacy, string directory)
        {
            int count = 0;
            var paths = new HashSet<string>(db.folders, IgnoreCase);
            foreach (var b in source.backups.Values)
            {
                string key = Paths.Key(b.display_path);
                if (db.backups.ContainsKey(key)) continue;
                if (legacy)
                {
                    if (!Matches(b)) continue;
                    if (b.ini_existed) Convert.FromBase64String(b.ini_content);
                    if (PictureIcon.IsPicture(b.color))
                    {
                        string file = Path.Combine(directory, "pictures", b.color + ".ico");
                        if (!File.Exists(file)) continue;
                        SavePicture(b.color, File.ReadAllBytes(file));
                    }
                }
                db.backups.Add(key, b);
                if (!b.hidden_from_list && paths.Add(b.display_path)) db.folders.Add(b.display_path);
                count++;
            }
            int before = db.folders.Count;
            foreach (var path in source.folders)
                if (!source.backups.ContainsKey(Paths.Key(path)) && !db.backups.ContainsKey(Paths.Key(path)) &&
                    paths.Add(path)) db.folders.Add(path);
            int pins = db.restored_pictures.Count;
            db.restored_pictures = db.restored_pictures.Union(source.restored_pictures, IgnoreCase).ToList();
            if (count > 0 || before != db.folders.Count || pins != db.restored_pictures.Count) db.Save();
            return count;
        }

        static bool Matches(Backup b)
        {
            if (!Directory.Exists(b.display_path) || (!Palette.Names.Contains(b.color) && !PictureIcon.IsPicture(b.color))) return false;
            var value = Shell.Resource(b.display_path);
            if (!value.EndsWith(",0", StringComparison.Ordinal)) return false;
            var file = value.Substring(0, value.Length - 2).Trim('"');
            return IgnoreCase.Equals(Path.GetFileName(file), b.color + ".ico") && File.Exists(file);
        }

        public static string Check(bool details)
        {
            var db = Store.Read();
            var issues = new List<string>();
            foreach (var b in db.backups.Values)
            {
                if (!Directory.Exists(b.display_path)) issues.Add("无法访问  " + b.display_path);
                else if (!Matches(b)) issues.Add("图标不符或缺失  " + b.display_path);
                else if (PictureIcon.IsPicture(b.color))
                {
                    string file = Path.Combine(PictureIcon.DirectoryPath, b.color + ".ico");
                    if (!File.Exists(file) || !PictureCache.Matches(new FileInfo(file), b.color))
                        issues.Add("图片缓存缺失或校验失败  " + b.display_path);
                }
            }
            if (issues.Count == 0) return details ? $"已核对 {db.backups.Count} 条记录，图标正常。" : "";
            return details ? string.Join(Environment.NewLine, issues.Take(20)) :
                $"发现 {issues.Count} 条异常，请在「数据」中检查。";
        }
    }
}
