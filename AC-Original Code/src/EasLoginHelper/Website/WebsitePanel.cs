// SPDX-License-Identifier: MPL-2.0
using System.ComponentModel;

namespace EasLoginHelper;

internal sealed class WebsitePanel : Panel
{
    private readonly WebsiteWorkerClient _worker;
    private WebsiteAccountSettings _settings = new();
    private readonly Dictionary<string, WebsiteNotice> _notices = new();
    private readonly WebsiteSelector _sites = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly BufferedAccountGrid _accounts = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AutoGenerateColumns = false, AllowUserToAddRows = false,
        AllowUserToDeleteRows = false, RowHeadersVisible = false, MultiSelect = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, BackgroundColor = Color.White,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
    };
    private readonly CheckBox _autoLogin = new OptionCheckBox("填写完成后自动登录");
    private readonly WrappingLabel _help = UiTheme.WrapText("");
    private readonly WrappingLabel _status = UiTheme.Status("正在读取网站账号。");
    private readonly TableLayoutPanel _page;
    internal int MinimumPageHeight => UiTheme.GridPageHeight(_page, _accounts, 1);
    private readonly RoundedButton _edit, _delete, _makeDefault;
    private readonly RoundedButton _launch, _add, _tutorial;
    private bool _refreshing, _busy, _loaded;

    private Website SelectedWebsite => Website.All[_sites.SelectedIndex];
    private AccountProfile? Selection => _accounts.SelectedRows.Count == 1 ? _accounts.SelectedRows[0].Tag as AccountProfile : null;

    internal WebsitePanel(WebsiteWorkerClient worker)
    {
        _worker = worker;
        Dock = DockStyle.Fill;
        var page = _page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Margin = Padding.Empty };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var siteActions = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 2, Margin = new Padding(0, 0, 0, 8) };
        siteActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        siteActions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _sites.Margin = Padding.Empty;
        siteActions.Controls.Add(_sites, 0, 0);
        _launch = UiTheme.Button("打开网站", async () => await RequestAsync("open"), true);
        _launch.Glyph = Symbol.Launch;
        _launch.Padding = new Padding(14, 7, 14, 7);
        _launch.Margin = new Padding(8, 0, 0, 0);
        siteActions.Controls.Add(_launch, 1, 0);
        page.Controls.Add(siteActions, 0, 0);

        _accounts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "默认", FillWeight = 15, MinimumWidth = 64 });
        _accounts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "账号名称", FillWeight = 35, MinimumWidth = 80 });
        _accounts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "用户名", FillWeight = 50, MinimumWidth = 100 });
        _accounts.Columns[0].SortMode = DataGridViewColumnSortMode.NotSortable;
        _accounts.Columns[0].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _accounts.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 10, FontStyle.Bold);
        _accounts.ColumnHeadersDefaultCellStyle.Padding = _accounts.DefaultCellStyle.Padding = new Padding(10, 6, 10, 6);
        GridColumnSizing.Attach(_accounts);
        var card = new RoundedPanel { Dock = DockStyle.Fill, Padding = new Padding(8), Margin = Padding.Empty };
        card.Controls.Add(_accounts);
        page.Controls.Add(card, 0, 1);

        _edit = UiTheme.ActionButton("修改", () => Edit(Selection), Symbol.Edit);
        _delete = UiTheme.ActionButton("删除", async () => await DeleteAsync(), Symbol.Delete);
        _delete.Destructive = true;
        _makeDefault = UiTheme.ActionButton("设为默认", async () =>
        { if (Selection is { } profile) await RequestAsync("default", profile.Id); }, Symbol.Star);
        _add = UiTheme.ActionButton("新增账号", () => Edit(null), Symbol.Add);
        _tutorial = UiTheme.ActionButton("网站登录教程", () =>
        {
            using var tutorial = new WebsiteTutorialForm();
            tutorial.ShowDialog(FindForm());
        }, Symbol.Book);
        _tutorial.SoftGreen = true;
        var actions = UiTheme.DialogActions(_add, _edit, _makeDefault, _delete, _tutorial);
        actions.Margin = new Padding(0, 8, 0, 0);
        page.Controls.Add(actions, 0, 2);
        _autoLogin.Margin = new Padding(0, 2, 0, 4);
        page.Controls.Add(_autoLogin, 0, 3);
        _help.ForeColor = UiTheme.Muted;
        _help.Margin = new Padding(0, 0, 0, 4);
        page.Controls.Add(_help, 0, 4);
        page.Controls.Add(_status, 0, 5);
        Controls.Add(page);

        _sites.SelectedIndexChanged += async (_, _) =>
        {
            _settings = new WebsiteAccountSettings();
            _loaded = false;
            RefreshAccounts();
            await RequestAsync("get");
        };
        _accounts.SelectionChanged += (_, _) => { if (!_refreshing) RefreshActions(); };
        _accounts.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0 && _edit.Enabled) _edit.PerformClick(); };
        _accounts.KeyDown += (_, e) =>
        {
            if (e.KeyData != Keys.F2 || !_edit.Enabled) return;
            e.Handled = true;
            _edit.PerformClick();
        };
        _autoLogin.CheckedChanged += async (_, _) =>
        {
            if (!_refreshing && _loaded) await RequestAsync("auto", enabled: _autoLogin.Checked);
        };
        RefreshAccounts();
    }

    internal async Task EnsureLoadedAsync()
    {
        if (!_loaded && !_busy) await RequestAsync("get");
    }

    internal void ApplyAppearance()
    {
        UiTheme.Palette.ApplyGrid(_accounts);
        UiTheme.StyleStatus(_status);
    }

    internal void SetNotice(WebsiteNotice notice)
    {
        _notices[notice.Site] = notice;
        if (SelectedWebsite.Key == notice.Site) _status.Text = NoticeText(notice);
    }

    internal static string NoticeText(WebsiteNotice notice) => (notice.Stage, notice.Reason) switch
    {
        (WebsiteStage.Opened, _) => "已打开网站，正在等待扩展。",
        (WebsiteStage.Filled, WebsiteReason.ManualCaptcha) => "已填账号密码，请在网页手输验证码。",
        (WebsiteStage.Filled, WebsiteReason.ManualSubmit) => "已填写，请在网页点击登录。",
        (WebsiteStage.Filled, _) => "正在填写登录表单。",
        (WebsiteStage.Submitted, _) => "已提交登录，正在确认结果。",
        (WebsiteStage.Success, _) => "登录成功。",
        (WebsiteStage.Failed, _) => "登录失败，请查看网页登录提示。",
        (WebsiteStage.NeedsAction, WebsiteReason.MissingAccount) => "请先设置默认账号，或在网页手动登录。",
        (WebsiteStage.NeedsAction, WebsiteReason.BrowserConnection) => "请确认 Edge / Chrome 已加载配套扩展并设为默认浏览器，或在网页手动登录。",
        (WebsiteStage.NeedsAction, WebsiteReason.ExtraVerification) => "需要操作，请在网页完成额外验证。",
        (WebsiteStage.NeedsAction, _) => "登录表单需要手动处理，请查看网页。",
        (WebsiteStage.Unconfirmed, WebsiteReason.TabClosed) => "标签页已关闭，登录结果未确认。",
        _ => "登录结果未确认，请查看网页。"
    };

    private void RefreshAccounts(Guid? selected = null)
    {
        _refreshing = true;
        try
        {
            var settings = _settings;
            _accounts.DisplayAccounts(settings, selected);
            _autoLogin.Text = SelectedWebsite.RequiresManualCaptcha ? "手输验证码后自动提交" : "填写完成后自动登录";
            _autoLogin.Checked = SelectedWebsite.RequiresManualCaptcha ? settings.SubmitAfterManualCaptcha : settings.AutoLoginEnabled;
            _help.Text = SelectedWebsite.RequiresManualCaptcha
                ? "扩展填写账号密码。请在网页手输验证码。"
                : SelectedWebsite == Website.Mail
                    ? "邮箱支持用户名或完整的 @rccpa.com.cn 地址。自动填写需要配套扩展。"
                    : "在默认浏览器打开网站。自动填写需要配套扩展。";
            _status.Text = _notices.TryGetValue(SelectedWebsite.Key, out var notice) ? NoticeText(notice) :
                !_loaded ? "正在读取网站账号。" : settings.DefaultAccount is null ?
                "可先新增账号，也可直接打开网站手动登录。" : "已准备好默认账号，可打开网站。";
            RefreshActions();
        }
        finally { _refreshing = false; }
    }

    private void RefreshActions()
    {
        var profile = Selection;
        _edit.Enabled = _delete.Enabled = !_busy && profile is not null;
        _makeDefault.Enabled = !_busy && profile is not null && profile.Id != _settings.DefaultAccountId;
        _sites.Enabled = _launch.Enabled = _add.Enabled = !_busy;
        _autoLogin.Enabled = _loaded && !_busy;
    }

    private void Edit(AccountProfile? profile)
    {
        var site = SelectedWebsite;
        using var editor = new AccountEditForm(async (id, label, user, password) =>
        {
            _settings = await _worker.SendAsync(new WebsiteRequest("save", site.Key, id, label, user, password))
                ?? throw new IOException("网站账号未保存。");
            _loaded = true;
        }, profile, site.Vault.Read);
        if (editor.ShowDialog(FindForm()) == DialogResult.OK && !IsDisposed) RefreshAccounts(profile?.Id);
    }

    private async Task DeleteAsync()
    {
        if (Selection is not { } profile ||
            MessageBox.Show(this, $"从「{SelectedWebsite.Name}」删除「{profile.Label}」及其保存的密码？", "删除账号",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        await RequestAsync("delete", profile.Id);
    }

    private async Task<bool> RequestAsync(string kind, Guid id = default, bool enabled = false)
    {
        if (_busy || IsDisposed) return false;
        var selected = Selection?.Id;
        _busy = true;
        RefreshActions();
        string? error = null;
        try
        {
            if (await _worker.SendAsync(new WebsiteRequest(kind, SelectedWebsite.Key, id, Enabled: enabled)) is { } settings)
            {
                _settings = settings;
                _loaded = true;
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception or ArgumentException)
        { error = e.Message; return false; }
        finally
        {
            _busy = false;
            if (!IsDisposed)
            {
                RefreshAccounts(selected);
                if (error is not null) _status.Text = error;
            }
        }
    }
}
