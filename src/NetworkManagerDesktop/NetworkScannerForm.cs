using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

internal sealed class NetworkScannerForm : Form
{
    // Hosts behind a firewall may drop ICMP and every probed port, but on the local subnet
    // they still answer ARP. SendARP also returns the MAC without parsing locale-dependent arp.exe text.
    [DllImport("iphlpapi.dll",ExactSpelling=true)]
    private static extern int SendARP(uint destIp,uint srcIp,byte[] mac,ref int macLength);
    private static IPAddress? arpLocalIp;
    private static uint arpMask;
    private static string? ArpLookup(IPAddress ip)
    {
        var local=arpLocalIp;
        if(local==null||arpMask==0||ip.Equals(local))return null;
        if((Number(ip)&arpMask)!=(Number(local)&arpMask))return null;
        try
        {
            var mac=new byte[6];int length=mac.Length;
            int rc=SendARP(BitConverter.ToUInt32(ip.GetAddressBytes(),0),BitConverter.ToUInt32(local.GetAddressBytes(),0),mac,ref length);
            return rc==0&&length==6?string.Join(":",mac.Select(b=>b.ToString("X2"))):null;
        }
        catch(Exception){return null;}
    }
    private readonly Theme theme;
    private readonly ProfileWorkspace workspace;
    private readonly IpProfile profile;
    private readonly string adapterId;
    private readonly NetworkSnapshot? snapshot;
    private readonly OuiDatabase vendors;
    private readonly ScannerOptions options;
    private readonly Dictionary<string,DiscoveredDevice> hosts=new(StringComparer.OrdinalIgnoreCase);
    private List<DiscoveredDevice> registry;
    private readonly TextBox from=new(),to=new(),ports=new();
    private readonly TextBox timeout=new(),workers=new();
    private RadioButton quick=new(),advanced=new();
    private CheckBox ping=new(),names=new(),mac=new(),vendor=new();
    private readonly DataGridView grid=new();
    private readonly AccentProgressBar progress;
    private readonly SubnetMap subnetMap=new(){Dock=DockStyle.Fill,Margin=new Padding(0,10,0,4)};
    private readonly RadarSpinner radar=new(){Margin=new Padding(0,5,4,5)};
    private uint mapBegin;
    private readonly TextBox filter=new();
    private readonly CheckBox onlyPing=new(),onlyWeb=new(),onlySsh=new(),onlyVendor=new(),onlyNamed=new();
    private readonly Dictionary<string,Bitmap> typeImages=new();
    private Button importOui=null!,presetsButton=null!;
    private Label status=new(),details=new(),heading=new();
    private Label rangeOrigin=null!;
    private string automaticFrom="",automaticTo="";
    private string automaticSource="";
    private readonly FlowLayoutPanel actions=new();
    private readonly Panel advancedPanel=new();
    private Button start=null!,cancel=null!,export=null!,saveDevice=null!,rename=null!;
    private CancellationTokenSource? stop;
    private int completed,total;
    private const int MaxHosts=1024;
    private bool updating;
    private bool closingWhenStopped;
    private bool acceptingProgress;
    private DateTime started;
    public NetworkScannerForm(string adapterId,NetworkSnapshot? snapshot,Theme theme,IpProfile profile,string dataRoot)
    {
        this.adapterId=adapterId;this.snapshot=snapshot;this.theme=theme;this.profile=profile;
        progress=new AccentProgressBar(theme);
        workspace=new ProfileWorkspace(dataRoot,profile.Id);vendors=new OuiDatabase(dataRoot);
        options=workspace.Options();registry=workspace.Devices();
        Text="Network Scanner — "+profile.Name;ClientSize=new Size(1280,760);
        MinimumSize=new Size(990,610);StartPosition=FormStartPosition.CenterParent;
        Font=new Font("Segoe UI",9.5f);BackColor=theme.Background;ForeColor=theme.Foreground;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)??SystemIcons.Application;
        WinTitlebar.Apply(this,theme.Dark);
        // DHCP: current adapter IPv4/mask. Static: selected profile IPv4/mask.
        // A DHCP address is not the same as the DHCP server's lease-pool boundaries.
        var suggested=SuggestAutoRange(profile,snapshot);
        automaticFrom=suggested.Start;
        automaticTo=suggested.End;
        automaticSource=suggested.Source;
        from.Text=automaticFrom;
        to.Text=automaticTo;
        Build();Perf.Buffer(this);
        RefreshRangeOrigin();
        FormClosed+=(_,_)=>{foreach(var image in typeImages.Values)image.Dispose();};
        FormClosing+=(_,e)=>
        {
            if(stop!=null)
            {
                e.Cancel=true;closingWhenStopped=true;stop.Cancel();
                status.Text="Скасовуємо сканування перед закриттям…";
            }
        };
    }
    private static Label L(string s,Theme t,int size=9,bool bold=false)=>new(){Text=s,ForeColor=t.Foreground,
        AutoEllipsis=true,AutoSize=false,TextAlign=ContentAlignment.MiddleLeft,
        Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),Margin=new Padding(0)};
    private Button B(string text,bool primary=false,int width=110)
    {
        var b=new Button{Text=text,Width=width,Height=34,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
            BackColor=primary?theme.Accent:theme.Input,ForeColor=primary?theme.OnAccent:theme.Foreground,
            Margin=new Padding(0,1,8,0)};b.FlatAppearance.BorderSize=0;return b;
    }
    private void StyleText(TextBox b){b.BackColor=theme.Input;b.ForeColor=theme.Foreground;b.BorderStyle=BorderStyle.FixedSingle;b.Width=143;b.Height=28;}
    private void Build()
    {
        var root=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(14)};
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,56));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,options.Advanced?230:145));
        root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
        Controls.Add(root);
        heading=L($"СКАНЕР МЕРЕЖІ   •   {profile.Name}    •   {snapshot?.Name??"Адаптер не визначено"}",theme,13,true);
        heading.Dock=DockStyle.Fill;root.Controls.Add(heading,0,0);
        var config=new Panel{Dock=DockStyle.Fill,Padding=new Padding(13,10,13,7),BackColor=theme.Card,Margin=new Padding(0,0,0,8)};
        root.Controls.Add(config,0,1);
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,52));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,45));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));config.Controls.Add(layout);
        var modeRow=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true,AutoScroll=false};
        quick=new RadioButton{Text="Швидке (Ping, MAC, назва, HTTP/HTTPS)",AutoSize=true,Checked=!options.Advanced,ForeColor=theme.Foreground,Margin=new Padding(0,8,20,0)};
        advanced=new RadioButton{Text="Розширене",AutoSize=true,Checked=options.Advanced,ForeColor=theme.Foreground,Margin=new Padding(0,8,0,0)};
        quick.CheckedChanged+=(_,_)=>
        {
            advancedPanel.Visible=!quick.Checked;
            root.RowStyles[1].Height=quick.Checked?145:230;
        };
        modeRow.Controls.Add(quick);modeRow.Controls.Add(advanced);
        rangeOrigin=L("",theme,9);
        rangeOrigin.AutoSize=true;rangeOrigin.ForeColor=theme.Muted;
        rangeOrigin.Margin=new Padding(24,9,0,0);
        modeRow.Controls.Add(rangeOrigin);
        var capInfo=L($"Ліміт: {MaxHosts} IP",theme,9);
        capInfo.ForeColor=theme.Muted;
        capInfo.Margin=new Padding(12,10,0,0);
        modeRow.Controls.Add(capInfo);
        layout.Controls.Add(modeRow,0,0);
        var row=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
        row.Controls.Add(L("Від",theme));row.Controls[^1].Width=31;row.Controls[^1].Height=31;
        StyleText(from);row.Controls.Add(from);
        row.Controls.Add(L("  До",theme));row.Controls[^1].Width=46;row.Controls[^1].Height=31;
        StyleText(to);row.Controls.Add(to);
        from.TextChanged+=(_,_)=>RefreshRangeOrigin();
        to.TextChanged+=(_,_)=>RefreshRangeOrigin();
        start=B("▶  Сканувати",true,135);start.Click+=async(_,_)=>await StartAsync();row.Controls.Add(start);
        cancel=B("■  Зупинити",false,121);cancel.Enabled=false;cancel.Click+=(_,_)=>stop?.Cancel();row.Controls.Add(cancel);
        export=B("Експорт CSV",false,118);export.Click+=(_,_)=>Export();row.Controls.Add(export);
        layout.Controls.Add(row,0,1);
        advancedPanel.Dock=DockStyle.Fill;advancedPanel.BackColor=theme.Card;layout.Controls.Add(advancedPanel,0,2);
        // Wrap the controls instead of creating a light native horizontal scrollbar.
        var extras=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true,AutoScroll=false,
            FlowDirection=FlowDirection.LeftToRight,BackColor=theme.Card,Margin=new Padding(0)};
        advancedPanel.Controls.Add(extras);
        ping=new CheckBox{Text="Ping",Checked=options.Ping,AutoSize=true,ForeColor=theme.Foreground,Margin=new Padding(0,7,12,0)};
        names=new CheckBox{Text="DNS",Checked=options.Hostnames,AutoSize=true,ForeColor=theme.Foreground,Margin=new Padding(0,7,12,0)};
        mac=new CheckBox{Text="MAC",Checked=options.Mac,AutoSize=true,ForeColor=theme.Foreground,Margin=new Padding(0,7,12,0)};
        vendor=new CheckBox{Text="Vendor",Checked=options.Vendor,AutoSize=true,ForeColor=theme.Foreground,Margin=new Padding(0,7,12,0)};
        foreach(var c in new[]{ping,names,mac,vendor})extras.Controls.Add(c);
        extras.Controls.Add(L("Порти:",theme));extras.Controls[^1].Width=63;extras.Controls[^1].Height=30;
        StyleText(ports);ports.Text=options.Ports;ports.Width=215;extras.Controls.Add(ports);
        extras.Controls.Add(L("Тайм-аут:",theme));extras.Controls[^1].Width=84;extras.Controls[^1].Height=30;
        StyleText(timeout);timeout.Text=Math.Clamp(options.TimeoutMs,150,5000).ToString();
        timeout.Width=74;extras.Controls.Add(timeout);
        extras.Controls.Add(L("Потоки:",theme));extras.Controls[^1].Width=65;extras.Controls[^1].Height=30;
        StyleText(workers);workers.Text=Math.Clamp(options.Workers,1,64).ToString();
        workers.Width=55;extras.Controls.Add(workers);
        importOui=B("Імпорт OUI",false,118);
        importOui.Click+=(_,_)=>ImportOui();
        extras.Controls.Add(importOui);
        presetsButton=B("Шаблони ▾",false,115);
        presetsButton.Click+=(_,_)=>ShowPresets();
        extras.Controls.Add(presetsButton);
        advancedPanel.Visible=options.Advanced;
        var main=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};
        main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,68));main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,32));
        root.Controls.Add(main,0,2);
        var gridHost=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=new Padding(0)};
        gridHost.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
        gridHost.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
        gridHost.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var searchRow=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0,0,0,5)};
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,75));
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        searchRow.Controls.Add(L("Пошук:",theme),0,0);
        StyleText(filter);filter.Dock=DockStyle.Fill;filter.Margin=new Padding(0,4,6,5);
        filter.PlaceholderText="IP, назва, MAC, виробник, порт або примітка";
        filter.TextChanged+=(_,_)=>RefreshRows();searchRow.Controls.Add(filter,1,0);
        gridHost.Controls.Add(searchRow,0,0);
        var quickFilterBar=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.LeftToRight,
            WrapContents=false,BackColor=theme.Background,AutoScroll=false,Margin=new Padding(0,0,0,4)};
        void AddQuickFilter(CheckBox b,string caption)
        {
            b.Text=caption;b.AutoSize=true;b.ForeColor=theme.Foreground;b.BackColor=theme.Background;
            b.Margin=new Padding(0,3,16,0);b.CheckedChanged+=(_,_)=>RefreshRows();
            quickFilterBar.Controls.Add(b);
        }
        AddQuickFilter(onlyPing,"Ping");AddQuickFilter(onlyWeb,"Web");
        AddQuickFilter(onlySsh,"SSH");AddQuickFilter(onlyVendor,"Виробник");
        AddQuickFilter(onlyNamed,"Власна назва");
        gridHost.Controls.Add(quickFilterBar,0,1);
        SetupGrid();gridHost.Controls.Add(grid,0,2);main.Controls.Add(gridHost,0,0);
        var side=new Panel{Dock=DockStyle.Fill,BackColor=theme.Card,Padding=new Padding(14),Margin=new Padding(9,0,0,0)};
        main.Controls.Add(side,1,0);
        var sideLayout=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=4,ColumnCount=1};
        sideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
        sideLayout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        sideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,150));
        sideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,104));
        subnetMap.SetTheme(theme);
        subnetMap.CellClicked+=SelectMapCell;
        var title=L("ІНФОРМАЦІЯ ПРО ПРИСТРІЙ",theme,10,true);title.Dock=DockStyle.Fill;sideLayout.Controls.Add(title,0,0);
        details=L("Вибери пристрій у таблиці, щоб переглянути його параметри та способи керування.",theme,10);
        details.Dock=DockStyle.Fill;details.TextAlign=ContentAlignment.TopLeft;
        sideLayout.Controls.Add(details,0,1);
        actions.Dock=DockStyle.Fill;actions.FlowDirection=FlowDirection.LeftToRight;actions.WrapContents=true;
        saveDevice=B("★ Зберегти",false,115);saveDevice.Click+=(_,_)=>SaveSelected();actions.Controls.Add(saveDevice);
        rename=B("✎ Назва",false,97);rename.Click+=(_,_)=>RenameSelected();actions.Controls.Add(rename);
        sideLayout.Controls.Add(subnetMap,0,2);
        sideLayout.Controls.Add(actions,0,3);side.Controls.Add(sideLayout);
        var bottom=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,Margin=new Padding(0,9,0,0)};
        bottom.ColumnCount=3;
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,34));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,225));
        radar.SetTheme(theme);bottom.Controls.Add(radar,1,0);
        status=L(vendors.Count==0?"База OUI порожня · виробників можна додати локальним файлом: розширений режим → Імпорт OUI":"Готово до сканування · дозволені мережі",theme,9);status.Dock=DockStyle.Fill;
        bottom.Controls.Add(status,0,0);progress.Dock=DockStyle.Fill;progress.Margin=new Padding(5,12,0,12);bottom.Controls.Add(progress,2,0);
        root.Controls.Add(bottom,0,3);UpdateInfo();
    }
    private void SetupGrid()
    {
        grid.Dock=DockStyle.Fill;grid.Margin=new Padding(0);grid.ReadOnly=true;
        grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;
        grid.MultiSelect=false;grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
        StyledGrid.Apply(grid,theme);
        grid.RowTemplate.Height=32;
        grid.RowTemplate.DefaultCellStyle.Padding=new Padding(2,0,2,0);
        grid.DefaultCellStyle.Font=new Font("Segoe UI",9.3f);
        grid.ColumnHeadersDefaultCellStyle.Font=new Font("Segoe UI",9.4f,FontStyle.Bold);
        grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
        var typeColumn=new DataGridViewImageColumn{Name="TypeIcon",HeaderText="",Width=42,
            AutoSizeMode=DataGridViewAutoSizeColumnMode.None,ImageLayout=DataGridViewImageCellLayout.Zoom};
        typeColumn.DefaultCellStyle.BackColor=theme.Card;
        typeColumn.DefaultCellStyle.SelectionBackColor=theme.Selected;
        grid.Columns.Add(typeColumn);
        foreach(var (name,title,width) in new[]{("Ip","IPv4",17f),("Name","Назва",24f),("Mac","MAC",22f),
            ("Vendor","Виробник",20f),("Services","Сервіси",22f)})
        {
            var column=new DataGridViewTextBoxColumn{Name=name,HeaderText=title,FillWeight=width,SortMode=DataGridViewColumnSortMode.NotSortable};
            if(name is "Ip" or "Mac" or "Services")column.DefaultCellStyle.Font=new Font(Theme.MonoFamily,9.2f);
            grid.Columns.Add(column);
        }
        grid.SelectionChanged+=(_,_)=>{UpdateInfo();SyncMapSelection();};
        grid.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0)OpenPreferred();};
    }
    protected override CreateParams CreateParams
    {
        get
        {
            var cp=base.CreateParams;
            return cp;
        }
    }
    private static bool ParseV4(string s,out IPAddress ip)
    {
        ip=IPAddress.None;
        var parts=s.Split('.');
        if(parts.Length!=4 || !parts.All(x=>x.Length is >=1 and <=3 && x.All(char.IsAsciiDigit)))
            return false;
        if(!IPAddress.TryParse(s,out var parsed) || parsed.AddressFamily!=AddressFamily.InterNetwork)
            return false;
        ip=parsed;
        return true;
    }
    internal static uint Number(IPAddress ip)
    {
        var b=ip.GetAddressBytes();return ((uint)b[0]<<24)|((uint)b[1]<<16)|((uint)b[2]<<8)|b[3];
    }
    private static IPAddress Address(uint value)=>new(new[]{(byte)(value>>24),(byte)(value>>16),(byte)(value>>8),(byte)value});
    // The selected profile is an organizational workspace, not necessarily the
    // current adapter configuration. In DHCP mode the adapter is the source of truth.
    public static (string Start,string End,string Source) SuggestAutoRange(IpProfile profile,NetworkSnapshot? snap)
    {
        if(snap?.Dhcp==true)
        {
            if(ParseV4(snap.IPv4,out var leaseIp) &&
               ParseV4(snap.Mask,out var leaseMask) &&
               !IsApipa(leaseIp) && IsUsableMask(leaseMask))
            {
                var (start,end)=RangeFor(leaseIp,leaseMask);
                return(start,end,"DHCP · поточний адаптер" +
                    (Number(leaseMask)<0xFFFFFF00u ? " · автообмеження /24" : ""));
            }
            return("","","DHCP · немає придатної IPv4-адреси (перевір підключення)");
        }
        if(ParseV4(profile.Address,out var profileIp) &&
           ParseV4(profile.Mask,out var profileMask) && IsUsableMask(profileMask))
        {
            var (start,end)=RangeFor(profileIp,profileMask);
            return(start,end,"Статичний · вибраний профіль" +
                (Number(profileMask)<0xFFFFFF00u ? " · автообмеження /24" : ""));
        }
        if(snap!=null && ParseV4(snap.IPv4,out var currentIp) &&
           ParseV4(snap.Mask,out var currentMask) &&
           !IsApipa(currentIp) && IsUsableMask(currentMask))
        {
            var (start,end)=RangeFor(currentIp,currentMask);
            return(start,end,"Поточний адаптер" +
                (Number(currentMask)<0xFFFFFF00u ? " · автообмеження /24" : ""));
        }
        return("","","Не вдалося визначити підмережу · введи діапазон вручну");
    }

    // Keep older callers compatible while ensuring DHCP is always prioritized.
    public static (string,string) SuggestProfileRange(IpProfile profile,NetworkSnapshot? snap)
    {
        var range=SuggestAutoRange(profile,snap);
        return(range.Start,range.End);
    }

    private static bool IsApipa(IPAddress ip)
    {
        var bytes=ip.GetAddressBytes();
        return bytes.Length==4 && bytes[0]==169 && bytes[1]==254;
    }
    private static bool IsUsableMask(IPAddress mask)
    {
        var m=Number(mask);
        if(m==0)return false;
        uint inverted=~m;
        return (inverted & (inverted+1))==0;
    }
    private bool IsAutomaticRange() =>
        from.Text.Trim()==automaticFrom && to.Text.Trim()==automaticTo;

    private void RefreshRangeOrigin()
    {
        if(rangeOrigin==null)return;
        rangeOrigin.Text=IsAutomaticRange()
            ? "Діапазон: "+automaticSource
            : "Діапазон: вказано вручну";
    }

    private void RefreshAutomaticRange(NetworkSnapshot? liveSnapshot)
    {
        if(!IsAutomaticRange())return; // NEVER overwrite the user's manual range.
        var suggestion=SuggestAutoRange(profile,liveSnapshot);
        automaticFrom=suggestion.Start;
        automaticTo=suggestion.End;
        automaticSource=suggestion.Source;
        from.Text=automaticFrom;
        to.Text=automaticTo;
        RefreshRangeOrigin();
    }

    public static (string,string) SuggestRange(NetworkSnapshot? snap)
    {
        if(snap==null || !ParseV4(snap.IPv4,out var ip) ||
           !ParseV4(snap.Mask,out var mask) || IsApipa(ip) || !IsUsableMask(mask))
            return("","");
        return RangeFor(ip,mask);
    }
    private static (string,string) RangeFor(IPAddress ip,IPAddress mask)
    {
        uint n=Number(ip),m=Number(mask),network=n&m,broadcast=network|~m;
        // Never auto-propose a huge /16 or /8. Keep to a /24-sized window.
        if(broadcast-network>256){network=n&0xFFFFFF00u;broadcast=network+255;}
        if(broadcast==network)return(Address(network).ToString(),Address(network).ToString());
        if(broadcast==network+1)return(Address(network).ToString(),Address(broadcast).ToString());
        uint first=network+1,last=broadcast-1;
        return(Address(first).ToString(),Address(last).ToString());
    }
    private async Task StartAsync()
    {
        if(stop!=null)return;
        // Refresh the adapter state immediately before scanning, not just when
        // opening the dialog: a DHCP lease can change while the scanner is open.
        NetworkSnapshot? liveSnapshot;
        try{liveSnapshot=NetworkSnapshot.Read(adapterId)??snapshot;}
        catch{liveSnapshot=snapshot;}
        bool wasAutomatic=IsAutomaticRange();
        RefreshAutomaticRange(liveSnapshot);
        if(wasAutomatic && string.IsNullOrWhiteSpace(from.Text))
        {
            UiDialogs.Confirm(this,theme,"Не отримано адресу від DHCP",
                "Вибраний адаптер працює в DHCP, але Windows не має придатної IPv4-адреси або маски.\n\n"+
                "Перевір кабель, DHCP-сервер та стан адаптера.\n"+
                "Якщо потрібно сканувати APIPA або інший діапазон, введи його вручну.","Зрозуміло");
            return;
        }
        if(!ParseV4(from.Text.Trim(),out var first)||!ParseV4(to.Text.Trim(),out var last))
        {MessageBox.Show(this,"Введи початкову та кінцеву повні IPv4-адреси діапазону.");return;}
        uint begin=Number(first),end=Number(last);
        if(end<begin||end-begin>=MaxHosts)
        {MessageBox.Show(this,$"Діапазон повинен містити від 1 до {MaxHosts} IPv4-адрес.");return;}
        var requested=new List<int>();
        if(advanced.Checked)
        {
            foreach(string part in ports.Text.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
            {
                if(!int.TryParse(part,out int port)||port<1||port>65535){MessageBox.Show(this,"Некоректний TCP-порт: "+part);return;}
                if(!requested.Contains(port))requested.Add(port);
            }
            if(requested.Count>25){MessageBox.Show(this,"Максимум 25 TCP-портів за одне сканування.");return;}
        }
        else requested.AddRange(new[]{80,443});
        if(liveSnapshot==null||!ParseV4(liveSnapshot.IPv4,out var realIp)||
           !ParseV4(liveSnapshot.Mask,out var realMask))
        {MessageBox.Show(this,"Неможливо визначити IPv4 вибраного адаптера. Сканування не запущено.");return;}
        if(liveSnapshot.Dhcp==true)
        {
            if(IsApipa(realIp) && !UiDialogs.Confirm(this,theme,"DHCP не видав адресу",
                $"Адаптер {liveSnapshot.Name} має адресу APIPA {realIp}.\n"+
                "Сканування вручну вказаного діапазону може не дати результатів.\n\nПродовжити?","Продовжити"))return;
            if(!IsApipa(realIp) &&
               ((Number(first)&Number(realMask))!=(Number(realIp)&Number(realMask)) ||
                (Number(last)&Number(realMask))!=(Number(realIp)&Number(realMask))) &&
               !UiDialogs.Confirm(this,theme,"Діапазон поза DHCP-підмережею",
                   $"DHCP видав {realIp} / {realMask}.\n"+
                   $"Ти обрав {first} — {last}.\n\nПереконайся, що маршрут до цих адрес доступний.",
                   "Продовжити"))return;
        }
        else if(ParseV4(profile.Address,out var configured)&&ParseV4(profile.Mask,out var configuredMask))
        {
            bool aligned=(Number(realIp)&Number(configuredMask))==(Number(configured)&Number(configuredMask));
            if(!aligned&&!UiDialogs.Confirm(this,theme,"Профіль і адаптер відрізняються",
                $"Профіль: {profile.Name} ({profile.Address})\nАдаптер: {liveSnapshot.Name} ({liveSnapshot.IPv4})\n\n"+
                "Перевір діапазон: вибраний профіль не відповідає фактичній мережі.","Продовжити"))return;
        }
        if(!UiDialogs.Confirm(this,theme,"Підтвердити сканування",
            $"Профіль: {profile.Name}\nАдаптер: {liveSnapshot.Name}\n"+
            $"Джерело: {(IsAutomaticRange()?automaticSource:"Вказано вручну")}\n"+
            $"Діапазон: {first} — {last}\nХостів: {end-begin+1}\n\n"+
            "Скануй лише власні мережі або мережі з дозволом.","Сканувати"))return;
        options.Advanced=advanced.Checked;options.From=first.ToString();options.To=last.ToString();
        options.Ping=ping.Checked;options.Hostnames=names.Checked;options.Mac=mac.Checked;
        options.Vendor=vendor.Checked;options.Ports=ports.Text;
        if(!int.TryParse(timeout.Text.Trim(),out int timeoutMsValue)||timeoutMsValue<150||timeoutMsValue>5000 ||
           !int.TryParse(workers.Text.Trim(),out int workerCount)||workerCount<1||workerCount>64)
        {MessageBox.Show(this,"Тайм-аут: 150–5000 мс; потоки: 1–64.");return;}
        options.TimeoutMs=timeoutMsValue;options.Workers=workerCount;
        try{workspace.SaveOptions(options);}catch(Exception ex){MessageBox.Show(this,ex.Message,"Неможливо зберегти параметри");return;}
        int[] tcp=requested.ToArray();bool doPing=!advanced.Checked||options.Ping,doNames=!advanced.Checked||options.Hostnames;
        int timeoutMs=advanced.Checked?options.TimeoutMs:650;
        int concurrency=advanced.Checked?options.Workers:24;
        stop=new CancellationTokenSource();var token=stop.Token;
        arpLocalIp=realIp;arpMask=Number(realMask);
        grid.Rows.Clear();hosts.Clear();completed=0;total=checked((int)(end-begin+1));
        progress.Minimum=0;progress.Maximum=total;progress.Value=0;started=DateTime.UtcNow;
        start.Enabled=false;cancel.Enabled=true;status.Text="Сканування…";acceptingProgress=true;
        mapBegin=begin;var mapScanned=subnetMap.Begin(total);var mapFound=subnetMap.Found!;
        subnetMap.Scanning=true;radar.Active=true;
        IProgress<(int Index,DiscoveredDevice? Host)> report=new Progress<(int Index,DiscoveredDevice? Host)>(item=>
        {
            var found=item.Host;
            if(IsDisposed||!acceptingProgress)return;
            if(item.Index>=0&&item.Index<mapScanned.Length){mapScanned[item.Index]=true;if(found!=null)mapFound[item.Index]=true;}
            completed++;progress.Value=Math.Min(completed,total);
            if(found!=null)
            {
                hosts[found.IPv4]=found;
                CopySavedMetadata(found);
                if(MatchesFilters(found))
                {
                    int row=grid.Rows.Add(TypeImage(found),found.IPv4,found.DisplayName,found.Mac,found.Vendor,string.Join(", ",found.Ports.Select(PortName)));
                    grid.Rows[row].Tag=found;
                }
            }
            status.Text=$"Перевірено {completed}/{total}  •  Знайдено {hosts.Count}";
        });
        string outcome="Завершено";
        try
        {
            using var gate=new SemaphoreSlim(concurrency);
            var completedHosts=new System.Collections.Concurrent.ConcurrentBag<DiscoveredDevice>();
            var tasks=Enumerable.Range(0,total).Select(async i=>
            {
                bool taken=false;
                try
                {
                    await gate.WaitAsync(token);taken=true;
                    var ip=Address(begin+(uint)i);
                    var host=await Probe(ip,tcp,doPing,doNames,timeoutMs,token);
                    if(host!=null)completedHosts.Add(host);
                    report.Report((i,host));
                }
                catch(OperationCanceledException){}
                catch(Exception){report.Report((i,null));}
                finally{if(taken)gate.Release();}
            }).ToArray();
            await Task.WhenAll(tasks);
            // Progress<T> posts to the UI synchronization context. Stop UI progress
            // callbacks before publishing the canonical worker result set below.
            acceptingProgress=false;
            // Build authoritative result set from completed worker tasks. Progress<T> is async
            // and may not have posted all callbacks when Task.WhenAll completes.
            hosts.Clear();
            foreach(var found in completedHosts)
            {
                CopySavedMetadata(found);
                hosts[found.IPv4]=found;
            }
            if(token.IsCancellationRequested)outcome="Скасовано";
            if(!token.IsCancellationRequested && (!advanced.Checked||options.Mac))
            {
                // A DHCP lease may change even while the scan is running.
                NetworkSnapshot arpSource=liveSnapshot;
                try{arpSource=NetworkSnapshot.Read(adapterId)??liveSnapshot;}catch{}
                await ReadArpAsync(arpSource.IPv4,token);
            }
            if(!token.IsCancellationRequested && (!advanced.Checked||options.Vendor))
            {
                foreach(var d in hosts.Values)d.Vendor=vendors.Lookup(d.Mac);
            }
            RefreshRows();
            var record=new ScanRecord{ProfileId=profile.Id,ProfileName=profile.Name,
                AdapterId=adapterId,AdapterName=liveSnapshot.Name,
                RangeStart=first.ToString(),RangeEnd=last.ToString(),Mode=advanced.Checked?"Розширене":"Швидке",
                StartedUtc=started,EndedUtc=DateTime.UtcNow,Status=outcome,
                Devices=hosts.Values.OrderBy(d=>Number(IPAddress.Parse(d.IPv4))).ToList()};
            workspace.SaveScan(record);
            status.Text=$"{outcome} • Виявлено {hosts.Count} • {DateTime.Now:HH:mm:ss}";
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Помилка сканування");}
        finally
        {
            acceptingProgress=false;subnetMap.Scanning=false;radar.Active=false;
            stop?.Dispose();stop=null;start.Enabled=true;cancel.Enabled=false;
            RefreshRows();
            if(closingWhenStopped && IsHandleCreated && !IsDisposed)
                BeginInvoke((MethodInvoker)(()=>Close()));
        }
    }
    // All stored metadata stays tied to this profile's device registry.
    // Used both for progressive UI rows and the final authoritative scan result.
    private void CopySavedMetadata(DiscoveredDevice found)
    {
        var existing=registry.FirstOrDefault(d=>DeviceMatching(d,found));
        if(existing==null)return;
        found.Id=existing.Id;
        found.CustomName=existing.CustomName;
        found.Notes=existing.Notes;
        found.Favorite=existing.Favorite;
        found.ManagementUrl=existing.ManagementUrl;
        found.DeviceType=existing.DeviceType;
    }

    private void ShowPresets()
    {
        var menu=new ContextMenuStrip{BackColor=theme.Card,ForeColor=theme.Foreground,
            Renderer=new FlatMenuRenderer(theme),ShowImageMargin=false};
        menu.Items.Add("Зберегти поточні параметри як шаблон…",null,(_,_)=>SavePreset());
        menu.Items.Add(new ToolStripSeparator());
        foreach(var item in options.Presets.OrderBy(k=>k.Key))
        {
            var preset=item.Value;
            menu.Items.Add(item.Key,null,(_,_)=>ApplyPreset(preset));
        }
        if(options.Presets.Count==0)
            menu.Items.Add(new ToolStripMenuItem("Шаблони ще не створені"){Enabled=false});
        menu.Closed+=(_,_)=>{if(IsHandleCreated&&!IsDisposed)BeginInvoke((MethodInvoker)(()=>menu.Dispose()));};
        menu.Show(presetsButton,new Point(0,presetsButton.Height));
    }
    private void SavePreset()
    {
        using var dlg=new Form{Text="Зберегти шаблон сканування",ClientSize=new Size(430,175),
            StartPosition=FormStartPosition.CenterParent,BackColor=theme.Card,ForeColor=theme.Foreground};
        WinTitlebar.Apply(dlg,theme.Dark);
        var input=new TextBox{Dock=DockStyle.Top,Margin=new Padding(14),BackColor=theme.Input,
            ForeColor=theme.Foreground,PlaceholderText="Назва шаблону"};
        var ok=B("Зберегти",true,115);ok.Dock=DockStyle.Bottom;ok.DialogResult=DialogResult.OK;
        dlg.Controls.Add(ok);dlg.Controls.Add(input);
        if(dlg.ShowDialog(this)!=DialogResult.OK)return;
        string title=input.Text.Trim();
        if(title.Length is < 1 or > 50){MessageBox.Show(this,"Введи назву шаблону до 50 символів.");return;}
        if(!int.TryParse(timeout.Text,out int ms)||ms is <150 or >5000 ||
           !int.TryParse(workers.Text,out int threads)||threads is <1 or >64)
        {MessageBox.Show(this,"Перевір тайм-аут і кількість потоків.");return;}
        options.Presets[title]=new ScannerPreset{Ping=ping.Checked,Hostnames=names.Checked,
            Mac=mac.Checked,Vendor=vendor.Checked,Ports=ports.Text.Trim(),
            TimeoutMs=ms,Workers=threads};
        try{workspace.SaveOptions(options);MessageBox.Show(this,"Шаблон збережено: "+title);}
        catch(Exception ex){MessageBox.Show(this,ex.Message);}
    }
    private void ApplyPreset(ScannerPreset preset)
    {
        advanced.Checked=true;
        ping.Checked=preset.Ping;names.Checked=preset.Hostnames;
        mac.Checked=preset.Mac;vendor.Checked=preset.Vendor;
        ports.Text=preset.Ports;
        timeout.Text=Math.Clamp(preset.TimeoutMs,150,5000).ToString();
        workers.Text=Math.Clamp(preset.Workers,1,64).ToString();
    }
    private void ImportOui()
    {
        using var picker=new OpenFileDialog
        {
            Title="Імпортувати базу виробників (IEEE oui.csv або Nmap prefixes)",
            Filter="Бази OUI (*.csv;*.txt)|*.csv;*.txt|Усі файли (*.*)|*.*",
            CheckFileExists=true
        };
        if(picker.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            int count=vendors.ImportFile(picker.FileName);
            foreach(var d in hosts.Values)d.Vendor=vendors.Lookup(d.Mac);
            RefreshRows();
            status.Text=$"OUI: {count:N0} записів · {vendors.SourceName}";
            MessageBox.Show(this,$"Базу імпортовано.\nЗаписів: {count:N0}","Network Scanner");
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Помилка імпорту OUI");}
    }
    private static bool DeviceMatching(DiscoveredDevice stored,DiscoveredDevice found)
        => !string.IsNullOrWhiteSpace(stored.Mac)&&!string.IsNullOrWhiteSpace(found.Mac)
           ? string.Equals(stored.Mac,found.Mac,StringComparison.OrdinalIgnoreCase)
           : string.Equals(stored.IPv4,found.IPv4,StringComparison.OrdinalIgnoreCase);
    private static string PortName(int port)=>port switch{80=>"HTTP",443=>"HTTPS",22=>"SSH",23=>"Telnet",21=>"FTP",445=>"SMB",3389=>"RDP",8291=>"WinBox",8080=>"HTTP:8080",8443=>"HTTPS:8443",_=>"TCP:"+port};
    private static async Task<DiscoveredDevice?> Probe(IPAddress ip,int[] ports,bool ping,bool dns,int timeout,CancellationToken token)
    {
        bool replied=false;double? latency=null;
        if(ping)
        {
            try{using var p=new Ping();var r=await p.SendPingAsync(ip,timeout);replied=r.Status==IPStatus.Success; if(replied)latency=r.RoundtripTime;}
            catch(PingException){}catch(SocketException){}
        }
        var states=await Task.WhenAll(ports.Select(async port=>await Open(ip,port,timeout,token)));
        string? arpMac=null;
        if(!token.IsCancellationRequested)arpMac=await Task.Run(()=>ArpLookup(ip));
        if(!replied&&!states.Any(x=>x)&&arpMac==null)return null;
        string hostname="";
        if(dns)
        {
            try{hostname=(await Dns.GetHostEntryAsync(ip).WaitAsync(TimeSpan.FromMilliseconds(timeout),token)).HostName;}
            catch(Exception) when(!token.IsCancellationRequested){}
            // Some resolvers echo the address back when there is no PTR record.
            if(hostname==ip.ToString())hostname="";
        }
        return new DiscoveredDevice{IPv4=ip.ToString(),Hostname=hostname,Mac=arpMac??"",Ping=replied,PingMs=latency,
            Ports=ports.Where((_,i)=>states[i]).ToList()};
    }
    private static async Task<bool> Open(IPAddress ip,int port,int timeout,CancellationToken token)
    {
        try{using var tcp=new TcpClient();using var c=CancellationTokenSource.CreateLinkedTokenSource(token);
            c.CancelAfter(timeout);await tcp.ConnectAsync(ip,port,c.Token);return tcp.Connected;}
        catch(OperationCanceledException){return false;}
        catch(Exception){return false;}
    }
    private async Task ReadArpAsync(string? liveIp,CancellationToken token)
    {
        // ARP must query the adapter IPv4 at scan time, not a snapshot captured
        // when the scanner window opened. ARP entries are local-link only.
        if(!IPAddress.TryParse(liveIp,out var localIp) ||
            localIp.AddressFamily!=AddressFamily.InterNetwork)return;
        try
        {
            var psi=new ProcessStartInfo{FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"arp.exe"),
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true};
            psi.ArgumentList.Add("-a");psi.ArgumentList.Add("-N");psi.ArgumentList.Add(localIp.ToString());
            using var p=Process.Start(psi);if(p==null)return;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            try
            {
                Task<string> read=p.StandardOutput.ReadToEndAsync(timeout.Token);
                await p.WaitForExitAsync(timeout.Token);
                string stdout=await read;
                foreach(Match m in Regex.Matches(stdout,@"(?<ip>\d{1,3}(?:\.\d{1,3}){3})\s+(?<mac>[0-9a-fA-F]{2}(?:-[0-9a-fA-F]{2}){5})"))
                {
                    if(hosts.TryGetValue(m.Groups["ip"].Value,out var host))
                        host.Mac=m.Groups["mac"].Value.Replace('-',':').ToUpperInvariant();
                }
            }
            catch(OperationCanceledException)
            {
                try{if(!p.HasExited)p.Kill(entireProcessTree:true);}catch{}
            }
        }
        catch(Exception){ /* ARP data is optional. Never fail an entire scan. */ }
    }
    private bool MatchesFilters(DiscoveredDevice d)
        => (!onlyPing.Checked||d.Ping)&&
           (!onlyWeb.Checked||d.Ports.Any(p=>p is 80 or 443 or 8080 or 8443))&&
           (!onlySsh.Checked||d.Ports.Contains(22))&&
           (!onlyVendor.Checked||!string.IsNullOrWhiteSpace(d.Vendor))&&
           (!onlyNamed.Checked||!string.IsNullOrWhiteSpace(d.CustomName))&&
           (string.IsNullOrWhiteSpace(filter.Text)||
            string.Join(" ",d.IPv4,d.DisplayName,d.Mac,d.Vendor,d.Hostname,d.Notes,
                string.Join(" ",d.Ports.Select(PortName)))
                .Contains(filter.Text.Trim(),StringComparison.OrdinalIgnoreCase));

    private void RefreshRows()
    {
        if(IsDisposed)return;
        updating=true;
        try
        {
            var selected=Current()?.IPv4;
            grid.Rows.Clear();
            foreach(var host in hosts.Values.Where(MatchesFilters)
                .OrderBy(d=>Number(IPAddress.Parse(d.IPv4))))
            {
                int i=grid.Rows.Add(TypeImage(host),host.IPv4,host.DisplayName,host.Mac,host.Vendor,string.Join(", ",host.Ports.Select(PortName)));
                grid.Rows[i].Tag=host;
                if(host.IPv4==selected)grid.Rows[i].Selected=true;
            }
        }
        finally{updating=false;UpdateInfo();}
    }
    private Bitmap TypeImage(DiscoveredDevice device)
    {
        string key=DeviceTypes.Resolve(device);
        if(!typeImages.TryGetValue(key,out var img))
        {
            img=DeviceTypes.Draw(key,DeviceTypes.ColorFor(key,theme.Accent));
            typeImages[key]=img;
        }
        return img;
    }
    private DiscoveredDevice? Current()=>grid.SelectedRows.Count>0?grid.SelectedRows[0].Tag as DiscoveredDevice:null;
    private void SelectMapCell(int index)
    {
        string ip=Address(mapBegin+(uint)index).ToString();
        foreach(DataGridViewRow row in grid.Rows)
            if(row.Cells.Count>1&&string.Equals(row.Cells[1].Value as string,ip,StringComparison.Ordinal))
            {grid.ClearSelection();row.Selected=true;grid.CurrentCell=row.Cells[1];return;}
    }
    private void SyncMapSelection()
    {
        if(grid.SelectedRows.Count==0||!IPAddress.TryParse(grid.SelectedRows[0].Cells[1].Value as string,out var ip)){subnetMap.Selected=-1;return;}
        long index=(long)Number(ip)-mapBegin;
        subnetMap.Selected=index>=0&&index<total?(int)index:-1;
    }
    private void UpdateInfo()
    {
        if(updating||details==null)return;
        var d=Current();
        details.Text=d==null?"Оберіть пристрій у таблиці.":
            $"{d.DisplayName}\nТип: {DeviceTypes.Label(d.DeviceType=="auto"?DeviceTypes.Resolve(d):d.DeviceType)}"+
            $"\n\nIPv4: {d.IPv4}\nMAC: {OrDash(d.Mac)}\nВиробник: {OrDash(d.Vendor)}\nHostname: {OrDash(d.Hostname)}\nPing: {(d.Ping?$"Відповідь · {d.PingMs} мс":"Немає відповіді")}\n\nСервіси: {string.Join(", ",d.Ports.Select(PortName))}\n\nПримітка: {OrDash(d.Notes)}";
        saveDevice.Enabled=rename.Enabled=d!=null;
        for(int i=actions.Controls.Count-1;i>=2;i--)
        { var old=actions.Controls[i];actions.Controls.RemoveAt(i);old.Dispose(); }
        if(d==null)return;
        foreach(int port in d.Ports.Where(x=>x is 80 or 443 or 8080 or 8443 or 22 or 3389 or 23 or 8291))
        {
            var b=B(PortName(port),false,port==8291?90:78);
            b.Click+=(_,_)=>OpenManagement(d,port);actions.Controls.Add(b);
        }
    }
    private static string OrDash(string text)=>string.IsNullOrWhiteSpace(text)?"—":text;
    private void OpenPreferred()
    {
        var d=Current();if(d==null)return;
        // Prefer HTTPS, then HTTP, then SSH. Keep the panel open when none is available.
        int port=new[]{443,8443,80,8080,22}.FirstOrDefault(d.Ports.Contains);
        if(port!=0)OpenManagement(d,port);
    }
    private void OpenManagement(DiscoveredDevice d,int port)
    {
        try
        {
            string destination=port switch
            {
                80=>$"http://{d.IPv4}/",443=>$"https://{d.IPv4}/",
                8080=>$"http://{d.IPv4}:8080/",8443=>$"https://{d.IPv4}:8443/",_=>""
            };
            if(destination.Length>0)Process.Start(new ProcessStartInfo(destination){UseShellExecute=true});
            else if(port==22)
            {
                string ssh=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"OpenSSH","ssh.exe");
                if(!File.Exists(ssh))
                {
                    MessageBox.Show(this,"OpenSSH Client не встановлено. Додай його в додаткових компонентах Windows.","SSH");
                    return;
                }
                Process.Start(new ProcessStartInfo(ssh,d.IPv4){UseShellExecute=true});
            }
            else if(port==3389)Process.Start(new ProcessStartInfo("mstsc.exe","/v:"+d.IPv4){UseShellExecute=true});
            else if(port==23)Process.Start(new ProcessStartInfo("telnet.exe",d.IPv4){UseShellExecute=true});
            else if(port==8291)MessageBox.Show(this,"Для WinBox відкрий WinBox і введи IP: "+d.IPv4,"WinBox");
            else MessageBox.Show(this,"Порт відкритий, але для нього не налаштований клієнт.");
        }
        catch(Exception ex){MessageBox.Show(this,"Не вдалося відкрити керування: "+ex.Message);}
    }
    private void SaveSelected()
    {
        var d=Current();if(d==null)return;
        var i=registry.FindIndex(x=>x.Id==d.Id || DeviceMatching(x,d));
        if(i>=0)registry[i]=d;else registry.Add(d);
        try{workspace.SaveDevices(registry);MessageBox.Show(this,"Пристрій збережено в профілі «"+profile.Name+"».");}
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Не вдалося зберегти пристрій");}
    }
    private void RenameSelected()
    {
        var d=Current();if(d==null)return;
        using var dlg=new DeviceEditorDialog(d,theme);
        if(dlg.ShowDialog(this)!=DialogResult.OK)return;
        d.CustomName=dlg.DeviceName;d.Notes=dlg.Notes;d.Group=dlg.Group;d.Favorite=dlg.Favorite;
        d.ManagementUrl=dlg.ManagementUrl;d.DeviceType=dlg.DeviceType;
        SaveSelected();RefreshRows();
    }
    private void Export()
    {
        if(hosts.Count==0){MessageBox.Show(this,"Спочатку виконай сканування.");return;}
        using var s=new SaveFileDialog{Filter="CSV UTF-8 (*.csv)|*.csv",FileName=$"scan-{profile.Name}-{DateTime.Now:yyyyMMdd-HHmm}.csv"};
        if(s.ShowDialog(this)!=DialogResult.OK)return;
        static string Q(string value)=>"\""+value.Replace("\"","\"\"")+"\"";
        try
        {
            using var w=new StreamWriter(s.FileName,false,new UTF8Encoding(true));
            w.WriteLine("IP,Назва,MAC,Виробник,Hostname,Ping,Порти");
            foreach(var d in hosts.Values.OrderBy(x=>Number(IPAddress.Parse(x.IPv4))))
                w.WriteLine(string.Join(",",new[]{d.IPv4,d.DisplayName,d.Mac,d.Vendor,d.Hostname,d.Ping.ToString(),string.Join(";",d.Ports.Select(PortName))}.Select(Q)));
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Експорт не вдався");}
    }
}
