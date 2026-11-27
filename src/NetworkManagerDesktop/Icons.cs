using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NetworkManagerDesktop;

// One consistent line-icon set drawn on a 24x24 grid: 2 px round strokes, rounded joins.
// Used for buttons, tiles, the profile list and device types, so every icon shares one visual language.
internal static class UiIcons
{
    public static void Draw(Graphics g, string? key, Rectangle rect, Color color, float stroke = 2f)
    {
        var state = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TranslateTransform(rect.X, rect.Y);
            float k = Math.Min(rect.Width, rect.Height) / 24f;
            g.ScaleTransform(k, k);
            using var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            using var brush = new SolidBrush(color);
            Shape(g, key ?? "", pen, brush);
        }
        finally { g.Restore(state); }
    }

    public static Bitmap ToBitmap(string key, Color color, int size)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        Draw(g, key, new Rectangle(0, 0, size, size), color);
        return bmp;
    }

    private static GraphicsPath Round(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        float d = r * 2;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
    private static void Box(Graphics g, Pen pen, float x, float y, float w, float h, float r)
    {
        using var p = Round(x, y, w, h, r);
        g.DrawPath(pen, p);
    }
    private static void FillBox(Graphics g, Brush b, float x, float y, float w, float h, float r)
    {
        using var p = Round(x, y, w, h, r);
        g.FillPath(b, p);
    }
    private static void Dot(Graphics g, Brush b, float x, float y, float r) =>
        g.FillEllipse(b, x - r, y - r, r * 2, r * 2);
    private static void Line(Graphics g, Pen pen, float x1, float y1, float x2, float y2) =>
        g.DrawLine(pen, x1, y1, x2, y2);

    private static void Shape(Graphics g, string key, Pen pen, Brush brush)
    {
        switch (key)
        {
            // ---------- interface icons ----------
            case "plus": Line(g, pen, 12, 5, 12, 19); Line(g, pen, 5, 12, 19, 12); break;
            case "edit":
                g.DrawPolygon(pen, new PointF[] { new(4, 20), new(5, 15), new(16, 4), new(20, 8), new(9, 19) });
                Line(g, pen, 13.5f, 6.5f, 17.5f, 10.5f); break;
            case "trash":
                Line(g, pen, 4, 7, 20, 7);
                g.DrawLines(pen, new PointF[] { new(9, 7), new(9, 4), new(15, 4), new(15, 7) });
                g.DrawLines(pen, new PointF[] { new(6, 7), new(7, 20), new(17, 20), new(18, 7) });
                Line(g, pen, 10, 11, 10, 16); Line(g, pen, 14, 11, 14, 16); break;
            case "search": g.DrawEllipse(pen, 4, 4, 13, 13); Line(g, pen, 15, 15, 20, 20); break;
            case "folder":
                g.DrawPolygon(pen, new PointF[] { new(3, 6), new(9, 6), new(11.5f, 8.5f), new(21, 8.5f), new(21, 19), new(3, 19) }); break;
            case "folder-plus":
                g.DrawPolygon(pen, new PointF[] { new(3, 6), new(9, 6), new(11.5f, 8.5f), new(21, 8.5f), new(21, 19), new(3, 19) });
                Line(g, pen, 12, 11.5f, 12, 16.5f); Line(g, pen, 9.5f, 14, 14.5f, 14); break;
            case "copy":
                Box(g, pen, 9, 9, 11, 11, 2);
                g.DrawLines(pen, new PointF[] { new(9, 15), new(6, 15), new(4, 13), new(4, 6), new(6, 4), new(13, 4), new(15, 6), new(15, 9) }); break;
            case "settings":
                g.DrawEllipse(pen, 9, 9, 6, 6); g.DrawEllipse(pen, 5, 5, 14, 14);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                    Line(g, pen, 12 + c * 7, 12 + s * 7, 12 + c * 10, 12 + s * 10);
                }
                break;
            case "scan":
                g.DrawLines(pen, new PointF[] { new(4, 9), new(4, 4), new(9, 4) });
                g.DrawLines(pen, new PointF[] { new(15, 4), new(20, 4), new(20, 9) });
                g.DrawLines(pen, new PointF[] { new(20, 15), new(20, 20), new(15, 20) });
                g.DrawLines(pen, new PointF[] { new(9, 20), new(4, 20), new(4, 15) });
                Line(g, pen, 7, 12, 17, 12); break;
            case "refresh":
                g.DrawArc(pen, 5, 5, 14, 14, 25, 280);
                g.DrawLines(pen, new PointF[] { new(15.5f, 2.8f), new(15.8f, 6.2f), new(19.2f, 6.4f) }); break;
            case "devices":
                Box(g, pen, 3, 4, 18, 12, 2); Line(g, pen, 9, 20, 15, 20); Line(g, pen, 12, 16, 12, 20); break;
            case "history":
                g.DrawEllipse(pen, 4, 4, 16, 16);
                g.DrawLines(pen, new PointF[] { new(12, 8), new(12, 12), new(15, 14) }); break;
            case "archive":
                Box(g, pen, 3, 4, 18, 5, 1.5f);
                g.DrawLines(pen, new PointF[] { new(5, 9), new(5, 19), new(19, 19), new(19, 9) });
                Line(g, pen, 10, 13, 14, 13); break;
            case "pulse":
                g.DrawLines(pen, new PointF[] { new(2, 12), new(7, 12), new(10, 5), new(14, 19), new(17, 12), new(22, 12) }); break;
            case "play": g.FillPolygon(brush, new PointF[] { new(7, 4.5f), new(19, 12), new(7, 19.5f) }); break;
            case "stop": FillBox(g, brush, 6, 6, 12, 12, 2); break;
            case "download":
                Line(g, pen, 12, 4, 12, 15); g.DrawLines(pen, new PointF[] { new(7, 10.5f), new(12, 15.5f), new(17, 10.5f) });
                Line(g, pen, 5, 20, 19, 20); break;
            case "star-outline": g.DrawPolygon(pen, Star(12, 12.5f, 9.5f, 4.2f)); break;
            case "compact":
                Box(g, pen, 3, 4, 18, 16, 2); Line(g, pen, 10, 4, 10, 20); break;
            case "check": g.DrawLines(pen, new PointF[] { new(5, 12.5f), new(10, 17.5f), new(19, 7) }); break;
            case "bolt":
                g.DrawPolygon(pen, new PointF[] { new(13, 3), new(5, 13), new(11, 13), new(10, 21), new(19, 10), new(13, 10) }); break;
            case "external":
                g.DrawLines(pen, new PointF[] { new(14, 4), new(20, 4), new(20, 10) });
                Line(g, pen, 20, 4, 11, 13);
                g.DrawLines(pen, new PointF[] { new(10, 6), new(5, 6), new(5, 19), new(18, 19), new(18, 14) }); break;
            case "chevron-down": g.DrawLines(pen, new PointF[] { new(6, 9), new(12, 15), new(18, 9) }); break;
            case "chevron-right": g.DrawLines(pen, new PointF[] { new(9, 6), new(15, 12), new(9, 18) }); break;
            case "close": Line(g, pen, 6, 6, 18, 18); Line(g, pen, 18, 6, 6, 18); break;
            case "star-filled": g.FillPolygon(brush, Star(12, 12.5f, 9.5f, 4.2f)); g.DrawPolygon(pen, Star(12, 12.5f, 9.5f, 4.2f)); break;

            // ---------- profile / device icons ----------
            case "router":
                Box(g, pen, 3, 13, 18, 7, 2); Dot(g, brush, 7, 16.5f, 1.2f); Dot(g, brush, 11, 16.5f, 1.2f);
                Line(g, pen, 7, 13, 7, 5); Line(g, pen, 17, 13, 17, 5); break;
            case "switch":
                Box(g, pen, 2, 8, 20, 9, 2);
                for (int i = 0; i < 4; i++) g.DrawRectangle(pen, 5 + i * 4.2f, 11, 2.4f, 3f);
                break;
            case "wifi":
                foreach (float r in new[] { 4f, 8f, 12f }) g.DrawArc(pen, 12 - r, 18 - r, r * 2, r * 2, 225, 90);
                Dot(g, brush, 12, 18, 1.6f); break;
            case "server":
                Box(g, pen, 4, 3.5f, 16, 7, 2); Box(g, pen, 4, 13.5f, 16, 7, 2);
                Dot(g, brush, 8, 7, 1.2f); Dot(g, brush, 8, 17, 1.2f); break;
            case "nas":
                Box(g, pen, 3, 7, 18, 10, 2); Dot(g, brush, 7, 12, 1.3f); Line(g, pen, 11, 12, 17, 12); break;
            case "rack":
                Box(g, pen, 4, 3, 16, 5, 1.5f); Box(g, pen, 4, 9.5f, 16, 5, 1.5f); Box(g, pen, 4, 16, 16, 5, 1.5f);
                Dot(g, brush, 7.5f, 5.5f, 1f); Dot(g, brush, 7.5f, 12, 1f); Dot(g, brush, 7.5f, 18.5f, 1f); break;
            case "phone":
                Box(g, pen, 7, 3, 10, 18, 2.5f); Dot(g, brush, 12, 17.5f, 1.1f); break;
            case "printer":
                Box(g, pen, 3, 9, 18, 8, 2); g.DrawRectangle(pen, 7, 4, 10, 5); g.DrawRectangle(pen, 7, 14, 10, 6); break;
            case "cloud":
                using (var p = new GraphicsPath())
                {
                    p.AddArc(3, 11, 8, 8, 90, 180);
                    p.AddArc(7, 5, 10, 10, 180, 200);
                    p.AddArc(13.5f, 11.5f, 8, 8, 270, 180);
                    p.CloseFigure();
                    g.DrawPath(pen, p);
                }
                break;
            case "vpn":
                g.DrawPolygon(pen, new PointF[] { new(12, 3), new(20, 6), new(20, 12), new(12, 21), new(4, 12), new(4, 6) });
                g.DrawEllipse(pen, 10, 8, 4, 4); Line(g, pen, 12, 12, 12, 15.5f); break;
            case "shield":
                g.DrawPolygon(pen, new PointF[] { new(12, 3), new(20, 6), new(20, 12), new(12, 21), new(4, 12), new(4, 6) });
                g.DrawLines(pen, new PointF[] { new(8.5f, 12), new(11, 14.5f), new(15.5f, 9.5f) }); break;
            case "firewall":
                Box(g, pen, 3, 4, 18, 16, 1.5f);
                Line(g, pen, 3, 9.3f, 21, 9.3f); Line(g, pen, 3, 14.7f, 21, 14.7f);
                Line(g, pen, 9, 4, 9, 9.3f); Line(g, pen, 15, 9.3f, 15, 14.7f); Line(g, pen, 9, 14.7f, 9, 20); break;
            case "laptop":
                Box(g, pen, 5, 5, 14, 10, 1.5f); Box(g, pen, 2, 17, 20, 3, 1.5f); break;
            case "desktop":
                Box(g, pen, 3, 4, 18, 12, 2); Line(g, pen, 9, 20, 15, 20); Line(g, pen, 12, 16, 12, 20); break;
            case "antenna":
                Line(g, pen, 12, 10, 12, 21); Dot(g, brush, 12, 9, 1.8f);
                g.DrawArc(pen, 8, 5, 8, 8, 135, 90); g.DrawArc(pen, 8, 5, 8, 8, -45, 90);
                g.DrawArc(pen, 4, 1, 16, 16, 135, 90); g.DrawArc(pen, 4, 1, 16, 16, -45, 90); break;
            case "globe":
                g.DrawEllipse(pen, 3, 3, 18, 18); g.DrawEllipse(pen, 8, 3, 8, 18); Line(g, pen, 3, 12, 21, 12); break;
            case "camera":
                Box(g, pen, 3, 7, 13, 10, 2); g.DrawEllipse(pen, 7.5f, 9.5f, 4, 4);
                g.DrawLines(pen, new PointF[] { new(16, 10.5f), new(21, 7.5f), new(21, 16.5f), new(16, 13.5f) }); break;
            case "network":
                Line(g, pen, 12, 5, 5, 18); Line(g, pen, 12, 5, 19, 18); Line(g, pen, 5, 18, 19, 18);
                Dot(g, brush, 12, 5, 2.4f); Dot(g, brush, 5, 18, 2.4f); Dot(g, brush, 19, 18, 2.4f); break;
            case "diamond": g.FillPolygon(brush, new PointF[] { new(12, 4), new(20, 12), new(12, 20), new(4, 12) }); break;
            case "square": FillBox(g, brush, 5, 5, 14, 14, 3); break;
            case "triangle": g.FillPolygon(brush, new PointF[] { new(12, 4.5f), new(20, 19), new(4, 19) }); break;
            case "ring": g.DrawEllipse(pen, 5, 5, 14, 14); break;
            case "star": g.FillPolygon(brush, Star(12, 12.5f, 9.5f, 4.2f)); break;
            default: Dot(g, brush, 12, 12, 7); break;
        }
    }

    private static PointF[] Star(float cx, float cy, float outer, float inner)
    {
        var pts = new PointF[10];
        for (int i = 0; i < 10; i++)
        {
            double a = -Math.PI / 2 + i * Math.PI / 5;
            float r = i % 2 == 0 ? outer : inner;
            pts[i] = new PointF(cx + (float)Math.Cos(a) * r, cy + (float)Math.Sin(a) * r);
        }
        return pts;
    }
}
