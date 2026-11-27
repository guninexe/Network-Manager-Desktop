using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

// A centred vector glyph avoids Unicode font baseline drift at 125–200% DPI.
internal sealed class SearchIconButton : Button
{
    public Color GlyphColor { get; set; } = Color.White;
    public SearchIconButton()
    {
        Text="";FlatStyle=FlatStyle.Flat;UseVisualStyleBackColor=false;
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint,true);
        AccessibleName="Пошук профілів";
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        float s=Math.Min(Width,Height)*0.30f;
        float x=Width/2f-s*0.66f,y=Height/2f-s*0.72f;
        using var pen=new Pen(GlyphColor,Math.Max(1.7f,DeviceDpi/96f*1.75f))
        {StartCap=LineCap.Round,EndCap=LineCap.Round};
        e.Graphics.DrawEllipse(pen,x,y,s,s);
        e.Graphics.DrawLine(pen,x+s*.82f,y+s*.82f,x+s*1.47f,y+s*1.47f);
    }
}
