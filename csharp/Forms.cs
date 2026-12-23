using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Windows.Forms;

namespace FolderHeat
{
    internal class AppForm : Form
    {
        protected AppForm()
        {
            Font = new Font("Microsoft YaHei UI", 9);
            Icon = Icon.ExtractAssociatedIcon(Paths.Exe);
            Text = Program.Title;
            BackColor = Color.FromArgb(246, 248, 252);
            ForeColor = Color.FromArgb(34, 48, 72);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
        }

        protected void Run(Action action)
        {
            try { action(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        protected Button ButtonAt(Control container, string text, int x, int y, int width, Action action, int height = 34)
        {
            var b = new Button
            {
                Text = text,
                Left = x,
                Top = y,
                Width = width,
                Height = height,
                BackColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(209, 218, 230);
            b.Click += (s, e) => Run(action);
            container.Controls.Add(b);
            return b;
        }

        protected void Swatches(Control container, int x, int y, int columns, int width, Action<string> pick)
        {
            for (int i = 0; i < Palette.Names.Length; i++)
            {
                string color = Palette.Names[i];
                var button = ButtonAt(container, Palette.Labels[i], x + i % columns * (width + 8), y + i / columns * 52, width, () => pick(color), 44);
                button.FlatAppearance.BorderSize = 0;
                button.BackColor = Color.FromArgb(unchecked((int)0xff000000) | Palette.Colors[i]);
                button.ForeColor = i == 2 ? Color.FromArgb(82, 57, 0) : Color.White;
                button.AccessibleName = Palette.Labels[i] + "色";
            }
        }
    }

    internal sealed class MiniForm : AppForm
    {
        public string Choice;
        public string ImagePath;
        public MiniForm(string path)
        {
            Text = "文件夹配色";
            ClientSize = new Size(304, 194);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.Manual;
            MinimizeBox = MaximizeBox = false;
            TopMost = true;
            KeyPreview = true;
            Controls.Add(new Label { Text = new DirectoryInfo(path).Name, AutoEllipsis = true, Left = 12, Top = 10, Width = 280, Height = 24 });
            Swatches(this, 12, 38, 4, 64, Finish);
            ButtonAt(this, "选择图片…", 12, 144, 136, () =>
            {
                var file = PictureIcon.Pick(this);
                if (file != null) { ImagePath = file; Finish(null); }
            });
            ButtonAt(this, "还原图标", 156, 144, 136, () => Finish(null));
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            Load += (s, e) =>
            {
                var pos = Cursor.Position;
                var bounds = Screen.FromPoint(pos).WorkingArea;
                Location = new Point(Math.Max(bounds.Left, Math.Min(pos.X, bounds.Right - Width)),
                    Math.Max(bounds.Top, Math.Min(pos.Y, bounds.Bottom - Height)));
            };
        }
        void Finish(string name) { Choice = name; DialogResult = DialogResult.OK; }
    }

    internal sealed class MainForm : AppForm
    {
        readonly ListView list = new ListView
        {
            View = View.Details,
            MultiSelect = true,
            FullRowSelect = true,
            HideSelection = false,
            BorderStyle = BorderStyle.FixedSingle,
            AllowDrop = true
        };
        readonly Label status = new Label { AutoEllipsis = true };
        string[] Selected => list.SelectedItems.Cast<ListViewItem>().Select(i => (string)i.Tag).ToArray();
        readonly ComboBox filter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly Timer sync = new Timer { Interval = 650 };
        DateTime lastWrite;
        int colored, total;

        public MainForm()
        {
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(960, 620);
            MinimumSize = new Size(882, 500);
            Controls.Add(new Label { Left = 20, Top = 14, Width = 284, Height = 36, Text = Text, Font = new Font(Font.FontFamily, 16, FontStyle.Bold) });
            Controls.Add(new Label { Left = 22, Top = 55, Width = 570, Height = 24, Text = "拖入文件夹，或按住 Ctrl / Shift 多选。选中后点击色块或选择图片来更换图标。" });
            filter.Items.AddRange(new object[] { "全部", "已配色", "自定义图片", "未设置" });
            filter.SelectedIndex = 0;
            filter.AccessibleName = "筛选图标";
            filter.SetBounds(810, 54, 130, 30);
            filter.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            filter.SelectedIndexChanged += (s, e) => Run(() => Reload());
            Controls.Add(filter);
            ButtonAt(this, "添加文件夹…", 20, 88, 120, () => Add(FolderPicker.Select(this)));
            ButtonAt(this, "从列表移除", 148, 88, 102, Remove);
            ButtonAt(this, "打开文件夹", 258, 88, 100, Open);
            ButtonAt(this, "刷新", 366, 88, 68, () => Reload());
            ButtonAt(this, "添加到右键菜单", 620, 88, 126, () => SetMenu(true)).Anchor = AnchorStyles.Top | AnchorStyles.Right;
            ButtonAt(this, "移除右键菜单", 754, 88, 116, () => SetMenu(false)).Anchor = AnchorStyles.Top | AnchorStyles.Right;
            var system = ButtonAt(this, "系统 ▾", 878, 88, 62, () => { });
            system.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            ButtonAt(this, "图片缓存…", 830, 16, 110, () => PictureCache.Manage(this)).Anchor = AnchorStyles.Top | AnchorStyles.Right;
            var dataButton = ButtonAt(this, "数据 ▾", 732, 16, 90, () => { });
            dataButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            var tools = new ContextMenuStrip();
            tools.Items.Add("打开数据目录", null, (s, e) => Run(() => Process.Start(DataFiles.Root)));
            tools.Items.Add("检查图标与记录…", null, (s, e) => Run(() =>
                MessageBox.Show(this, DataFiles.Check(true), "数据检查")));
            tools.Items.Add("修复所选图标…", null, (s, e) => Run(() =>
            {
                var paths = RequireSelection();
                if (MessageBox.Show(this, "按记录重新设置所选文件夹的图标？会替换当前图标。", "修复图标",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                int count = Engine.Change(paths, null, true);
                Reload(paths);
                status.Text = $"已修复 {count} 个图标。";
            }));
            tools.Items.Add("导出备份…", null, (s, e) => Run(ExportData));
            tools.Items.Add("导入并合并备份…", null, (s, e) => Run(ImportData));
            dataButton.Click += (s, e) => tools.Show(dataButton, 0, dataButton.Height);
            var menu = new ContextMenuStrip();
            menu.Items.Add("安装 / 更新系统菜单…", null, (s, e) => Run(() => SystemMenu(true)));
            menu.Items.Add("移除系统菜单 / 恢复原菜单…", null, (s, e) => Run(() => SystemMenu(false)));
            system.Click += (s, e) => menu.Show(system, 0, system.Height);
            list.SetBounds(20, 136, 920, 296);
            list.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
            list.Columns.Add("图标", 90); list.Columns.Add("文件夹", 650); list.Columns.Add("状态", 140);
            list.Resize += (s, e) => list.Columns[1].Width = Math.Max(140, list.ClientSize.Width - list.Columns[0].Width - list.Columns[2].Width - 22);
            list.SelectedIndexChanged += (s, e) => UpdateStatus();
            list.DoubleClick += (s, e) => Run(Open);
            list.KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == Keys.A) { foreach (ListViewItem item in list.Items) item.Selected = true; e.Handled = true; }
                if (e.KeyCode == Keys.Enter) Run(Open);
            };
            list.DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            list.DragDrop += (s, e) => Run(() => Add(((string[])e.Data.GetData(DataFormats.FileDrop)).Where(Directory.Exists)));
            Controls.Add(list);
            var footer = new Panel { Left = 20, Top = 448, Width = 920, Height = 165, Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Controls.Add(footer);
            footer.Controls.Add(new Label { Text = "为所选文件夹设置图标", Width = 400, Height = 24 });
            Swatches(footer, 0, 26, 8, 86, Apply);
            ButtonAt(footer, "选择图片…", 0, 84, 120, () =>
            {
                var paths = RequireSelection();
                var file = PictureIcon.Pick(this);
                if (file == null) return;
                try { Engine.Change(paths, null, imagePath: file); } finally { Reload(paths); }
            });
            ButtonAt(footer, "还原所选图标", 130, 84, 120, () => Apply(null));
            ButtonAt(footer, "还原全部图标", 260, 84, 120, ClearAll);
            footer.Controls.Add(new Label { Text = "图片等比居中，支持透明背景。", Left = 400, Top = 92, Width = 410 });
            status.SetBounds(0, 133, 800, 26);
            footer.Controls.Add(status);
            Reload();

            sync.Tick += (s, e) => SyncChanges();
            Activated += (s, e) => SyncChanges();
            Disposed += (s, e) => sync.Dispose();
            sync.Start();
            Shown += (s, e) => Run(() =>
            {
                string warning = DataFiles.Check(false);
                if (warning.Length > 0) status.Text = warning;
            });
        }

        void ExportData()
        {
            using (var dialog = new SaveFileDialog { InitialDirectory = DataFiles.Root,
                Filter = "配色备份|*.zip", FileName = "FolderHeat-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                DataFiles.Export(dialog.FileName);
                status.Text = "已导出 " + dialog.FileName;
            }
        }

        void ImportData()
        {
            using (var dialog = new OpenFileDialog { InitialDirectory = DataFiles.Root, Filter = "配色备份|*.zip" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (MessageBox.Show(this, "仅导入自己信任的备份。将保留当前记录，合并缺失项，不会直接更改文件夹图标。继续吗？",
                    "合并备份", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
                    != DialogResult.Yes) return;
                int count = DataFiles.Import(dialog.FileName);
                filter.SelectedIndex = 0;
                Reload();
                MessageBox.Show(this, $"新增 {count} 条图标记录。需要应用时，请选中对应项目并使用「数据 → 修复所选图标」。",
                    "导入完成");
            }
        }

        void SyncChanges()
        {
            try
            {
                if (File.GetLastWriteTimeUtc(Paths.Data) != lastWrite) Reload();
            }
            catch (Exception ex) { status.Text = "同步失败，稍后重试。" + ex.Message; }
        }

        void UpdateStatus() => status.Text = $"共 {total} 个文件夹    显示 {list.Items.Count} 个    已设置 {colored} 个    已选 {list.SelectedItems.Count} 个";
        void Reload(IEnumerable<string> selection = null)
        {
            var selected = new HashSet<string>(selection ?? Selected, StringComparer.OrdinalIgnoreCase);
            var stamp = File.GetLastWriteTimeUtc(Paths.Data);
            var data = Store.ForDisplay();
            total = data.folders.Count;
            var top = list.TopItem?.Tag as string;
            list.BeginUpdate();
            try
            {
                list.Items.Clear(); colored = 0;
                foreach (string path in data.folders)
                {
                    data.backups.TryGetValue(Paths.Key(path), out Backup record);
                    int i = Array.IndexOf(Palette.Names, record?.color);
                    bool picture = PictureIcon.IsPicture(record?.color);
                    if ((filter.SelectedIndex == 1 && i < 0) ||
                        (filter.SelectedIndex == 2 && !picture) ||
                        (filter.SelectedIndex == 3 && (i >= 0 || picture))) continue;
                    bool exists = Directory.Exists(path);
                    if (picture || i >= 0) colored++;
                    var item = new ListViewItem(new[] { picture ? "图片" : i < 0 ? "—" : Palette.Labels[i], path, !exists ? "文件夹不存在" : picture ? "自定义图片" : i < 0 ? "未设置" : "已着色" });
                    item.Tag = path;
                    item.UseItemStyleForSubItems = false;
                    if (i >= 0 && exists)
                    {
                        item.BackColor = Color.FromArgb(unchecked((int)0xff000000) | Palette.Colors[i]);
                        item.ForeColor = i == 2 ? Color.Black : Color.White;
                    }
                    list.Items.Add(item);
                    item.Selected = selected.Contains(path);
                }
            }
            finally { list.EndUpdate(); }
            if (top != null && list.IsHandleCreated)
            {
                var row = list.Items.Cast<ListViewItem>().FirstOrDefault(x => (string)x.Tag == top);
                if (row != null) list.TopItem = row;
            }
            lastWrite = stamp;
            UpdateStatus();
        }

        string[] RequireSelection()
        {
            var paths = Selected;
            if (paths.Length == 0) throw new InvalidOperationException("请先选择文件夹。");
            return paths;
        }
        void Add(IEnumerable<string> paths)
        {
            var added = paths.Select(Paths.Full).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (added.Length == 0) return;
            Store.Edit(db =>
            {
                db.folders = db.folders.Union(added, StringComparer.OrdinalIgnoreCase).ToList();
                foreach (var path in added)
                    if (db.backups.TryGetValue(Paths.Key(path), out Backup b)) b.hidden_from_list = false;
                db.Save();
            });
            filter.SelectedIndex = 0;
            Reload(added);
            if (list.SelectedItems.Count > 0) list.SelectedItems[0].EnsureVisible();
        }
        void Remove()
        {
            var paths = RequireSelection();
            Store.Edit(db =>
            {
                db.folders = db.folders.Except(paths, StringComparer.OrdinalIgnoreCase).ToList();
                foreach (var path in paths)
                    if (db.backups.TryGetValue(Paths.Key(path), out Backup b)) b.hidden_from_list = true;
                db.Save();
            });
            Reload();
        }
        void Open()
        {
            foreach (var path in RequireSelection())
                if (Directory.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" });
        }
        void Apply(string color)
        {
            var paths = RequireSelection();
            try { Engine.Change(paths, color); } finally { Reload(); }
        }
        void ClearAll()
        {
            if (MessageBox.Show(this, "还原所有已更换图标的文件夹，包括已从列表移除的项目？", "还原全部图标", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { Engine.Change(null, null); } finally { Reload(); }
        }
        void SetMenu(bool enabled)
        {
            Menus.User(enabled);
            status.Text = enabled ? "已设置当前用户菜单及“发送到”色板。" : "已移除当前用户入口。系统级菜单请从“系统”管理。";
        }
        void SystemMenu(bool enabled)
        {
            Menus.RequestSystem(enabled);
            status.Text = enabled ? "系统级右键菜单已安装。" : "已移除 C# 系统菜单，有旧菜单时已还原。";
        }
    }
}
