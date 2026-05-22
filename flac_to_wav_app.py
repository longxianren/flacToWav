import queue
import threading
from pathlib import Path
import tkinter as tk
from tkinter import filedialog, messagebox, ttk

from converter import ConverterUnavailableError, convert_flac_to_wav, find_converter_backend


APP_TITLE = "FLAC 批量转 WAV"


class FlacToWavApp(tk.Tk):
    def __init__(self) -> None:
        super().__init__()
        self.title(APP_TITLE)
        self.geometry("920x620")
        self.minsize(760, 520)

        self.files: list[Path] = []
        self.worker: threading.Thread | None = None
        self.cancel_event = threading.Event()
        self.events: queue.Queue[tuple[str, object]] = queue.Queue()

        self.output_dir = tk.StringVar()
        self.same_as_source = tk.BooleanVar(value=True)
        self.overwrite = tk.BooleanVar(value=False)
        self.recursive = tk.BooleanVar(value=True)
        self.backend_text = tk.StringVar(value=self._backend_status())
        self.status_text = tk.StringVar(value="请选择 FLAC 文件或文件夹")
        self.progress_text = tk.StringVar(value="0 / 0")

        self._build_ui()
        self._poll_events()

    def _build_ui(self) -> None:
        self.columnconfigure(0, weight=1)
        self.rowconfigure(1, weight=1)

        toolbar = ttk.Frame(self, padding=(14, 12, 14, 8))
        toolbar.grid(row=0, column=0, sticky="ew")
        toolbar.columnconfigure(6, weight=1)

        self.add_files_button = ttk.Button(toolbar, text="添加文件", command=self.add_files)
        self.add_files_button.grid(row=0, column=0, padx=(0, 8))
        self.add_folder_button = ttk.Button(toolbar, text="添加文件夹", command=self.add_folder)
        self.add_folder_button.grid(row=0, column=1, padx=(0, 8))
        self.remove_button = ttk.Button(toolbar, text="移除选中", command=self.remove_selected)
        self.remove_button.grid(row=0, column=2, padx=(0, 8))
        self.clear_button = ttk.Button(toolbar, text="清空", command=self.clear_files)
        self.clear_button.grid(row=0, column=3, padx=(0, 14))
        ttk.Checkbutton(toolbar, text="递归扫描", variable=self.recursive).grid(row=0, column=4, padx=(0, 14))
        ttk.Label(toolbar, textvariable=self.backend_text, foreground="#555").grid(row=0, column=5, sticky="w")

        body = ttk.Frame(self, padding=(14, 0, 14, 10))
        body.grid(row=1, column=0, sticky="nsew")
        body.columnconfigure(0, weight=1)
        body.rowconfigure(0, weight=1)

        columns = ("name", "folder", "status")
        self.file_table = ttk.Treeview(body, columns=columns, show="headings", selectmode="extended")
        self.file_table.heading("name", text="文件名")
        self.file_table.heading("folder", text="所在目录")
        self.file_table.heading("status", text="状态")
        self.file_table.column("name", width=260, anchor="w")
        self.file_table.column("folder", width=430, anchor="w")
        self.file_table.column("status", width=120, anchor="w")
        self.file_table.grid(row=0, column=0, sticky="nsew")

        scrollbar = ttk.Scrollbar(body, orient="vertical", command=self.file_table.yview)
        scrollbar.grid(row=0, column=1, sticky="ns")
        self.file_table.configure(yscrollcommand=scrollbar.set)

        options = ttk.Frame(self, padding=(14, 8, 14, 8))
        options.grid(row=2, column=0, sticky="ew")
        options.columnconfigure(1, weight=1)

        ttk.Checkbutton(
            options,
            text="输出到原文件所在目录",
            variable=self.same_as_source,
            command=self._toggle_output_controls,
        ).grid(row=0, column=0, sticky="w", padx=(0, 12))

        self.output_entry = ttk.Entry(options, textvariable=self.output_dir)
        self.output_entry.grid(row=0, column=1, sticky="ew", padx=(0, 8))
        self.output_button = ttk.Button(options, text="选择输出目录", command=self.choose_output_dir)
        self.output_button.grid(row=0, column=2, padx=(0, 12))

        ttk.Checkbutton(options, text="覆盖已存在 WAV", variable=self.overwrite).grid(row=0, column=3, sticky="w")

        controls = ttk.Frame(self, padding=(14, 4, 14, 12))
        controls.grid(row=3, column=0, sticky="ew")
        controls.columnconfigure(1, weight=1)

        self.start_button = ttk.Button(controls, text="开始转换", command=self.start_conversion)
        self.start_button.grid(row=0, column=0, padx=(0, 10))
        self.cancel_button = ttk.Button(controls, text="取消", command=self.cancel_conversion, state="disabled")
        self.cancel_button.grid(row=0, column=1, sticky="w")

        self.progress = ttk.Progressbar(controls, mode="determinate")
        self.progress.grid(row=0, column=2, sticky="ew", padx=(14, 10))
        controls.columnconfigure(2, weight=1)

        ttk.Label(controls, textvariable=self.progress_text).grid(row=0, column=3, padx=(0, 14))
        ttk.Label(controls, textvariable=self.status_text).grid(row=0, column=4, sticky="e")

        self._toggle_output_controls()

    def _backend_status(self) -> str:
        backend = find_converter_backend()
        if backend:
            return f"转换后端：{backend.display_name}"
        return "未检测到转换后端"

    def _toggle_output_controls(self) -> None:
        state = "disabled" if self.same_as_source.get() else "normal"
        self.output_entry.configure(state=state)
        self.output_button.configure(state=state)

    def add_files(self) -> None:
        paths = filedialog.askopenfilenames(
            title="选择 FLAC 文件",
            filetypes=(("FLAC 文件", "*.flac"), ("所有文件", "*.*")),
        )
        self._add_paths(Path(path) for path in paths)

    def add_folder(self) -> None:
        folder = filedialog.askdirectory(title="选择包含 FLAC 的文件夹")
        if not folder:
            return
        root = Path(folder)
        pattern = "**/*.flac" if self.recursive.get() else "*.flac"
        self._add_paths(path for path in root.glob(pattern) if path.is_file())

    def _add_paths(self, paths) -> None:
        existing = {path.resolve() for path in self.files}
        added = 0
        for path in paths:
            path = Path(path)
            if path.suffix.lower() != ".flac" or not path.is_file():
                continue
            resolved = path.resolve()
            if resolved in existing:
                continue
            self.files.append(path)
            existing.add(resolved)
            added += 1

        if added:
            self._refresh_table()
            self.status_text.set(f"已添加 {added} 个文件，共 {len(self.files)} 个")
        elif self.files:
            self.status_text.set("没有新增 FLAC 文件")
        else:
            self.status_text.set("没有找到 FLAC 文件")

    def remove_selected(self) -> None:
        selected = self.file_table.selection()
        if not selected:
            return
        indexes = sorted((int(item) for item in selected), reverse=True)
        for index in indexes:
            del self.files[index]
        self._refresh_table()
        self.status_text.set(f"剩余 {len(self.files)} 个文件")

    def clear_files(self) -> None:
        self.files.clear()
        self._refresh_table()
        self.status_text.set("列表已清空")
        self.progress.configure(value=0, maximum=0)
        self.progress_text.set("0 / 0")

    def choose_output_dir(self) -> None:
        folder = filedialog.askdirectory(title="选择 WAV 输出目录")
        if folder:
            self.output_dir.set(folder)

    def start_conversion(self) -> None:
        if self.worker and self.worker.is_alive():
            return
        if not self.files:
            messagebox.showwarning(APP_TITLE, "请先添加至少一个 FLAC 文件。")
            return
        if not self.same_as_source.get() and not self.output_dir.get().strip():
            messagebox.showwarning(APP_TITLE, "请选择输出目录，或勾选输出到原文件所在目录。")
            return

        backend = find_converter_backend()
        if not backend:
            messagebox.showerror(
                APP_TITLE,
                "未检测到可用转换后端。\n\n"
                "请安装 ffmpeg，或执行：pip install soundfile numpy\n"
                "安装后重新打开本程序。",
            )
            self.backend_text.set(self._backend_status())
            return

        self.cancel_event.clear()
        self._set_running_state(True)
        self.cancel_button.configure(state="normal")
        self.progress.configure(maximum=len(self.files), value=0)
        self.progress_text.set(f"0 / {len(self.files)}")
        self.status_text.set("正在转换...")
        self._set_all_status("等待中")

        output_dir = Path(self.output_dir.get().strip()) if not self.same_as_source.get() else None
        overwrite = self.overwrite.get()
        files_snapshot = list(self.files)

        self.worker = threading.Thread(
            target=self._convert_worker,
            args=(files_snapshot, output_dir, overwrite),
            daemon=True,
        )
        self.worker.start()

    def cancel_conversion(self) -> None:
        self.cancel_event.set()
        self.cancel_button.configure(state="disabled")
        self.status_text.set("正在取消...")

    def _convert_worker(self, files: list[Path], output_dir: Path | None, overwrite: bool) -> None:
        completed = 0
        failed = 0
        for index, source in enumerate(files):
            if self.cancel_event.is_set():
                self.events.put(("cancelled", (completed, failed)))
                return
            self.events.put(("item_status", (index, "转换中")))
            try:
                convert_flac_to_wav(source, output_dir=output_dir, overwrite=overwrite)
            except ConverterUnavailableError as exc:
                self.events.put(("fatal", str(exc)))
                return
            except Exception as exc:
                failed += 1
                self.events.put(("item_status", (index, f"失败：{exc}")))
            else:
                completed += 1
                self.events.put(("item_status", (index, "完成")))
            finally:
                self.events.put(("progress", (completed + failed, len(files), failed)))
        self.events.put(("done", (completed, failed)))

    def _poll_events(self) -> None:
        try:
            while True:
                event, payload = self.events.get_nowait()
                self._handle_event(event, payload)
        except queue.Empty:
            pass
        self.after(100, self._poll_events)

    def _handle_event(self, event: str, payload: object) -> None:
        if event == "item_status":
            index, status = payload
            item = str(index)
            if self.file_table.exists(item):
                values = self.file_table.item(item, "values")
                self.file_table.item(item, values=(values[0], values[1], status))
        elif event == "progress":
            current, total, failed = payload
            self.progress.configure(value=current)
            self.progress_text.set(f"{current} / {total}")
            self.status_text.set(f"已处理 {current} 个，失败 {failed} 个")
        elif event == "done":
            completed, failed = payload
            self._finish_controls()
            self.status_text.set(f"转换完成：成功 {completed} 个，失败 {failed} 个")
            if failed:
                messagebox.showwarning(APP_TITLE, f"转换完成，但有 {failed} 个文件失败。")
            else:
                messagebox.showinfo(APP_TITLE, "全部转换完成。")
        elif event == "cancelled":
            completed, failed = payload
            self._finish_controls()
            self.status_text.set(f"已取消：成功 {completed} 个，失败 {failed} 个")
        elif event == "fatal":
            self._finish_controls()
            messagebox.showerror(APP_TITLE, str(payload))
            self.status_text.set("转换后端不可用")
            self.backend_text.set(self._backend_status())

    def _finish_controls(self) -> None:
        self._set_running_state(False)
        self.cancel_button.configure(state="disabled")

    def _set_running_state(self, running: bool) -> None:
        state = "disabled" if running else "normal"
        self.start_button.configure(state=state)
        self.add_files_button.configure(state=state)
        self.add_folder_button.configure(state=state)
        self.remove_button.configure(state=state)
        self.clear_button.configure(state=state)

    def _set_all_status(self, status: str) -> None:
        for index, path in enumerate(self.files):
            self.file_table.item(str(index), values=(path.name, str(path.parent), status))

    def _refresh_table(self) -> None:
        self.file_table.delete(*self.file_table.get_children())
        for index, path in enumerate(self.files):
            self.file_table.insert("", "end", iid=str(index), values=(path.name, str(path.parent), "待转换"))
        self.progress.configure(maximum=len(self.files), value=0)
        self.progress_text.set(f"0 / {len(self.files)}")


if __name__ == "__main__":
    app = FlacToWavApp()
    app.mainloop()
