using System.Drawing;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

internal static class StyledGrid
{
    public static void Apply(DataGridView grid,Theme theme)
    {
        NativeTheme.Apply(grid,theme.Dark);
        grid.BackgroundColor=theme.Card;
        grid.BorderStyle=BorderStyle.None;
        grid.GridColor=theme.Border;
        grid.EnableHeadersVisualStyles=false;
        grid.RowHeadersVisible=false;
        grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;
        grid.ColumnHeadersHeight=36;
        grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.RowTemplate.Height=31;
        grid.ColumnHeadersDefaultCellStyle.BackColor=theme.Input;
        grid.ColumnHeadersDefaultCellStyle.ForeColor=theme.Muted;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=theme.Input;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor=theme.Muted;
        grid.ColumnHeadersDefaultCellStyle.Font=new Font("Segoe UI",9.5f,FontStyle.Bold);
        grid.DefaultCellStyle.BackColor=theme.Card;
        grid.DefaultCellStyle.ForeColor=theme.Foreground;
        grid.DefaultCellStyle.SelectionBackColor=theme.Selected;
        grid.DefaultCellStyle.SelectionForeColor=theme.Foreground;
        grid.AlternatingRowsDefaultCellStyle.BackColor=theme.Subtle;
        grid.AlternatingRowsDefaultCellStyle.ForeColor=theme.Foreground;
        grid.AlternatingRowsDefaultCellStyle.SelectionBackColor=theme.Selected;
        grid.AlternatingRowsDefaultCellStyle.SelectionForeColor=theme.Foreground;
    }
}
