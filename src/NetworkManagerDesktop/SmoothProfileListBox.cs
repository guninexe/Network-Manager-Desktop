using System.Drawing;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

// Owner-drawn profile list painted through a back buffer. The native ListBox erases its
// background on every invalidate, which made the list flash on timers, menus and drag markers.
internal sealed class SmoothProfileListBox : ListBox
{
    private const int WM_ERASEBKGND = 0x0014;
    public SmoothProfileListBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_ERASEBKGND) { m.Result = (System.IntPtr)1; return; }
        base.WndProc(ref m);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        using (var back = new SolidBrush(BackColor)) e.Graphics.FillRectangle(back, ClientRectangle);
        for (int i = TopIndex; i < Items.Count; i++)
        {
            var bounds = GetItemRectangle(i);
            if (bounds.Top > Height) break;
            if (bounds.Bottom < 0 || !bounds.IntersectsWith(e.ClipRectangle)) continue;
            var state = SelectedIndices.Contains(i) ? DrawItemState.Selected : DrawItemState.None;
            OnDrawItem(new DrawItemEventArgs(e.Graphics, Font, bounds, i, state, ForeColor, BackColor));
        }
    }
}
