using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

internal sealed record PaletteCommand(string Title, string Hint, Action Run);

// Ctrl+K: type a few letters, press Enter. Applies profiles and runs the main actions without the mouse.
internal sealed class CommandPalette : Form
{
    private readonly Theme theme;
    private readonly List<PaletteCommand> all;
    private readonly List<PaletteCommand> shown = new();
    private readonly TextBox input = new() { BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 12f) };
    private readonly ListBox list = new() { BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false, ItemHeight = 34 };
    private PaletteCommand? chosen;
    private static readonly Font TitleFont = new("Segoe UI", 10f);
    private static readonly Font HintFont = new("Segoe UI", 8.5f);

    public CommandPalette(Theme theme, IEnumerable<PaletteCommand> commands)
    {
        this.theme = theme; all = commands.ToList();
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; KeyPreview = true; Size = new Size(560, 380);
        BackColor = theme.Border; Padding = new Padding(1);
        var inner = new Panel { Dock = DockStyle.Fill, BackColor = theme.Card, Padding = new Padding(16, 14, 16, 8) };
        Controls.Add(inner);
        input.BackColor = theme.Card; input.ForeColor = theme.Foreground; input.Dock = DockStyle.Top;
        input.PlaceholderText = "Команда або назва профілю…";
        var line = new Panel { Dock = DockStyle.Top, Height = 12, BackColor = theme.Card };
        list.Dock = DockStyle.Fill; list.BackColor = theme.Card; list.ForeColor = theme.Foreground;
        inner.Controls.Add(list); inner.Controls.Add(line); inner.Controls.Add(input);
        Perf.Buffer(this);
        input.TextChanged += (_, _) => Filter();
        list.DrawItem += DrawItem;
        list.MouseDoubleClick += (_, _) => Accept();
        list.MouseClick += (_, e) => { int i = list.IndexFromPoint(e.Location); if (i >= 0) { list.SelectedIndex = i; Accept(); } };
        Deactivate += (_, _) => { if (chosen == null) Close(); };
        Filter();
    }
    public PaletteCommand? Chosen => chosen;
    protected override void OnShown(EventArgs e) { base.OnShown(e); input.Focus(); }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape: Close(); return true;
            case Keys.Enter: Accept(); return true;
            case Keys.Down: MoveSelection(1); return true;
            case Keys.Up: MoveSelection(-1); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    private void MoveSelection(int delta)
    {
        if (shown.Count == 0) return;
        list.SelectedIndex = Math.Clamp(list.SelectedIndex + delta, 0, shown.Count - 1);
    }
    private void Accept()
    {
        if (list.SelectedIndex < 0 || list.SelectedIndex >= shown.Count) return;
        chosen = shown[list.SelectedIndex]; Close();
    }
    private void Filter()
    {
        string q = input.Text.Trim();
        shown.Clear();
        shown.AddRange(q.Length == 0 ? all : all.Where(c => c.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                                                        c.Hint.Contains(q, StringComparison.CurrentCultureIgnoreCase)));
        list.BeginUpdate(); list.Items.Clear();
        foreach (var c in shown) list.Items.Add(c.Title);
        list.EndUpdate();
        if (shown.Count > 0) list.SelectedIndex = 0;
    }
    private void DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= shown.Count) return;
        var cmd = shown[e.Index];
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(selected ? theme.Selected : theme.Card)) e.Graphics.FillRectangle(back, e.Bounds);
        if (selected) using (var bar = new SolidBrush(theme.Accent)) e.Graphics.FillRectangle(bar, e.Bounds.X, e.Bounds.Y, 3, e.Bounds.Height);
        var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        int hintWidth = 170;
        TextRenderer.DrawText(e.Graphics, cmd.Title, TitleFont, new Rectangle(e.Bounds.X + 12, e.Bounds.Y, e.Bounds.Width - hintWidth - 24, e.Bounds.Height), theme.Foreground, flags);
        TextRenderer.DrawText(e.Graphics, cmd.Hint, HintFont, new Rectangle(e.Bounds.Right - hintWidth - 8, e.Bounds.Y, hintWidth, e.Bounds.Height), theme.Muted,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}
