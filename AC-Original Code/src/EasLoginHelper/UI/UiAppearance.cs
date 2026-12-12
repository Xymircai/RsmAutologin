// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace EasLoginHelper;

internal sealed record UiPalette(string Key, string Name, Color Accent, Color Background, Color Line, Color Selection)
{
    internal static readonly UiPalette Default = new("sand", "暖砂棕", Color.FromArgb(155, 75, 39),
        Color.FromArgb(249, 247, 244), Color.FromArgb(222, 216, 208), Color.FromArgb(250, 231, 215));
    internal static readonly UiPalette[] Choices = [
        new("blue", "经典蓝", Color.FromArgb(37, 88, 182), Color.FromArgb(245, 248, 253),
            Color.FromArgb(210, 220, 235), Color.FromArgb(224, 236, 255)),
        new("jade", "青竹绿", Color.FromArgb(10, 105, 87), Color.FromArgb(244, 249, 247),
            Color.FromArgb(205, 222, 216), Color.FromArgb(217, 241, 232)),
        Default];

    internal Color HoverAccent => Blend(Accent, Color.Black, .08);
    internal Color PressedAccent => Blend(Accent, Color.Black, .18);
    internal static UiPalette FromKey(string? key) => Choices.FirstOrDefault(p => p.Key == key) ?? Default;
    internal static Color Blend(Color from, Color to, double progress) => Color.FromArgb(
        (int)Math.Round(from.R + (to.R - from.R) * progress), (int)Math.Round(from.G + (to.G - from.G) * progress),
        (int)Math.Round(from.B + (to.B - from.B) * progress));

    internal void ApplyGrid(DataGridView grid)
    {
        grid.EnableHeadersVisualStyles = false;
        grid.BackgroundColor = grid.DefaultCellStyle.BackColor = Color.White;
        grid.GridColor = Blend(Line, Color.White, .35);
        grid.DefaultCellStyle.ForeColor = grid.DefaultCellStyle.SelectionForeColor = UiTheme.Ink;
        grid.DefaultCellStyle.SelectionBackColor = Selection;
        grid.ColumnHeadersDefaultCellStyle.BackColor = grid.ColumnHeadersDefaultCellStyle.SelectionBackColor =
            Blend(Background, Line, .18);
        grid.ColumnHeadersDefaultCellStyle.ForeColor = UiTheme.Muted;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Accent;
    }
}

internal sealed class ModuleTabButton : RoundedButton
{
    private readonly System.Windows.Forms.Timer _animation = new() { Interval = 15 };
    private long _started;
    private double _from, _progress;

    internal ModuleTabButton(string caption, Symbol glyph, Action select)
    {
        Text = caption;
        Glyph = glyph;
        Padding = new Padding(14, 7, 14, 7);
        Margin = new Padding(0, 0, 6, 5);
        AccessibleRole = AccessibleRole.PageTab;
        Click += (_, _) => select();
        _animation.Tick += (_, _) =>
        {
            double t = Math.Min(1, Stopwatch.GetElapsedTime(_started).TotalMilliseconds / 130);
            _progress = _from + ((Primary ? 1 : 0) - _from) * (1 - Math.Pow(1 - t, 3));
            if (t >= 1) _animation.Stop();
            Invalidate();
        };
    }

    internal void SelectTab(bool selected, bool animate)
    {
        if (Primary == selected && animate) return;
        Primary = selected;
        _animation.Stop();
        if (animate && Visible && IsHandleCreated && !SystemInformation.HighContrast && System.Windows.SystemParameters.ClientAreaAnimation)
        {
            _from = _progress;
            _started = Stopwatch.GetTimestamp();
            _animation.Start();
        }
        else _progress = selected ? 1 : 0;
        Invalidate();
    }

    protected override (Color Fill, Color Line, Color Ink) Colors(bool hover, bool down)
    {
        var palette = UiTheme.Palette;
        var neutral = down || hover ? palette.Selection : palette.Background;
        var active = down ? palette.PressedAccent : hover ? palette.HoverAccent : palette.Accent;
        var fill = UiPalette.Blend(neutral, active, _progress);
        return (fill, fill, _progress >= .54 ? Color.White : hover ? palette.PressedAccent : UiTheme.Ink);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _animation.Dispose();
        base.Dispose(disposing);
    }
}

// A WinForms page consists of child HWNDs. Buffer the whole scrolling surface so the
// split panes, labels and grids reach the screen together when their bounds change.
internal sealed class ModuleViewport : Panel
{
    internal bool SuspendPainting()
    {
        if (!Visible || !IsHandleCreated) return false;
        SendMessageW(Handle, 0x000B /* WM_SETREDRAW */, 0, 0);
        return true;
    }

    internal void ResumePainting()
    {
        SendMessageW(Handle, 0x000B /* WM_SETREDRAW */, 1, 0);
        const uint invalidate = 0x1, erase = 0x4, frame = 0x400, allChildren = 0x80;
        RedrawWindow(Handle, 0, 0, invalidate | erase | frame | allChildren);
    }

    [DllImport("user32.dll")] private static extern nint SendMessageW(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool RedrawWindow(nint window, nint rect, nint region, uint flags);

    protected override CreateParams CreateParams
    {
        get
        {
            const int WsExComposited = 0x02000000;
            var parameters = base.CreateParams;
            parameters.ExStyle |= WsExComposited;
            return parameters;
        }
    }
}

internal sealed class BufferedAccountGrid : DataGridView
{
    private AccountSettings? _displayed;

    internal BufferedAccountGrid()
    {
        DoubleBuffered = true;
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;
        BorderStyle = BorderStyle.None;
        CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        GridDesign.Decorate(this, Symbol.User, "暂无账号，点击「新增账号」开始设置");
        CellPainting += (_, e) =>
        {
            if (e.ColumnIndex != 0 || e.RowIndex < 0 || e.Value is not "默认" || SystemInformation.HighContrast) return;
            e.Paint(e.ClipBounds, e.PaintParts & ~DataGridViewPaintParts.ContentForeground);
            var d = Math.Min(e.CellBounds.Height - 4, Font.Height * .82f);
            var x = e.CellBounds.X + (e.CellBounds.Width - d) / 2;
            var y = e.CellBounds.Y + (e.CellBounds.Height - d) / 2;
            var g = e.Graphics!;
            var mode = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(UiTheme.Blue);
            g.FillEllipse(brush, x, y, d, d);
            UiSymbols.Draw(g, Symbol.Check, new RectangleF(x + .13f * d, y + .13f * d, .74f * d, .74f * d), Color.White);
            g.SmoothingMode = mode;
            e.Handled = true;
        };
    }

    // Both stores replace the metadata snapshot after edits. Returning to an unchanged
    // account list can keep its rows, selection and scroll position.
    internal void DisplayAccounts(AccountSettings settings, Guid? selected)
    {
        if (ReferenceEquals(settings, _displayed)) return;
        var rows = settings.Accounts.OrderByDescending(a => a.Id == settings.DefaultAccountId).ThenBy(a => a.Label)
            .Select(account =>
            {
                var row = new DataGridViewRow { Tag = account };
                row.CreateCells(this, account.Id == settings.DefaultAccountId ? "默认" : "", account.Label, account.UserName);
                return row;
            }).ToArray();
        Rows.Clear();
        if (rows.Length > 0) Rows.AddRange(rows);
        if (rows.FirstOrDefault(row => ((AccountProfile)row.Tag!).Id == selected) is { } match)
            CurrentCell = match.Cells[0];
        _displayed = settings;
    }
}

internal static class GridDesign
{
    internal static void Decorate(DataGridView grid, Symbol symbol, string empty)
    {
        grid.AccessibleDescription = empty;
        grid.Paint += (_, e) =>
        {
            if (grid.RowCount > 0) return;
            var area = grid.ClientRectangle;
            area.Y += grid.ColumnHeadersHeight;
            area.Height -= grid.ColumnHeadersHeight;
            if (area.Height < grid.Font.Height) return;
            var icon = grid.Font.Height * 1.35f;
            if (area.Height > icon + grid.Font.Height + 32)
            {
                var top = area.Y + (area.Height - grid.Font.Height - icon - 12) / 2;
                UiSymbols.Draw(e.Graphics, symbol, new RectangleF((area.Width - icon) / 2, top, icon, icon), UiTheme.Blue);
                area.Offset(0, (int)(icon + 12) / 2);
            }
            TextRenderer.DrawText(e.Graphics, empty, grid.Font, area, UiTheme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        };
        grid.RowPostPaint += (_, e) =>
        {
            if ((e.State & DataGridViewElementStates.Selected) == 0) return;
            using var brush = new SolidBrush(UiTheme.Blue);
            e.Graphics.FillRectangle(brush, e.RowBounds.Left, e.RowBounds.Top, Math.Max(3, grid.DeviceDpi / 32), e.RowBounds.Height - 1);
        };
        grid.SizeChanged += (_, _) => { if (grid.RowCount == 0) grid.Invalidate(); };
    }
}
