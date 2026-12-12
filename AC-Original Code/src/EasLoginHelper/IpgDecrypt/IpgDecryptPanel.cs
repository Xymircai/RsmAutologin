// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace EasLoginHelper;

internal sealed class IpgDecryptPanel : Panel
{
    private readonly IpgDecryptMonitor _monitor;
    private readonly BufferedIpgGrid _grid;
    private readonly RoundedButton _addFolder, _remove, _refresh, _decryptSelected, _decryptAll, _stop;
    private readonly CheckBox _includeSub = new OptionCheckBox("包含子文件夹");
    private readonly CheckBox _autoDecrypt = new OptionCheckBox("后台自动监控并解密");
    private readonly CheckBox _silentDecrypt = new OptionCheckBox("静默解密（无提示弹窗）");
    private readonly WrappingLabel _status = UiTheme.Status("正在准备 IPG 快捷解密…");
    private readonly TableLayoutPanel _page;
    internal int MinimumPageHeight => UiTheme.GridPageHeight(_page, _grid, 0);
    private readonly ContextMenuStrip _rowMenu = new();
    private readonly ToolStripMenuItem _viewFailedItem;
    private readonly List<FlowLayoutPanel> _flows = [];
    private bool _refreshing, _busy, _cancelling, _initialized;

    internal IpgDecryptPanel(IpgDecryptMonitor monitor)
    {
        _monitor = monitor;
        Dock = DockStyle.Fill;

        _grid = new BufferedIpgGrid(HandleDroppedPaths)
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AutoGenerateColumns = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            MultiSelect = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            BackgroundColor = Color.White,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ShowCellToolTips = true
        };
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Path", HeaderText = "目标文件夹", FillWeight = 68, MinimumWidth = 220 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "State", HeaderText = "状态", FillWeight = 32, MinimumWidth = 110 });
        _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 10, FontStyle.Bold);
        _grid.ColumnHeadersDefaultCellStyle.Padding = _grid.DefaultCellStyle.Padding = new Padding(10, 6, 10, 6);
        GridColumnSizing.Attach(_grid);
        GridDesign.Decorate(_grid, Symbol.Folder, "暂无目标文件夹");

        var page = _page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var card = new RoundedPanel { Dock = DockStyle.Fill, Padding = new Padding(8), Margin = Padding.Empty };
        card.Controls.Add(_grid);
        page.Controls.Add(card, 0, 0);

        _addFolder = UiTheme.ActionButton("添加文件夹", AddFolder, Symbol.Add);
        _remove = UiTheme.ActionButton("移除文件夹", RemoveSelected, Symbol.Delete);
        _remove.Destructive = true;
        _refresh = UiTheme.ActionButton("刷新状态", () => _ = _monitor.RefreshStatusesAsync(), Symbol.Refresh);
        _decryptSelected = UiTheme.ActionButton("解密选中", () => _ = DecryptSelectedAsync());
        _decryptAll = UiTheme.ActionButton("全部解密", () => _ = _monitor.DecryptTargetsAsync(), primary: true);
        _stop = UiTheme.ActionButton("停止扫描", CancelCurrent, Symbol.Stop);

        var actionFlow = CreateFlow(new Padding(0, 10, 0, 0), _addFolder, _remove, _refresh, _decryptSelected, _decryptAll, _stop);
        page.Controls.Add(actionFlow, 0, 1);

        _includeSub.Margin = new Padding(0, 2, 16, 4);
        _autoDecrypt.Margin = new Padding(0, 2, 16, 4);
        _silentDecrypt.Margin = new Padding(0, 2, 8, 4);
        var optionFlow = CreateFlow(new Padding(0, 2, 0, 2), _includeSub, _autoDecrypt, _silentDecrypt);
        page.Controls.Add(optionFlow, 0, 2);

        page.Controls.Add(_status, 0, 3);
        Controls.Add(page);

        _viewFailedItem = new ToolStripMenuItem("查看失败文件（无）", null, (_, _) => ShowSelectedFailedFiles());
        _rowMenu.Items.Add(_viewFailedItem);
        _rowMenu.Items.Add("在资源管理器中定位", null, (_, _) => RevealSelectedInExplorer());
        _rowMenu.Opening += (_, _) => UpdateRowMenuItems();
        _grid.ContextMenuStrip = _rowMenu;
        _grid.CellMouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && !_grid.Rows[e.RowIndex].Selected)
            {
                _grid.ClearSelection();
                _grid.Rows[e.RowIndex].Selected = true;
            }
        };
        _grid.SelectionChanged += (_, _) => { if (!_refreshing) RefreshActions(); };
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) RevealSelectedInExplorer(); };

        _includeSub.CheckedChanged += (_, _) =>
        {
            if (_refreshing) return;
            var includeSub = _includeSub.Checked;
            _monitor.Store.Update(s => s.IncludeSubdirectories = includeSub);
            if (includeSub) _monitor.Store.ResetAllWatermarks();
            _monitor.ConfigurationChanged();
        };
        _autoDecrypt.CheckedChanged += (_, _) =>
        {
            if (_refreshing) return;
            var enabled = _autoDecrypt.Checked;
            _monitor.Store.Update(s => s.AutoDecryptEnabled = enabled);
            if (enabled && _monitor.Paused) _monitor.Pause(false);
            _monitor.ConfigurationChanged(triggerInitialScan: enabled);
        };
        _silentDecrypt.CheckedChanged += (_, _) =>
        {
            if (_refreshing) return;
            _monitor.Store.Update(s => s.SilentDecrypt = _silentDecrypt.Checked);
            _monitor.ConfigurationChanged();
        };

        SizeChanged += (_, _) => ConstrainFlows();
        HandleCreated += (_, _) => EnableElevatedFileDrop(Handle);

        _monitor.StatusChanged += OnMonitorStatusChanged;
        _monitor.TargetStatusUpdated += OnTargetStatusUpdated;
        _monitor.BusyChanged += OnMonitorBusyChanged;
        _monitor.ConfigurationReloaded += OnMonitorConfigurationReloaded;

        _busy = _monitor.Busy;
        ReloadFromStore();
        _status.Text = _monitor.Status;
    }

    internal void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;
        ReloadFromStore();
        if (_monitor.Store.Current.Targets.Count > 0 && !_monitor.Busy)
            _ = _monitor.RefreshStatusesAsync();
    }

    internal void ApplyAppearance()
    {
        var palette = UiTheme.Palette;
        BackColor = palette.Background;
        UiTheme.Palette.ApplyGrid(_grid);
        UiTheme.StyleStatus(_status);
        _includeSub.ForeColor = _autoDecrypt.ForeColor = _silentDecrypt.ForeColor = UiTheme.Ink;
        Invalidate(true);
    }

    private FlowLayoutPanel CreateFlow(Padding margin, params Control[] controls)
    {
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Margin = margin
        };
        flow.Controls.AddRange(controls);
        _flows.Add(flow);
        return flow;
    }

    private void ConstrainFlows()
    {
        var width = Math.Max(120, ClientSize.Width - Padding.Horizontal);
        foreach (var flow in _flows)
            if (flow.MaximumSize.Width != width) flow.MaximumSize = new Size(width, 0);
    }

    private IpgTargetEntry[] SelectedTargets =>
        _grid.SelectedRows.Cast<DataGridViewRow>()
            .Select(r => r.Tag as IpgTargetEntry)
            .OfType<IpgTargetEntry>()
            .ToArray();

    private void ReloadFromStore()
    {
        _refreshing = true;
        try
        {
            var selectedIds = SelectedTargets.Select(t => t.Id).ToHashSet();
            var settings = _monitor.Store.Current;
            _includeSub.Checked = settings.IncludeSubdirectories;
            _autoDecrypt.Checked = settings.AutoDecryptEnabled;
            _silentDecrypt.Checked = settings.SilentDecrypt;

            _grid.Rows.Clear();
            foreach (var target in settings.Targets)
            {
                var statusText = _monitor.GetTargetStatus(target.Id)?.StatusText
                    ?? (target.LastScannedUtc is { } last ? $"待增量扫描（上次扫描时间：{last.ToLocalTime():HH:mm}）" : "待全量扫描");
                var row = new DataGridViewRow { Tag = target };
                row.CreateCells(_grid, target.Path, statusText);
                row.Cells[0].ToolTipText = target.Path;
                row.Cells[1].ToolTipText = statusText;
                _grid.Rows.Add(row);
                if (selectedIds.Contains(target.Id)) row.Selected = true;
            }
            if (_grid.Rows.Count > 0 && _grid.SelectedRows.Count == 0)
                _grid.Rows[0].Selected = true;
            RefreshActions();
        }
        finally { _refreshing = false; }
    }

    private void RefreshActions()
    {
        var hasRows = _grid.Rows.Count > 0;
        var hasSelection = _grid.SelectedRows.Count > 0;
        _addFolder.Enabled = !_busy;
        _remove.Enabled = !_busy && hasSelection;
        _refresh.Enabled = !_busy && hasRows;
        _decryptSelected.Enabled = !_busy && hasSelection;
        _decryptAll.Enabled = !_busy && hasRows;
        _decryptAll.Primary = !_busy;
        _stop.Enabled = _busy && !_cancelling;
        _stop.Primary = _busy;
        _includeSub.Enabled = _autoDecrypt.Enabled = _silentDecrypt.Enabled = !_busy;
        UpdateRowMenuItems();
    }

    private void UpdateRowMenuItems()
    {
        var selected = SelectedTargets;
        var hasSelection = selected.Length > 0;
        var failedCount = selected.Sum(t => _monitor.GetFailedFiles(t.Id).Count);
        foreach (ToolStripItem item in _rowMenu.Items)
        {
            if (item == _viewFailedItem)
            {
                item.Text = failedCount > 0 ? $"查看失败文件（{failedCount}）" : "查看失败文件（无）";
                item.Enabled = hasSelection && failedCount > 0;
            }
            else if (item is not ToolStripSeparator)
            {
                item.Enabled = hasSelection;
            }
        }
    }

    private void ShowSelectedFailedFiles()
    {
        var selected = SelectedTargets;
        if (selected.Length == 0) return;
        var records = selected.SelectMany(t => _monitor.GetFailedFiles(t.Id)).ToArray();
        if (records.Length == 0)
        {
            MessageBox.Show(FindForm(), "当前选中文件夹暂无解密失败或异常文件记录。", IpgDecrypt.ModuleTitle,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var title = selected.Length == 1 ? selected[0].Path : $"已选 {selected.Length} 个文件夹";
        using var dialog = new IpgFailedFilesForm(title, records);
        dialog.ShowDialog(FindForm());
    }

    private void CancelCurrent()
    {
        if (!_busy || _cancelling) return;
        _cancelling = true;
        RefreshActions();
        _monitor.CancelCurrentOperation();
    }

    private void AddFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "选择需要 IPG 快捷解密的文件夹",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.SelectedPath)) return;
        AddPaths([dialog.SelectedPath]);
    }

    private void HandleDroppedPaths(string[] paths)
    {
        if (_busy || paths.Length == 0) return;
        AddPaths(paths);
    }

    private void AddPaths(IEnumerable<string> rawPaths)
    {
        var candidates = new List<(string Path, bool IsDirectory)>();
        var skippedNonDirectory = false;
        foreach (var raw in rawPaths)
        {
            var normalized = IpgDecryptSettingsStore.NormalizePath(raw);
            if (normalized.Length == 0) continue;
            if (Directory.Exists(normalized)) candidates.Add((normalized, true));
            else if (File.Exists(normalized)) skippedNonDirectory = true;
        }
        if (candidates.Count == 0)
        {
            if (skippedNonDirectory) _status.Text = "仅支持添加文件夹路径，请拖入文件夹或点击「添加文件夹」。";
            return;
        }

        var added = _monitor.Store.AddTargetsAndReturn(candidates);
        if (added.Count == 0)
        {
            _status.Text = "所选文件夹已在列表中。";
            return;
        }
        _monitor.ConfigurationChanged(triggerInitialScan: false);
        ReloadFromStore();
        // Initial add: perform a full scan + auto-decrypt on the newly added folder(s) and record the baseline watermark.
        _ = _monitor.DecryptTargetsAsync(added, fromAutoMonitor: false, forceFullScan: true);
    }

    private void RemoveSelected()
    {
        var ids = SelectedTargets.Select(t => t.Id).ToArray();
        if (ids.Length == 0) return;
        _monitor.Store.RemoveTargets(ids);
        _monitor.ConfigurationChanged();
        ReloadFromStore();
    }

    private async Task DecryptSelectedAsync(bool forceFullScan = false)
    {
        var selected = SelectedTargets;
        if (selected.Length == 0) return;
        await _monitor.DecryptTargetsAsync(selected, forceFullScan: forceFullScan);
    }

    private void RevealSelectedInExplorer()
    {
        if (SelectedTargets.FirstOrDefault() is not { } target) return;
        try
        {
            if (target.IsDirectory && Directory.Exists(target.Path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{target.Path}\"") { UseShellExecute = true });
            else if (File.Exists(target.Path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{target.Path}\"") { UseShellExecute = true });
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _status.Text = "无法打开资源管理器：" + e.Message;
        }
    }

    private void OnMonitorStatusChanged(string text, bool _) => Post(() => _status.Text = text);

    private void OnTargetStatusUpdated(IpgTargetStatus status) => Post(() =>
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is IpgTargetEntry entry && entry.Id == status.TargetId)
            {
                row.Cells[1].Value = status.StatusText;
                row.Cells[1].ToolTipText = status.FailedCount > 0
                    ? status.StatusText + "（右键可查看具体失败文件）"
                    : status.StatusText;
                break;
            }
        }
    });

    private void OnMonitorBusyChanged(bool busy) => Post(() =>
    {
        _busy = busy;
        if (!busy) _cancelling = false;
        RefreshActions();
    });

    private void OnMonitorConfigurationReloaded() => Post(ReloadFromStore);

    private void Post(Action action)
    {
        if (IsDisposed) return;
        if (!IsHandleCreated) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(action); }
            catch (ObjectDisposedException) { }
            return;
        }
        action();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmDropFiles)
        {
            HandleDroppedPaths(ExtractDroppedFiles(m.WParam));
            return;
        }
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _monitor.StatusChanged -= OnMonitorStatusChanged;
            _monitor.TargetStatusUpdated -= OnTargetStatusUpdated;
            _monitor.BusyChanged -= OnMonitorBusyChanged;
            _monitor.ConfigurationReloaded -= OnMonitorConfigurationReloaded;
            _rowMenu.Dispose();
        }
        base.Dispose(disposing);
    }

    private const int WmDropFiles = 0x0233;
    private const uint WmCopyData = 0x004A;
    private const uint WmCopyGlobalData = 0x0049;
    private const uint MsgFltAllow = 1;

    internal static void EnableElevatedFileDrop(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return;
        ChangeWindowMessageFilterEx(handle, WmDropFiles, MsgFltAllow, IntPtr.Zero);
        ChangeWindowMessageFilterEx(handle, WmCopyData, MsgFltAllow, IntPtr.Zero);
        ChangeWindowMessageFilterEx(handle, WmCopyGlobalData, MsgFltAllow, IntPtr.Zero);
        DragAcceptFiles(handle, true);
    }

    internal static string[] ExtractDroppedFiles(IntPtr hDrop)
    {
        try
        {
            var count = DragQueryFileW(hDrop, 0xFFFFFFFF, null, 0);
            var list = new List<string>((int)Math.Min(count, 200));
            for (uint i = 0; i < count && list.Count < 200; i++)
            {
                var length = DragQueryFileW(hDrop, i, null, 0);
                if (length == 0) continue;
                var buffer = new StringBuilder((int)length + 2);
                if (DragQueryFileW(hDrop, i, buffer, (uint)buffer.Capacity) > 0)
                    list.Add(buffer.ToString());
            }
            return list.ToArray();
        }
        finally { DragFinish(hDrop); }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint message, uint action, IntPtr changeInfo);

    [DllImport("shell32.dll")]
    private static extern void DragAcceptFiles(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool accept);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint DragQueryFileW(IntPtr hDrop, uint iFile, StringBuilder? lpszFile, uint cch);

    [DllImport("shell32.dll")]
    private static extern void DragFinish(IntPtr hDrop);

    private sealed class BufferedIpgGrid : DataGridView
    {
        private readonly Action<string[]> _onDrop;

        internal BufferedIpgGrid(Action<string[]> onDrop)
        {
            _onDrop = onDrop;
            DoubleBuffered = true;
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;
            BorderStyle = BorderStyle.None;
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            EnableElevatedFileDrop(Handle);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmDropFiles)
            {
                _onDrop(ExtractDroppedFiles(m.WParam));
                return;
            }
            base.WndProc(ref m);
        }
    }
}

internal sealed class IpgFailedFilesForm : Form
{
    private readonly DataGridView _grid;
    private readonly IReadOnlyList<IpgFailedFileRecord> _records;

    internal IpgFailedFilesForm(string targetLabel, IReadOnlyList<IpgFailedFileRecord> records)
    {
        _records = records;
        Text = "解密失败/异常文件列表";
        UiTheme.ConfigureWindow(this, new Size(760, 440), new Size(460, 280), dialog: true);

        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(16)
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = UiTheme.WrapText($"目标路径：{targetLabel}（共 {records.Count} 个异常文件，双击行可在资源管理器中定位）", 9.5f);
        header.ForeColor = UiTheme.Muted;
        header.Margin = new Padding(0, 0, 0, 8);
        page.Controls.Add(header, 0, 0);

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AutoGenerateColumns = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            ShowCellToolTips = true
        };
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "FileName", HeaderText = "文件名", FillWeight = 26, MinimumWidth = 110 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Category", HeaderText = "状态", FillWeight = 14, MinimumWidth = 76 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Detail", HeaderText = "原因说明", FillWeight = 28, MinimumWidth = 120 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "FullPath", HeaderText = "完整路径", FillWeight = 32, MinimumWidth = 140 });
        _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
        _grid.ColumnHeadersDefaultCellStyle.Padding = _grid.DefaultCellStyle.Padding = new Padding(8, 5, 8, 5);
        GridColumnSizing.Attach(_grid);
        UiTheme.Palette.ApplyGrid(_grid);

        foreach (var record in records)
        {
            var row = new DataGridViewRow { Tag = record };
            var name = Path.GetFileName(record.Path);
            if (string.IsNullOrEmpty(name)) name = record.Path;
            row.CreateCells(_grid, name, record.Category, record.Detail, record.Path);
            row.Cells[0].ToolTipText = record.Path;
            row.Cells[2].ToolTipText = record.Detail;
            row.Cells[3].ToolTipText = record.Path;
            _grid.Rows.Add(row);
        }
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) RevealSelected(); };

        var card = new RoundedPanel { Dock = DockStyle.Fill, Padding = new Padding(8), Margin = Padding.Empty };
        card.Controls.Add(_grid);
        page.Controls.Add(card, 0, 1);

        var revealBtn = UiTheme.Button("在资源管理器中定位", RevealSelected, primary: true);
        var copyBtn = UiTheme.Button("复制全部路径", CopyAll);
        var closeBtn = UiTheme.Button("关闭", Close);
        closeBtn.DialogResult = DialogResult.Cancel;
        CancelButton = closeBtn;
        page.Controls.Add(UiTheme.DialogActions(revealBtn, copyBtn, closeBtn), 0, 2);

        Controls.Add(page);
    }

    private IpgFailedFileRecord? SelectedRecord =>
        _grid.SelectedRows.Count == 1 ? _grid.SelectedRows[0].Tag as IpgFailedFileRecord : null;

    private void RevealSelected()
    {
        if (SelectedRecord is not { } record) return;
        try
        {
            if (File.Exists(record.Path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{record.Path}\"") { UseShellExecute = true });
            else if (Path.GetDirectoryName(record.Path) is { Length: > 0 } dir && Directory.Exists(dir))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
            else
                MessageBox.Show(this, "文件或所在目录已不存在：\n" + record.Path, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, "无法打开资源管理器：" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void CopyAll()
    {
        var text = string.Join(Environment.NewLine, _records.Select(r => $"[{r.Category}] {r.Path} — {r.Detail}"));
        try
        {
            Clipboard.SetText(text);
            MessageBox.Show(this, $"已复制 {_records.Count} 条失败文件记录到剪贴板。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception e) when (e is ExternalException or System.Threading.ThreadStateException)
        {
            MessageBox.Show(this, "无法写入剪贴板：" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
