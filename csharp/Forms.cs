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
        public byte[] Picture;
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
                if (file != null) { Picture = file; Finish(null); }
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
        readonly FolderList list = new FolderList();
        readonly Panel actions = new Panel();
        readonly Label count = new Label { ForeColor = Color.SlateGray, TextAlign = ContentAlignment.MiddleLeft };
        readonly Label chosen = new Label { TextAlign = ContentAlignment.MiddleLeft };
        readonly ContextMenuStrip more = new ContextMenuStrip();
        readonly ContextMenuStrip row = new ContextMenuStrip();
        readonly ToolTip tips = new ToolTip();
        bool loading;
        readonly Label status = new Label { AutoEllipsis = true };
        string[] Selected => list.SelectedItems.Cast<ListViewItem>().Select(i => (string)i.Tag).ToArray();
        readonly ComboBox filter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly Timer sync = new Timer { Interval = 650 };
        DateTime lastWrite;
        int total;

        public MainForm()
        {
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(868, 526);
            MinimumSize = new Size(748, 420);
            BackColor = Color.White;
            var right = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(new Label { Left = 22, Top = 18, Width = 143, Height = 38, Text = "文件夹配色",
                TextAlign = ContentAlignment.MiddleLeft, Font = new Font(Font.FontFamily, 15, FontStyle.Bold) });
            count.SetBounds(165, 19, 245, 38);
            Controls.Add(count);
            var add = ButtonAt(this, "＋ 添加文件夹", 524, 19, 132, () => Add(FolderPicker.Select(this)), 38);
            add.Anchor = right;
            add.BackColor = Color.FromArgb(48, 93, 204);
            add.ForeColor = Color.White;
            add.FlatAppearance.BorderSize = 0;
            filter.Items.AddRange(new object[] { "全部", "已配色", "自定义图片", "未设置" });
            filter.SelectedIndex = 0;
            filter.AccessibleName = "筛选图标";
            filter.SetBounds(670, 25, 112, 30);
            filter.Anchor = right;
            filter.SelectedIndexChanged += (s, e) => Run(() => Reload(Array.Empty<string>()));
            Controls.Add(filter);
            var options = ButtonAt(this, "•••", 794, 19, 50, () => { }, 38);
            options.AccessibleName = "更多";
            options.Anchor = right;
            tips.SetToolTip(options, "更多操作与设置");
            options.Click += (s, e) => more.Show(options, new Point(options.Width, options.Height),
                ToolStripDropDownDirection.BelowLeft);
            var menus = new ToolStripMenuItem("右键菜单");
            menus.DropDownItems.Add("为当前账户添加", null, (s, e) => Run(() => SetMenu(true)));
            menus.DropDownItems.Add("移除当前账户菜单", null, (s, e) => Run(() => SetMenu(false)));
            menus.DropDownItems.Add(new ToolStripSeparator());
            menus.DropDownItems.Add("安装 / 更新系统菜单…", null, (s, e) => Run(() => SystemMenu(true)));
            menus.DropDownItems.Add("移除系统菜单 / 恢复原菜单…", null, (s, e) => Run(() => SystemMenu(false)));
            more.Items.Add(menus);
            var tools = new ToolStripMenuItem("数据与备份");
            tools.DropDownItems.Add("打开数据目录", null, (s, e) => Run(() => Process.Start(DataFiles.Root)));
            tools.DropDownItems.Add("检查图标与记录…", null, (s, e) => Run(() =>
                MessageBox.Show(this, DataFiles.Check(true), "数据检查")));
            tools.DropDownItems.Add("导出备份…", null, (s, e) => Run(ExportData));
            tools.DropDownItems.Add("导入并合并备份…", null, (s, e) => Run(ImportData));
            more.Items.Add(tools);
            more.Items.Add("图片缓存…", null, (s, e) => Run(() => PictureCache.Manage(this)));
            more.Items.Add("刷新列表", null, (s, e) => Run(() => Reload()));
            more.Items.Add(new ToolStripSeparator());
            more.Items.Add("还原全部图标…", null, (s, e) => Run(ClearAll)).ForeColor = Color.Firebrick;

            row.Items.Add("打开文件夹", null, (s, e) => Run(Open));
            row.Items.Add("修复所选图标…", null, (s, e) => Run(() =>
            {
                var paths = RequireSelection();
                if (MessageBox.Show(this, "按记录重新设置所选文件夹的图标？会替换当前图标。", "修复图标",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                int repaired = Engine.Change(paths, null, true);
                Reload(paths);
                MessageBox.Show(this, $"已修复 {repaired} 个图标。", "修复图标");
            }));
            row.Items.Add(new ToolStripSeparator());
            row.Items.Add("从列表移除", null, (s, e) => Run(Remove));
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
                dot.SetBounds(104 + i * 41, 11, 38, 38);
                dot.Click += (s, e) => Run(() => Apply(name));
                tips.SetToolTip(dot, dot.AccessibleName);
                actions.Controls.Add(dot);
            }
            ButtonAt(actions, "换图片…", 606, 11, 106, () =>
            {
                var paths = RequireSelection();
                var file = PictureIcon.Pick(this);
                if (file == null) return;
                try { Engine.Change(paths, null, picture: file); } finally { Reload(paths); }
            }, 38).Anchor = right;
            var restore = ButtonAt(actions, "还原所选", 724, 11, 100, () => Apply(null), 38);
            restore.Anchor = right;
            restore.FlatAppearance.BorderSize = 0;
            restore.BackColor = footer.BackColor;
            restore.ForeColor = Color.FromArgb(61, 85, 119);
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape && !filter.DroppedDown) list.SelectedItems.Clear();
                if (e.KeyCode == Keys.F5) Run(() => Reload());
            };
            Reload();

            sync.Tick += (s, e) => SyncChanges();
            Activated += (s, e) => SyncChanges();
            Disposed += (s, e) => { sync.Dispose(); more.Dispose(); row.Dispose(); tips.Dispose(); };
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
                MessageBox.Show(this, "已导出 " + dialog.FileName, "数据与备份");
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
                MessageBox.Show(this, $"新增 {count} 条图标记录。需要应用时，请选中对应项目并使用右键菜单中的「修复所选图标」。",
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
                    bool picture = PictureIcon.IsPicture(record?.color);
                    if ((filter.SelectedIndex == 1 && i < 0) ||
                        (filter.SelectedIndex == 2 && !picture) ||
                        (filter.SelectedIndex == 3 && (i >= 0 || picture))) continue;
                    bool exists = Directory.Exists(path);
                    string label = !exists ? "文件夹不存在" : picture ? "自定义图片" :
                        i < 0 ? "未设置" : Palette.Labels[i] + "色";
                    var item = new ListViewItem(new DirectoryInfo(path).Name) { ToolTipText = label };
                    item.Tag = path;
                    item.ImageKey = picture || i >= 0 ? record.color : "yellow";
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
            if (MessageBox.Show(this, "还原所有已更换图标的文件夹，包括已从列表移除的项目？", "还原全部图标", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { Engine.Change(null, null); } finally { Reload(); }
        }
        void SetMenu(bool enabled)
        {
            Menus.User(enabled);
            MessageBox.Show(this, enabled ? "已设置当前用户菜单及“发送到”色板。" : "已移除当前用户入口。系统级菜单请从“更多 → 右键菜单”管理。", "右键菜单");
        }
        void SystemMenu(bool enabled)
        {
            Menus.RequestSystem(enabled);
            MessageBox.Show(this, enabled ? "系统级右键菜单已安装。" : "已移除 C# 系统菜单，有旧菜单时已还原。", "右键菜单");
        }
    }
}
