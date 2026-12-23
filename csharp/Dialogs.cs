using System;
using System.Drawing;
using System.Windows.Forms;

namespace FolderHeat
{
    internal class Sheet : AppForm
    {
        readonly Panel footer;
        protected static readonly Color Muted = Color.FromArgb(89, 108, 136);
        protected Sheet(string title, int height)
        {
            Text = title;
            ClientSize = new Size(482, height);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = false;
            BackColor = Color.White;
            AutoScroll = true;
            Caption(title, 24, 17, 430, 35, 14);
            footer = new Panel { Left = 0, Top = height - 72, Width = 482, Height = 72,
                BackColor = Color.FromArgb(246, 248, 252) };
            Controls.Add(footer);
        }

        protected Label Caption(string text, int x, int y, int w, int h, float size = 0)
        {
            var label = new Label { Text = text, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = size > 0 ? ForeColor : Muted, Left = x, Top = y, Width = w, Height = h };
            if (size > 0) label.Font = new Font(Font.FontFamily, size, FontStyle.Bold);
            Controls.Add(label);
            return label;
        }

        protected RoundedButton Footer(string text, int x, int width, Action click)
        {
            return ButtonAt(footer, text, x, 17, width, click, 38);
        }

        protected static void Primary(Button button, bool danger = false)
        {
            button.BackColor = danger ? MenuPaint.Red : RoundedButton.Accent;
            button.ForeColor = Color.White;
        }

        protected Button CloseButton(string text = "关闭", int x = 358)
        {
            var close = Footer(text, x, 100, () => DialogResult = DialogResult.Cancel);
            CancelButton = close;
            return close;
        }
    }

    internal sealed class Notice : Sheet
    {
        static int BodyHeight(string text)
        {
            using (var font = new Font("Microsoft YaHei UI", 9))
                return Math.Max(54, Math.Min(286, 16 + TextRenderer.MeasureText(text, font,
                    new Size(408, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height));
        }

        public Notice(string message, string title, string action, bool danger)
            : base(title, 148 + BodyHeight(message))
        {
            if (danger) Controls[0].ForeColor = MenuPaint.Red;
            var body = new TextBox { Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None,
                BackColor = Color.White, ForeColor = Muted, TabStop = false, Text = message.Replace("\r\n", "\n").Replace("\n", "\r\n"),
                ScrollBars = BodyHeight(message) >= 286 ? ScrollBars.Vertical : ScrollBars.None };
            body.SetBounds(26, 65, 430, ClientSize.Height - 148);
            Controls.Add(body);
            if (action == null)
            {
                var close = CloseButton("知道了");
                Primary(close);
                AcceptButton = close;
                ActiveControl = close;
            }
            else
            {
                var cancel = CloseButton("取消", 222);
                var confirm = Footer(action, 334, 124, () => DialogResult = DialogResult.Yes);
                Primary(confirm, danger);
                ActiveControl = cancel;
                AcceptButton = cancel;
            }
        }

        public static void Info(Form owner, string message, string title, bool warning = false)
        {
            using (var box = new Notice(message, title, null, warning))
            {
                if (owner == null) box.StartPosition = FormStartPosition.CenterScreen;
                box.ShowDialog(owner);
            }
        }

        public static bool Ask(Form owner, string message, string title, string action, bool danger = false)
        {
            using (var box = new Notice(message, title, action, danger))
                return box.ShowDialog(owner) == DialogResult.Yes;
        }
    }

    internal sealed class MenuSettings : Sheet
    {
        readonly Label userStatus, machineStatus, detail;
        readonly Button add, remove, install, uninstall;

        public MenuSettings() : base("右键菜单设置", 366)
        {
            Caption("当前账户", 24, 63, 147, 27, 10);
            userStatus = Caption("", 182, 63, 274, 27);
            userStatus.TextAlign = ContentAlignment.MiddleRight;
            detail = Caption("", 24, 91, 435, 30);
            add = ButtonAt(this, "", 24, 126, 154, () => UpdateMenu(false, true));
            remove = ButtonAt(this, "", 188, 126, 164, () => UpdateMenu(false, false));
            Controls.Add(new Panel { Left = 24, Top = 179, Width = 434, Height = 1, BackColor = Color.FromArgb(225, 231, 241) });
            Caption("系统菜单", 24, 192, 147, 27, 10);
            machineStatus = Caption("", 182, 192, 274, 27);
            machineStatus.TextAlign = ContentAlignment.MiddleRight;
            Caption("影响这台电脑上的所有账户，修改时需要管理员确认。", 24, 219, 438, 26);
            install = ButtonAt(this, "", 24, 248, 154, () => UpdateMenu(true, true));
            uninstall = ButtonAt(this, "移除并恢复原菜单", 188, 248, 164, () => UpdateMenu(true, false));
            uninstall.ForeColor = MenuPaint.Red;
            CloseButton();
            ReadStatus();
        }

        void ReadStatus()
        {
            var state = Menus.Inspect();
            machineStatus.Text = state.System;
            machineStatus.ForeColor = state.Managed ? Color.SeaGreen : Muted;
            userStatus.Text = state.User;
            detail.Text = state.SystemPresent ? "系统菜单已注册，当前账户可单独设置「发送到」。" :
                "为当前账户设置文件夹右键入口和「发送到」小色板。";
            add.Text = state.SystemPresent ? "设置「发送到」" : "添加或更新入口";
            remove.Text = state.SystemPresent && !state.UserPresent ? "移除「发送到」" : "移除账户入口";
            remove.Enabled = (state.UserPresent || state.SendTo) && !state.ForeignUser;
            add.Enabled = !state.ForeignUser;
            install.Text = state.Managed ? "更新系统菜单" : "安装系统菜单";
            uninstall.Enabled = state.Managed;
        }

        void UpdateMenu(bool system, bool enable)
        {
            if (!enable && !Notice.Ask(this, system ?
                "将移除本工具的系统菜单，并恢复安装前备份的菜单（如有）。已设置的图标保持不变。" :
                "将移除当前账户入口并恢复已备份的「发送到」快捷方式（如有）。系统菜单和文件夹图标保持不变。",
                system ? "移除系统菜单" : "移除账户入口", "确认移除", true)) return;
            try
            {
                if (system) Menus.RequestSystem(enable);
                else Menus.User(enable);
            }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { return; }
            finally { ReadStatus(); }
            Notice.Info(this, "操作已完成。当前状态已更新，文件夹配色保持不变。", "右键菜单设置");
        }
    }
}
