// SPDX-License-Identifier: MPL-2.0
namespace EasLoginHelper;

internal static class GridColumnSizing
{
    // Install after the columns, header font and padding have been set.
    internal static void Attach(DataGridView grid, Action? onFit = null)
    {
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        var columns = grid.Columns.Cast<DataGridViewColumn>().ToArray();
        var minimums = columns.Select(c => c.MinimumWidth).ToArray();

        void MeasureHeaders(object? sender, EventArgs args)
        {
            if (!grid.IsHandleCreated || grid.Disposing) return;
            foreach (var column in columns)
            {
                // Let WinForms include the current font, padding and any sorting glyph.
                var width = column.GetPreferredWidth(DataGridViewAutoSizeColumnMode.ColumnHeader, false);
                column.MinimumWidth = Math.Max(minimums[column.Index], width + grid.LogicalToDeviceUnits(4));
            }
        }
        grid.HandleCreated += MeasureHeaders;
        grid.FontChanged += MeasureHeaders;
        grid.DpiChangedAfterParent += MeasureHeaders;
        MeasureHeaders(null, EventArgs.Empty);

        void Fit(DataGridViewColumn? target)
        {
            var widths = columns.Select(c => target is null || c == target
                ? Math.Clamp(c.GetPreferredWidth(DataGridViewAutoSizeColumnMode.AllCells, false), c.MinimumWidth, 65536)
                : c.Width).ToArray();
            var spare = AvailableWidth(grid) - widths.Sum();
            // Keep the other columns unchanged where possible. Give spare space to a text column.
            for (var i = columns.Length - 1; i >= 0 && spare != 0; i--)
            {
                if (columns[i] == target || (target is null && spare < 0)) continue;
                var change = Math.Max(spare, columns[i].MinimumWidth - widths[i]);
                widths[i] += change;
                spare -= change;
            }

            if (spare < 0)
            {
                // The requested contents cannot fit. Keep the measured widths and allow horizontal scrolling.
                grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
                foreach (var column in columns) column.Width = widths[column.Index];
            }
            else Fill(widths);
            onFit?.Invoke();
        }

        void Fill(int[] widths)
        {
            var total = widths.Sum();
            foreach (var column in columns) column.FillWeight = 1000f * widths[column.Index] / total;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        }

        grid.SizeChanged += (_, _) =>
        {
            if (grid.AutoSizeColumnsMode != DataGridViewAutoSizeColumnsMode.None) return;
            var widths = columns.Select(c => c.Width).ToArray();
            if (widths.Sum() <= AvailableWidth(grid)) Fill(widths);
        };
        grid.ColumnDividerDoubleClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || e.ColumnIndex < 0) return;
            e.Handled = true;
            Fit(grid.Columns[e.ColumnIndex]);
        };
        foreach (var column in columns)
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("自动调整此列宽度", null, (_, _) => Fit(column));
            menu.Items.Add("自动调整所有列宽度", null, (_, _) => Fit(null));
            column.HeaderCell.ContextMenuStrip = menu;
            column.HeaderCell.ToolTipText = "双击右侧分隔线调整列宽，右键可调整所有列";
            grid.Disposed += (_, _) => menu.Dispose();
        }
        grid.CellPainting += (_, e) =>
        {
            if (e.RowIndex != -1 || e.ColumnIndex < 0 || e.ColumnIndex == grid.ColumnCount - 1) return;
            e.Paint(e.ClipBounds, e.PaintParts);
            var r = e.CellBounds;
            using var line = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : UiTheme.Line);
            e.Graphics!.DrawLine(line, r.Right - 1, r.Top + r.Height / 4, r.Right - 1, r.Bottom - r.Height / 4);
            e.Handled = true;
        };
    }

    private static int AvailableWidth(DataGridView grid) => grid.ClientSize.Width -
        grid.Controls.OfType<VScrollBar>().Where(b => b.Visible).Sum(b => b.Width);
}
