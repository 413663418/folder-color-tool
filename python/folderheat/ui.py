import os
import tkinter as tk
from pathlib import Path
from tkinter import filedialog, messagebox, ttk

from . import set_window_icon
from .coloring import COLOR_ORDER, PALETTE, color_label
from .context_menu import register_context_menu, unregister_context_menu
from .folder_picker import pick_folders

FONT = ("Microsoft YaHei UI", 9)


class FolderColorApp:
    def __init__(self, window, store, colorizer):
        self.window = window
        set_window_icon(window)
        self.store = store
        self.colorizer = colorizer
        self.status = tk.StringVar()
        self._marquee_origin = None
        self._marquee_box = None
        self._build()
        self.reload()

    def _set_menu(self, enabled):
        try:
            if enabled:
                register_context_menu(self.colorizer.icon_directory)
                self.status.set(
                    "已添加。右键单个文件夹 → 文件夹配色 → 选择颜色。也可从“发送到”打开色板。"
                )
            else:
                unregister_context_menu()
                self.status.set("已移除文件夹配色菜单。")
        except OSError as error:
            messagebox.showerror("右键菜单设置失败", str(error))

    def _build(self):
        self.window.title("文件夹配色工具")
        self.window.geometry("980x660")
        self.window.minsize(780, 500)
        self.window.option_add("*Font", FONT)

        container = ttk.Frame(self.window, padding=12)
        container.pack(fill=tk.BOTH, expand=True)

        ttk.Label(
            container, text="文件夹配色工具", font=("Microsoft YaHei UI", 16, "bold")
        ).pack(anchor=tk.W)
        ttk.Label(
            container,
            text="添加文件夹时可按住 Ctrl / Shift 一次选多个；在列表中选中后点色块即可换色，清除后恢复系统默认样式。",
            foreground="#555555",
        ).pack(anchor=tk.W, pady=(2, 10))

        toolbar = ttk.Frame(container)
        toolbar.pack(fill=tk.X, pady=(0, 8))
        ttk.Button(toolbar, text="添加文件夹…", command=self.add_folders).pack(
            side=tk.LEFT, padx=(0, 6)
        )
        ttk.Button(toolbar, text="从列表移除", command=self.remove_folders).pack(
            side=tk.LEFT, padx=(0, 6)
        )
        ttk.Button(toolbar, text="打开文件夹", command=self.open_folders).pack(
            side=tk.LEFT, padx=(0, 6)
        )
        ttk.Button(toolbar, text="刷新", command=self.reload).pack(side=tk.LEFT)

        ttk.Button(
            toolbar, text="移除右键菜单", command=lambda: self._set_menu(False)
        ).pack(side=tk.RIGHT)
        ttk.Button(
            toolbar, text="添加到右键菜单", command=lambda: self._set_menu(True)
        ).pack(side=tk.RIGHT, padx=6)

        table_frame = ttk.Frame(container)
        table_frame.pack(fill=tk.BOTH, expand=True)
        self.tree = ttk.Treeview(
            table_frame,
            columns=("color", "path", "state"),
            show="headings",
            selectmode="extended",
        )
        self.tree.heading("color", text="颜色")
        self.tree.heading("path", text="文件夹")
        self.tree.heading("state", text="状态")
        self.tree.column("color", width=80, anchor=tk.CENTER, stretch=False)
        self.tree.column("path", width=620, stretch=True)
        self.tree.column("state", width=140, anchor=tk.CENTER, stretch=False)
        scrollbar = ttk.Scrollbar(
            table_frame, orient=tk.VERTICAL, command=self.tree.yview
        )
        self.tree.configure(yscrollcommand=scrollbar.set)
        self.tree.pack(side=tk.LEFT, fill=tk.BOTH, expand=True)
        scrollbar.pack(side=tk.RIGHT, fill=tk.Y)
        self.tree.tag_configure("empty", foreground="#999999")
        for name, palette in PALETTE.items():
            self.tree.tag_configure(name, foreground=palette["hex"])
        self.tree.bind("<Double-1>", lambda _event: self.open_folders())
        self.tree.bind("<Control-a>", self._select_all)
        self.tree.bind("<ButtonPress-1>", self._marquee_start, add="+")
        self.tree.bind("<B1-Motion>", self._marquee_drag, add="+")
        self.tree.bind("<<TreeviewSelect>>", self._update_status)
        self.window.bind("<ButtonRelease-1>", self._marquee_end, add="+")

        palette_frame = ttk.LabelFrame(
            container, text="为所选文件夹设置颜色", padding=10
        )
        palette_frame.pack(fill=tk.X, pady=(10, 8))
        colors = ttk.Frame(palette_frame)
        colors.pack(anchor=tk.W)
        for name in COLOR_ORDER:
            palette = PALETTE[name]
            text_color = "#4a3b00" if name == "yellow" else "#ffffff"
            tk.Button(
                colors,
                text=palette["label"],
                bg=palette["hex"],
                fg=text_color,
                activebackground=palette["hex"],
                activeforeground=text_color,
                relief=tk.FLAT,
                width=4,
                font=("Microsoft YaHei UI", 10, "bold"),
                cursor="hand2",
                command=lambda color=name: self.apply_color(color),
            ).pack(side=tk.LEFT, padx=(0, 8), ipady=4)

        clear_frame = ttk.Frame(container)
        clear_frame.pack(fill=tk.X)
        ttk.Button(clear_frame, text="清除所选颜色", command=self.clear_selected).pack(
            side=tk.LEFT
        )
        ttk.Button(clear_frame, text="清除全部颜色", command=self.clear_all).pack(
            side=tk.LEFT, padx=(8, 0)
        )
        ttk.Label(
            clear_frame,
            text="提示：仅修改图标样式，不会移动或删除文件夹内容。",
            foreground="#777777",
        ).pack(side=tk.LEFT, padx=(16, 0))

        ttk.Label(container, textvariable=self.status, foreground="#333333").pack(
            anchor=tk.W, pady=(10, 0)
        )

    # ---------- 列表 ----------

    def reload(self):
        self.tree.delete(*self.tree.get_children())
        colored = 0
        for path in self.store.folders():
            color = self.store.color_of(path)
            if not os.path.isdir(path):
                label, state, tag = "—", "文件夹不存在", "empty"
            elif color:
                label, state, tag = color_label(color), "已着色", color
                colored += 1
            else:
                label, state, tag = "—", "未着色", ""
            self.tree.insert(
                "", tk.END, iid=path, values=(label, path, state), tags=(tag,)
            )
        total = len(self.store.folders())
        self.status.set(f"共 {total} 个文件夹，其中 {colored} 个已着色。")

    def _update_status(self, _event=None):
        rows = self.tree.get_children()
        colored = sum(1 for iid in rows if self.tree.set(iid, "state") == "已着色")
        text = f"共 {len(rows)} 个文件夹，其中 {colored} 个已着色。"
        selected = len(self.tree.selection())
        if selected:
            text = f"已选 {selected} 个 · {text}"
        self.status.set(text)

    def _selected_paths(self):
        return list(self.tree.selection())

    def _select_all(self, _event=None):
        self.tree.selection_set(self.tree.get_children())
        return "break"

    # ---------- 框选 ----------

    def _marquee_start(self, event):
        self._marquee_origin = None
        if self.tree.identify_region(event.x, event.y) not in ("cell", "nothing"):
            return
        self._marquee_origin = (event.x, event.y)
        self._close_marquee_box()

    def _marquee_drag(self, event):
        origin = self._marquee_origin
        if origin is None:
            return
        if self._marquee_box is None:
            if abs(event.x - origin[0]) < 5 and abs(event.y - origin[1]) < 5:
                return
            self._marquee_box = tk.Toplevel(self.tree)
            self._marquee_box.overrideredirect(True)
            self._marquee_box.attributes("-topmost", True)
            try:
                self._marquee_box.attributes("-alpha", 0.45)
            except tk.TclError:
                pass
            tk.Canvas(self._marquee_box, bg="#3f7fe0", highlightthickness=0).pack(
                fill=tk.BOTH, expand=True
            )
        left = min(origin[0], event.x)
        top = min(origin[1], event.y)
        width = max(abs(event.x - origin[0]), 1)
        height = max(abs(event.y - origin[1]), 1)
        self._marquee_box.geometry(
            f"{width}x{height}+{self.tree.winfo_rootx() + left}"
            f"+{self.tree.winfo_rooty() + top}"
        )
        self._select_between(origin[1], event.y)

    def _select_between(self, y1, y2):
        top, bottom = sorted((y1, y2))
        chosen = []
        for iid in self.tree.get_children():
            box = self.tree.bbox(iid)
            if not box:
                continue
            if box[1] + box[3] > top and box[1] < bottom:
                chosen.append(iid)
        self.tree.selection_set(chosen)

    def _marquee_end(self, _event=None):
        self._marquee_origin = None
        self._close_marquee_box()

    def _close_marquee_box(self):
        if self._marquee_box is not None:
            self._marquee_box.destroy()
            self._marquee_box = None

    # ---------- 操作 ----------

    def add_folders(self):
        initial = self.store.folders()[-1] if self.store.folders() else None
        try:
            selected = pick_folders(
                self.window.winfo_id(),
                "选择文件夹（按住 Ctrl 或 Shift 可多选）",
                initial,
            )
        except OSError as error:
            # 原生多选不可用时退回系统单选对话框
            single = filedialog.askdirectory(
                parent=self.window,
                title=f"选择文件夹（{error}）",
                initialdir=initial or str(Path.home()),
                mustexist=True,
            )
            selected = [single] if single else []
        if not selected:
            return
        added = self.store.add_folders(selected)
        self.reload()
        if added:
            self.status.set(f"已添加 {len(added)} 个文件夹。")
        else:
            self.status.set("所选文件夹已在列表中。")

    def remove_folders(self):
        paths = self._selected_paths()
        if not paths:
            messagebox.showinfo("文件夹配色工具", "请先选择要移除的条目。")
            return
        self.store.remove_folders(paths)
        self.reload()
        self.status.set(f"已从列表移除 {len(paths)} 个文件夹（未改变其图标）。")

    def open_folders(self):
        paths = self._selected_paths()
        if not paths:
            messagebox.showinfo("文件夹配色工具", "请先选择文件夹。")
            return
        for path in paths[:5]:
            if os.path.isdir(path):
                os.startfile(path)

    def apply_color(self, color):
        paths = self._selected_paths()
        if not paths:
            messagebox.showinfo("文件夹配色工具", "请先在列表中选择一个或多个文件夹。")
            return
        errors = self.colorizer.apply(paths, color)
        self.reload()
        for path in paths:
            if self.tree.exists(path):
                self.tree.selection_add(path)
        self._report(
            f"已为 {len(paths) - len(errors)} 个文件夹设置{color_label(color)}色",
            errors,
        )

    def clear_selected(self):
        paths = self._selected_paths()
        if not paths:
            messagebox.showinfo("文件夹配色工具", "请先在列表中选择一个或多个文件夹。")
            return
        errors = self.colorizer.clear(paths)
        self.reload()
        self._report(f"已清除 {len(paths) - len(errors)} 个文件夹的颜色", errors)

    def clear_all(self):
        if not messagebox.askyesno(
            "清除全部颜色", "将还原所有已着色文件夹的原始图标，确定继续？"
        ):
            return
        errors = self.colorizer.clear_all()
        self.reload()
        self._report("已清除全部文件夹颜色", errors)

    def _report(self, message, errors):
        self.status.set(f"{message}；失败 {len(errors)} 项。")
        if errors:
            messagebox.showwarning("部分操作未成功", "\n".join(errors[:10]))

    def run(self):
        self.window.mainloop()
