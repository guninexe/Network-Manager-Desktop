using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

internal sealed class Theme
{
    public bool Dark { get; }
    public Color Background { get; }
    public Color Card { get; }
    public Color Input { get; }
    public Color Foreground { get; }
    public Color Muted { get; }
    public Color Accent { get; }
    public Color Border { get; }
    public Color Selected { get; }
    public Color Green { get; }
    public Color Red { get; }
    public Color Amber { get; }

    public Color OnAccent { get; }
    public Color Subtle { get; }

    // Two hand-tuned palettes: "Graphite" (dark, teal signal accent) and "Paper" (light, deep teal).
    // The accentHex argument is kept only for source compatibility; custom accents were removed.
    public Theme(bool dark, string accentHex = "")
    {
        Dark = dark;
        Background = dark ? Color.FromArgb(11, 15, 20)    : Color.FromArgb(243, 245, 248);
        Card       = dark ? Color.FromArgb(18, 25, 33)    : Color.White;
        Input      = dark ? Color.FromArgb(25, 35, 46)    : Color.FromArgb(238, 241, 245);
        Foreground = dark ? Color.FromArgb(230, 237, 243) : Color.FromArgb(20, 32, 43);
        Muted      = dark ? Color.FromArgb(138, 155, 173) : Color.FromArgb(91, 107, 123);
        Border     = dark ? Color.FromArgb(38, 51, 65)    : Color.FromArgb(213, 220, 229);
        Accent     = dark ? Color.FromArgb(45, 212, 191)  : Color.FromArgb(15, 118, 110);
        OnAccent   = dark ? Color.FromArgb(3, 34, 29)     : Color.White;
        Selected   = Blend(Card, Accent, dark ? 0.20 : 0.11);
        Subtle     = Blend(Card, Input, 0.55);
        Green = dark ? Color.FromArgb(61, 220, 151)  : Color.FromArgb(21, 128, 61);
        Red   = dark ? Color.FromArgb(255, 107, 107) : Color.FromArgb(198, 40, 40);
        Amber = dark ? Color.FromArgb(245, 184, 75)  : Color.FromArgb(180, 83, 9);
    }
    // Monospace for IP/MAC/ports: Cascadia Mono on Windows 11, Consolas elsewhere.
    private static string? monoFamily;
    public static string MonoFamily
    {
        get
        {
            if (monoFamily != null) return monoFamily;
            try
            {
                using var fonts = new System.Drawing.Text.InstalledFontCollection();
                foreach (var f in fonts.Families) if (f.Name == "Cascadia Mono") return monoFamily = "Cascadia Mono";
            }
            catch { }
            return monoFamily = "Consolas";
        }
    }
    private static Color Blend(Color a,Color b,double t)=>Color.FromArgb(
        (int)(a.R*(1-t)+b.R*t),(int)(a.G*(1-t)+b.G*t),(int)(a.B*(1-t)+b.B*t));
}

internal static class IconPainter
{
    public static readonly (string Key, string Name)[] Icons =
    {
        ("circle", "Коло"), ("diamond", "Ромб"), ("star", "Зірка"),
        ("square", "Квадрат"), ("triangle", "Трикутник"),
        ("plus", "Хрест"), ("ring", "Кільце"), ("network", "Мережа"),
        ("router", "Маршрутизатор"), ("switch", "Комутатор"),
        ("wifi", "Точка доступу Wi-Fi"), ("server", "Сервер"),
        ("nas", "NAS / сховище"), ("phone", "IP-телефон"),
        ("printer", "Принтер"), ("cloud", "Хмара"),
        ("vpn", "VPN / захист"), ("laptop", "Ноутбук"),
        ("rack", "Серверна шафа"), ("antenna", "Радіоміст"),
        ("globe", "Інтернет"), ("shield", "Безпека"),
        ("desktop", "Комп’ютер"), ("camera", "IP-камера"), ("firewall", "Firewall")
    };

    public static void Paint(Graphics g, string? key, Color color, Rectangle rect)
        => UiIcons.Draw(g, key, rect, color, Math.Max(1.6f, 24f / Math.Max(1, Math.Min(rect.Width, rect.Height)) * 1.5f));

    public static void PaintBrand(Graphics g, Rectangle r, Theme t)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var bg = new SolidBrush(t.Accent);
        using var line = new Pen(t.OnAccent, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var dot = new SolidBrush(t.OnAccent);
        using var path = new GraphicsPath();
        int rad = 10;
        path.AddArc(r.X,r.Y,rad*2,rad*2,180,90);
        path.AddArc(r.Right-rad*2,r.Y,rad*2,rad*2,270,90);
        path.AddArc(r.Right-rad*2,r.Bottom-rad*2,rad*2,rad*2,0,90);
        path.AddArc(r.X,r.Bottom-rad*2,rad*2,rad*2,90,90);
        path.CloseFigure();
        g.FillPath(bg,path);
        var a = new PointF(r.X+r.Width*.28f,r.Y+r.Height*.38f);
        var b = new PointF(r.X+r.Width*.69f,r.Y+r.Height*.28f);
        var c = new PointF(r.X+r.Width*.62f,r.Y+r.Height*.73f);
        g.DrawLine(line,a,b);g.DrawLine(line,b,c);g.DrawLine(line,c,a);
        foreach(var p in new[]{a,b,c}) g.FillEllipse(dot,p.X-3.5f,p.Y-3.5f,7,7);
    }
}

internal static class GraphicsCompat
{
    public static void DrawRoundedRectangleCompat(this Graphics g,Pen pen,RectangleF rect,float radius)
    {
        using var path=new GraphicsPath();
        float d=Math.Max(2,radius*2);
        path.AddArc(rect.X,rect.Y,d,d,180,90);
        path.AddArc(rect.Right-d,rect.Y,d,d,270,90);
        path.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);
        path.AddArc(rect.X,rect.Bottom-d,d,d,90,90);
        path.CloseFigure();g.DrawPath(pen,path);
    }
}
internal static class SettingsGear
{
    public static Bitmap Create(Color color)=>UiIcons.ToBitmap("settings",color,22);
}

internal sealed class SettingsIconButton : Button
{
    private Theme palette=new(true);
    private bool hot;
    private Bitmap? gearCache;
    private Color gearColor=Color.Empty;
    public SettingsIconButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|
            ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        FlatStyle=FlatStyle.Flat;Cursor=Cursors.Hand;
        FlatAppearance.BorderSize=0;
    }
    public void SetTheme(Theme theme)
    {
        if(gearColor!=theme.Foreground)
        {
            gearCache?.Dispose();gearCache=null;
            gearColor=theme.Foreground;
        }
        palette=theme;Invalidate();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){gearCache?.Dispose();gearCache=null;}
        base.Dispose(disposing);
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using var bg=new SolidBrush(hot?palette.Selected:palette.Input);
        using var border=new Pen(palette.Border);
        e.Graphics.FillRectangle(bg,ClientRectangle);
        e.Graphics.DrawRectangle(border,0,0,Math.Max(0,Width-1),Math.Max(0,Height-1));
        // One 22x22 bitmap per foreground color, not a new GDI+ image per Paint.
        gearCache ??= SettingsGear.Create(palette.Foreground);
        var label=string.IsNullOrWhiteSpace(Text)?"Налаштування":Text;
        var measure=TextRenderer.MeasureText(label,Font,new Size(200,Height),TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        int iconSize=18,spacing=7,total=iconSize+spacing+measure.Width;
        int left=Math.Max(4,(Width-total)/2);
        e.Graphics.DrawImage(gearCache,new Rectangle(left,(Height-iconSize)/2,iconSize,iconSize));
        TextRenderer.DrawText(e.Graphics,label,Font,
            new Rectangle(left+iconSize+spacing,0,Math.Max(2,Width-left-iconSize-spacing),Height),
            palette.Foreground,TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        if(Focused&&ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(3,3,Width-6,Height-6));
    }
}
