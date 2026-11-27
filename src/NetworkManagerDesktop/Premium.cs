using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NetworkManagerDesktop;

internal static class Gfx
{
    // Fonts are created once: allocating GDI fonts on every repaint made animations and resizing sluggish.
    public static readonly Font Bold95 = new("Segoe UI Semibold", 9.5f);
    public static readonly Font Small85 = new("Segoe UI", 8.5f);
    public static readonly Font Cap75 = new("Segoe UI Semibold", 7.5f);
    public static readonly Font Name115 = new("Segoe UI Semibold", 11.5f);
    public static readonly Font Mono10 = new(Theme.MonoFamily, 10f, FontStyle.Bold);
    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Max(1f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (int)(a.R * (1 - t) + b.R * t), (int)(a.G * (1 - t) + b.G * t), (int)(a.B * (1 - t) + b.B * t));
    public static int PrefixLength(string mask)
    {
        if (!System.Net.IPAddress.TryParse(mask, out var ip)) return 0;
        int bits = 0;
        foreach (byte b in ip.GetAddressBytes()) for (int i = 7; i >= 0; i--) if ((b & (1 << i)) != 0) bits++;
        return bits;
    }
}

// Follows the Windows "app mode" (light/dark) setting.
internal static class SystemTheme
{
    public static bool IsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch { return true; }
    }
}

// Header status: adapter icon in a ring that gently pulses while the link is up.
internal sealed class LinkBadge : Control
{
    private Theme theme = new(true);
    private bool connected;
    private string kind = "router", title = "Адаптер не вибрано", detail = "";
    private double phase;
    private readonly System.Windows.Forms.Timer pulse = new() { Interval = 80 };
    public LinkBadge()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        pulse.Tick += (_, _) => { phase += 0.11; if (connected && Visible) Invalidate(); };
        pulse.Start();
    }
    public void SetTheme(Theme t) { theme = t; BackColor = t.Background; Invalidate(); }
    public void SetState(bool isConnected, string iconKey, string heading, string subheading)
    {
        if (connected == isConnected && kind == iconKey && title == heading && detail == subheading) return;
        connected = isConnected; kind = iconKey; title = heading; detail = subheading; Invalidate();
    }
    protected override void Dispose(bool disposing) { if (disposing) pulse.Dispose(); base.Dispose(disposing); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var back = new SolidBrush(theme.Background)) g.FillRectangle(back, ClientRectangle);
        var bold = Gfx.Bold95; var small = Gfx.Small85;
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        int w1 = TextRenderer.MeasureText(g, title, bold, new Size(int.MaxValue, 40), flags).Width;
        int w2 = TextRenderer.MeasureText(g, detail, small, new Size(int.MaxValue, 40), flags).Width;
        int textW = Math.Min(Math.Max(w1, w2), Math.Max(40, Width - 52));
        int textX = Width - 4 - textW;
        Color statusColor = connected ? theme.Green : theme.Muted;
        int size = Math.Min(Height - 6, 36);
        int iconX = textX - 10 - size, iconY = (Height - size) / 2;
        if (connected)
        {
            double wave = (Math.Sin(phase) + 1) / 2; // 0..1
            using var halo = new Pen(Color.FromArgb((int)(110 * (1 - wave)), statusColor), 2f);
            float grow = (float)(wave * 5);
            g.DrawEllipse(halo, iconX - grow, iconY - grow, size + grow * 2, size + grow * 2);
        }
        using (var fill = new SolidBrush(Gfx.Mix(theme.Input, statusColor, connected ? 0.14 : 0.04)))
            g.FillEllipse(fill, iconX, iconY, size, size);
        using (var ring = new Pen(statusColor, 1.5f)) g.DrawEllipse(ring, iconX, iconY, size, size);
        UiIcons.Draw(g, kind, new Rectangle(iconX + size / 4, iconY + size / 4, size / 2, size / 2), statusColor, 2.1f);
        TextRenderer.DrawText(g, title, bold, new Rectangle(textX, 2, textW, Height / 2 - 1), statusColor,
            TextFormatFlags.Right | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | flags);
        TextRenderer.DrawText(g, detail, small, new Rectangle(textX, Height / 2 + 1, textW, Height / 2 - 2), theme.Muted,
            TextFormatFlags.Right | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | flags);
    }
}

// "What is applied right now": active profile on the left, copyable console line on the right.
internal sealed class ActiveProfileCard : Control
{
    private Theme theme = new(true);
    private IpProfile? profile;
    private string caption = "ПРОФІЛЬ НЕ ЗАСТОСОВАНО", name = "—", line = "";
    public event Action<string>? CopyRequested;
    public ActiveProfileCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 62;
    }
    public void SetTheme(Theme t) { theme = t; BackColor = t.Card; Invalidate(); }
    public void SetState(IpProfile? active, NetworkSnapshot? snap, bool connected)
    {
        profile = active;
        if (active != null)
        {
            caption = "АКТИВНИЙ ПРОФІЛЬ"; name = active.Name;
        }
        else
        {
            caption = "ПРОФІЛЬ НЕ ЗАСТОСОВАНО";
            name = snap == null ? "Адаптер не вибрано" : snap.Dhcp == true ? "Адаптер працює в DHCP" : "Власна конфігурація";
        }
        string ip = connected && snap != null && snap.IPv4.Length > 0 ? snap.IPv4 : "";
        if (ip.Length == 0) line = "";
        else
        {
            int prefix = Gfx.PrefixLength(snap!.Mask);
            line = ip + (prefix > 0 ? "/" + prefix : "") + (snap.Gateway.Length > 0 ? "  ·  gw " + snap.Gateway : "");
        }
        Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = line.Length > 0 && e.X > Width / 2 ? Cursors.Hand : Cursors.Default;
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (line.Length > 0 && e.X > Width / 2) CopyRequested?.Invoke(line);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var back = new SolidBrush(theme.Card)) g.FillRectangle(back, ClientRectangle);
        var rect = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
        using (var path = Gfx.RoundRect(rect, 8))
        {
            using (var fill = new SolidBrush(theme.Input)) g.FillPath(fill, path);
            using (var border = new Pen(theme.Border)) g.DrawPath(border, path);
            if (profile != null)
            {
                var clip = g.Clip; g.SetClip(path, CombineMode.Intersect);
                using var stripe = new SolidBrush(theme.Accent); g.FillRectangle(stripe, 0, 0, 4, Height);
                g.Clip = clip;
            }
        }
        int tile = Height - 22; int x = 18;
        var tileRect = new RectangleF(x, 11, tile, tile);
        Color iconColor = profile != null ? ProfileRules.ParseColor(profile.Color) : theme.Muted;
        using (var path = Gfx.RoundRect(tileRect, 8))
        using (var fill = new SolidBrush(Gfx.Mix(theme.Card, iconColor, 0.18))) g.FillPath(fill, path);
        UiIcons.Draw(g, profile?.Icon ?? "network", new Rectangle(x + tile / 4, 11 + tile / 4, tile / 2, tile / 2), iconColor, 2f);
        int textX = x + tile + 12;
        var capFont = Gfx.Cap75; var nameFont = Gfx.Name115;
        int half = Width / 2;
        TextRenderer.DrawText(g, caption, capFont, new Rectangle(textX, 10, Math.Max(10, half - textX), 16),
            profile != null ? theme.Accent : theme.Muted,
            TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        TextRenderer.DrawText(g, name, nameFont, new Rectangle(textX, 25, Math.Max(10, half - textX), 26), theme.Foreground,
            TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        if (line.Length > 0)
        {
            var mono = Gfx.Mono10;
            TextRenderer.DrawText(g, line, mono, new Rectangle(half, 0, Width - half - 34, Height), theme.Foreground,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            UiIcons.Draw(g, "copy", new Rectangle(Width - 28, (Height - 14) / 2, 14, 14), theme.Muted, 2.1f);
        }
    }
}

// One dot per scanned address: pending → checked → found, with a moving "radar" highlight while scanning.
internal sealed class SubnetMap : Control
{
    private Theme theme = new(true);
    private bool[]? scanned, found;
    private int count, selected = -1, phase;
    private bool scanning;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 90 };
    public event Action<int>? CellClicked;
    public SubnetMap()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        timer.Tick += (_, _) => { phase = (phase + 1) % 24; Invalidate(); };
    }
    public void SetTheme(Theme t) { theme = t; BackColor = t.Card; Invalidate(); }
    public bool[] Begin(int total)
    {
        count = Math.Max(0, total); scanned = new bool[count]; found = new bool[count]; selected = -1; Invalidate();
        return scanned;
    }
    public bool[]? Found => found;
    public bool[]? Scanned => scanned;
    public bool Scanning
    {
        get => scanning;
        set { if (scanning == value) return; scanning = value; if (value) timer.Start(); else timer.Stop(); Invalidate(); }
    }
    public int Selected { get => selected; set { if (selected == value) return; selected = value; Invalidate(); } }
    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    private (int columns, int rows, int cell, int gap, int left, int top) Metrics()
    {
        int columns = count <= 64 ? 8 : count <= 256 ? 16 : 32;
        int rows = Math.Max(1, (count + columns - 1) / columns);
        int cell = Math.Max(2, Math.Min((Width - 2) / columns, (Height - 2) / rows));
        int gap = cell >= 9 ? 2 : cell >= 6 ? 1 : 0;
        int left = Math.Max(0, (Width - columns * cell) / 2), top = 0;
        return (columns, rows, cell, gap, left, top);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (count == 0) return;
        var m = Metrics();
        int c = (e.X - m.left) / m.cell, r = (e.Y - m.top) / m.cell;
        int index = r * m.columns + c;
        if (c >= 0 && c < m.columns && r >= 0 && index >= 0 && index < count) CellClicked?.Invoke(index);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var back = new SolidBrush(theme.Card)) g.FillRectangle(back, ClientRectangle);
        if (count == 0 || scanned == null || found == null)
        {
            TextRenderer.DrawText(g, "Карта підмережі з’явиться під час сканування", Font, ClientRectangle, theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }
        var m = Metrics();
        int firstPending = Array.IndexOf(scanned, false);
        Color pending = Gfx.Mix(theme.Card, theme.Border, 0.9), done = Gfx.Mix(theme.Card, theme.Muted, 0.35);
        using var pendingBrush = new SolidBrush(pending);
        using var doneBrush = new SolidBrush(done);
        using var foundBrush = new SolidBrush(theme.Accent);
        for (int i = 0; i < count; i++)
        {
            int c = i % m.columns, r = i / m.columns;
            var rect = new RectangleF(m.left + c * m.cell, m.top + r * m.cell, m.cell - m.gap, m.cell - m.gap);
            Brush brush = found[i] ? foundBrush : scanned[i] ? doneBrush : pendingBrush;
            if (m.cell >= 7) { using var path = Gfx.RoundRect(rect, Math.Min(2.5f, rect.Width / 3)); g.FillPath(brush, path); }
            else g.FillRectangle(brush, rect);
            if (scanning && firstPending >= 0 && i >= firstPending && i < firstPending + 6)
            {
                int alpha = (int)(150 * (1 - (i - firstPending) / 6.0) * (0.6 + 0.4 * Math.Sin(phase / 24.0 * Math.PI * 2)));
                using var glow = new SolidBrush(Color.FromArgb(Math.Max(0, alpha), theme.Accent));
                g.FillRectangle(glow, rect);
            }
            if (i == selected)
            {
                using var pen = new Pen(theme.Foreground, 1.4f);
                g.DrawRectangle(pen, rect.X - 0.5f, rect.Y - 0.5f, rect.Width + 1, rect.Height + 1);
            }
        }
    }
}

// Small rotating radar sweep shown while a scan is running.
internal sealed class RadarSpinner : Control
{
    private Theme theme = new(true);
    private float angle;
    private bool active;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 40 };
    public RadarSpinner()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(26, 26);
        timer.Tick += (_, _) => { angle = (angle + 10) % 360; Invalidate(); };
    }
    public bool Active
    {
        get => active;
        set { if (active == value) return; active = value; if (value) timer.Start(); else timer.Stop(); Invalidate(); }
    }
    public void SetTheme(Theme t) { theme = t; BackColor = t.Background; Invalidate(); }
    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var back = new SolidBrush(theme.Background)) g.FillRectangle(back, ClientRectangle);
        int s = Math.Min(Width, Height) - 4;
        var r = new RectangleF((Width - s) / 2f, (Height - s) / 2f, s, s);
        Color c = active ? theme.Accent : theme.Border;
        using (var ring = new Pen(c, 1.5f)) { g.DrawEllipse(ring, r); g.DrawEllipse(ring, r.X + s * 0.25f, r.Y + s * 0.25f, s * 0.5f, s * 0.5f); }
        if (!active) return;
        using (var sweep = new SolidBrush(Color.FromArgb(90, theme.Accent))) g.FillPie(sweep, Rectangle.Round(r), angle - 55, 55);
        double a = angle * Math.PI / 180;
        using var line = new Pen(theme.Accent, 1.6f);
        g.DrawLine(line, r.X + s / 2f, r.Y + s / 2f, r.X + s / 2f + (float)Math.Cos(a) * s / 2f, r.Y + s / 2f + (float)Math.Sin(a) * s / 2f);
    }
}

internal static class Perf
{
    private static readonly System.Reflection.PropertyInfo? Buffered =
        typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    // Per-control double buffering is much cheaper than WS_EX_COMPOSITED, which re-composes the whole window tree.
    public static void Buffer(Control root)
    {
        try { Buffered?.SetValue(root, true); } catch { }
        foreach (Control child in root.Controls) Buffer(child);
    }
}

// Cross-fade between the old and the new theme: a snapshot of the old look fades out over the repainted window.
internal sealed class FadeOverlay : Control
{
    private Bitmap? snapshot;
    private float alpha = 1f;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 15 };
    private DateTime started;
    private const int DurationMs = 280;
    private FadeOverlay()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        timer.Tick += (_, _) =>
        {
            double t = (DateTime.UtcNow - started).TotalMilliseconds / DurationMs;
            if (t >= 1) { timer.Stop(); Parent?.Controls.Remove(this); Dispose(); return; }
            alpha = (float)(1 - t * t * (3 - 2 * t)); // smoothstep
            Invalidate();
        };
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { timer.Dispose(); snapshot?.Dispose(); snapshot = null; }
        base.Dispose(disposing);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (snapshot == null) return;
        using var attributes = new System.Drawing.Imaging.ImageAttributes();
        attributes.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = alpha });
        e.Graphics.DrawImage(snapshot, new Rectangle(0, 0, Width, Height), 0, 0, snapshot.Width, snapshot.Height, GraphicsUnit.Pixel, attributes);
    }
    // Runs `change` (which switches the theme) with a short cross-fade; falls back to a plain call when it cannot fade.
    public static void Run(Form form, Control area, Action change)
    {
        Bitmap? shot = null;
        try
        {
            if (form.IsHandleCreated && form.Visible && form.WindowState != FormWindowState.Minimized && area.Width > 0 && area.Height > 0)
            {
                shot = new Bitmap(area.Width, area.Height);
                area.DrawToBitmap(shot, new Rectangle(0, 0, area.Width, area.Height));
            }
        }
        catch { shot?.Dispose(); shot = null; }
        if (shot == null) { change(); return; }
        var overlay = new FadeOverlay { snapshot = shot, Bounds = area.Bounds };
        form.Controls.Add(overlay);
        overlay.BringToFront();
        overlay.Update(); // paint the old look first so the switch below is not visible
        change();
        overlay.BringToFront();
        overlay.started = DateTime.UtcNow;
        overlay.timer.Start();
    }
}
