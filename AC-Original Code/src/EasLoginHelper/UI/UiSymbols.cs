// SPDX-License-Identifier: MPL-2.0
using System.Drawing.Drawing2D;

namespace EasLoginHelper;

internal enum Symbol
{
    None, Screen, Layers, Web, Folder, Add, Edit, Delete, Star, Launch, Book, Refresh,
    Stop, Check, Palette, Help, Info, User, Shield
}

// All strokes share a 24-unit grid. Keep the captions as native control text for keyboard and screen reader users.
internal static class UiSymbols
{
    internal static void Draw(Graphics g, Symbol symbol, RectangleF bounds, Color color)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(bounds.X, bounds.Y);
        g.ScaleTransform(bounds.Width / 24, bounds.Height / 24);
        using var pen = new Pen(color, 1.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        void Line(params PointF[] points) => g.DrawLines(pen, points);
        void Box(float x, float y, float w, float h, float r)
        {
            using var shape = UiTheme.Round(new RectangleF(x, y, w, h), r);
            g.DrawPath(pen, shape);
        }
        switch (symbol)
        {
            case Symbol.Screen:
                Box(2, 3.5f, 20, 13, 2);
                Line(new(12, 17), new(12, 20)); Line(new(7, 20.5f), new(17, 20.5f)); break;
            case Symbol.Layers:
                Line(new(2, 7), new(12, 2), new(22, 7), new(12, 12), new(2, 7));
                Line(new(2, 12), new(12, 17), new(22, 12)); Line(new(2, 17), new(12, 22), new(22, 17)); break;
            case Symbol.Web:
                g.DrawEllipse(pen, 2, 2, 20, 20); g.DrawEllipse(pen, 8, 2, 8, 20);
                Line(new(2, 12), new(22, 12)); break;
            case Symbol.Folder:
                Line(new(2, 9), new(2, 4), new(9, 4), new(12, 7), new(22, 7), new(22, 9));
                Box(2, 9, 20, 11, 1.8f); break;
            case Symbol.Add:
                Line(new(4, 12), new(20, 12)); Line(new(12, 4), new(12, 20)); break;
            case Symbol.Edit:
                Line(new(3, 21), new(4, 16), new(17, 3), new(21, 7), new(8, 20), new(3, 21));
                Line(new(14, 6), new(18, 10)); break;
            case Symbol.Delete:
                Line(new(3, 6), new(21, 6)); Line(new(9, 5), new(9, 3), new(15, 3), new(15, 5));
                Line(new(5, 6), new(6, 21), new(18, 21), new(19, 6));
                Line(new(10, 10), new(10, 17)); Line(new(14, 10), new(14, 17)); break;
            case Symbol.Star:
                Line(new(12, 2), new(15, 8.5f), new(22, 9.5f), new(17, 14), new(18, 21),
                    new(12, 18), new(6, 21), new(7, 14), new(2, 9.5f), new(9, 8.5f), new(12, 2)); break;
            case Symbol.Launch:
                Line(new(5, 19), new(19, 5)); Line(new(6, 5), new(19, 5), new(19, 18)); break;
            case Symbol.Book:
                Box(5, 3, 15, 18, 2); Line(new(5, 16), new(20, 16)); Line(new(9, 8), new(16, 8)); break;
            case Symbol.Refresh:
                g.DrawArc(pen, 3, 3, 18, 18, 5, 310); Line(new(20, 2), new(20, 7), new(15, 7)); break;
            case Symbol.Stop: Box(4, 4, 16, 16, 2); break;
            case Symbol.Check: Line(new(4, 12), new(10, 18), new(20, 6)); break;
            case Symbol.Palette:
                g.DrawArc(pen, 2, 2, 20, 20, 90, 270);
                g.DrawBezier(pen, 22, 12, 22, 17, 11, 11, 14, 18);
                g.DrawBezier(pen, 14, 18, 16, 21, 14, 22, 12, 22);
                g.DrawEllipse(pen, 6, 11, 1, 1); g.DrawEllipse(pen, 10, 6, 1, 1); g.DrawEllipse(pen, 15, 7, 1, 1); break;
            case Symbol.Help:
                g.DrawEllipse(pen, 2, 2, 20, 20); g.DrawArc(pen, 9, 6, 6, 6, 180, 270);
                Line(new(12, 12), new(12, 13.5f)); Line(new(12, 17), new(12, 17.3f)); break;
            case Symbol.Info:
                g.DrawEllipse(pen, 2, 2, 20, 20);
                Line(new(12, 11), new(12, 17)); Line(new(12, 7), new(12, 7.3f)); break;
            case Symbol.User:
                g.DrawEllipse(pen, 8, 3, 8, 8); g.DrawArc(pen, 4, 14, 16, 13, 180, 180); break;
            case Symbol.Shield:
                Line(new(12, 2), new(21, 5), new(21, 10));
                g.DrawBezier(pen, 21, 10, 21, 16, 17, 20, 12, 22);
                g.DrawBezier(pen, 12, 22, 7, 20, 3, 16, 3, 10);
                Line(new(3, 10), new(3, 5), new(12, 2));
                Line(new(8, 11), new(11, 14), new(16, 9)); break;
        }
        g.Restore(state);
    }
}

internal sealed class AppMark : Control
{
    internal AppMark()
    {
        Size = new Size(40, 40);
        Margin = new Padding(0, 0, 10, 0);
        Anchor = AnchorStyles.Left;
        DoubleBuffered = true;
        TabStop = false;
        AccessibleRole = AccessibleRole.Graphic;
        AccessibleName = "登录助手";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var s = Math.Min(Width, Height);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var box = UiTheme.Round(new RectangleF(0, 0, s - 1, s - 1), s * .29f);
        using var fill = new LinearGradientBrush(ClientRectangle, UiTheme.Blue, UiTheme.Palette.PressedAccent, 55);
        e.Graphics.FillPath(fill, box);
        UiSymbols.Draw(e.Graphics, Symbol.Shield, new RectangleF(s * .16f, s * .16f, s * .66f, s * .66f), Color.White);
    }
}
