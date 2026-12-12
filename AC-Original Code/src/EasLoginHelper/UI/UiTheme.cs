// SPDX-License-Identifier: MPL-2.0
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace EasLoginHelper;

public static class UiTheme
{
    internal static UiPalette Palette { get; set; } = UiPalette.Default;
    // The tutorial generator also uses Blue for its accent.
    public static Color Blue => Palette.Accent;
    public static Color Background => Palette.Background;
    public static readonly Color Ink = Color.FromArgb(37, 42, 50);
    public static readonly Color Muted = Color.FromArgb(91, 99, 110);
    public static Color Line => Palette.Line;
    public static readonly Color SoftGreen = Color.FromArgb(224, 246, 232);
    public static readonly Color SoftGreenHover = Color.FromArgb(205, 239, 219);
    public static readonly Color SoftGreenDown = Color.FromArgb(183, 228, 201);
    public static readonly Color SoftGreenLine = Color.FromArgb(126, 201, 158);
    public static readonly Color SoftGreenInk = Color.FromArgb(21, 104, 62);
    public static string Signature => "EAS Autologin Version: " + Branding.FileVersion + ", Xymircai Initial Development";
    public static WrappingLabel WrapText(string text, float size = 10, bool bold = false) => new()
    { Text = text, ForeColor = Ink, Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular) };
    internal static WrappingLabel Status(string text)
    {
        var status = WrapText(text, 9.5f);
        status.AccessibleRole = AccessibleRole.StatusBar;
        status.Margin = new Padding(0, 6, 0, 0);
        status.Padding = new Padding(32, 7, 10, 7);
        status.UseMnemonic = false;
        status.Paint += (_, e) =>
        {
            var size = Math.Min(status.Padding.Left - 12, status.Font.Height * .86f);
            UiSymbols.Draw(e.Graphics, Symbol.Info, new RectangleF((status.Padding.Left - size) / 2,
                (status.Height - size) / 2, size, size), status.ForeColor);
        };
        return status;
    }
    internal static void StyleStatus(Label status)
    {
        status.ForeColor = Palette.PressedAccent;
        status.BackColor = UiPalette.Blend(Palette.Background, Palette.Selection, .58);
    }
    // Reserve enough height for the grid even when action rows wrap on compact displays.
    internal static int GridPageHeight(TableLayoutPanel page, DataGridView grid, int gridRow)
    {
        var rows = page.GetRowHeights();
        return rows.Sum() - rows[gridRow] + page.Padding.Vertical + (int)Math.Ceiling(104 * grid.DeviceDpi / 96d);
    }
    internal static RoundedButton ActionButton(string text, Action click, Symbol symbol = Symbol.None, bool primary = false)
    {
        var button = Button(text, click, primary);
        button.Glyph = symbol;
        button.Padding = new Padding(11, 6, 11, 6);
        button.Margin = new Padding(0, 0, 8, 7);
        return button;
    }
    public static TableLayoutPanel DialogPage(Form form)
    {
        var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        var page = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(24) };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); viewport.Controls.Add(page); form.Controls.Add(viewport); return page;
    }
    public static FlowLayoutPanel DialogActions(params Control[] buttons)
    {
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(0, 12, 0, 0) };
        actions.Controls.AddRange(buttons); return actions;
    }
    internal static RoundedPanel AccountField(AccountTextBox textBox)
    {
        var field = new RoundedPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(12, 10, 12, 10), Margin = new Padding(0, 0, 0, 12) };
        textBox.GotFocus += (_, _) => field.Invalidate();
        textBox.LostFocus += (_, _) => field.Invalidate();
        field.Click += (_, _) => textBox.Focus();
        field.Cursor = Cursors.IBeam;
        field.Controls.Add(textBox); return field;
    }
    public static void ConfigureWindow(Form form, Size preferred, Size minimum, bool dialog = false)
    {
        form.AutoScaleDimensions = new SizeF(96, 96); form.AutoScaleMode = AutoScaleMode.Dpi;
        form.Font = new Font("Microsoft YaHei UI", 10); form.ForeColor = Ink; form.BackColor = Background;
        form.FormBorderStyle = FormBorderStyle.Sizable; form.MaximizeBox = true; form.MinimizeBox = !dialog;
        form.SizeGripStyle = SizeGripStyle.Show; form.ClientSize = preferred; form.MinimumSize = minimum;
        form.Icon = Branding.WindowIcon(form.DeviceDpi);
        form.StartPosition = dialog ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
        void Fit()
        {
            form.Icon = Branding.WindowIcon(form.DeviceDpi);
            var work = Screen.FromControl(form).WorkingArea; var scale = form.DeviceDpi / 96d;
            form.MinimumSize = new Size(Math.Max(150, Math.Min((int)(minimum.Width * scale), work.Width - 24)),
                Math.Max(120, Math.Min((int)(minimum.Height * scale), work.Height - 24)));
            FitWorkingArea(form);
        }
        form.Shown += (_, _) => Fit();
        form.DpiChanged += (_, _) => { if (!form.IsDisposed) form.BeginInvoke(Fit); };
    }
    internal static GraphicsPath Round(RectangleF rectangle, float radius)
    {
        var path = new GraphicsPath(); var diameter = Math.Min(radius * 2, Math.Min(rectangle.Width, rectangle.Height));
        if (diameter < 1) { path.AddRectangle(rectangle); return path; }
        path.AddArc(rectangle.X, rectangle.Y, diameter, diameter, 180, 90);
        path.AddArc(rectangle.Right - diameter, rectangle.Y, diameter, diameter, 270, 90);
        path.AddArc(rectangle.Right - diameter, rectangle.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rectangle.X, rectangle.Bottom - diameter, diameter, diameter, 90, 90); path.CloseFigure(); return path;
    }
    public static RoundedButton Button(string text, Action click, bool primary = false)
    {
        var button = new RoundedButton { Text = text, Primary = primary };
        button.Click += (_, _) => click(); return button;
    }
    public static Label Text(string value, float size = 10, bool bold = false) => new()
    {
        Text = value, AutoSize = true, ForeColor = Ink, Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
        Margin = new Padding(0, 0, 0, 6)
    };
    public static void FitWorkingArea(Form form, Rectangle? workArea = null)
    {
        var preference = 2;
        _ = DwmSetWindowAttribute(form.Handle, 33, ref preference, sizeof(int));
        var working = workArea ?? Screen.FromControl(form).WorkingArea;
        form.MinimumSize = new Size(Math.Min(form.MinimumSize.Width, working.Width - 32), Math.Min(form.MinimumSize.Height, working.Height - 32));
        form.Size = new Size(Math.Min(form.Width, working.Width - 32), Math.Min(form.Height, working.Height - 32));
        if (!working.Contains(form.Bounds)) form.Location = new System.Drawing.Point(working.Left + (working.Width - form.Width) / 2, working.Top + (working.Height - form.Height) / 2);
    }
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}

internal sealed class OptionCheckBox : CheckBox
{
    internal OptionCheckBox(string caption)
    {
        Text = caption;
        AutoSize = true;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        ResizeRedraw = true;
        UseMnemonic = false;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var native = base.GetPreferredSize(proposedSize);
        return new Size(native.Width + Font.Height / 2, Math.Max(native.Height, Font.Height + 6));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        // CheckBox is opaque. WinForms can reuse a buffer without first painting the background.
        e.Graphics.Clear(Parent?.BackColor ?? BackColor);
        if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
        var size = (int)Math.Round(Font.Height * .79);
        var top = (Height - size) / 2;
        var hover = ClientRectangle.Contains(PointToClient(MousePosition));
        var color = !Enabled ? UiTheme.Muted : hover ? UiTheme.Palette.HoverAccent : UiTheme.Blue;
        var box = new Rectangle(1, top, size, size);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = UiTheme.Round(box, size / 4f);
        using var fill = new SolidBrush(Checked ? color : Color.White);
        using var pen = new Pen(Checked || hover ? color : UiTheme.Muted);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(pen, path);
        if (Checked) UiSymbols.Draw(e.Graphics, Symbol.Check, box, Color.White);
        var left = size + Font.Height / 3;
        var text = new Rectangle(left, 0, Width - left, Height);
        TextRenderer.DrawText(e.Graphics, Text, Font, text, Enabled ? ForeColor : UiTheme.Muted,
            TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, text);
    }
}

internal sealed class AccountTextBox : TextBox
{
    public AccountTextBox()
    {
        AutoSize = false; Multiline = false; BorderStyle = BorderStyle.None;
        Dock = DockStyle.Top; Margin = Padding.Empty; BackColor = Color.White;
        FitTextHeight();
    }
    // Borderless TextBox.AutoSize uses the legacy font height, which can clip descenders.
    // Give the native edit itself extra space; padding on its parent cannot enlarge its client area.
    private int RequiredHeight => Math.Max(PreferredHeight,
        TextRenderer.MeasureText("Agypqj_国", Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Height)
        + (int)Math.Ceiling(6 * DeviceDpi / 96d);
    private void FitTextHeight()
    {
        var height = RequiredHeight;
        if (Height == height) return;
        Height = height; Parent?.PerformLayout();
    }
    public override Size GetPreferredSize(Size proposedSize) => new(base.GetPreferredSize(proposedSize).Width, RequiredHeight);
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); FitTextHeight(); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); FitTextHeight(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); FitTextHeight(); }
}

public sealed class RoundedPanel : Panel
{
    [System.ComponentModel.DefaultValue(10)] public int Radius { get; set; } = 10;
    [System.ComponentModel.DefaultValue(typeof(Color), "White")] public Color FillColor { get; set; } = Color.White;
    public RoundedPanel() { DoubleBuffered = true; ResizeRedraw = true; Padding = new Padding(14); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); if (Width < 2 || Height < 2) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = UiTheme.Round(new RectangleF(.5f, .5f, Width - 1, Height - 1), Radius * DeviceDpi / 96f);
        var focused = ContainsFocus && Controls.Count == 1 && Controls[0] is AccountTextBox;
        using var fill = new SolidBrush(FillColor);
        using var line = new Pen(focused ? UiTheme.Blue : UiTheme.Line, focused ? 2 : 1);
        e.Graphics.FillPath(fill, shape); e.Graphics.DrawPath(line, shape);
    }
}

public class RoundedButton : Button
{
    [System.ComponentModel.DefaultValue(Symbol.None)] internal Symbol Glyph { get; set; }
    [System.ComponentModel.DefaultValue(false)] internal bool Destructive { get; set; }
    private int IconSpace => Glyph == Symbol.None ? 0 : (int)Math.Ceiling(Font.Height * 1.08);
    public override Size GetPreferredSize(Size proposedSize)
    {
        var size = base.GetPreferredSize(proposedSize);
        return new Size(size.Width + IconSpace, Math.Max(size.Height, (int)Math.Ceiling(32 * DeviceDpi / 96d)));
    }
    private bool _hover, _down, _primary, _softGreen;
    [System.ComponentModel.DefaultValue(false)] public bool Primary { get => _primary; set { if (_primary != value) { _primary = value; Invalidate(); } } }
    [System.ComponentModel.DefaultValue(false)] public bool SoftGreen { get => _softGreen; set { _softGreen = value; Invalidate(); } }
    public RoundedButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseVisualStyleBackColor = false; Cursor = Cursors.Hand;
        ForeColor = UiTheme.Ink; BackColor = Color.White; AccessibleRole = AccessibleRole.PushButton;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16, 7, 16, 7); Margin = new Padding(0, 0, 10, 8);
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? UiTheme.Background); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (Width < 2 || Height < 2) return;
        using var path = UiTheme.Round(new RectangleF(.5f, .5f, Width - 1, Height - 1), 6 * DeviceDpi / 96f);
        var (fill, line, ink) = Colors(_hover, _down);
        if (SystemInformation.HighContrast)
        {
            fill = Primary && Enabled ? SystemColors.Highlight : SystemColors.Control;
            ink = !Enabled ? SystemColors.GrayText : Primary ? SystemColors.HighlightText : SystemColors.ControlText;
            line = ink;
        }
        using var brush = new SolidBrush(fill); using var border = new Pen(line);
        e.Graphics.FillPath(brush, path); e.Graphics.DrawPath(border, path);
        var caption = Rectangle.Inflate(ClientRectangle, -4, -2);
        const TextFormatFlags format = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        if (Glyph != Symbol.None)
        {
            var size = Font.Height * .81f;
            var width = TextRenderer.MeasureText(e.Graphics, Text, Font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width;
            var left = Math.Max(4, (Width - width - IconSpace) / 2);
            UiSymbols.Draw(e.Graphics, Glyph, new RectangleF(left, (Height - size) / 2, size, size), ink);
            caption.X += IconSpace;
            caption.Width -= IconSpace;
        }
        TextRenderer.DrawText(e.Graphics, Text, Font, caption, ink, format);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -5, -5),
            ink, fill);
    }

    protected virtual (Color Fill, Color Line, Color Ink) Colors(bool hover, bool down)
    {
        var palette = UiTheme.Palette;
        if (!Enabled) return (UiPalette.Blend(palette.Background, Color.White, .45), palette.Line, Color.FromArgb(136, 141, 148));
        if (Destructive && (hover || down))
            return (down ? Color.MistyRose : Color.Snow, Color.FromArgb(222, 157, 149), Color.FromArgb(162, 45, 32));
        if (Primary)
        {
            var fill = down ? palette.PressedAccent : hover ? palette.HoverAccent : palette.Accent;
            return (fill, fill, Color.White);
        }
        if (SoftGreen) return (down ? UiTheme.SoftGreenDown : hover ? UiTheme.SoftGreenHover : UiTheme.SoftGreen,
            UiTheme.SoftGreenLine, UiTheme.SoftGreenInk);
        return (down ? palette.Selection : hover ? palette.Background : Color.White,
            hover ? palette.Accent : palette.Line, hover ? palette.Accent : UiTheme.Ink);
    }
}
