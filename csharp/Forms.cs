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
            catch (Exception ex) { Notice.Info(this, ex.Message, "操作未完成", true); }
        }

        protected RoundedButton ButtonAt(Control container, string text, int x, int y, int width, Action action, int height = 34)
        {
            var b = new RoundedButton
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
            b.Click += (s, e) => Run(action);
            container.Controls.Add(b);
            return b;
        }

        internal static string PickCustom(IWin32Window owner, string current = null, Action<Image,string> preview = null)
        {
            var initial = Palette.Custom(current) ? ColorTranslator.FromHtml("#" + current.Substring(4)) :
                FolderArt.Tint(Palette.Names.Contains(current) ? Array.IndexOf(Palette.Names, current) : 4);
            using (var dialog = new LivePalette(initial, preview))
                return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.Choice : null;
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
        public byte[] Picture;
        public MiniForm(string path)
        {
            Text = "文件夹配色";
            ClientSize = new Size(304, 238);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.Manual;
            MinimizeBox = MaximizeBox = false;
            TopMost = true;
            KeyPreview = true;
            Controls.Add(new Label { Text = new DirectoryInfo(path).Name, AutoEllipsis = true, Left = 12, Top = 10, Width = 280, Height = 24 });
            Swatches(this, 12, 38, 4, 64, Finish);
            var custom = new ColorDot(-1);
            custom.SetBounds(133, 143, 38, 38);
            Controls.Add(custom);
            custom.Click += (sender, args) => Run(() =>
            {
                var color = PickCustom(this);
                if (color != null) Finish(color);
            });
            ButtonAt(this, "选择图片…", 12, 188, 136, () =>
            {
                var file = PictureIcon.Pick(this);
                if (file != null) { Picture = file; Finish(null); }
            });
            ButtonAt(this, "还原图标", 156, 188, 136, () => Finish(null));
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
        readonly FolderList list = new FolderList();
        readonly Panel actions = new Panel();
        readonly Label count = new Label { ForeColor = Color.SlateGray, TextAlign = ContentAlignment.MiddleLeft };
        readonly Label chosen = new Label { TextAlign = ContentAlignment.MiddleLeft };
        readonly AppMenu more = new AppMenu();
        readonly AppMenu row = new AppMenu(188);
        readonly ToolTip tips = new ToolTip();
        bool loading;
        readonly Label status = new Label { AutoEllipsis = true };
        string[] Selected => list.SelectedItems.Cast<ListViewItem>().Select(i => (string)i.Tag).ToArray();
        readonly FilterButton filter = new FilterButton();
        readonly Timer sync = new Timer { Interval = 650 };
        DateTime lastWrite;
        int total;

        public MainForm()
        {
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(868, 526);
            MinimumSize = new Size(830, 420);
            BackColor = Color.White;
            var right = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(new Label { Left = 22, Top = 18, Width = 143, Height = 38, Text = "文件夹配色",
                TextAlign = ContentAlignment.MiddleLeft, Font = new Font(Font.FontFamily, 15, FontStyle.Bold) });
            count.SetBounds(172, 19, 138, 38);
            Controls.Add(count);
            var add = ButtonAt(this, "添加文件夹", 474, 19, 130, () => Add(FolderPicker.Select(this)), 38);
            add.Anchor = right;
            add.Mark = ButtonMark.Add;
            add.BackColor = RoundedButton.Accent;
            add.ForeColor = Color.White;
            add.FlatAppearance.BorderSize = 0;
            filter.SetBounds(614, 19, 128, 38);
            filter.Anchor = right;
            filter.SelectedIndexChanged += (s, e) => Run(() => Reload(Array.Empty<string>()));
            Controls.Add(filter);
            var options = ButtonAt(this, "更多", 752, 19, 92, () => { }, 38);
            options.Mark = ButtonMark.Down;
            options.Anchor = right;
            tips.SetToolTip(options, "更多操作与设置");
            options.Click += (s, e) => more.Show(options, new Point(options.Width, options.Height),
                ToolStripDropDownDirection.BelowLeft);
            more.Entry("右键菜单设置", "\uE713", () => Run(() =>
            {
                using (var settings = new MenuSettings()) settings.ShowDialog(this);
            }));
            var tools = new AppMenu(212);
            tools.Entry("打开数据目录", "\uE8B7", () => Run(() => Process.Start(DataFiles.Root)));
            tools.Entry("检查图标与记录", "\uE721", () => Run(() =>
                Notice.Info(this, DataFiles.Check(true), "数据检查")));
            tools.Items.Add(new ToolStripSeparator());
            tools.Entry("导出备份", "\uE898", () => Run(ExportData));
            tools.Entry("导入并合并备份", "\uE896", () => Run(ImportData));
            more.Entry("数据与备份", "\uE8B8", null).DropDown = tools;
            more.Entry("图片缓存", "\uE91B", () => Run(() => PictureCache.Manage(this)));
            more.Entry("刷新列表", "\uE72C", () => Run(() => Reload()));
            more.Items.Add(new ToolStripSeparator());
            more.Entry("还原全部图标", "\uE7A7", () => Run(ClearAll), true);

            row.Entry("打开文件夹", "\uE8B7", () => Run(Open));
            row.Entry("修复所选图标", "\uE90F", () => Run(() =>
            {
                var paths = RequireSelection();
                if (!Notice.Ask(this, $"将按记录替换所选 {paths.Length} 个文件夹的当前图标。", "修复图标", "修复")) return;
                int repaired = Engine.Change(paths, null, true);
                Reload(paths);
                Notice.Info(this, $"已修复 {repaired} 个图标。", "修复图标");
            }));
            row.Items.Add(new ToolStripSeparator());
            row.Entry("从列表移除", "\uE738", () => Run(Remove));
            row.Opening += (s, e) => e.Cancel = list.SelectedItems.Count == 0;
            list.ContextMenuStrip = row;
            list.SetBounds(14, 76, 840, 358);
            list.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
            list.SelectedIndexChanged += (s, e) => UpdateStatus();
            list.DoubleClick += (s, e) => Run(Open);
            list.KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == Keys.A) { foreach (ListViewItem item in list.Items) item.Selected = true; e.Handled = true; }
                if (e.KeyCode == Keys.Enter && list.SelectedItems.Count > 0) Run(Open);
            };
            list.DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            list.DragDrop += (s, e) => Run(() => Add(((string[])e.Data.GetData(DataFormats.FileDrop)).Where(Directory.Exists)));
            Controls.Add(list);
            var footer = new Panel { Left = 0, Top = 446, Width = 868, Height = 80,
                BackColor = Color.FromArgb(247, 249, 253),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Controls.Add(footer);
            footer.Paint += (s, e) => e.Graphics.DrawLine(Pens.Gainsboro, 0, 0, footer.Width, 0);
            status.SetBounds(24, 24, 814, 30);
            status.ForeColor = Color.SlateGray;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            footer.Controls.Add(status);
            actions.SetBounds(20, 8, 828, 62);
            actions.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            footer.Controls.Add(actions);
            chosen.SetBounds(4, 12, 98, 38);
            actions.Controls.Add(chosen);
            for (int i = 0; i < Palette.Names.Length; i++)
            {
                string name = Palette.Names[i];
                var dot = new ColorDot(i);
                dot.SetBounds(104 + i * 39, 11, 38, 38);
                dot.Click += (s, e) => Run(() => Apply(name));
                tips.SetToolTip(dot, dot.AccessibleName);
                actions.Controls.Add(dot);
            }
            var custom = new ColorDot(-1);
            custom.SetBounds(104 + Palette.Names.Length * 39, 11, 38, 38);
            actions.Controls.Add(custom);
            tips.SetToolTip(custom, "自定义颜色 · 实时预览");
            custom.Click += (sender, args) => Run(() =>
            {
                var paths = RequireSelection();
                var color = PickCustom(this, list.SelectedItems[0].ImageKey, list.Preview);
                if (color == null) return;
                try { Engine.Change(paths, color); } finally { Reload(paths); }
            });
            var pictureButton = ButtonAt(actions, "换图片…", 606, 11, 106, () =>
            {
                var paths = RequireSelection();
                var file = PictureIcon.Pick(this);
                if (file == null) return;
                try { Engine.Change(paths, null, picture: file); } finally { Reload(paths); }
            }, 38);
            pictureButton.Anchor = right;
            var restore = ButtonAt(actions, "还原所选", 724, 11, 100, () => Apply(null), 38);
            restore.Anchor = right;
            filter.Secondary = options.Secondary = pictureButton.Secondary = restore.Secondary = true;
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape && !filter.DroppedDown) list.SelectedItems.Clear();
                if (e.KeyCode == Keys.F5) Run(() => Reload());
            };
            Reload();

            sync.Tick += (s, e) => SyncChanges();
            Activated += (s, e) => SyncChanges();
            Disposed += (s, e) => { sync.Dispose(); tools.Dispose(); more.Dispose(); row.Dispose(); tips.Dispose(); };
            sync.Start();
            Shown += (s, e) => Run(() =>
            {
                string warning = DataFiles.Check(false);
                if (warning.Length > 0) status.Text = warning.Replace("「数据」", "「更多 → 数据与备份」");
            });
        }

        void ExportData()
        {
            using (var dialog = new SaveFileDialog { InitialDirectory = DataFiles.Root,
                Filter = "配色备份|*.zip", FileName = "FolderHeat-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                DataFiles.Export(dialog.FileName);
                Notice.Info(this, "已导出 " + dialog.FileName, "数据与备份");
            }
        }

        void ImportData()
        {
            using (var dialog = new OpenFileDialog { InitialDirectory = DataFiles.Root, Filter = "配色备份|*.zip" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (!Notice.Ask(this, "仅导入可信备份。将保留当前记录，合并缺失项，不会直接更改文件夹图标。", "合并备份", "导入并合并")) return;
                int count = DataFiles.Import(dialog.FileName);
                filter.SelectedIndex = 0;
                Reload();
                Notice.Info(this, $"新增 {count} 条图标记录。需要应用时，请选中对应项目并使用右键菜单中的「修复所选图标」。",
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

        void UpdateStatus()
        {
            if (loading) return;
            int n = list.SelectedItems.Count;
            count.Text = filter.SelectedIndex == 0 ? $"{total} 个" : $"{list.Items.Count} / {total} 个";
            chosen.Text = $"已选 {n} 项";
            status.Text = "勾选文件夹即可换色、换图片或还原。双击打开，右键查看更多操作。";
            actions.Visible = n > 0;
            status.Visible = n == 0;
        }

        void Reload(IEnumerable<string> selection = null)
        {
            var selected = new HashSet<string>(selection ?? Selected, StringComparer.OrdinalIgnoreCase);
            var stamp = File.GetLastWriteTimeUtc(Paths.Data);
            var data = Store.ForDisplay();
            total = data.folders.Count;
            var top = list.TopItem?.Tag as string;
            loading = true;
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                list.ResetIcons();
                foreach (string path in data.folders)
                {
                    data.backups.TryGetValue(Paths.Key(path), out Backup record);
                    int i = Array.IndexOf(Palette.Names, record?.color);
                    bool colored = Palette.IsColor(record?.color);
                    bool picture = PictureIcon.IsPicture(record?.color);
                    if ((filter.SelectedIndex == 1 && !colored) ||
                        (filter.SelectedIndex == 2 && !picture) ||
                        (filter.SelectedIndex == 3 && (colored || picture))) continue;
                    bool exists = Directory.Exists(path);
                    string label = !exists ? "文件夹不存在" : picture ? "自定义图片" :
                        Palette.Custom(record?.color) ? "#" + record.color.Substring(4) : i < 0 ? "未设置" : Palette.Labels[i] + "色";
                    var item = new ListViewItem(new DirectoryInfo(path).Name) { ToolTipText = label };
                    item.Tag = path;
                    item.ImageKey = picture || colored ? record.color : "yellow";
                    list.Items.Add(item);
                    item.Selected = selected.Contains(path);
                }
            }
            finally { list.EndUpdate(); loading = false; }
            list.EmptyText = total == 0 ? "拖入文件夹，或点击上方「添加文件夹」" : "当前筛选下没有文件夹";
            list.FitColumn();
            list.Invalidate();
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
            if (!Notice.Ask(this, "将恢复所有文件夹的原图标，包括已从列表移除和被筛选隐藏的项目。", "还原全部图标", "全部还原", true)) return;
            try { Engine.Change(null, null); } finally { Reload(); }
        }
    }
}
