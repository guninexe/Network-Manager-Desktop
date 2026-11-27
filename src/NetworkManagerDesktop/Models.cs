using System;
using System.Collections.Generic;
using System.Drawing;
using System.Net;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace NetworkManagerDesktop;

public sealed class IpProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public bool Archived { get; set; }
    public string Group { get; set; } = "";
    // Folder membership uses a stable ID, never a visible name. The legacy
    // Group field is retained for migrating existing profiles.
    public string GroupId { get; set; } = "";
    // The default management device is a reference into this profile's registry.
    public string PrimaryDeviceId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string Mask { get; set; } = "255.255.255.0";
    public string Gateway { get; set; } = "";
    public string Dns1 { get; set; } = "";
    public string Dns2 { get; set; } = "";
    public string Icon { get; set; } = "circle";
    public string Color { get; set; } = "#57A2FF";
    public bool Favorite { get; set; }
    // Stable user-defined order within Favorites or Other profiles. Legacy files default to original order.
    public int SortOrder { get; set; } = int.MaxValue;
    public int FavoriteOrder { get; set; } = int.MaxValue;
}

internal sealed class ProfileGroup
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Icon { get; set; } = "network";
    public string Color { get; set; } = "#57A2FF";
    public int SortOrder { get; set; }
    public bool Expanded { get; set; } = true;
}

internal sealed class UiPreferences
{
    public bool DarkMode { get; set; } = true;
    // "" = use DarkMode, "system" = follow the Windows app theme.
    public string ThemeMode { get; set; } = "";
    public bool TrayEnabled { get; set; } = true;
    public string SelectedAdapterId { get; set; } = "";
    public string AccentHex { get; set; } = "#4990F4";
    public bool TransparencyEnabled { get; set; } = false;
    public double WindowOpacity { get; set; } = 0.97;
    public bool HasWindowPlacement { get; set; }
    public int WindowLeft { get; set; }
    public int WindowTop { get; set; }
    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }
    public bool FavoritesExpanded { get; set; } = true;
    public bool UngroupedExpanded { get; set; } = true;
}

public sealed class AdapterInfo
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Type { get; init; } = "";
    public bool Connected { get; init; }
    public override string ToString() => $"{Name}  ·  {Type}";
}

public sealed class NetworkSnapshot
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public bool Connected { get; init; }
    public bool? Dhcp { get; init; }
    public bool Mixed { get; init; }
    public string IPv4 { get; init; } = "";
    public string Mask { get; init; } = "";
    public string Gateway { get; init; } = "";
    public string Dns1 { get; init; } = "";
    public string Dns2 { get; init; } = "";
    public string Mac { get; init; } = "";
    public int AddressCount { get; init; }

    public static NetworkSnapshot? Read(string id)
    {
        var ni = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.Id == id);
        if (ni == null) return null;
        var props = ni.GetIPProperties();
        var v4 = props.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).ToArray();
        var manual = v4.Where(a => a.PrefixOrigin == PrefixOrigin.Manual && !IsApipa(a.Address)).ToArray();
        var primary = manual.FirstOrDefault()
            ?? v4.FirstOrDefault(a => a.PrefixOrigin == PrefixOrigin.Dhcp)
            ?? v4.FirstOrDefault(a => !IsApipa(a.Address))
            ?? v4.FirstOrDefault();
        var ipv4 = props.GetIPv4Properties();
        bool? dhcp = ipv4 == null ? null : manual.Length > 0 ? false : ipv4.IsDhcpEnabled;
        var dns = props.DnsAddresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.ToString()).ToArray();
        return new NetworkSnapshot
        {
            Id = ni.Id,
            Name = ni.Name,
            Connected = ni.OperationalStatus == OperationalStatus.Up,
            Dhcp = dhcp,
            Mixed = ipv4?.IsDhcpEnabled == true && manual.Length > 0,
            IPv4 = primary?.Address.ToString() ?? "",
            Mask = primary?.IPv4Mask?.ToString() ?? "",
            Gateway = props.GatewayAddresses.FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "",
            Dns1 = dns.ElementAtOrDefault(0) ?? "",
            Dns2 = dns.ElementAtOrDefault(1) ?? "",
            Mac = string.Join(":", ni.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2"))),
            AddressCount = v4.Length
        };
    }

    private static bool IsApipa(IPAddress a)
    {
        byte[] b = a.GetAddressBytes();
        return b.Length == 4 && b[0] == 169 && b[1] == 254;
    }
}

internal static class ProfileRules
{
    // IPAddress.TryParse("1") accepts short/integer notation (0.0.0.1).
    // Profile editor requires exactly four decimal octets to avoid accidental misconfiguration.
    private static bool V4(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var parts = value.Split('.');
        if (parts.Length != 4) return false;
        foreach (string part in parts)
        {
            if (part.Length is < 1 or > 3) return false;
            if (part.Length > 1 && part[0] == '0') return false;
            foreach (char c in part) if (c < '0' || c > '9') return false;
            if (!byte.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _)) return false;
        }
        return true;
    }
    private static bool Mask(string value)
    {
        if (!V4(value)) return false;
        var b = IPAddress.Parse(value).GetAddressBytes();
        uint n = ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        uint inverted = ~n;
        return n != 0 && (inverted & (inverted + 1)) == 0;
    }
    public static bool Validate(IpProfile p, out string error)
    {
        error = "";
        if (string.IsNullOrWhiteSpace(p.Name)) error = "Вкажи назву профілю.";
        else if (!V4(p.Address)) error = "IPv4 має складатися з 4 чисел від 0 до 255 (наприклад, 192.168.88.10).";
        else if (!Mask(p.Mask)) error = "Некоректна маска підмережі.";
        else if (p.Gateway.Length > 0 && !V4(p.Gateway)) error = "Некоректна адреса шлюзу.";
        else if (p.Dns1.Length > 0 && !V4(p.Dns1)) error = "Некоректний DNS 1.";
        else if (p.Dns2.Length > 0 && (!V4(p.Dns2) || p.Dns1.Length == 0)) error = "DNS 2 потребує DNS 1.";
        return error.Length == 0;
    }
    public static bool IsActive(IpProfile p, NetworkSnapshot? snapshot)
    {
        if (snapshot?.Dhcp != false || snapshot.IPv4 != p.Address || snapshot.Mask != p.Mask) return false;
        if (p.Gateway.Length > 0 && p.Gateway != snapshot.Gateway) return false;
        if (p.Dns1.Length > 0 && p.Dns1 != snapshot.Dns1) return false;
        if (p.Dns2.Length > 0 && p.Dns2 != snapshot.Dns2) return false;
        return true;
    }
    public static Color ParseColor(string? hex)
    {
        try { return ColorTranslator.FromHtml(hex ?? "#57A2FF"); }
        catch { return Color.FromArgb(87, 162, 255); }
    }
}
