using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace NetworkManagerDesktop;

internal static class DeviceTypes
{
    internal static readonly (string Key,string Label)[] Choices={
        ("auto","Автоматично / невідомо"),("router","Маршрутизатор"),
        ("switch","Комутатор"),("wifi","Wi-Fi / точка доступу"),
        ("server","Сервер"),("nas","NAS"),("desktop","Комп'ютер"),
        ("laptop","Ноутбук"),("printer","Принтер"),("camera","IP-камера"),
        ("phone","IP-телефон"),("firewall","Firewall"),("antenna","Радіоміст")};
    public static string Label(string type)=>Choices.FirstOrDefault(x=>x.Key==type).Label??"Невідомо";
    public static string Resolve(DiscoveredDevice d)
    {
        if(!string.IsNullOrWhiteSpace(d.DeviceType)&&d.DeviceType!="auto"&&Choices.Any(c=>c.Key==d.DeviceType))return d.DeviceType;
        // These are only hints; unknown devices remain generic rather than misidentified.
        if(d.Ports.Contains(8291))return "router";
        if(d.Ports.Contains(3389))return "desktop";
        if(d.Ports.Contains(9100))return "printer";
        if(d.Ports.Contains(554))return "camera";
        return "network";
    }
    // Every device class has its own colour, so a long table can be scanned by eye.
    public static Color ColorFor(string key,Color accent)=>key switch
    {
        "router" or "switch" or "firewall"=>accent,
        "wifi" or "antenna"=>Color.FromArgb(96,165,250),
        "server" or "nas"=>Color.FromArgb(167,139,250),
        "desktop" or "laptop"=>Color.FromArgb(74,222,128),
        "printer"=>Color.FromArgb(251,191,36),
        "camera"=>Color.FromArgb(248,113,113),
        "phone"=>Color.FromArgb(244,114,182),
        _=>Color.FromArgb(139,155,173)
    };
    public static Bitmap Draw(string key,Color color)
    {
        var bitmap=new Bitmap(30,30);
        using(var g=Graphics.FromImage(bitmap))IconPainter.Paint(g,key,color,new Rectangle(4,4,22,22));
        return bitmap;
    }
}
