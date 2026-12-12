// SPDX-License-Identifier: MPL-2.0
namespace EasLoginHelper;

internal static class GridSelfTest
{
    internal static bool HeadersFit(DataGridView grid) => grid.Columns.Cast<DataGridViewColumn>().All(c =>
        c.HeaderCell.InheritedStyle.WrapMode == DataGridViewTriState.False &&
        c.MinimumWidth >= c.GetPreferredWidth(DataGridViewAutoSizeColumnMode.ColumnHeader, false) &&
        c.Width >= c.MinimumWidth && c.HeaderCell.ContextMenuStrip?.Items.Count == 2);
}
