// SPDX-License-Identifier: MPL-2.0
// EASLOGIN-TUTORIAL-GENERATED v1
namespace EasLoginHelper;

/// <summary>「网站登录教程」可配置步骤的图文说明，图片全部内置在单 EXE 中。</summary>
internal sealed class WebsiteTutorialForm : Form
{
    private static readonly TutorialStep[] Steps = TutorialContent.Steps;

    private readonly RoundedButton[] _tabs = new RoundedButton[Steps.Length];
    private readonly WrappingLabel _description = UiTheme.WrapText("", 10.5f);
    private readonly Label _counter = UiTheme.Text("", 9.5f);
    private readonly PictureBox _picture = new() { SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly RoundedButton _previous, _next;
    private int _index;

    internal WebsiteTutorialForm()
    {
        Text = TutorialContent.WindowTitle;
        UiTheme.ConfigureWindow(this, new Size(1000, 720), new Size(720, 540), dialog: true);

        var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(20, 16, 20, 16) };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var title = UiTheme.WrapText(TutorialContent.MainTitle, 16, true);
        title.ForeColor = UiTheme.Ink;
        page.Controls.Add(title, 0, 0);

        var tabs = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(0, 12, 0, 8) };
        for (var i = 0; i < Steps.Length; i++)
        {
            var step = i;
            _tabs[i] = UiTheme.Button(Steps[i].Title, () => ShowStep(step));
            tabs.Controls.Add(_tabs[i]);
        }
        page.Controls.Add(tabs, 0, 1);

        _description.Margin = new Padding(0, 0, 0, 10);
        page.Controls.Add(_description, 0, 2);

        var card = new RoundedPanel { Dock = DockStyle.Fill, Padding = new Padding(10), Margin = new Padding(0, 0, 0, 12) };
        card.Controls.Add(_picture);
        page.Controls.Add(card, 0, 3);

        _previous = UiTheme.Button(TutorialContent.PreviousText, () => ShowStep(_index - 1));
        _next = UiTheme.Button(TutorialContent.NextText, () => ShowStep(_index + 1), true);
        var close = UiTheme.Button(TutorialContent.CloseText, Close);
        _counter.ForeColor = UiTheme.Muted;
        _counter.Anchor = AnchorStyles.Left;
        _counter.Margin = new Padding(8, 0, 16, 8);
        var footer = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        footer.Controls.AddRange([_previous, _next, _counter, close]);
        page.Controls.Add(footer, 0, 4);

        Controls.Add(page);
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Left) { ShowStep(_index - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { ShowStep(_index + 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape) Close();
        };
        ShowStep(0);
    }

    private void ShowStep(int index)
    {
        if (index < 0 || index >= Steps.Length) return;
        _index = index;
        var step = Steps[index];
        _description.Text = step.Text;
        _counter.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                      TutorialContent.CounterFormat, index + 1, Steps.Length);
        for (var i = 0; i < _tabs.Length; i++) _tabs[i].Primary = i == index;
        _previous.Enabled = index > 0;
        _next.Enabled = index < Steps.Length - 1;

        var previous = _picture.Image;
        _picture.Image = null;
        if (_picture.SizeMode != step.SizeMode) _picture.SizeMode = step.SizeMode;

        if (step.Resource is null)
        {
            // 无图步骤：保留空白卡片，不追加提示，布局不变
        }
        else
        {
            try { _picture.Image = EmbeddedAssets.LoadImage(step.Resource); }
            catch (Exception e) when (e is FileNotFoundException or IOException or ArgumentException or OutOfMemoryException)
            {
                _picture.Image = null;
                _description.Text = step.Text + "\n" + TutorialContent.ImageMissingText + "（" + e.Message + "）";
            }
        }
        previous?.Dispose();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _picture.Image?.Dispose();
        _picture.Image = null;
        base.OnFormClosed(e);
    }
}
