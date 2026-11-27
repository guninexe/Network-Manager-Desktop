using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

// Compare snapshots only inside the active ProfileWorkspace. Users select dates explicitly;
// there is no dependency on DataGridView Ctrl+click / multiselect state.
internal sealed class ScanComparisonForm : Form
{
    private readonly Theme theme;
    private readonly List<ScanRecord> records;
    private readonly ComboBox older = new(), newer = new();
    private readonly Label summary = new(), caution = new();
    private readonly DataGridView differences = new();

    public ScanComparisonForm(string profileName, IEnumerable<ScanRecord> history, Theme palette)
    {
        theme = palette;
        records = history.Where(r => r.Status == "Завершено")
            .OrderByDescending(r => r.StartedUtc).ToList();
        Text = "Порівняння сканувань — " + profileName;
        ClientSize = new Size(1080, 680);
        MinimumSize = new Size(760, 470);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = theme.Background;
        ForeColor = theme.Foreground;
        Font = new Font("Segoe UI", 10);
        WinTitlebar.Apply(this, theme.Dark);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14),
            ColumnCount = 1, RowCount = 4, BackColor = theme.Background };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 89));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var selectors = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2 };
        selectors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        selectors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        selectors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 8));
        selectors.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        selectors.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(selectors, 0, 0);
        selectors.Controls.Add(new Label { Text = "ПОПЕРЕДНЄ СКАНУВАННЯ", Dock = DockStyle.Fill,
            ForeColor = theme.Muted, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        selectors.Controls.Add(new Label { Text = "НАСТУПНЕ СКАНУВАННЯ", Dock = DockStyle.Fill,
            ForeColor = theme.Muted, TextAlign = ContentAlignment.MiddleLeft }, 1, 0);
        SetupSelector(older);
        SetupSelector(newer);
        selectors.Controls.Add(older, 0, 1);
        selectors.Controls.Add(newer, 1, 1);
        older.SelectedIndexChanged += (_, _) => Recompare();
        newer.SelectedIndexChanged += (_, _) => Recompare();

        summary.Dock = DockStyle.Fill;
        summary.ForeColor = theme.Foreground;
        summary.Font = new Font("Segoe UI", 11, FontStyle.Bold);
        summary.TextAlign = ContentAlignment.MiddleLeft;
        root.Controls.Add(summary, 0, 1);
        caution.Dock = DockStyle.Fill;
        caution.ForeColor = theme.Muted;
        caution.TextAlign = ContentAlignment.MiddleLeft;
        root.Controls.Add(caution, 0, 2);

        StyledGrid.Apply(differences, theme);
        differences.Dock = DockStyle.Fill;
        differences.ReadOnly = true;
        differences.AllowUserToAddRows = false;
        differences.AllowUserToDeleteRows = false;
        differences.RowHeadersVisible = false;
        differences.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        differences.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        differences.Columns.Add(new DataGridViewTextBoxColumn { Name = "Change", HeaderText = "Зміна", FillWeight = 15 });
        differences.Columns.Add(new DataGridViewTextBoxColumn { Name = "Ip", HeaderText = "IPv4 (раніше → тепер)", FillWeight = 31 });
        differences.Columns.Add(new DataGridViewTextBoxColumn { Name = "Device", HeaderText = "Назва / MAC", FillWeight = 32 });
        differences.Columns.Add(new DataGridViewTextBoxColumn { Name = "Details", HeaderText = "Деталі", FillWeight = 65 });
        root.Controls.Add(differences, 0, 3);

        foreach (ScanRecord scan in records)
        {
            older.Items.Add(new RunChoice(scan));
            newer.Items.Add(new RunChoice(scan));
        }
        if (records.Count >= 2)
        {
            older.SelectedIndex = 1;  // Second newest -> oldest snapshot.
            newer.SelectedIndex = 0;  // Most recent -> newest snapshot.
        }
        else
        {
            summary.Text = "Потрібно щонайменше два завершені сканування цього профілю.";
            caution.Text = "Скасовувані або незавершені сканування не використовуються для порівняння.";
        }
    }

    private void SetupSelector(ComboBox selector)
    {
        selector.Dock = DockStyle.Fill;
        selector.DropDownStyle = ComboBoxStyle.DropDownList;
        selector.FlatStyle = FlatStyle.Flat;
        selector.BackColor = theme.Input;
        selector.ForeColor = theme.Foreground;
        selector.Margin = new Padding(0, 5, 12, 9);
    }

    private sealed class RunChoice
    {
        public ScanRecord Scan { get; }
        public RunChoice(ScanRecord run) => Scan = run;
        public override string ToString() => $"{Scan.StartedUtc.ToLocalTime():dd.MM.yyyy HH:mm:ss} · {Scan.Mode} · {Scan.Devices.Count} пристр.";
    }

    private static uint? IpNumber(string value)
    {
        if (!IPAddress.TryParse(value, out var address) || address.AddressFamily != AddressFamily.InterNetwork)
            return null;
        byte[] b = address.GetAddressBytes();
        return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
    }

    private static bool InRange(string ip, ScanRecord run)
    {
        uint? number = IpNumber(ip), first = IpNumber(run.RangeStart), last = IpNumber(run.RangeEnd);
        return number.HasValue && first.HasValue && last.HasValue &&
            number.Value >= first.Value && number.Value <= last.Value;
    }

    private static string NormMac(string mac) =>
        new string((mac ?? "").Where(Uri.IsHexDigit).Select(char.ToUpperInvariant).ToArray());

    private static bool SameDevice(DiscoveredDevice old, DiscoveredDevice current)
    {
        string a = NormMac(old.Mac), b = NormMac(current.Mac);
        if (a.Length == 12 && b.Length == 12) return a == b;
        // With no MAC on one side, only a matching IP is evidence of sameness.
        return string.Equals(old.IPv4, current.IPv4, StringComparison.OrdinalIgnoreCase);
    }

    private static string Services(DiscoveredDevice device) => string.Join(", ",
        (device.Ports ?? new List<int>()).Distinct().OrderBy(p => p));

    private static string Difference(DiscoveredDevice a, DiscoveredDevice b)
    {
        var changes = new List<string>();
        if (a.IPv4 != b.IPv4) changes.Add("IPv4: " + a.IPv4 + " → " + b.IPv4);
        if (!string.Equals(a.Hostname, b.Hostname, StringComparison.OrdinalIgnoreCase))
            changes.Add("Hostname: " + a.Hostname + " → " + b.Hostname);
        if (!string.Equals(NormMac(a.Mac), NormMac(b.Mac), StringComparison.OrdinalIgnoreCase))
            changes.Add("MAC: " + (a.Mac.Length == 0 ? "—" : a.Mac) + " → " + (b.Mac.Length == 0 ? "—" : b.Mac));
        if (Services(a) != Services(b)) changes.Add("Порти: " + Services(a) + " → " + Services(b));
        return string.Join("; ", changes);
    }

    private void Recompare()
    {
        if (older.SelectedItem is not RunChoice start || newer.SelectedItem is not RunChoice end)
            return;
        differences.Rows.Clear();
        ScanRecord before = start.Scan, after = end.Scan;
        if (before.Id == after.Id)
        {
            summary.Text = "Вибери два різні сканування.";
            caution.Text = "Для порівняння потрібні результати двох запусків.";
            return;
        }
        if (before.StartedUtc > after.StartedUtc)
        {
            (before, after) = (after, before);
        }
        bool sameRange = before.RangeStart == after.RangeStart && before.RangeEnd == after.RangeEnd;
        bool sameMode = before.Mode == after.Mode;
        caution.Text = (sameRange ? "" : "Увага: діапазони різні; відсутність поза новим діапазоном не оцінюється.  ") +
            (sameMode ? "" : "Методи сканування відрізняються; результати портів можуть бути непорівнюваними.  ") +
            "«Не виявлено» не означає, що пристрій вимкнений.";

        var unmatched = new List<DiscoveredDevice>(after.Devices ?? new List<DiscoveredDevice>());
        var lines = new List<(string Status, string IP, string Name, string Details)>();
        int added = 0, changed = 0, missed = 0;
        foreach (var previous in before.Devices ?? new List<DiscoveredDevice>())
        {
            var current = unmatched.FirstOrDefault(d => SameDevice(previous, d));
            if (current != null)
            {
                unmatched.Remove(current);
                string delta = Difference(previous, current);
                if (delta.Length > 0)
                {
                    changed++;
                    lines.Add(("Змінено", previous.IPv4 == current.IPv4 ? current.IPv4 : previous.IPv4 + " → " + current.IPv4,
                        current.DisplayName + "  " + (current.Mac ?? ""), delta));
                }
            }
            else if (InRange(previous.IPv4, after))
            {
                missed++;
                lines.Add(("Не виявлено", previous.IPv4, previous.DisplayName + "  " + (previous.Mac ?? ""),
                    "Відсутній у наступному результаті; перевір доступність вручну"));
            }
        }
        foreach (var current in unmatched)
        {
            if (!InRange(current.IPv4, before))
            {
                lines.Add(("Новий діапазон", current.IPv4, current.DisplayName, "Адреса не входила до попереднього діапазону"));
                continue;
            }
            added++;
            lines.Add(("Новий", current.IPv4, current.DisplayName + "  " + (current.Mac ?? ""),
                "Виявлений у наступному скануванні; порти: " + Services(current)));
        }
        foreach (var line in lines.OrderBy(x => IpNumber(x.IP.Split(' ')[0]) ?? uint.MaxValue))
            differences.Rows.Add(line.Status, line.IP, line.Name, line.Details);
        summary.Text = $"Нових: {added}    Змінено: {changed}    Не виявлено: {missed}    Разом відмінностей: {lines.Count}";
        if (lines.Count == 0) summary.Text += "    •    Відмінностей не знайдено";
    }
}
