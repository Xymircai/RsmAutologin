// SPDX-License-Identifier: MPL-2.0
namespace EasLoginHelper;

public sealed partial class AccountsForm
{
    private const string MainLayoutKey = "accounts-compact";
    private readonly UiLayoutStore _layouts;
    private WindowLayout LayoutState => _layouts.Get(MainLayoutKey);
    private readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 350 };
    private readonly ModuleViewport _viewport = new() { Dock = DockStyle.Fill, AutoScroll = true };
    private readonly ContextMenuStrip _appearanceMenu = new();
    private readonly Label _title = UiTheme.Text("审计软件自动登录助手", 16, true);
    private readonly AppMark _mark = new();
    private readonly ToolTip _tips = new();
    private RoundedButton _add = null!, _edit = null!, _delete = null!, _makeDefault = null!, _fill = null!;
    private readonly Label _signature = UiTheme.WrapText(UiTheme.Signature, 9);
    private readonly Label _ipgNotice = UiTheme.Text("该功能旨仅供学习参考用途", 9, true);
    private readonly TableLayoutPanel _footer = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2,
        Margin = new Padding(0, 12, 0, 0), Padding = new Padding(0, 9, 0, 0) };
    private readonly Panel _workspace = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly TableLayoutPanel _page = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, RowCount = 5, Padding = new Padding(24, 19, 24, 15) };
    private readonly SplitContainer _split = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal,
        Size = new Size(680, 224), SplitterWidth = 8, Margin = Padding.Empty };
    private readonly TableLayoutPanel _details = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new Padding(0, 8, 0, 0) };
    private readonly List<FlowLayoutPanel> _flows = [];
    private bool _layingOut, _layoutReady, _splitterMoving;
    private double? _splitRatio;
    private (int Width, int Dpi, string Text) _descriptionSize;

    private FlowLayoutPanel Flow(params Control[] controls)
    {
        var flow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
        flow.Controls.AddRange(controls); _flows.Add(flow); return flow;
    }
    private void InitializeLayout()
    {
        var preferredSize = new Size(844, 532);
        Text = _title.Text; UiTheme.ConfigureWindow(this, preferredSize, new Size(440, 300));
        Load += (_, _) => ClientSize = new Size(ToDevicePixels(preferredSize.Width), ToDevicePixels(preferredSize.Height));
        _page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 5; i++) _page.RowStyles.Add(new RowStyle(i == 3 ? SizeType.Absolute : SizeType.AutoSize, i == 3 ? 224 : 0));
        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, Margin = new Padding(0, 0, 0, 14) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _title.Margin = Padding.Empty;
        _title.Anchor = AnchorStyles.Left;
        header.Controls.Add(_mark, 0, 0);
        header.Controls.Add(_title, 1, 0);
        header.Controls.Add(CreateAppearanceButton(), 2, 0);
        var help = UiTheme.ActionButton("帮助", ShowHelpPage, Symbol.Help);
        help.Margin = new Padding(8, 0, 0, 0);
        help.Anchor = AnchorStyles.Right;
        _tips.SetToolTip(help, "使用说明、源码与许可  (F1)");
        header.Controls.Add(help, 3, 0);
        header.SizeChanged += (_, _) =>
        {
            var compact = header.ClientSize.Width < ToDevicePixels(510);
            _mark.Visible = !compact;
            help.Visible = !compact;
        };
        _page.Controls.Add(header, 0, 0);
        _easTab = new ModuleTabButton("EAS快捷登录", Symbol.Screen, OnEasTabClicked);
        _newEraTab = new ModuleTabButton("新纪元快捷登录", Symbol.Layers, () => SelectModule(ModuleId.NewEra));
        _websiteTab = new ModuleTabButton(Website.ModuleTitle, Symbol.Web, SelectWebsites);
        _ipgTab = new ModuleTabButton(IpgDecrypt.ModuleTitle, Symbol.Folder, SelectIpgDecrypt) { Visible = _ipgUnlocked };
        foreach (var tab in new[] { _easTab, _newEraTab, _websiteTab, _ipgTab })
            _tips.SetToolTip(tab, "Ctrl + Tab 切换到下一页，Ctrl + Shift + Tab 返回上一页");
        _page.Controls.Add(Flow(_easTab, _newEraTab, _websiteTab, _ipgTab), 0, 1);
        _description.Margin = new Padding(0, 6, 0, 12);
        _description.ForeColor = UiTheme.Muted; _page.Controls.Add(_description, 0, 2);
        _grid.DefaultCellStyle.Padding = new Padding(10, 8, 10, 8);
        _grid.ColumnHeadersDefaultCellStyle.Font = new Font(Font, FontStyle.Bold);
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(10, 6, 10, 6);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Default", HeaderText = "默认", FillWeight = 12, MinimumWidth = 64 });
        _grid.Columns[0].SortMode = DataGridViewColumnSortMode.NotSortable;
        _grid.Columns[0].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Label", HeaderText = "账号名称", FillWeight = 36, MinimumWidth = 80 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "UserName", HeaderText = "用户名", FillWeight = 50, MinimumWidth = 100 });
        GridColumnSizing.Attach(_grid, SavePartitions);
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditAccount(); };
        var card = new RoundedPanel { Dock = DockStyle.Fill, Padding = new Padding(7), Margin = Padding.Empty }; card.Controls.Add(_grid);
        _split.Panel1.Controls.Add(card);
        _split.Paint += (_, e) =>
        {
            var grip = _split.SplitterRectangle;
            using var pen = new Pen(UiTheme.Line, ToDevicePixels(3));
            var y = grip.Top + grip.Height / 2;
            e.Graphics.DrawLine(pen, grip.Width / 2 - 22, y, grip.Width / 2 + 22, y);
        };
        _copy.LinkClicked += (_, _) => CopyFromEas();
        _startup = UiTheme.ActionButton("开机自启", ToggleStartup);
        _startup.AccessibleDescription = "点击切换。开启后，登录当前 Windows 账户时在托盘启动助手；把 EXE 移到别处后，只要打开新位置的助手就会自动更新启动路径。";
        _tips.SetToolTip(_startup, _startup.AccessibleDescription);
        _add = UiTheme.ActionButton("新增账号", () => ShowEditor(null), Symbol.Add);
        _edit = UiTheme.ActionButton("修改", EditAccount, Symbol.Edit);
        _delete = UiTheme.ActionButton("删除", DeleteAccount, Symbol.Delete);
        _delete.Destructive = true;
        _makeDefault = UiTheme.ActionButton("设为默认", SetDefault, Symbol.Star);
        _fill = UiTheme.ActionButton("立即填充", () => ModuleFillRequested?.Invoke(SelectedModule,
            Selected?.Id ?? Current.DefaultAccountId, false), Symbol.Launch);
        _grid.SelectionChanged += (_, _) => { if (!_refreshing) RefreshActions(); };
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyData != Keys.F2 || !_edit.Enabled) return;
            e.Handled = true;
            EditAccount();
        };
        _tips.SetToolTip(_edit, "双击账号或按 F2 修改");
        _tips.SetToolTip(_fill, "立即在登录窗口填充选中的账号");
        _autoLogin.Margin = _ocr.Margin = _copy.Margin = new Padding(0, 3, 18, 4);
        _details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _details.Controls.Add(Flow(_add, _edit, _makeDefault, _delete, _fill, _startup));
        _details.Controls.Add(Flow(_autoLogin, _ocr, _copy));
        _details.Controls.Add(_status);
        foreach (Control unused in _details.Controls) _details.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _split.Panel2.AutoScroll = true; _split.Panel2.Controls.Add(_details);
        _workspace.Controls.Add(_split);
        _workspace.Controls.Add(_websitePanel);
        _workspace.Controls.Add(_ipgPanel);
        _page.Controls.Add(_workspace, 0, 3);
        _footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _signature.Margin = _ipgNotice.Margin = Padding.Empty;
        _ipgNotice.Visible = false;
        _ipgNotice.Anchor = AnchorStyles.Right;
        _footer.Controls.Add(_signature, 0, 0);
        _footer.Controls.Add(_ipgNotice, 1, 0);
        _footer.Paint += (_, e) =>
        {
            using var line = new Pen(UiTheme.Line);
            e.Graphics.DrawLine(line, 0, 0, _footer.Width, 0);
        };
        _page.Controls.Add(_footer, 0, 4);
        _viewport.Controls.Add(_page); Controls.Add(_viewport);
        _viewport.SizeChanged += (_, _) => LayoutWorkspace(); _page.SizeChanged += (_, _) => LayoutWorkspace();
        _details.SizeChanged += (_, _) => LayoutWorkspace();
        _split.SplitterMoving += (_, _) => _splitterMoving = _layoutReady && !_layingOut;
        _split.SplitterMoved += (_, _) =>
        {
            if (!_splitterMoving) return;
            _splitterMoving = false;
            _splitRatio = _split.SplitterDistance / (double)_split.Height;
            SavePartitions();
            LayoutWorkspace();
        };
        _split.MouseCaptureChanged += (_, _) => FinishCancelledSplitterMove();
        _split.KeyUp += (_, _) => FinishCancelledSplitterMove();
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); _layouts.Save(); };
        _grid.ColumnWidthChanged += (_, _) =>
        {
            if (_layoutReady && !_layingOut && !_switching && _grid.Capture && MouseButtons == MouseButtons.Left)
                SavePartitions();
        };
        _layouts.Attach(this, MainLayoutKey, state =>
        {
            _splitRatio = state.WidthDip > 0 && state.SplitRatio is > 0 and < 1 ? state.SplitRatio : null;
            var columns = state.ColumnsDip is { Length: 3 } ? state.ColumnsDip : _layouts.Get("accounts").ColumnsDip;
            if (columns is { Length: 3 } widths && widths.All(w => w is > 20 and < 5000))
                for (var i = 0; i < 3; i++) _grid.Columns[i].FillWeight = widths[i];
            LayoutWorkspace();
        }, CapturePartitions);
        Shown += (_, _) => { _layoutReady = true; LayoutWorkspace(); };
        DpiChanged += (_, _) => BeginInvoke(LayoutWorkspace);
    }
    private RoundedButton CreateAppearanceButton()
    {
        var button = new RoundedButton { Text = "外观 ▾", Glyph = Symbol.Palette, AccessibleName = "外观", Anchor = AnchorStyles.Right,
            Padding = new Padding(11, 6, 11, 6), Margin = new Padding(8, 0, 0, 0) };
        foreach (var palette in UiPalette.Choices)
        {
            var item = new ToolStripMenuItem(palette.Name) { Tag = palette, Checked = palette == UiTheme.Palette };
            item.Click += (_, _) =>
            {
                if (palette == UiTheme.Palette) return;
                UiTheme.Palette = palette;
                LayoutState.Palette = palette.Key;
                foreach (var choice in _appearanceMenu.Items.OfType<ToolStripMenuItem>())
                    if (choice.Tag is UiPalette) choice.Checked = choice == item;
                ApplyAppearance();
                QueueLayoutSave();
            };
            _appearanceMenu.Items.Add(item);
        }
        _appearanceMenu.Items.Add(new ToolStripSeparator());
        var motion = new ToolStripMenuItem("页签过渡动画") { CheckOnClick = true, Checked = LayoutState.AnimateTabs };
        motion.Click += (_, _) =>
        {
            LayoutState.AnimateTabs = motion.Checked;
            UpdateTabs(false);
            QueueLayoutSave();
        };
        _appearanceMenu.Items.Add(motion);
        button.ContextMenuStrip = _appearanceMenu;
        button.Click += (_, _) => _appearanceMenu.Show(button, new Point(0, button.Height));
        return button;
    }
    private void ApplyAppearance()
    {
        var palette = UiTheme.Palette;
        BackColor = palette.Background;
        _copy.LinkColor = palette.Accent;
        _copy.ActiveLinkColor = palette.PressedAccent;
        _signature.ForeColor = UiTheme.Muted;
        _ipgNotice.ForeColor = palette.Accent;
        UiTheme.StyleStatus(_status);
        _split.BackColor = palette.Background;
        _split.Panel1.BackColor = _split.Panel2.BackColor = palette.Background;
        palette.ApplyGrid(_grid);
        _websitePanel.ApplyAppearance();
        _ipgPanel.ApplyAppearance();
        _viewport.Invalidate(true);
    }
    private void LayoutWorkspace()
    {
        if (_switching || _layingOut || _splitterMoving || IsDisposed || _page.Controls.Count < 5) return;
        _layingOut = true;
        try
        {
            if (_view == MainView.IpgDecrypt)
            {
                var required = TextRenderer.MeasureText(_signature.Text, _signature.Font).Width +
                    _ipgNotice.PreferredWidth + ToDevicePixels(16);
                var position = _footer.ClientSize.Width >= required
                    ? new TableLayoutPanelCellPosition(1, 0) : new TableLayoutPanelCellPosition(0, 1);
                if (_footer.GetCellPosition(_ipgNotice) != position)
                    _footer.SetCellPosition(_ipgNotice, position);
            }
            foreach (var flow in _flows)
            {
                var width = Math.Max(120, (flow.Parent?.ClientSize.Width ?? _page.Width) - (flow.Parent?.Padding.Horizontal ?? 0));
                if (flow.MaximumSize.Width != width) flow.MaximumSize = new Size(width, 0);
            }
            // Fit the description height to the active module's text so single-line views avoid blank space.
            int textWidth = Math.Max(40, _page.ClientSize.Width - _page.Padding.Horizontal - _description.Margin.Horizontal);
            var descText = _description.Text ?? "";
            if (_descriptionSize != (textWidth, DeviceDpi, descText))
            {
                _descriptionSize = (textWidth, DeviceDpi, descText);
                int descHeight = descText.Length == 0 ? 0 : TextRenderer.MeasureText(descText, _description.Font,
                    new Size(textWidth, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                _description.MinimumSize = new Size(0, descHeight);
            }
            var otherHeight = _page.Padding.Vertical;
            foreach (Control child in _page.Controls) if (child != _workspace) otherHeight += child.Height + child.Margin.Vertical;
            var gridMinimum = ToDevicePixels(86);
            var actionsMinimum = ToDevicePixels(65);
            var actionsHeight = Math.Max(actionsMinimum, _details.Height);
            var minimum = _view switch
            {
                MainView.Website => _websitePanel.MinimumPageHeight,
                MainView.IpgDecrypt => _ipgPanel.MinimumPageHeight,
                _ => gridMinimum + _split.SplitterWidth + actionsHeight
            };
            var height = Math.Max(minimum, _viewport.ClientSize.Height - otherHeight - 2);
            if (Math.Abs(_page.RowStyles[3].Height - height) > 1) _page.RowStyles[3].Height = height;
            if (_view is not (MainView.Eas or MainView.NewEra) || _split.Height < gridMinimum + actionsMinimum + _split.SplitterWidth) return;
            if (_split.Panel1MinSize != gridMinimum) _split.Panel1MinSize = gridMinimum;
            if (_split.Panel2MinSize != actionsMinimum) _split.Panel2MinSize = actionsMinimum;
            var maximum = _split.Height - actionsMinimum - _split.SplitterWidth;
            var distance = _splitRatio is { } ratio ? (int)(_split.Height * ratio) : _split.Height - _split.SplitterWidth - actionsHeight;
            var clamped = Math.Clamp(distance, gridMinimum, maximum);
            if (_split.SplitterDistance != clamped) _split.SplitterDistance = clamped;
        }
        finally { _layingOut = false; }
    }
    private void FinishCancelledSplitterMove()
    {
        if (!_splitterMoving || IsDisposed) return;
        // WinForms applies the new distance after the input event returns.
        BeginInvoke(() =>
        {
            if (!_splitterMoving) return;
            _splitterMoving = false;
            LayoutWorkspace();
        });
    }
    private int ToDevicePixels(int value) => (int)Math.Round(value * DeviceDpi / 96d);
    private void CapturePartitions(WindowLayout state)
    {
        state.SplitRatio = _splitRatio ?? 0;
        state.ColumnsDip = _grid.Columns.Cast<DataGridViewColumn>().Select(c => (int)Math.Round(c.Width * 96d / DeviceDpi)).ToArray();
    }
    private void SavePartitions() { CapturePartitions(LayoutState); QueueLayoutSave(); }
    private void QueueLayoutSave() { _saveTimer.Stop(); _saveTimer.Start(); }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            if (_saveTimer.Enabled) _layouts.Save();
            _saveTimer.Dispose();
            _tips.Dispose();
            _appearanceMenu.Dispose();
            if (_ownsIpgMonitor) _ipgMonitor.Dispose();
        }
        base.Dispose(disposing);
    }
}
