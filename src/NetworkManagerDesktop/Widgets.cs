using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

internal sealed class AdapterPicker : Control
{
    private Theme theme = new(true);
    private readonly List<AdapterInfo> items = new();
    private string selectedId = "";
    public event EventHandler? SelectedAdapterChanged;
    public AdapterInfo? Selected => items.FirstOrDefault(i => i.Id == selectedId);
    public string SelectedId => selectedId;
    public AdapterPicker()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.ComboBox;
        Height = 42; MinimumSize = new Size(180, 37);
        Font = new Font("Segoe UI", 10, FontStyle.Regular);
    }
    public void SetTheme(Theme value) { theme = value; BackColor = value.Input; ForeColor = value.Foreground; Invalidate(); }
    public void SetAdapters(IEnumerable<AdapterInfo> adapters)
    {
        var previous = selectedId;
        items.Clear(); items.AddRange(adapters);
        selectedId = items.Any(a => a.Id == previous) ? previous : items.FirstOrDefault()?.Id ?? "";
        Invalidate();
        if (selectedId != previous) SelectedAdapterChanged?.Invoke(this, EventArgs.Empty);
    }
    public void SelectById(string id)
    {
        if (id == selectedId || !items.Any(a => a.Id == id)) return;
        selectedId = id; Invalidate(); SelectedAdapterChanged?.Invoke(this, EventArgs.Empty);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using var back = new SolidBrush(theme.Input);
        using var border = new Pen(theme.Border, 1);
        g.FillRectangle(back, ClientRectangle);
        g.DrawRectangle(border, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        var item = Selected;
        using var dot = new SolidBrush(item?.Connected == true ? theme.Green : theme.Muted);
        g.FillEllipse(dot, 14, (Height - 8) / 2f, 8, 8);
        var textArea = new Rectangle(32, 0, Math.Max(0, Width - 74), Height);
        TextRenderer.DrawText(g, item?.ToString() ?? "Оберіть мережевий адаптер", Font, textArea,
            theme.Foreground, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        using var arrow = new Pen(theme.Muted, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        int x = Width - 27, y = Height / 2;
        g.DrawLines(arrow,new[]{new Point(x-5,y-2),new Point(x,y+3),new Point(x+5,y-2)});
        using var sep = new Pen(theme.Border);
        g.DrawLine(sep, Width-51, 8, Width-51, Height-9);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.Down)
        {
            e.Handled = true; OpenMenu(); return;
        }
        base.OnKeyDown(e);
    }
    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e); OpenMenu();
    }
    private void OpenMenu()
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false, BackColor = theme.Card, ForeColor = theme.Foreground,
            Font = new Font("Segoe UI", 10), Padding = new Padding(5), MinimumSize = new Size(Math.Max(Width, 260), 0) };
        menu.Renderer = new FlatMenuRenderer(theme);
        if (items.Count == 0) menu.Items.Add(new ToolStripMenuItem("Мережевих адаптерів не знайдено") { Enabled = false });
        foreach (var adapter in items)
        {
            var item = new ToolStripMenuItem($"{(adapter.Id == selectedId ? "✓" : " ")}  {(adapter.Connected ? "●" : "○")}  {adapter}")
            {
                ForeColor = adapter.Connected ? theme.Foreground : theme.Muted,
                AutoSize = false,
                Width = Math.Max(Width-16, 260), Height = 34
            };
            var id = adapter.Id;
            item.Click += (_, _) => SelectById(id);
            menu.Items.Add(item);
        }
        // Closing is still inside ToolStrip's event handling; defer disposal.
        menu.Closed += (_, _) =>
        {
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke((MethodInvoker)(() => menu.Dispose()));
        };
        menu.Show(this, new Point(0, Height));
    }
}

internal sealed class FlatMenuRenderer : ToolStripProfessionalRenderer
{
    public FlatMenuRenderer(Theme theme) : base(new MenuColors(theme)) { RoundedEdges = false; }
    private sealed class MenuColors : ProfessionalColorTable
    {
        private readonly Theme t;
        public MenuColors(Theme theme) { t = theme; UseSystemColors = false; }
        public override Color ToolStripDropDownBackground => t.Card;
        public override Color ImageMarginGradientBegin => t.Card;
        public override Color ImageMarginGradientMiddle => t.Card;
        public override Color ImageMarginGradientEnd => t.Card;
        public override Color MenuItemSelected => t.Selected;
        public override Color MenuItemSelectedGradientBegin => t.Selected;
        public override Color MenuItemSelectedGradientEnd => t.Selected;
        public override Color MenuItemBorder => t.Border;
        public override Color MenuBorder => t.Border;
        public override Color SeparatorDark => t.Border;
        public override Color SeparatorLight => t.Border;
        public override Color MenuItemPressedGradientBegin => t.Selected;
        public override Color MenuItemPressedGradientMiddle => t.Selected;
        public override Color MenuItemPressedGradientEnd => t.Selected;
    }
}

// Owner-drawn flat button: readable disabled state, hover and pressed feedback in both themes.
internal sealed class FlatActionButton : Button
{
    private bool hot, down;
    private float hover;
    private readonly System.Windows.Forms.Timer fade = new() { Interval = 16 };
    // Optional line icon (UiIcons key) drawn left of the text in the text colour.
    public string? Glyph { get; set; }
    public FlatActionButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        fade.Tick += (_, _) =>
        {
            float target = hot ? 1f : 0f;
            hover += (target - hover) * 0.35f;
            if (Math.Abs(target - hover) < 0.02f) { hover = target; fade.Stop(); }
            Invalidate();
        };
    }
    protected override void Dispose(bool disposing) { if (disposing) fade.Dispose(); base.Dispose(disposing); }
    // The whole surface is painted in OnPaint; painting the parent background first causes a flash.
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnMouseEnter(EventArgs e) { hot = true; fade.Start(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; down = false; fade.Start(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    private static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (int)(a.R * (1 - t) + b.R * t), (int)(a.G * (1 - t) + b.G * t), (int)(a.B * (1 - t) + b.B * t));
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Color back = BackColor;
        if (Enabled)
        {
            bool darkBack = back.GetBrightness() < 0.5f;
            if (down) back = Mix(back, Color.Black, 0.14);
            else if (hover > 0.01f) back = Mix(back, darkBack ? Color.White : Color.Black, (darkBack ? 0.10 : 0.06) * hover);
        }
        using (var fill = new SolidBrush(back)) g.FillRectangle(fill, ClientRectangle);
        if (FlatAppearance.BorderSize > 0)
        {
            using var pen = new Pen(Enabled ? FlatAppearance.BorderColor : Mix(FlatAppearance.BorderColor, back, 0.5));
            g.DrawRectangle(pen, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        }
        Color fore = Enabled ? ForeColor : Mix(ForeColor, back, 0.40);
        if (Glyph != null)
        {
            int icon = (int)Math.Round(16f * DeviceDpi / 96f), gap = (int)Math.Round(7f * DeviceDpi / 96f);
            var textSize = string.IsNullOrEmpty(Text) ? Size.Empty :
                TextRenderer.MeasureText(g, Text, Font, new Size(Width, Height),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int fit = Math.Min(textSize.Width, Math.Max(0, Width - icon - gap - 10));
            int total = icon + (fit > 0 ? gap + fit : 0);
            int left = Math.Max(5, (Width - total) / 2);
            UiIcons.Draw(g, Glyph, new Rectangle(left, (Height - icon) / 2, icon, icon), fore);
            if (fit > 0)
                TextRenderer.DrawText(g, Text, Font, new Rectangle(left + icon + gap, 0, fit + 2, Height), fore,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
        else
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(g, new Rectangle(3, 3, Math.Max(0, Width - 6), Math.Max(0, Height - 6)));
    }
}

// Thin themed scroll indicator for areas that scroll by mouse wheel: shows that there is more below.
internal sealed class MiniScrollBar : Control
{
    private int maximum, page, current, dragOffset;
    private bool dragging;
    private Theme theme = new(true);
    public event EventHandler? ValueChanged;
    public int Value => current;
    public MiniScrollBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Width = 10; Cursor = Cursors.Hand;
    }
    public void SetTheme(Theme t) { theme = t; Invalidate(); }
    public void Configure(int maxValue, int pageSize, int value)
    {
        maximum = Math.Max(0, maxValue); page = Math.Max(1, pageSize);
        current = Math.Clamp(value, 0, maximum); Invalidate();
    }
    private Rectangle Thumb()
    {
        if (maximum <= 0 || Height <= 0) return Rectangle.Empty;
        int thumbHeight = Math.Clamp((int)((long)Height * page / (page + maximum)), 28, Math.Max(28, Height));
        int top = (int)((long)(Height - thumbHeight) * current / maximum);
        return new Rectangle(2, top, Math.Max(2, Width - 4), thumbHeight);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var track = new SolidBrush(theme.Input)) g.FillRectangle(track, ClientRectangle);
        var thumb = Thumb();
        if (thumb.IsEmpty) return;
        using var brush = new SolidBrush(dragging ? theme.Accent : theme.Muted);
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        int d = Math.Min(thumb.Width, 6);
        path.AddArc(thumb.X, thumb.Y, d, d, 180, 90); path.AddArc(thumb.Right - d, thumb.Y, d, d, 270, 90);
        path.AddArc(thumb.Right - d, thumb.Bottom - d, d, d, 0, 90); path.AddArc(thumb.X, thumb.Bottom - d, d, d, 90, 90);
        path.CloseFigure(); g.FillPath(brush, path);
    }
    private void SetFromY(int y)
    {
        var thumb = Thumb(); int travel = Height - thumb.Height;
        if (travel <= 0) return;
        int top = Math.Clamp(y - dragOffset, 0, travel);
        int value = (int)((long)top * maximum / travel);
        if (value == current) return;
        current = value; Invalidate(); ValueChanged?.Invoke(this, EventArgs.Empty);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var thumb = Thumb();
        if (thumb.Contains(e.Location)) { dragging = true; dragOffset = e.Y - thumb.Top; Capture = true; Invalidate(); }
        else { dragOffset = thumb.Height / 2; SetFromY(e.Y); dragging = true; Capture = true; }
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragging) SetFromY(e.Y); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; Capture = false; Invalidate(); }
}

// Result line of a tile: status text on the left and, for live ping, a latency sparkline on the right.
internal sealed class ResultStrip : Control
{
    public IReadOnlyList<double?>? Samples { get; set; }
    public Color SparkColor { get; set; } = Color.Gray;
    public ResultStrip()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);
        var samples = Samples;
        int sparkWidth = samples != null && samples.Count > 1 ? Math.Min(120, Width * 5 / 11) : 0;
        TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Math.Max(1, Width - sparkWidth - 6), Height), ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        if (sparkWidth == 0 || samples == null) return;
        var area = new RectangleF(Width - sparkWidth, 2, sparkWidth - 2, Height - 4);
        double max = 20;
        foreach (var s in samples) if (s.HasValue && s.Value > max) max = s.Value;
        int n = samples.Count; int visible = Math.Min(n, 60);
        var points = new List<PointF>();
        using var failPen = new Pen(Color.FromArgb(160, 220, 80, 80), 1.4f);
        for (int i = 0; i < visible; i++)
        {
            var sample = samples[n - visible + i];
            float x = area.X + area.Width * i / Math.Max(1, 59);
            if (sample.HasValue) points.Add(new PointF(x, area.Bottom - (float)(sample.Value / max) * area.Height));
            else
            {
                if (points.Count > 1) { using var p = new Pen(SparkColor, 1.5f); g.DrawLines(p, points.ToArray()); }
                points.Clear();
                g.DrawLine(failPen, x, area.Bottom - 3, x, area.Bottom);
            }
        }
        if (points.Count > 1) { using var p = new Pen(SparkColor, 1.5f) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round }; g.DrawLines(p, points.ToArray()); }
    }
}

internal enum ReachState { None, Checking, Reachable, Unreachable, Route }

internal sealed class StatusTile : Panel
{
    private readonly Label caption = new() { AutoSize = false, AutoEllipsis = true, Font = new Font("Segoe UI", 8, FontStyle.Bold) };
    private readonly Label value = new() { AutoSize = false, AutoEllipsis = false, UseMnemonic = false, Font = new Font(Theme.MonoFamily, 12.5f, FontStyle.Bold) };
    private readonly ResultStrip result = new() { Font = new Font("Segoe UI", 8) };
    private readonly Button check = new() { Text = "", FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, TabStop = false };
    private Font? fittedFont;
    private TableLayoutPanel? inner;
    private readonly ToolTip tips = new();
    private readonly Button copy = new(){Text="",FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,TabStop=false};
    private Theme theme = new(true);
    private string target = "";
    private ReachState state;
    public string Target => target;
    public event Action<StatusTile, string>? CheckRequested;
    public event Action<StatusTile>? Copied;
    public StatusTile(string title, bool monitor)
    {
        Dock = DockStyle.Fill; Margin = new Padding(0, 0, 10, 10); Padding = new Padding(14, 8, 8, 6);
        BorderStyle = BorderStyle.None;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0), ColumnCount = 3, RowCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 26));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, monitor ? 26 : 0));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        caption.Text = title.ToUpperInvariant(); caption.Dock = DockStyle.Fill; caption.TextAlign = ContentAlignment.MiddleLeft;
        value.Text = "—"; value.Dock = DockStyle.Fill; value.TextAlign = ContentAlignment.MiddleLeft;
        result.Dock = DockStyle.Fill; result.Text = " ";
        layout.Controls.Add(caption,0,0);
        copy.Dock=DockStyle.Fill;copy.Margin=new Padding(0);copy.FlatAppearance.BorderSize=0;
        tips.SetToolTip(copy,"Копіювати значення");
        copy.Paint+=(_,e)=>
        {
            e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            UiIcons.Draw(e.Graphics,"copy",new Rectangle((copy.Width-16)/2,(copy.Height-16)/2,16,16),
                copy.Enabled?theme.Muted:theme.Border,2.1f);
        };
        copy.Click+=(_,_)=>
        {
            if(target=="—"||string.IsNullOrWhiteSpace(target))return;
            try{Clipboard.SetText(target);Copied?.Invoke(this);}catch(Exception){/* Clipboard may be locked */}
        };
        layout.Controls.Add(copy,1,0);
        if (monitor)
        {
            check.FlatAppearance.BorderSize = 0;
            check.AutoSize = false;check.Dock = DockStyle.Fill;
            check.Margin = new Padding(0,0,0,0);
            tips.SetToolTip(check,"Перевірити: Ping / Tracert");
            check.Paint += (_,e) =>
                UiIcons.Draw(e.Graphics,"pulse",new Rectangle((check.Width-16)/2,(check.Height-16)/2,16,16),
                    check.Enabled?theme.Accent:theme.Border,2.1f);
            check.Click += (_,_) => ShowChecks();
            layout.Controls.Add(check,2,0);
        }
        value.SizeChanged += (_,_) => FitValue();
        value.HandleCreated += (_,_) => FitValue();
        SizeChanged += (_,_) => FitValue();
        layout.SizeChanged += (_,_) => FitValue();
        layout.Controls.Add(value,0,1); layout.SetColumnSpan(value,3);
        layout.Controls.Add(result,0,2); layout.SetColumnSpan(result,3);
        inner = layout;
        Controls.Add(layout);
        foreach(Control c in layout.Controls) c.Margin = new Padding(0);
        SetTheme(theme);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var path = Gfx.RoundRect(new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), 8);
        using (var fill = new SolidBrush(theme.Input)) g.FillPath(fill, path);
        using (var border = new Pen(theme.Border)) g.DrawPath(border, path);
        // Accent stripe is lit only when the tile holds a value.
        var clip = g.Clip; g.SetClip(path, System.Drawing.Drawing2D.CombineMode.Intersect);
        using (var stripe = new SolidBrush(target != "" && target != "—" ? theme.Accent : theme.Border))
            g.FillRectangle(stripe, 0, 0, 4, Height);
        g.Clip = clip;
    }
    public void SetTheme(Theme t)
    {
        theme = t;BackColor = t.Card; // corners show the card colour, the rounded body is painted in OnPaint
        foreach(Control c in Controls) c.BackColor = t.Input;
        caption.BackColor = t.Input;caption.ForeColor = t.Muted;
        value.BackColor = t.Input;value.ForeColor = t.Foreground;
        result.BackColor = t.Input;
        check.BackColor = t.Input;check.ForeColor = t.Accent;Invalidate();
        copy.BackColor=t.Input;copy.ForeColor=t.Muted;
        UpdateResult();
    }
    public void SetValue(string text)
    {
        string actual = string.IsNullOrWhiteSpace(text) ? "—" : text;
        if (!string.Equals(target, actual, StringComparison.OrdinalIgnoreCase))
        {
            target = actual; state = ReachState.None; UpdateResult();
        }
        value.Text = actual; tips.SetToolTip(value,actual); FitValue();
        check.Enabled = actual != "—";
        copy.Enabled = actual != "—";
    }
    // Shrinks the monospace value until the whole address fits the tile (never "100.10...").
    private const float MaxValueSize = 12.5f, MinValueSize = 8.5f;
    // Largest monospace size at which this tile's text fits. Measured with the control's own Graphics
    // so the DPI matches what is drawn.
    public float BestSize()
    {
        if (!value.IsHandleCreated || string.IsNullOrEmpty(value.Text) || value.Text == "—") return MaxValueSize;
        int width = value.ClientSize.Width - 14; // safety margin: Label wraps by a few pixels earlier than TextRenderer measures
        if (width <= 8) return MaxValueSize;
        using var g = value.CreateGraphics();
        for (float size = MaxValueSize; size > MinValueSize; size -= 0.5f)
        {
            using var probe = new Font(Theme.MonoFamily, size, FontStyle.Bold);
            if (TextRenderer.MeasureText(g, value.Text, probe, new Size(int.MaxValue, 100),
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width <= width) return size;
        }
        return MinValueSize;
    }
    // All tiles share one size (set by the longest value) so the grid looks even.
    public void ApplySize(float size)
    {
        if (fittedFont != null && Math.Abs(fittedFont.Size - size) < 0.01f) return;
        var next = new Font(Theme.MonoFamily, size, FontStyle.Bold);
        var old = fittedFont; fittedFont = next; value.Font = next; old?.Dispose();
    }
    // Forces the inner layout to match the tile's final bounds before measuring.
    public void RefreshLayout() { PerformLayout(); inner?.PerformLayout(); }
    // Sizing is decided for all tiles together by MainForm.LayoutTiles (uniform font), never per tile.
    private void FitValue() { }
    public void SetReach(ReachState next) { state=next; UpdateResult(); }
    private void UpdateResult()
    {
        var (text, color) = state switch
        {
            ReachState.Checking => ("◌  Перевірка…",theme.Amber),
            ReachState.Reachable => ("●  Доступно",theme.Green),
            ReachState.Unreachable => ("●  Недоступно",theme.Red),
            ReachState.Route => ("●  Маршрут перевірено",theme.Muted),
            _ => (" ",theme.Muted)
        };
        if (live != null && live.Count > 0 && state == ReachState.None)
        {
            double? last = live[live.Count - 1];
            text = last.HasValue ? "●  " + Math.Round(last.Value) + " мс" : "●  немає відповіді";
            color = last.HasValue ? theme.Green : theme.Red;
        }
        result.Text=text;result.ForeColor=color;result.Samples = live;
        result.SparkColor = color; result.Invalidate();
    }
    // ---- live ping (graph) support, used by the gateway tile ----
    private IReadOnlyList<double?>? live;
    public bool SupportsLive { get; set; }
    public bool LiveEnabled { get; private set; }
    public event Action<StatusTile, bool>? LiveToggled;
    public void SetLive(IReadOnlyList<double?>? samples) { live = samples; UpdateResult(); }
    public void ResetLive() { LiveEnabled = false; live = null; UpdateResult(); }
    private void ShowChecks()
    {
        if (target == "—") return;
        var menu = new ContextMenuStrip { ShowImageMargin = false, BackColor = theme.Card, ForeColor = theme.Foreground };
        menu.Renderer = new FlatMenuRenderer(theme);
        menu.Items.Add("Ping — перевірити доступність",null,(_,_)=> CheckRequested?.Invoke(this,"ping"));
        menu.Items.Add("Tracert — маршрут до адреси",null,(_,_)=> CheckRequested?.Invoke(this,"tracert"));
        if (SupportsLive)
        {
            menu.Items.Add(new ToolStripSeparator());
            var liveItem = new ToolStripMenuItem("Живий ping (графік)") { Checked = LiveEnabled, CheckOnClick = false };
            liveItem.Click += (_, _) =>
            {
                LiveEnabled = !LiveEnabled;
                if (!LiveEnabled) { live = null; UpdateResult(); }
                LiveToggled?.Invoke(this, LiveEnabled);
            };
            menu.Items.Add(liveItem);
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Скинути результат",null,(_,_)=>SetReach(ReachState.None));
        // A synchronous Dispose in Closed causes ContextMenuStrip.SetVisibleCore to crash.
        menu.Closed += (_,_)=>
        {
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke((MethodInvoker)(() => menu.Dispose()));
        };
        menu.Show(check,new Point(0,check.Height));
    }
}

// Theme-painted progress bar avoids the native bright green/white themed control.
internal sealed class AccentProgressBar : Control
{
    private readonly Theme theme;
    private int min,max=100,val;
    public AccentProgressBar(Theme theme)
    {
        this.theme=theme;DoubleBuffered=true;Height=15;
        BackColor=theme.Input;
    }
    public int Minimum {get=>min;set{min=Math.Max(0,value);if(max<min)max=min;if(val<min)val=min;Invalidate();}}
    public int Maximum {get=>max;set{max=Math.Max(min,value);if(val>max)val=max;Invalidate();}}
    public int Value {get=>val;set{val=Math.Clamp(value,min,max);Invalidate();}}
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var background=new SolidBrush(theme.Input);
        using var fill=new SolidBrush(theme.Accent);
        var bar=new Rectangle(0,Math.Max(0,(Height-12)/2),Math.Max(1,Width-1),12);
        e.Graphics.FillRectangle(background,bar);
        double fraction=max==min?0:(double)(val-min)/(max-min);
        if(fraction>0)e.Graphics.FillRectangle(fill,new Rectangle(bar.Left,bar.Top,Math.Max(1,(int)Math.Round(bar.Width*fraction)),bar.Height));
    }
}
