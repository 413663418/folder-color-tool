using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace FolderHeat
{
    internal static class Program
    {
        public const string Title = "文件夹配色工具";
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                var list = args.ToList();
                list.Remove("--system-action");
                bool custom = list.Contains("--data");
                foreach (var opt in new[] { "--data", "--icons" })
                {
                    int idx = list.IndexOf(opt);
                    if (idx < 0) continue;
                    string value = Paths.Full(list[idx + 1]);
                    if (opt == "--data") Paths.Data = value; else Paths.Icons = value;
                    list.RemoveRange(idx, 2);
                }
                if (!custom && list.FirstOrDefault() != "--system-menu" && list.FirstOrDefault() != "--help")
                    DataFiles.Initialize(list.FirstOrDefault() == "--import");
                switch (list.FirstOrDefault())
                {
                    case null:
                        Application.Run(new MainForm()); return 0;
                    case "--export" when list.Count == 2: DataFiles.Export(list[1]); return 0;
                    case "--import" when list.Count == 2: DataFiles.Import(list[1]); return 0;
                    case "--quick-color" when list.Count == 3: Engine.Change(new[] { list[2] }, list[1]); return 0;
                    case "--custom-color" when list.Count == 2:
                        var color = AppForm.PickCustom(null);
                        if (color != null) Engine.Change(new[] { list[1] }, color);
                        return 0;
                    case "--pick-image" when list.Count == 2:
                        var file = PictureIcon.Pick();
                        if (file != null) Engine.Change(new[] { list[1] }, null, picture: file);
                        return 0;
                    case "--quick-image" when list.Count == 3:
                        Engine.Change(new[] { list[2] }, null, picture: PictureIcon.Original(list[1]));
                        return 0;
                    case "--quick-clear" when list.Count == 2: Engine.Change(new[] { list[1] }, null); return 0;
                    case "--clear-all" when list.Count == 1: Engine.Change(null, null); return 0;
                    case "--repair-icons" when list.Count == 1: Engine.Change(null, null, true); return 0;
                    case "--register-menu": Menus.User(true); return 0;
                    case "--unregister-menu": Menus.User(false); return 0;
                    case "--system-menu" when list.Count == 2 && (list[1] == "install" || list[1] == "remove"):
                        Menus.SystemMenu(list[1] == "install"); return 0;
                    case "--pick-color" when list.Count == 2:
                        if (!Directory.Exists(list[1])) throw new IOException("请选择单个文件夹。");
                        using (var picker = new MiniForm(list[1]))
                            if (picker.ShowDialog() == DialogResult.OK) Engine.Change(new[] { list[1] }, picker.Choice, picture: picker.Picture);
                        return 0;
                    default:
                        Notice.Info(null, "可选参数：--data 文件  --icons 目录\n--export 备份.zip  /  --import 备份.zip\n--custom-color 文件夹\n--quick-color 颜色 文件夹\n--pick-image 文件夹\n--quick-image 图片 文件夹\n--quick-clear 文件夹\n--pick-color 文件夹\n--clear-all  /  --repair-icons\n--register-menu  /  --unregister-menu\n--system-menu install|remove", Title);
                        return list[0] == "--help" ? 0 : 2;
                }
            }
            catch (Exception e)
            {
                Notice.Info(null, e.Message, "操作未完成", true);
                return 1;
            }
        }
    }
}
