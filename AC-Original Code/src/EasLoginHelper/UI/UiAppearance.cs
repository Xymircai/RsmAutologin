// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace EasLoginHelper;

internal sealed record UiPalette(string Key, string Name, Color Accent, Color Background, Color Line, Color Selection)
{
    internal static readonly UiPalette Default = new("sand", "暖砂棕", Color.FromArgb(141, 80, 43),
        Color.FromArgb(251, 247, 240), Color.FromArgb(230, 218, 199), Color.FromArgb(245, 228, 204));
    internal static readonly UiPalette[] Choices = [
        new("blue", "经典蓝", Color.FromArgb(28, 99, 202), Color.FromArgb(244, 248, 255),
            Color.FromArgb(213, 225, 242), Color.FromArgb(219, 234, 255)),
        new("jade", "青竹绿", Color.FromArgb(20, 106, 85), Color.FromArgb(243, 249, 245),
            Color.FromArgb(205, 224, 214), Color.FromArgb(215, 238, 224)),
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
        grid.GridColor = Line;
        grid.DefaultCellStyle.ForeColor = grid.DefaultCellStyle.SelectionForeColor = UiTheme.Ink;
        grid.DefaultCellStyle.SelectionBackColor = Selection;
        grid.ColumnHeadersDefaultCellStyle.BackColor = grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Background;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = UiTheme.Muted;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Accent;
    }
}

internal sealed class ModuleTabButton : RoundedButton
{
    private readonly System.Windows.Forms.Timer _animation = new() { Interval = 15 };
    private long _started;
    private double _from, _progress;

    internal ModuleTabButton(string caption, Action select)
    {
        Text = caption;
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
        var neutral = down ? palette.Selection : hover ? palette.Background : Color.White;
        return (UiPalette.Blend(neutral, palette.Selection, _progress),
            UiPalette.Blend(palette.Line, palette.Accent, _progress), Primary ? palette.PressedAccent : UiTheme.Ink);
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
                row.CreateCells(this, account.Id == settings.DefaultAccountId ? "●" : "", account.Label, account.UserName);
                return row;
            }).ToArray();
        Rows.Clear();
        if (rows.Length > 0) Rows.AddRange(rows);
        if (rows.FirstOrDefault(row => ((AccountProfile)row.Tag!).Id == selected) is { } match)
            CurrentCell = match.Cells[0];
        _displayed = settings;
    }
}
