using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace FlacToWav
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    internal sealed class MainForm : Form
    {
        private const int ProgressUnitsPerFile = 1000;

        private readonly List<string> files = new List<string>();
        private readonly DataGridView grid = new DataGridView();
        private readonly Button addFilesButton = new Button();
        private readonly Button addFolderButton = new Button();
        private readonly Button removeButton = new Button();
        private readonly Button clearButton = new Button();
        private readonly Button startButton = new Button();
        private readonly Button cancelButton = new Button();
        private readonly Button chooseOutputButton = new Button();
        private readonly CheckBox recursiveCheckBox = new CheckBox();
        private readonly CheckBox sameDirCheckBox = new CheckBox();
        private readonly CheckBox overwriteCheckBox = new CheckBox();
        private readonly TextBox outputTextBox = new TextBox();
        private readonly ProgressBar progressBar = new ProgressBar();
        private readonly Label backendLabel = new Label();
        private readonly Label progressLabel = new Label();
        private readonly Label statusLabel = new Label();

        private Thread workerThread;
        private volatile bool cancelRequested;

        public MainForm()
        {
            Text = "FLAC 批量转 WAV";
            Width = 980;
            Height = 680;
            MinimumSize = new Size(780, 520);
            Font = new Font("Microsoft YaHei UI", 9F);
            StartPosition = FormStartPosition.CenterScreen;

            BuildLayout();
            RefreshBackendStatus();
            RefreshTable();
            UpdateOutputControls();
        }

        private void BuildLayout()
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.RowCount = 4;
            root.ColumnCount = 1;
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            var toolbar = new FlowLayoutPanel();
            toolbar.Dock = DockStyle.Fill;
            toolbar.AutoSize = true;
            toolbar.Padding = new Padding(10, 10, 10, 6);
            toolbar.WrapContents = true;
            root.Controls.Add(toolbar, 0, 0);

            ConfigureButton(addFilesButton, "添加文件", AddFiles);
            ConfigureButton(addFolderButton, "添加文件夹", AddFolder);
            ConfigureButton(removeButton, "移除选中", RemoveSelected);
            ConfigureButton(clearButton, "清空", ClearFiles);

            recursiveCheckBox.Text = "递归扫描";
            recursiveCheckBox.Checked = true;
            recursiveCheckBox.AutoSize = true;
            recursiveCheckBox.Margin = new Padding(12, 7, 16, 0);

            backendLabel.AutoSize = true;
            backendLabel.Margin = new Padding(8, 7, 0, 0);
            backendLabel.ForeColor = Color.FromArgb(80, 80, 80);

            toolbar.Controls.Add(addFilesButton);
            toolbar.Controls.Add(addFolderButton);
            toolbar.Controls.Add(removeButton);
            toolbar.Controls.Add(clearButton);
            toolbar.Controls.Add(recursiveCheckBox);
            toolbar.Controls.Add(backendLabel);

            grid.Dock = DockStyle.Fill;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.MultiSelect = true;
            grid.ReadOnly = true;
            grid.RowHeadersVisible = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.Columns.Add("name", "文件名");
            grid.Columns.Add("folder", "所在目录");
            grid.Columns.Add("status", "状态");
            grid.Columns[0].Width = 260;
            grid.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            grid.Columns[2].Width = 180;
            root.Controls.Add(grid, 0, 1);

            var options = new TableLayoutPanel();
            options.Dock = DockStyle.Fill;
            options.AutoSize = true;
            options.Padding = new Padding(10, 8, 10, 4);
            options.ColumnCount = 4;
            options.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            root.Controls.Add(options, 0, 2);

            sameDirCheckBox.Text = "输出到原文件所在目录";
            sameDirCheckBox.Checked = true;
            sameDirCheckBox.AutoSize = true;
            sameDirCheckBox.Margin = new Padding(0, 6, 14, 0);
            sameDirCheckBox.CheckedChanged += delegate { UpdateOutputControls(); };
            options.Controls.Add(sameDirCheckBox, 0, 0);

            outputTextBox.Dock = DockStyle.Fill;
            outputTextBox.Margin = new Padding(0, 2, 8, 0);
            options.Controls.Add(outputTextBox, 1, 0);

            ConfigureButton(chooseOutputButton, "选择输出目录", ChooseOutputDirectory);
            chooseOutputButton.Margin = new Padding(0, 0, 12, 0);
            options.Controls.Add(chooseOutputButton, 2, 0);

            overwriteCheckBox.Text = "覆盖已存在 WAV";
            overwriteCheckBox.AutoSize = true;
            overwriteCheckBox.Margin = new Padding(0, 6, 0, 0);
            options.Controls.Add(overwriteCheckBox, 3, 0);

            var controls = new TableLayoutPanel();
            controls.Dock = DockStyle.Fill;
            controls.AutoSize = true;
            controls.Padding = new Padding(10, 4, 10, 12);
            controls.ColumnCount = 5;
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            root.Controls.Add(controls, 0, 3);

            ConfigureButton(startButton, "开始转换", StartConversion);
            ConfigureButton(cancelButton, "取消", CancelConversion);
            cancelButton.Enabled = false;

            progressBar.Dock = DockStyle.Fill;
            progressBar.Height = 24;
            progressBar.Margin = new Padding(12, 4, 10, 0);

            progressLabel.Text = "0 / 0";
            progressLabel.AutoSize = true;
            progressLabel.Margin = new Padding(0, 7, 18, 0);

            statusLabel.Text = "请选择 FLAC 文件或文件夹";
            statusLabel.AutoSize = true;
            statusLabel.Margin = new Padding(0, 7, 0, 0);

            controls.Controls.Add(startButton, 0, 0);
            controls.Controls.Add(cancelButton, 1, 0);
            controls.Controls.Add(progressBar, 2, 0);
            controls.Controls.Add(progressLabel, 3, 0);
            controls.Controls.Add(statusLabel, 4, 0);
        }

        private static void ConfigureButton(Button button, string text, EventHandler handler)
        {
            button.Text = text;
            button.AutoSize = true;
            button.Height = 30;
            button.Margin = new Padding(0, 0, 8, 0);
            button.Click += handler;
        }

        private void AddFiles(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "选择 FLAC 文件";
                dialog.Filter = "FLAC 文件 (*.flac)|*.flac|所有文件 (*.*)|*.*";
                dialog.Multiselect = true;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    AddPaths(dialog.FileNames);
                }
            }
        }

        private void AddFolder(object sender, EventArgs e)
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择包含 FLAC 的文件夹";
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    AddPaths(FindFlacFiles(dialog.SelectedPath, recursiveCheckBox.Checked));
                }
            }
        }

        private IEnumerable<string> FindFlacFiles(string folder, bool recursive)
        {
            var pending = new Stack<string>();
            pending.Push(folder);

            while (pending.Count > 0)
            {
                var current = pending.Pop();
                string[] currentFiles;
                try
                {
                    currentFiles = Directory.GetFiles(current, "*.flac");
                }
                catch
                {
                    continue;
                }

                foreach (var file in currentFiles)
                {
                    yield return file;
                }

                if (!recursive)
                {
                    continue;
                }

                string[] directories;
                try
                {
                    directories = Directory.GetDirectories(current);
                }
                catch
                {
                    continue;
                }

                foreach (var directory in directories)
                {
                    pending.Push(directory);
                }
            }
        }

        private void AddPaths(IEnumerable<string> paths)
        {
            var existing = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
            var added = 0;

            foreach (var path in paths)
            {
                if (!File.Exists(path) || !path.EndsWith(".flac", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var fullPath = Path.GetFullPath(path);
                if (existing.Contains(fullPath))
                {
                    continue;
                }

                files.Add(fullPath);
                existing.Add(fullPath);
                added++;
            }

            RefreshTable();
            statusLabel.Text = added > 0 ? "已添加 " + added + " 个文件，共 " + files.Count + " 个" : "没有新增 FLAC 文件";
        }

        private void RemoveSelected(object sender, EventArgs e)
        {
            var indexes = grid.SelectedRows.Cast<DataGridViewRow>()
                .Select(row => row.Index)
                .OrderByDescending(index => index)
                .ToList();

            foreach (var index in indexes)
            {
                if (index >= 0 && index < files.Count)
                {
                    files.RemoveAt(index);
                }
            }

            RefreshTable();
            statusLabel.Text = "剩余 " + files.Count + " 个文件";
        }

        private void ClearFiles(object sender, EventArgs e)
        {
            files.Clear();
            RefreshTable();
            statusLabel.Text = "列表已清空";
        }

        private void ChooseOutputDirectory(object sender, EventArgs e)
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择 WAV 输出目录";
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    outputTextBox.Text = dialog.SelectedPath;
                }
            }
        }

        private void StartConversion(object sender, EventArgs e)
        {
            if (workerThread != null && workerThread.IsAlive)
            {
                return;
            }

            if (files.Count == 0)
            {
                MessageBox.Show(this, "请先添加至少一个 FLAC 文件。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!sameDirCheckBox.Checked && string.IsNullOrWhiteSpace(outputTextBox.Text))
            {
                MessageBox.Show(this, "请选择输出目录，或勾选输出到原文件所在目录。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var backend = FindBackend();
            if (backend == null)
            {
                MessageBox.Show(
                    this,
                    "未找到转换工具。\r\n\r\n请将 ffmpeg.exe 放到本程序同目录，或安装 ffmpeg 并加入系统 PATH。",
                    Text,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                RefreshBackendStatus();
                return;
            }

            cancelRequested = false;
            SetRunningState(true);
            SetAllStatus("等待中");
            progressBar.Minimum = 0;
            progressBar.Maximum = files.Count * ProgressUnitsPerFile;
            progressBar.Value = 0;
            progressLabel.Text = "0%";
            statusLabel.Text = "正在转换...";

            var snapshot = files.ToList();
            var outputDir = sameDirCheckBox.Checked ? null : outputTextBox.Text.Trim();
            var overwrite = overwriteCheckBox.Checked;
            workerThread = new Thread(new ThreadStart(delegate { ConvertWorker(snapshot, outputDir, overwrite); }));
            workerThread.IsBackground = true;
            workerThread.Start();
        }

        private void CancelConversion(object sender, EventArgs e)
        {
            cancelRequested = true;
            cancelButton.Enabled = false;
            statusLabel.Text = "正在取消...";
        }

        private void ConvertWorker(List<string> snapshot, string outputDir, bool overwrite)
        {
            var completed = 0;
            var failed = 0;

            for (var i = 0; i < snapshot.Count; i++)
            {
                if (cancelRequested)
                {
                    ReportCancelled(completed, failed);
                    return;
                }

                SetRowStatus(i, "转换中");
                try
                {
                    ConvertOne(snapshot[i], outputDir, overwrite, i, snapshot.Count, completed, failed);
                    completed++;
                    SetRowStatus(i, "完成");
                }
                catch (Exception ex)
                {
                    failed++;
                    SetRowStatus(i, "失败：" + Shorten(ex.Message, 90));
                }

                ReportProgress(completed + failed, snapshot.Count, failed, 0);
            }

            ReportDone(completed, failed);
        }

        private void ConvertOne(
            string source,
            string outputDir,
            bool overwrite,
            int fileIndex,
            int totalFiles,
            int completed,
            int failed)
        {
            var backend = FindBackend();
            if (backend == null)
            {
                throw new InvalidOperationException("未找到 ffmpeg.exe 或 flac.exe");
            }

            var targetDir = outputDir ?? Path.GetDirectoryName(source);
            if (string.IsNullOrEmpty(targetDir))
            {
                throw new InvalidOperationException("无法确定输出目录");
            }

            Directory.CreateDirectory(targetDir);
            var destination = Path.Combine(targetDir, Path.GetFileNameWithoutExtension(source) + ".wav");
            if (File.Exists(destination) && !overwrite)
            {
                throw new IOException(Path.GetFileName(destination) + " 已存在");
            }

            if (backend.Name == "ffmpeg")
            {
                RunFfmpegWithProgress(
                    backend.Path,
                    source,
                    destination,
                    overwrite,
                    fileIndex,
                    totalFiles,
                    completed,
                    failed);
            }
            else
            {
                RunProcess(
                    backend.Path,
                    "-d " + (overwrite ? "--force " : "") + "-o " + Quote(destination) + " " + Quote(source));
            }
        }

        private void RunProcess(string executable, string arguments)
        {
            using (var process = new Process())
            {
                process.StartInfo.FileName = executable;
                process.StartInfo.Arguments = arguments;
                process.StartInfo.CreateNoWindow = true;
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.RedirectStandardError = true;
                process.StartInfo.RedirectStandardOutput = true;

                process.Start();

                while (!process.WaitForExit(200))
                {
                    if (cancelRequested)
                    {
                        try
                        {
                            process.Kill();
                        }
                        catch
                        {
                        }
                        throw new OperationCanceledException("已取消");
                    }
                }

                var error = process.StandardError.ReadToEnd();
                var output = process.StandardOutput.ReadToEnd();
                if (process.ExitCode != 0)
                {
                    var message = string.IsNullOrWhiteSpace(error) ? output : error;
                    if (string.IsNullOrWhiteSpace(message))
                    {
                        message = "转换命令执行失败";
                    }
                    throw new InvalidOperationException(message.Trim());
                }
            }
        }

        private void RunFfmpegWithProgress(
            string executable,
            string source,
            string destination,
            bool overwrite,
            int fileIndex,
            int totalFiles,
            int completed,
            int failed)
        {
            var durationUs = ProbeDurationMicroseconds(executable, source);
            var arguments = "-hide_banner -loglevel error "
                + (overwrite ? "-y " : "-n ")
                + "-i " + Quote(source) + " "
                + "-progress pipe:1 -stats_period 0.25 -nostats "
                + Quote(destination);

            using (var process = new Process())
            {
                var output = new StringBuilder();
                var error = new StringBuilder();

                process.StartInfo.FileName = executable;
                process.StartInfo.Arguments = arguments;
                process.StartInfo.CreateNoWindow = true;
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.RedirectStandardError = true;
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.StandardOutputEncoding = Encoding.UTF8;
                process.StartInfo.StandardErrorEncoding = Encoding.UTF8;
                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null)
                    {
                        return;
                    }

                    output.AppendLine(e.Data);
                    var progress = ParseFfmpegProgress(e.Data, durationUs);
                    if (progress >= 0)
                    {
                        var percent = Math.Max(0, Math.Min(99, progress));
                        SetRowStatus(fileIndex, "转换中 " + percent + "%");
                        ReportProgress(completed + failed, totalFiles, failed, percent);
                    }
                };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data != null)
                    {
                        error.AppendLine(e.Data);
                    }
                };

                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                while (!process.WaitForExit(200))
                {
                    if (cancelRequested)
                    {
                        try
                        {
                            process.Kill();
                        }
                        catch
                        {
                        }
                        throw new OperationCanceledException("已取消");
                    }
                }

                process.WaitForExit();

                if (process.ExitCode != 0)
                {
                    var message = error.Length > 0 ? error.ToString() : output.ToString();
                    if (string.IsNullOrWhiteSpace(message))
                    {
                        message = "转换命令执行失败";
                    }
                    throw new InvalidOperationException(message.Trim());
                }

                ReportProgress(completed + failed, totalFiles, failed, 100);
            }
        }

        private long ProbeDurationMicroseconds(string executable, string source)
        {
            using (var process = new Process())
            {
                process.StartInfo.FileName = executable;
                process.StartInfo.Arguments = "-hide_banner -i " + Quote(source);
                process.StartInfo.CreateNoWindow = true;
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.RedirectStandardError = true;
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.StandardErrorEncoding = Encoding.UTF8;

                process.Start();
                var error = process.StandardError.ReadToEnd();
                process.WaitForExit();

                var duration = ParseDurationFromFfmpegInfo(error);
                return duration > 0 ? duration : 0;
            }
        }

        private static int ParseFfmpegProgress(string line, long durationUs)
        {
            if (durationUs <= 0 || !line.StartsWith("out_time_us=", StringComparison.Ordinal))
            {
                return -1;
            }

            long outTimeUs;
            if (!long.TryParse(line.Substring("out_time_us=".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out outTimeUs))
            {
                return -1;
            }

            if (outTimeUs <= 0)
            {
                return 0;
            }

            return (int)Math.Round(outTimeUs * 100.0 / durationUs);
        }

        private static long ParseDurationFromFfmpegInfo(string text)
        {
            var marker = "Duration:";
            var index = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return 0;
            }

            index += marker.Length;
            while (index < text.Length && char.IsWhiteSpace(text[index]))
            {
                index++;
            }

            if (index + 11 > text.Length)
            {
                return 0;
            }

            var value = text.Substring(index, Math.Min(11, text.Length - index));
            var parts = value.Split(':');
            if (parts.Length != 3)
            {
                return 0;
            }

            int hours;
            int minutes;
            double seconds;
            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out hours)
                || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out minutes)
                || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out seconds))
            {
                return 0;
            }

            var totalSeconds = hours * 3600.0 + minutes * 60.0 + seconds;
            return (long)Math.Round(totalSeconds * 1000000.0);
        }

        private void RefreshTable()
        {
            grid.Rows.Clear();
            foreach (var file in files)
            {
                grid.Rows.Add(Path.GetFileName(file), Path.GetDirectoryName(file), "待转换");
            }
            progressBar.Maximum = Math.Max(1, files.Count * ProgressUnitsPerFile);
            progressBar.Value = 0;
            progressLabel.Text = "0%";
        }

        private void RefreshBackendStatus()
        {
            var backend = FindBackend();
            backendLabel.Text = backend == null
                ? "转换后端：未找到 ffmpeg/flac"
                : "转换后端：" + backend.Name + " (" + backend.Path + ")";
        }

        private void UpdateOutputControls()
        {
            var enabled = !sameDirCheckBox.Checked;
            outputTextBox.Enabled = enabled;
            chooseOutputButton.Enabled = enabled;
        }

        private void SetRunningState(bool running)
        {
            addFilesButton.Enabled = !running;
            addFolderButton.Enabled = !running;
            removeButton.Enabled = !running;
            clearButton.Enabled = !running;
            startButton.Enabled = !running;
            cancelButton.Enabled = running;
            recursiveCheckBox.Enabled = !running;
            sameDirCheckBox.Enabled = !running;
            outputTextBox.Enabled = !running && !sameDirCheckBox.Checked;
            chooseOutputButton.Enabled = !running && !sameDirCheckBox.Checked;
            overwriteCheckBox.Enabled = !running;
        }

        private void SetAllStatus(string status)
        {
            for (var i = 0; i < grid.Rows.Count; i++)
            {
                grid.Rows[i].Cells[2].Value = status;
            }
        }

        private void SetRowStatus(int index, string status)
        {
            RunOnUiThread(delegate
            {
                if (index >= 0 && index < grid.Rows.Count)
                {
                    grid.Rows[index].Cells[2].Value = status;
                }
            });
        }

        private void ReportProgress(int finished, int total, int failed, int currentFilePercent)
        {
            RunOnUiThread(delegate
            {
                var percent = Math.Max(0, Math.Min(100, currentFilePercent));
                var value = Math.Min(
                    progressBar.Maximum,
                    finished * ProgressUnitsPerFile + percent * ProgressUnitsPerFile / 100);
                progressBar.Value = value;

                var totalPercent = total <= 0
                    ? 0
                    : Math.Min(100, (int)Math.Round(value * 100.0 / (total * ProgressUnitsPerFile)));
                progressLabel.Text = totalPercent + "%";
                statusLabel.Text = "已处理 " + finished + " / " + total
                    + "，当前 " + percent + "%"
                    + "，失败 " + failed + " 个";
            });
        }

        private void ReportDone(int completed, int failed)
        {
            RunOnUiThread(delegate
            {
                SetRunningState(false);
                statusLabel.Text = "转换完成：成功 " + completed + " 个，失败 " + failed + " 个";
                var icon = failed > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information;
                MessageBox.Show(this, statusLabel.Text, Text, MessageBoxButtons.OK, icon);
            });
        }

        private void ReportCancelled(int completed, int failed)
        {
            RunOnUiThread(delegate
            {
                SetRunningState(false);
                statusLabel.Text = "已取消：成功 " + completed + " 个，失败 " + failed + " 个";
            });
        }

        private void RunOnUiThread(MethodInvoker action)
        {
            if (IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(action);
            }
            else
            {
                action();
            }
        }

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static string Shorten(string value, int maxLength)
        {
            value = value.Replace("\r", " ").Replace("\n", " ").Trim();
            return value.Length <= maxLength ? value : value.Substring(0, maxLength - 3) + "...";
        }

        private static Backend FindBackend()
        {
            var ffmpeg = FindExecutable("ffmpeg.exe");
            if (ffmpeg != null)
            {
                return new Backend("ffmpeg", ffmpeg);
            }

            var flac = FindExecutable("flac.exe");
            if (flac != null)
            {
                return new Backend("flac", flac);
            }

            return null;
        }

        private static string FindExecutable(string fileName)
        {
            var appPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, fileName);
            if (File.Exists(appPath))
            {
                return appPath;
            }

            if (string.Equals(fileName, "ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
            {
                var embedded = ExtractEmbeddedFfmpeg();
                if (embedded != null)
                {
                    return embedded;
                }
            }

            var pathValue = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrEmpty(pathValue))
            {
                return null;
            }

            foreach (var directory in pathValue.Split(Path.PathSeparator))
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(directory))
                    {
                        continue;
                    }

                    var candidate = Path.Combine(directory.Trim(), fileName);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        private static string ExtractEmbeddedFfmpeg()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "FlacToWav");
            var exePath = Path.Combine(tempRoot, "ffmpeg.exe");

            try
            {
                Directory.CreateDirectory(tempRoot);
                if (File.Exists(exePath) && new FileInfo(exePath).Length > 0)
                {
                    return exePath;
                }

                var assembly = Assembly.GetExecutingAssembly();
                using (var stream = assembly.GetManifestResourceStream("FlacToWav.Embedded.ffmpeg.exe.zip"))
                {
                    if (stream == null)
                    {
                        return null;
                    }

                    using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                    {
                        foreach (var entry in archive.Entries)
                        {
                            if (!string.Equals(Path.GetFileName(entry.FullName), "ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            entry.ExtractToFile(exePath, true);
                            return exePath;
                        }
                    }
                }
            }
            catch
            {
                return null;
            }

            return null;
        }

        private sealed class Backend
        {
            public readonly string Name;
            public readonly string Path;

            public Backend(string name, string path)
            {
                Name = name;
                Path = path;
            }
        }
    }
}
