using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NetworkManagerDesktop;

public sealed class MainForm : Form
{
    private Theme theme = new(true);
    private string storeDir=DataLocation.Load();
    private string StoreFile => Path.Combine(storeDir,"profiles.json");
    private string SettingsFile => Path.Combine(storeDir,"settings.json");
    private UiPreferences preferences=new();
    private readonly List<IpProfile> data=new();
    private readonly List<IpProfile> visibleProfiles=new();
    private readonly List<ProfileGroup> folders=new();
    private string GroupsFile => Path.Combine(storeDir,"groups.json");
    private const string FolderPrefix="@folder:";
    private const string FavoriteHeader="@favorites:";
    private const string UngroupedHeader="@ungrouped:";
    private static bool IsHeader(IpProfile p) => p.Id.StartsWith("@",StringComparison.Ordinal);
    private static bool IsFolder(IpProfile p) => p.Id.StartsWith(FolderPrefix,StringComparison.Ordinal);
    private bool IsFavoriteRow(int index) => index>=0&&index<visibleProfiles.Count &&
        visibleProfiles.Take(index).Any(p=>p.Id==FavoriteHeader) &&
        !visibleProfiles.Take(index).Any(p=>IsFolder(p)||p.Id==UngroupedHeader);
    private readonly TextBox profileSearch=new(){Visible=false,BorderStyle=BorderStyle.FixedSingle,Font=new Font("Segoe UI",9)};
    private Button searchToggle=null!,groupButton=null!,dhcpAction=null!,mgmtAction=null!;
    private Point dragStart;
    private string dragProfileId="";
    private bool dragFromFavorite;
    private int dragTargetIndex=-1;
    private bool dragTargetAfter;
    private readonly AdapterPicker picker=new(){Dock=DockStyle.Fill,Margin=new Padding(0,0,10,0)};
    private readonly SmoothProfileListBox profiles=new(){Dock=DockStyle.Fill,BorderStyle=BorderStyle.None,
        DrawMode=DrawMode.OwnerDrawVariable,ItemHeight=42,IntegralHeight=false,Margin=new Padding(0,0,0,8)};
    private readonly Dictionary<string,StatusTile> tiles=new();
    // A scrollable viewport prevents the bottom row from disappearing at small heights / high DPI.
    private readonly Panel tileHost=new(){Dock=DockStyle.Fill,Margin=new Padding(0),AutoScroll=false};
    private readonly Panel tileGrid=new(){Dock=DockStyle.Fill,Margin=new Padding(0)};
    private int tileScroll;
    private readonly MiniScrollBar tileScrollBar=new(){Visible=false};
    private readonly Label headline=new(){Text="NETWORK MANAGER",Font=new Font("Segoe UI Semibold",16),AutoSize=true};
    private readonly Label subtitle=new(){Text="Мережеві профілі  ·  IPv4  ·  Діагностика  ·  Ctrl+K — команди",Font=new Font("Segoe UI",9),AutoSize=true};
    private readonly LinkBadge linkStatus=new(){Dock=DockStyle.Fill};
    private readonly ActiveProfileCard activeCard=new(){Dock=DockStyle.Fill};
    private TableLayoutPanel headerLayout=null!,adapterLayoutRef=null!,contentLayout=null!;
    private FlatActionButton compactButton=null!;
    private bool compact;
    private Size normalClientSize,normalMinimumSize;
    private readonly System.Windows.Forms.Timer liveTimer=new(){Interval=1500};
    private readonly List<double?> liveSamples=new();
    private bool liveBusy;
    private string liveGateway="";
    // A normal flat Button, not CheckBox(Appearance.Button): the latter changes its
    // native pressed/checked text offset on every theme change.
    private readonly SettingsIconButton darkSwitch=new(){Text="Налаштування",AutoSize=false,Width=134,Height=35,
        TextAlign=ContentAlignment.MiddleCenter,FlatStyle=FlatStyle.Flat,
        UseVisualStyleBackColor=false,Padding=new Padding(0),TabStop=true};
    private bool darkMode=true;
    private string lastActiveSignature="";
    private readonly Label toast=new(){Visible=false,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleRight,
        Dock=DockStyle.Fill,Cursor=Cursors.Hand,Font=new Font("Segoe UI",8.5f,FontStyle.Bold)};
    private readonly Label footer=new(){Text="Готово до роботи",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,
        AutoEllipsis=true,Font=new Font("Segoe UI",8.5f)};
    private readonly Label note=new(){Text="Ping, Tracert і живий ping запускаються лише вручну",AutoSize=true,
        Font=new Font("Segoe UI",8.5f)};
    private readonly System.Windows.Forms.Timer refreshTimer=new(){Interval=6000};
    private readonly System.Windows.Forms.Timer toastTimer=new(){Interval=6500};
    private readonly System.Windows.Forms.Timer searchTimer=new(){Interval=160};
    private readonly NotifyIcon tray=new(){Text="Network Manager Desktop"};
    private readonly ContextMenuStrip trayMenu=new(){ShowImageMargin=true};
    private Button mainAction=null!;
    private TableLayoutPanel root=null!;
    private Panel leftCard=null!,rightCard=null!,adapterCard=null!;
    private Label profilesTitle=null!;
    private Button newButton=null!,editButton=null!,deleteButton=null!,scanButton=null!,refreshAdaptersButton=null!,registryButton=null!,historyButton=null!,archivedButton=null!;
    private Panel brand=null!;
    private NetworkSnapshot? current;
    private string lastStatusAdapterId="";
    private bool busy,exiting;
    private int toastKind;
    private string toastDetails="";
    private bool? lastLinkConnected;
    private string linkTrackedAdapterId="";
    private const int TrayProfileLimit=24;
    private int scanTick;
    private readonly ToolTip noticeTip = new();
    private readonly System.Windows.Forms.Timer placementTimer=new(){Interval=650};
    private bool placementReady;
    private bool draggingProfiles;
    private readonly Dictionary<string,Bitmap> trayImages=new();
    private string lastListSignature="";

    public MainForm()
    {
        Text="Network Manager Desktop — керування IP";
        ClientSize=new Size(1220,665);
        MinimumSize=new Size(985,655);
        StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.Dpi;
        Font=new Font("Segoe UI",10);
        try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application; }
        catch { Icon = SystemIcons.Application; }
        BuildUi();
        Perf.Buffer(this);
        rightCard.Resize += (_, _) => QueueTileLayout();
        tileHost.Resize += (_, _) => QueueTileLayout();
        ResizeBegin+=(_,_)=>resizing=true;
        ResizeEnd+=(_,_)=>{resizing=false;LayoutTiles(true);};
        outsideClick=new OutsideClickFilter(HandleOutsideClick);Application.AddMessageFilter(outsideClick);
        SystemEvents.UserPreferenceChanged+=SystemPreferenceChanged;
        InitTray();
        LoadPreferences();
        LoadProfiles();
        RestoreWindowPlacement();
        ScanAdapters();
        picker.SelectById(preferences.SelectedAdapterId);
        RefreshStatus(true);
        ApplyTheme();UpdateTrayVisibility();
        darkSwitch.Click+=(_,_)=>OpenSettings();
        placementReady=true;
        placementTimer.Tick+=(_,_)=>{placementTimer.Stop();RememberWindowPlacement();SavePreferences();};
        Move+=(_,_)=>SchedulePlacementSave();
        ResizeEnd+=(_,_)=>SchedulePlacementSave();
        picker.SelectedAdapterChanged+=(_,_)=>{RefreshStatus();SavePreferences();};
        profiles.DrawItem+=DrawProfile;
        profiles.SelectedIndexChanged+=(_,_)=>{profiles.Invalidate();RefreshActionButtons();};
        profiles.MeasureItem+=(_,e)=>{if(e.Index>=0&&e.Index<visibleProfiles.Count)
            e.ItemHeight=IsHeader(visibleProfiles[e.Index])?35:44;};
        profiles.AllowDrop=true;
        profiles.MouseMove+=ProfilesMouseMove;
        profiles.DragEnter+=ProfilesDragEnter;
        profiles.DragOver+=ProfilesDragOver;
        profiles.DragLeave+=(_,_)=>ChangeDropMarker(-1,false);
        profiles.DragDrop+=ProfilesDragDrop;
        // Debounce searching; rebuilding an owner-drawn ListBox on every keystroke flickers.
        searchTimer.Tick+=(_,_)=>{searchTimer.Stop();if(!draggingProfiles)BindProfiles();};
        profileSearch.TextChanged+=(_,_)=>{searchTimer.Stop();searchTimer.Start();};
        profiles.DoubleClick+=(_,_)=>{if(SelectedProfile()!=null)EditProfile();};
        profiles.KeyDown+=(_,e)=>
        {
            if(e.KeyCode is Keys.Enter or Keys.Space)
            {
                int i=profiles.SelectedIndex;
                if(i>=0&&i<visibleProfiles.Count&&IsHeader(visibleProfiles[i]))
                    ToggleFolderHeader(visibleProfiles[i]);
                else if(e.KeyCode==Keys.Enter)EditProfile();
                e.Handled=true;
            }
        };
        profiles.MouseDown+=ProfilesMouseDown;
        profiles.MouseUp+=(_,e)=>{if(e.Button==MouseButtons.Left){int i=profiles.IndexFromPoint(e.Location);
            if(i>=0&&i<visibleProfiles.Count&&IsHeader(visibleProfiles[i]))ToggleFolderHeader(visibleProfiles[i]);}};
        refreshTimer.Tick+=(_,_)=>
        {
            if(busy||!Visible)return;
            if(++scanTick%4==0)ScanAdapters(keepSelection:true);
            else RefreshStatus();
        };
        refreshTimer.Start();
        // Re-read adapter state promptly when Windows reports a network change.
        System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += NetworkAddressChanged;
        toastTimer.Tick+=(_,_)=>{toast.Visible=false;toastTimer.Stop();};
        toast.Click+=(_,_)=>{if(toastDetails.Length>0)UiDialogs.Details(this,theme,"Подробиці",toastDetails);};
        Shown+=(_,_)=>LayoutTiles(true);
        SizeChanged+=(_,_)=>QueueTileLayout();
        DpiChanged+=(_,_)=>BeginInvoke((MethodInvoker)(()=>LayoutTiles(true)));
        Resize+=(_,_)=>
        {
            if(WindowState==FormWindowState.Minimized && preferences.TrayEnabled && !exiting)
                HideToTray();
        };
        FormClosing+=(sender,e)=>
        {
            placementTimer.Stop();RememberWindowPlacement();SavePreferences();
            if(!exiting && preferences.TrayEnabled && e.CloseReason==CloseReason.UserClosing)
            { e.Cancel=true;HideToTray();return; }
            exiting=true;
            if(outsideClick!=null){Application.RemoveMessageFilter(outsideClick);outsideClick=null;}
            SystemEvents.UserPreferenceChanged-=SystemPreferenceChanged;
            liveTimer.Stop();
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged -= NetworkAddressChanged;
            tray.Visible=false;tray.Dispose();refreshTimer.Stop();toastTimer.Stop();searchTimer.Stop();
            trayMenu.Items.Clear();
            foreach(var bmp in trayImages.Values)bmp.Dispose();
            trayImages.Clear();
        };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp=base.CreateParams;
            return cp; // no WS_EX_COMPOSITED: it made every repaint and animation re-compose the whole window
        }
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WinTitlebar.Update(this,theme.Dark);
    }

    private void NetworkAddressChanged(object? sender, EventArgs e)
    {
        if(IsDisposed || Disposing || !IsHandleCreated) return;
        try
        {
            BeginInvoke((MethodInvoker)(() =>
            {
                if(!IsDisposed && !busy && Visible) ScanAdapters(keepSelection:true);
            }));
        }
        catch(ObjectDisposedException) { /* Form closing. */ }
        catch(InvalidOperationException) { /* Form closing. */ }
    }

    private static Label Section(string text)=>new(){Text=text,AutoSize=true,
        Font=new Font("Segoe UI",10.5f,FontStyle.Bold),Margin=new Padding(0),TextAlign=ContentAlignment.MiddleLeft};
    private Button Button(string text,bool primary=false)
    {
        var btn=new FlatActionButton{Text=text,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
            AutoSize=false,Height=38,Tag=primary,Margin=new Padding(0)};
        btn.FlatAppearance.BorderSize=0;
        return btn;
    }
    private Panel Card()=>new(){Dock=DockStyle.Fill,Margin=new Padding(0),Padding=new Padding(14),BackColor=theme.Card};

    private void BuildUi()
    {
        root=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(16,12,16,9),Margin=new Padding(0)};
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,70));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,96));
        root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,29));
        Controls.Add(root);

        var header=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=5,RowCount=2,Margin=new Padding(0)};
        headerLayout=header;
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,58));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,300));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,48));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,162));
        header.RowStyles.Add(new RowStyle(SizeType.Absolute,37));
        header.RowStyles.Add(new RowStyle(SizeType.Absolute,26));
        brand=new Panel {Dock=DockStyle.Fill,Margin=new Padding(0,0,8,8)};
        // Use exactly the icon embedded in the EXE (also used by Windows shortcuts and tray).
        brand.Paint+=(_,e)=>
        {
            e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
            using var image=(Icon ?? SystemIcons.Application).ToBitmap();
            e.Graphics.DrawImage(image,new Rectangle(0,1,44,44));
        };
        header.Controls.Add(brand,0,0);header.SetRowSpan(brand,2);
        headline.Margin=new Padding(0,1,0,0);header.Controls.Add(headline,1,0);
        subtitle.Margin=new Padding(0);header.Controls.Add(subtitle,1,1);
        linkStatus.Margin=new Padding(0,0,10,0);
        header.Controls.Add(linkStatus,2,0);header.SetRowSpan(linkStatus,2);
        darkSwitch.Dock=DockStyle.Fill;darkSwitch.Margin=new Padding(4,8,1,16);
        darkSwitch.FlatAppearance.BorderSize=0;
        compactButton=new FlatActionButton{Text="",Glyph="compact",Dock=DockStyle.Fill,Margin=new Padding(4,8,4,16),
            Cursor=Cursors.Hand,AutoSize=false};
        compactButton.FlatAppearance.BorderSize=0;
        compactButton.Click+=(_,_)=>ToggleCompact();
        noticeTip.SetToolTip(compactButton,"Компактний режим / звичайний");
        header.Controls.Add(compactButton,3,0);header.SetRowSpan(compactButton,2);
        header.Controls.Add(darkSwitch,4,0);header.SetRowSpan(darkSwitch,2);
        root.Controls.Add(header,0,0);

        adapterCard=Card();adapterCard.Padding=new Padding(16,10,16,11);adapterCard.Margin=new Padding(0,0,0,11);
        var adapterLayout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=2,Margin=new Padding(0)};
        adapterLayoutRef=adapterLayout;
        adapterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        adapterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,160));
        adapterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,153));
        adapterLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,27));
        adapterLayout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        adapterLayout.Controls.Add(Section("Мережевий адаптер"),0,0);
        adapterLayout.Controls.Add(picker,0,1);
        scanButton=Button("Сканувати");((FlatActionButton)scanButton).Glyph="scan";scanButton.Dock=DockStyle.Fill;
        scanButton.Margin=new Padding(8,0,0,0);
        scanButton.Click+=(_,_)=>OpenScanner();
        adapterLayout.Controls.Add(scanButton,1,1);
        refreshAdaptersButton=Button("Оновити");((FlatActionButton)refreshAdaptersButton).Glyph="refresh";refreshAdaptersButton.Dock=DockStyle.Fill;
        refreshAdaptersButton.Margin=new Padding(8,0,0,0);
        refreshAdaptersButton.Click+=(_,_)=>{ScanAdapters();Notice("Список адаптерів оновлено",0);};
        adapterLayout.Controls.Add(refreshAdaptersButton,2,1);
        adapterCard.Controls.Add(adapterLayout);root.Controls.Add(adapterCard,0,1);

        var content=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};
        contentLayout=content;
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,372));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        content.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        root.Controls.Add(content,0,2);

        leftCard=Card();leftCard.Margin=new Padding(0,0,11,0);leftCard.Padding=new Padding(14,12,14,12);
        content.Controls.Add(leftCard,0,0);
        var left=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Margin=new Padding(0)};
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute,37));
        left.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute,38));
        var profileHeader=new Panel{Dock=DockStyle.Fill,BackColor=theme.Card};
        profilesTitle=Section("Збережені профілі");
        profilesTitle.AutoSize=false;profilesTitle.AutoEllipsis=true;profilesTitle.Dock=DockStyle.Fill;
        searchToggle=new SearchIconButton{Width=34,Height=31};
        searchToggle.Dock=DockStyle.Right;
        searchToggle.Click+=(_,_)=>SetSearchVisible(!profileSearch.Visible);
        profileSearch.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;SetSearchVisible(false);}};
        groupButton=Button("Нова папка");((FlatActionButton)groupButton).Glyph="folder-plus";groupButton.Width=122;groupButton.Height=31;
        groupButton.Dock=DockStyle.Right;
        groupButton.Font=new Font("Segoe UI",8.4f);
        groupButton.Click+=(_,_)=>CreateFolder();
        noticeTip.SetToolTip(groupButton,"Створити нову папку для профілів");
        profileSearch.Dock=DockStyle.Right;profileSearch.Width=248;
        profileSearch.PlaceholderText="Знайти профіль…";
        profileHeader.Controls.Add(searchToggle);profileHeader.Controls.Add(groupButton);profileHeader.Controls.Add(profileSearch);
        profileHeader.Controls.Add(profilesTitle);
        left.Controls.Add(profileHeader,0,0);
        left.Controls.Add(profiles,0,1);
        var edits=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=new Padding(0,0,0,7)};
        edits.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
        edits.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
        edits.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
        edits.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        newButton=Button("Новий");editButton=Button("Змінити");deleteButton=Button("Видалити");
        ((FlatActionButton)newButton).Glyph="plus";((FlatActionButton)editButton).Glyph="edit";((FlatActionButton)deleteButton).Glyph="trash";
        newButton.Font=editButton.Font=deleteButton.Font=new Font("Segoe UI",9.25f);
        deleteButton.FlatAppearance.BorderSize=1;
        deleteButton.FlatAppearance.BorderColor=Color.FromArgb(194,81,91);
        
        newButton.Margin=new Padding(0,0,5,0);editButton.Margin=new Padding(0,0,5,0);
        newButton.Dock=editButton.Dock=deleteButton.Dock=DockStyle.Fill;
        newButton.Click+=(_,_)=>OpenEditor(null);
        editButton.Click+=(_,_)=>EditProfile();
        deleteButton.Click+=(_,_)=>DeleteProfile();
        edits.Controls.Add(newButton,0,0);edits.Controls.Add(editButton,1,0);edits.Controls.Add(deleteButton,2,0);
        left.Controls.Add(edits,0,2);
        var actionHost=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};
        actionHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        actionHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        actionHost.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        mainAction=Button("Застосувати профіль",true);((FlatActionButton)mainAction).Glyph="check";mainAction.Dock=DockStyle.Fill;
        mainAction.Margin=new Padding(0,0,0,8);
        mainAction.Font=new Font("Segoe UI Semibold",10.5f);
        mainAction.Click+=async(_,_)=>await ApplyProfileAsync(SelectedProfile());
        dhcpAction=Button("DHCP (авто)");((FlatActionButton)dhcpAction).Glyph="bolt";dhcpAction.Dock=DockStyle.Fill;
        dhcpAction.Margin=new Padding(0,0,5,0);
        dhcpAction.Font=new Font("Segoe UI Semibold",9.25f);
        dhcpAction.Click+=async(_,_)=>await EnableDhcpAsync();
        noticeTip.SetToolTip(dhcpAction,"Повернути автоматичне отримання IPv4 та DNS");
        mgmtAction=Button("Керування");((FlatActionButton)mgmtAction).Glyph="external";mgmtAction.Dock=DockStyle.Fill;
        mgmtAction.Margin=new Padding(5,0,0,0);
        mgmtAction.Font=new Font("Segoe UI Semibold",9.25f);
        mgmtAction.Click+=(_,_)=>OpenPrimaryManagement(SelectedProfile());
        noticeTip.SetToolTip(mgmtAction,"Відкрити керування основним пристроєм профілю");
        actionHost.Controls.Add(dhcpAction,0,0);actionHost.Controls.Add(mgmtAction,1,0);
        left.Controls.Add(mainAction,0,4);
        left.Controls.Add(actionHost,0,5);
        var tools=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=new Padding(0,0,0,7)};
        for(int i=0;i<3;i++)tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
        registryButton=Button("Пристрої");historyButton=Button("Історія");archivedButton=Button("Архів");
        ((FlatActionButton)registryButton).Glyph="devices";((FlatActionButton)historyButton).Glyph="history";((FlatActionButton)archivedButton).Glyph="archive";
        registryButton.Font=historyButton.Font=archivedButton.Font=new Font("Segoe UI",9f);
        foreach(var (button,col) in new[]{(registryButton,0),(historyButton,1),(archivedButton,2)})
        {button.Dock=DockStyle.Fill;button.Margin=new Padding(0,0,col<2?5:0,0);tools.Controls.Add(button,col,0);}
        registryButton.Click+=(_,_)=>OpenRegistry();
        historyButton.Click+=(_,_)=>OpenHistory();
        archivedButton.Click+=(_,_)=>OpenArchive();
        left.Controls.Add(tools,0,3);
        leftCard.Controls.Add(left);

        rightCard=Card();rightCard.Padding=new Padding(15,12,9,10);
        content.Controls.Add(rightCard,1,0);
        var right=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Margin=new Padding(0)};
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute,37));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute,72));
        right.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute,23));
        var infoHeader=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};
        infoHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,70));
        infoHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,30));
        // Fixed one-line label; no invisible second line on narrow windows.
        var currentTitle = new Label
        {
            Text="Поточні параметри адаптера", Dock=DockStyle.Fill, AutoSize=false,
            AutoEllipsis=true, TextAlign=ContentAlignment.MiddleLeft,
            Font=new Font("Segoe UI",10.5f,FontStyle.Bold),Margin=new Padding(0)
        };
        infoHeader.Controls.Add(currentTitle,0,0);
        infoHeader.Controls.Add(toast,1,0);
        right.Controls.Add(infoHeader,0,0);
        activeCard.Margin=new Padding(0,0,10,10);
        activeCard.CopyRequested+=text=>{try{Clipboard.SetText(text);Notice("Скопійовано: "+text,0);}catch(Exception){/* clipboard busy */}};
        right.Controls.Add(activeCard,0,1);
        tileHost.Controls.Add(tileGrid);right.Controls.Add(tileHost,0,2);
        note.Margin=new Padding(1,2,0,0);
        note.AutoEllipsis=true;note.AutoSize=false;note.Dock=DockStyle.Fill;
        note.TextAlign=ContentAlignment.MiddleLeft;
        right.Controls.Add(note,0,3);
        rightCard.Controls.Add(right);
        foreach(var (key,monitor) in new[]{
            ("IPv4",true),("Маска",false),("Шлюз",true),("Режим роботи",false),
            ("DNS 1",true),("DNS 2",true),("MAC",false),("Адаптер",false)})
        {
            var tile=new StatusTile(key,monitor);
            tile.CheckRequested+=async(t,method)=>await CheckReachAsync(t,method);
            tile.Copied+=t=>Notice("Значення скопійовано: "+t.Target,0);
            tiles[key]=tile;
        }
        if(tiles.TryGetValue("Шлюз",out var gatewayTile))
        {
            gatewayTile.SupportsLive=true;
            gatewayTile.LiveToggled+=(_,on)=>{if(on)StartLiveMonitor();else StopLiveMonitor();};
        }
        liveTimer.Tick+=async(_,_)=>await LiveTickAsync();
        tileHost.Controls.Add(tileScrollBar);
        tileScrollBar.ValueChanged+=(_,_)=>{tileScroll=tileScrollBar.Value;LayoutTiles(true);};
        tileHost.MouseWheel+=TileWheel;tileGrid.MouseWheel+=TileWheel;tileScrollBar.MouseWheel+=TileWheel;
        foreach(var tile in tiles.Values)HookTileWheel(tile);
        root.Controls.Add(footer,0,3);
    }

    // ---------- live ping (manual opt-in from the gateway tile) ----------
    private void StartLiveMonitor(){liveSamples.Clear();liveGateway="";liveTimer.Start();_=LiveTickAsync();}
    private void StopLiveMonitor(){liveTimer.Stop();liveSamples.Clear();if(tiles.TryGetValue("Шлюз",out var t))t.SetLive(null);}
    private void ResetLiveMonitor(){liveTimer.Stop();liveSamples.Clear();liveGateway="";if(tiles.TryGetValue("Шлюз",out var t))t.ResetLive();}
    private async Task LiveTickAsync()
    {
        if(liveBusy||busy||!Visible||WindowState==FormWindowState.Minimized)return;
        var snap=current;
        if(snap==null||!snap.Connected||!IPAddress.TryParse(snap.Gateway,out var gateway)||
           gateway.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork)return;
        liveBusy=true;
        try
        {
            if(liveGateway!=snap.Gateway){liveSamples.Clear();liveGateway=snap.Gateway;}
            double? latency=null;
            try
            {
                using var ping=new Ping();
                var reply=await ping.SendPingAsync(gateway,900);
                if(reply.Status==IPStatus.Success)latency=reply.RoundtripTime;
            }
            catch(PingException){}
            catch(System.Net.Sockets.SocketException){}
            if(IsDisposed||!liveTimer.Enabled)return;
            liveSamples.Add(latency);
            if(liveSamples.Count>60)liveSamples.RemoveAt(0);
            if(tiles.TryGetValue("Шлюз",out var tile))tile.SetLive(liveSamples.ToList());
        }
        finally{liveBusy=false;}
    }
    // ---------- compact mode ----------
    private void ToggleCompact()
    {
        float scale=Math.Max(1f,DeviceDpi/96f);
        compact=!compact;
        SuspendLayout();
        try
        {
            if(compact)
            {
                if(WindowState!=FormWindowState.Normal)WindowState=FormWindowState.Normal;
                normalClientSize=ClientSize;normalMinimumSize=MinimumSize;
                MinimumSize=new Size(1,1);
                rightCard.Visible=false;
                contentLayout.ColumnStyles[0]=new ColumnStyle(SizeType.Percent,100);
                contentLayout.ColumnStyles[1]=new ColumnStyle(SizeType.Absolute,0);
                leftCard.Margin=new Padding(0);
                headerLayout.ColumnStyles[2]=new ColumnStyle(SizeType.Absolute,0);linkStatus.Visible=false;
                refreshAdaptersButton.Visible=false;adapterLayoutRef.ColumnStyles[2]=new ColumnStyle(SizeType.Absolute,0);
                ClientSize=new Size((int)Math.Round(540*scale),Math.Max(ClientSize.Height,(int)Math.Round(600*scale)));
                MinimumSize=new Size((int)Math.Round(480*scale),(int)Math.Round(520*scale));
            }
            else
            {
                MinimumSize=normalMinimumSize;
                rightCard.Visible=true;
                contentLayout.ColumnStyles[0]=new ColumnStyle(SizeType.Absolute,372);
                contentLayout.ColumnStyles[1]=new ColumnStyle(SizeType.Percent,100);
                leftCard.Margin=new Padding(0,0,11,0);
                headerLayout.ColumnStyles[2]=new ColumnStyle(SizeType.Absolute,300);linkStatus.Visible=true;
                refreshAdaptersButton.Visible=true;adapterLayoutRef.ColumnStyles[2]=new ColumnStyle(SizeType.Absolute,153);
                if(normalClientSize.Width>0)ClientSize=normalClientSize;
            }
        }
        finally{ResumeLayout(true);}
        if(!compact)LayoutTiles(true);
    }
    private void SystemPreferenceChanged(object? sender,UserPreferenceChangedEventArgs e)
    {
        if(preferences.ThemeMode!="system"||e.Category!=UserPreferenceCategory.General)return;
        try
        {
            if(IsHandleCreated&&!IsDisposed)
                BeginInvoke((MethodInvoker)(()=>
                {
                    bool dark=SystemTheme.IsDark();
                    if(dark!=darkMode){darkMode=dark;ApplyThemeAnimated();}
                }));
        }
        catch(InvalidOperationException){}
    }
    private void SetSearchVisible(bool show)
    {
        var host=profileSearch.Parent;
        host?.SuspendLayout();
        profileSearch.Visible=show;
        profilesTitle.Visible=!show;
        groupButton.Visible=!show;
        host?.ResumeLayout(true);
        if(show)profileSearch.Focus();
        else if(profileSearch.TextLength>0)profileSearch.Clear();
    }
    // An empty search box closes when the user clicks anywhere else in the window.
    private sealed class OutsideClickFilter:IMessageFilter
    {
        private readonly Action<Control?> handler;
        public OutsideClickFilter(Action<Control?> handler){this.handler=handler;}
        public bool PreFilterMessage(ref Message m)
        {
            if(m.Msg==0x0201||m.Msg==0x0204)handler(Control.FromHandle(m.HWnd));
            return false;
        }
    }
    private OutsideClickFilter? outsideClick;
    private void HandleOutsideClick(Control? clicked)
    {
        if(!profileSearch.Visible||profileSearch.TextLength>0||clicked==null)return;
        if(clicked==profileSearch||clicked==searchToggle)return;
        for(Control? c=clicked;c!=null;c=c.Parent)
            if(c==this){BeginInvoke((MethodInvoker)(()=>{if(!IsDisposed&&profileSearch.Visible&&profileSearch.TextLength==0)SetSearchVisible(false);}));return;}
    }
    private bool resizing,tileLayoutQueued,statusReading,statusAgain;
    // Several resize events arrive per frame; coalesce them into a single layout pass.
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
    {
        if(keyData==(Keys.Control|Keys.K)){ShowPalette();return true;}
        return base.ProcessCmdKey(ref msg,keyData);
    }
    private void ShowPalette()
    {
        if(busy)return;
        var commands=new List<PaletteCommand>();
        foreach(var p in data.Where(x=>!x.Archived&&!IsHeader(x)&&!IsFolder(x)).OrderByDescending(x=>x.Favorite).ThenBy(x=>x.SortOrder))
        {
            var profile=p;
            commands.Add(new("Застосувати: "+profile.Name,string.IsNullOrWhiteSpace(profile.Address)?"профіль":profile.Address,
                ()=>{_=ApplyProfileAsync(profile);}));
        }
        commands.Add(new("Увімкнути DHCP","адаптер",()=>{_=EnableDhcpAsync();}));
        commands.Add(new("Сканувати мережу","сканер",OpenScanner));
        commands.Add(new("Історія сканувань","історія",()=>OpenHistory()));
        commands.Add(new("Оновити адаптери","F5",()=>ScanAdapters(keepSelection:true)));
        commands.Add(new("Нова папка","профілі",CreateFolder));
        commands.Add(new("Компактний режим","вигляд",ToggleCompact));
        commands.Add(new("Налаштування","програма",OpenSettings));
        using var palette=new CommandPalette(theme,commands);
        palette.Location=new Point(Left+(Width-palette.Width)/2,Top+Math.Max(40,(int)(Height*0.18)));
        palette.ShowDialog(this);
        var chosen=palette.Chosen;
        if(chosen!=null)BeginInvoke((MethodInvoker)(()=>
        {
            try{chosen.Run();}catch(Exception ex){Notice("Команду не виконано: "+ex.Message,2,ex.ToString());}
        }));
    }
    private readonly Dictionary<bool,Icon> trayStateIcons=new();
    private Icon TrayStateIcon(bool connected)
    {
        if(trayStateIcons.TryGetValue(connected,out var cached))return cached;
        using var bmp=new Bitmap(32,32);
        using(var g=Graphics.FromImage(bmp))
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            using(var baseImage=(Icon??SystemIcons.Application).ToBitmap())g.DrawImage(baseImage,new Rectangle(0,0,32,32));
            var dot=new Rectangle(18,18,13,13);
            using(var ring=new SolidBrush(Color.FromArgb(24,30,38)))g.FillEllipse(ring,dot.X-2,dot.Y-2,dot.Width+4,dot.Height+4);
            using(var fill=new SolidBrush(connected?Color.FromArgb(74,222,128):Color.FromArgb(139,155,173)))g.FillEllipse(fill,dot);
        }
        var icon=Icon.FromHandle(bmp.GetHicon()); // two small icons for the whole run
        trayStateIcons[connected]=icon;return icon;
    }
    private void UpdateWindowState(IpProfile? activeProfile,NetworkSnapshot? snap,bool connected)
    {
        string ip=connected&&snap!=null&&snap.IPv4.Length>0?snap.IPv4:"";
        string label=activeProfile?.Name??(snap==null?"":snap.Dhcp==true?"DHCP":"");
        string title="Network Manager"+(label.Length>0?" · "+label:"")+(ip.Length>0?" · "+ip:"");
        if(Text!=title)Text=title;
        string tip=title.Length>63?title[..63]:title;
        if(tray.Text!=tip)tray.Text=tip;
        try{tray.Icon=TrayStateIcon(connected);}catch{}
    }
    private void QueueTileLayout()
    {
        if(tileLayoutQueued||!IsHandleCreated)return;
        tileLayoutQueued=true;
        BeginInvoke((MethodInvoker)(()=>{tileLayoutQueued=false;LayoutTiles();}));
    }
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        PerformLayout();LayoutTiles(true); // first frame is already laid out
    }
    private void LayoutTiles(bool force=false)
    {
        if((!IsHandleCreated && !force) || tileHost.IsDisposed || tiles.Count==0) return;
        float scale=Math.Max(1f,DeviceDpi/96f);
        int hostWidth=Math.Max(1,tileHost.ClientSize.Width), height=Math.Max(1,tileHost.ClientSize.Height);
        int gap=(int)Math.Round(10*scale);
        int barWidth=(int)Math.Round(10*scale);
        int minWidth=(int)Math.Round(150*scale), minHeight=(int)Math.Round(80*scale), preferredHeight=(int)Math.Round(112*scale);
        int count=tiles.Count;
        // Fewer columns look calmer; pick the smallest column count whose tiles are wide enough AND whose
        // rows fit the viewport. If nothing fits, tiles keep a minimum height and a thin scroll bar appears.
        (int columns,int tileHeight,bool fits,int width) Evaluate(int width)
        {
            int maxColumns=Math.Clamp((width+gap)/(minWidth+gap),1,4);
            for(int c=1;c<=maxColumns;c++)
            {
                int r=(count+c-1)/c;
                int h=(height-(r-1)*gap)/r;
                if(h>=minHeight)return(c,Math.Min(preferredHeight,h),true,width);
            }
            return(maxColumns,minHeight,false,width);
        }
        var layout=Evaluate(hostWidth);
        if(!layout.fits)layout=Evaluate(hostWidth-barWidth-gap);
        int columns=layout.columns,tileHeight=layout.tileHeight;
        int rows=(count+columns-1)/columns;
        int tileWidth=Math.Max(1,(layout.width-(columns-1)*gap)/columns);
        int contentHeight=rows*tileHeight+(rows-1)*gap;
        int maxScroll=layout.fits?0:Math.Max(0,contentHeight-height);
        tileScroll=Math.Clamp(tileScroll,0,maxScroll);
        tileGrid.SuspendLayout();
        try
        {
            int index=0;
            foreach(var tile in tiles.Values)
            {
                if(tile.Parent!=tileGrid)tileGrid.Controls.Add(tile);
                tile.Dock=DockStyle.None;tile.Margin=new Padding(0);
                int column=index%columns,row=index/columns;
                tile.SetBounds(column*(tileWidth+gap),row*(tileHeight+gap)-tileScroll,tileWidth,tileHeight);
                index++;
            }
        }
        finally{tileGrid.ResumeLayout(false);}
        // Text measuring is the expensive part: skip it while the window edge is being dragged.
        if(resizing&&!force){ UpdateTileBar(); return; }
        // One font size for every tile: the smallest that still fits the longest value.
        float uniform=12.5f;
        foreach(var tile in tiles.Values){tile.RefreshLayout();uniform=Math.Min(uniform,tile.BestSize());}
        foreach(var tile in tiles.Values)tile.ApplySize(uniform);
        UpdateTileBar();
        void UpdateTileBar()
        {
        bool needBar=maxScroll>0;
        if(needBar)
        {
            tileScrollBar.SetBounds(hostWidth-barWidth,0,barWidth,height);
            tileScrollBar.Configure(maxScroll,height,tileScroll);
            if(!tileScrollBar.Visible)tileScrollBar.Visible=true;
            tileScrollBar.BringToFront();
        }
        else if(tileScrollBar.Visible)tileScrollBar.Visible=false;
        }
    }
    // No scrollbars: if a very small window still cannot fit every tile, the mouse wheel scrolls them.
    private void TileWheel(object? sender,MouseEventArgs e)
    {
        tileScroll=Math.Max(0,tileScroll-Math.Sign(e.Delta)*(int)Math.Round(36*Math.Max(1f,DeviceDpi/96f)));
        LayoutTiles(true);
    }
    private void HookTileWheel(Control c)
    {
        c.MouseWheel+=TileWheel;
        foreach(Control child in c.Controls)HookTileWheel(child);
    }

    private void ApplyThemeAnimated()
    {
        SuspendLayout();
        FadeOverlay.Run(this,root,ApplyTheme);
        ResumeLayout(true);
    }
    private void ApplyTheme()
    {
        theme=new Theme(darkMode,preferences.AccentHex);
        BackColor=theme.Background;ForeColor=theme.Foreground;
        root.BackColor=theme.Background;
        foreach(var panel in new[]{leftCard,rightCard,adapterCard}) panel.BackColor=theme.Card;
        foreach(var control in Walk(root))
        {
            if(control is TableLayoutPanel or FlowLayoutPanel)control.BackColor=
                IsWithinCard(control)?theme.Card:theme.Background;
            if(control is Label label && label!=toast) label.ForeColor=theme.Foreground;
        }
        headline.ForeColor=theme.Foreground;subtitle.ForeColor=theme.Muted;footer.ForeColor=theme.Muted;
        note.ForeColor=theme.Muted;
        linkStatus.SetTheme(theme);activeCard.SetTheme(theme);
        foreach(var b in new[]{scanButton,refreshAdaptersButton,newButton,editButton,deleteButton,registryButton,historyButton,archivedButton,mainAction,dhcpAction,mgmtAction,searchToggle,groupButton})
        {
            var primary=b==mainAction;
            b.UseVisualStyleBackColor=false;
            b.BackColor=primary?theme.Accent:theme.Input;
            b.ForeColor=primary?theme.OnAccent:theme.Foreground;
            b.FlatAppearance.BorderSize=0;
        }
        darkSwitch.SetTheme(theme);
        if(profilesTitle.Parent is Control header)header.BackColor=theme.Card;
        profileSearch.BackColor=theme.Input;profileSearch.ForeColor=theme.Foreground;
        searchToggle.BackColor=theme.Input;searchToggle.ForeColor=theme.Foreground;
        if(searchToggle is SearchIconButton searchIcon){searchIcon.GlyphColor=theme.Foreground;searchIcon.Invalidate();}
        deleteButton.FlatAppearance.BorderSize=1;
        deleteButton.FlatAppearance.BorderColor=theme.Red;
        deleteButton.ForeColor=theme.Red;
        picker.SetTheme(theme);
        profiles.BackColor=theme.Input;profiles.ForeColor=theme.Foreground;
        NativeTheme.Apply(profiles,theme.Dark);
        tileGrid.BackColor=theme.Card;
        tileHost.BackColor=theme.Card;
        foreach(var tile in tiles.Values)tile.SetTheme(theme);
        tileScrollBar.SetTheme(theme);
        brand.BackColor=theme.Background;
        brand.Invalidate();profiles.Invalidate();
        RefreshActionButtons();
        WinTitlebar.Update(this,theme.Dark);
        SetToastColors();
        trayMenu.Renderer=new FlatMenuRenderer(theme);
        trayMenu.BackColor=theme.Card;trayMenu.ForeColor=theme.Foreground;
        Opacity=1.0; // window transparency was removed in the redesign
    }
    private bool IsWithinCard(Control c)
    {
        Control? p=c.Parent;
        while(p!=null){if(p==adapterCard||p==leftCard||p==rightCard)return true;p=p.Parent;}
        return false;
    }
    private static IEnumerable<Control> Walk(Control parent)
    {
        foreach(Control c in parent.Controls)
        {
            yield return c;
            foreach(var sub in Walk(c))yield return sub;
        }
    }

    private void OpenSettings()
    {
        if(busy)return;
        SavePreferences();
        using var settings=new SettingsDialog(preferences,theme,storeDir);
        if(settings.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            preferences.ThemeMode=settings.ThemeMode;preferences.DarkMode=settings.DarkMode;
            darkMode=preferences.ThemeMode=="system"?SystemTheme.IsDark():settings.DarkMode;
            preferences.AccentHex=settings.AccentHex;
            preferences.TransparencyEnabled=settings.TransparencyEnabled;
            preferences.WindowOpacity=settings.WindowOpacity;
            preferences.TrayEnabled=settings.TrayEnabled;
            ApplyThemeAnimated();UpdateTrayVisibility();SavePreferences();
            Notice("Налаштування збережено",0);
        }
        catch(Exception ex)
        { Notice("Не вдалося зберегти налаштування",2,ex.ToString()); }
    }
    private void OpenScanner()
    {
        if(busy)return;
        var p=SelectedProfile();
        if(p==null){Notice("Вибери профіль для сканування",1);return;}
        if(string.IsNullOrEmpty(picker.SelectedId))
        {Notice("Спочатку вибери мережевий адаптер",1);return;}
        var liveSnapshot=NetworkSnapshot.Read(picker.SelectedId);
        if(liveSnapshot?.Dhcp==true&&!ProfileRules.IsActive(p,liveSnapshot))
            Notice($"Адаптер у DHCP — результат і історія збережуться у вибраному профілі «{p.Name}».",0);
        else if(!ProfileRules.IsActive(p,liveSnapshot))
        {
            // The scan history is stored per profile, so it must go to the profile whose network is really
            // configured on the adapter, not to whatever happens to be highlighted in the list.
            var activeProfile=data.FirstOrDefault(x=>!x.Archived&&ProfileRules.IsActive(x,liveSnapshot));
            if(activeProfile!=null)
            {
                Notice($"«{p.Name}» не активний. Сканування й історія — у активному профілі «{activeProfile.Name}».",1);
                p=activeProfile;
            }
            else if(!UiDialogs.Confirm(this,theme,"Профіль не активований",
                $"Профіль «{p.Name}» зараз не застосований до адаптера"+
                (liveSnapshot?.Dhcp==true?" (працює DHCP).":" (поточна адреса не збігається з жодним профілем).")+
                $"\n\nРезультат і історія цього сканування збережуться в профілі «{p.Name}», хоча мережа адаптера інша.\n\n"+
                "Щоб історія була точною, спершу застосуй профіль.","Все одно сканувати"))return;
        }
        try
        {
            using var window=new NetworkScannerForm(picker.SelectedId,liveSnapshot,theme,p,storeDir);
            window.ShowDialog(this);
        }
        catch(Exception ex){Notice("Не вдалося відкрити сканер мережі",2,ex.ToString());}
    }
    private void OpenRegistry(IpProfile? p=null)
    {
        p??=SelectedProfile();if(p==null){Notice("Вибери профіль",1);return;}
        try
        {
            var profile=p;
            using var dlg=new DeviceRegistryForm(profile,storeDir,theme,device=>
            {
                profile.PrimaryDeviceId=device.Id;Persist();RefreshActionButtons();
                Notice("Основний MGMT: "+device.DisplayName,0);
            });
            dlg.ShowDialog(this);RefreshActionButtons();
        }
        catch(Exception ex){Notice("Не вдалося відкрити реєстр",2,ex.ToString());}
    }
    private void OpenPrimaryManagement(IpProfile? p)
    {
        if(p==null){Notice("Вибери профіль",1);return;}
        try
        {
            var devices=new ProfileWorkspace(storeDir,p.Id).Devices();
            var device=devices.FirstOrDefault(d=>d.Id==p.PrimaryDeviceId);
            if(device==null)
            {
                Notice("Основний MGMT ще не вибраний · відкрий «Пристрої»",1);
                return;
            }
            ManagementLauncher.Open(this,device);
            Notice("Відкрито MGMT: "+device.DisplayName,0);
        }
        catch(Exception ex){Notice("Не вдалося відкрити MGMT",2,ex.ToString());}
    }
    private void OpenHistory(IpProfile? p=null)
    {
        p??=SelectedProfile();if(p==null){Notice("Вибери профіль",1);return;}
        try{using var dlg=new ScanHistoryForm(p,storeDir,theme);dlg.ShowDialog(this);}
        catch(Exception ex){Notice("Не вдалося відкрити історію",2,ex.ToString());}
    }
    private void OpenArchive()
    {
        using var dlg=new ArchiveProfilesDialog(data.Where(p=>p.Archived).ToList(),theme);
        if(dlg.ShowDialog(this)!=DialogResult.OK || dlg.SelectedId.Length==0)return;
        var p=data.FirstOrDefault(x=>x.Id==dlg.SelectedId);if(p==null)return;
        try
        {
            string currentPath=Path.Combine(storeDir,"Data","Profiles",p.Id);
            string archivePath=Path.Combine(storeDir,"Data","ArchivedProfiles",p.Id);
            if(dlg.Restore)
            {
                if(Directory.Exists(archivePath))
                {
                    if(Directory.Exists(currentPath))throw new IOException("Папка профілю вже існує.");
                    Directory.CreateDirectory(Path.GetDirectoryName(currentPath)!);
                    Directory.Move(archivePath,currentPath);
                }
                p.Archived=false;Persist();BindProfiles();Notice("Профіль відновлено: "+p.Name,0);
            }
            else if(UiDialogs.Confirm(this,theme,"Видалити назавжди",$"Видалити «{p.Name}» та всі пристрої й історію без можливості відновлення?", "Видалити"))
            {
                // Move through an archive folder in case this was an older profile.
                if(Directory.Exists(archivePath))Directory.Delete(archivePath,true);
                if(Directory.Exists(currentPath))Directory.Delete(currentPath,true);
                data.Remove(p);Persist();BindProfiles();Notice("Профіль видалено назавжди",0);
            }
        }
        catch(Exception ex){Notice("Помилка роботи з архівом",2,ex.ToString());}
    }
    private void ArchiveProfile(IpProfile? p=null)
    {
        p??=SelectedProfile();if(p==null)return;
        if(!UiDialogs.Confirm(this,theme,"Архівувати профіль",$"Приховати «{p.Name}» з основного списку? Пристрої та історія збережуться.","Архівувати"))return;
        try{new ProfileWorkspace(storeDir,p.Id).Archive(p.Name);p.Archived=true;Persist();BindProfiles();Notice("Профіль в архіві",0);}
        catch(Exception ex){Notice("Помилка архівації",2,ex.ToString());}
    }
    private void ExportProfile(IpProfile? p=null)
    {
        p??=SelectedProfile();if(p==null)return;
        using var dlg=new SaveFileDialog{Filter="Network Manager profile (*.zip)|*.zip",FileName="profile-"+p.Name+".zip"};
        if(dlg.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            using var archive=System.IO.Compression.ZipFile.Open(dlg.FileName,System.IO.Compression.ZipArchiveMode.Create);
            var entry=archive.CreateEntry("profile.json");
            using(var writer=new StreamWriter(entry.Open(),new UTF8Encoding(false)))writer.Write(JsonSerializer.Serialize(p,new JsonSerializerOptions{WriteIndented=true}));
            var directory=new ProfileWorkspace(storeDir,p.Id).DirectoryPath;
            if(Directory.Exists(directory))foreach(var file in Directory.GetFiles(directory,"*",SearchOption.AllDirectories))
                archive.CreateEntryFromFile(file,"Data/"+Path.GetRelativePath(directory,file).Replace('\\','/'));
            Notice("Профіль експортовано",0);
        }
        catch(Exception ex){Notice("Не вдалося експортувати профіль",2,ex.ToString());}
    }
    private void RestoreWindowPlacement()
    {
        if(!preferences.HasWindowPlacement)return;
        var bounds=new Rectangle(preferences.WindowLeft,preferences.WindowTop,
            Math.Max(MinimumSize.Width,preferences.WindowWidth),
            Math.Max(MinimumSize.Height,preferences.WindowHeight));
        // A second monitor may have been disconnected since the last session.
        if(!Screen.AllScreens.Any(s=>Rectangle.Intersect(s.WorkingArea,bounds).Width>=100 &&
            Rectangle.Intersect(s.WorkingArea,bounds).Height>=80))return;
        StartPosition=FormStartPosition.Manual;
        Bounds=bounds;
    }
    private void SchedulePlacementSave()
    {
        if(!placementReady || WindowState!=FormWindowState.Normal || !Visible)return;
        placementTimer.Stop();placementTimer.Start();
    }
    private void RememberWindowPlacement()
    {
        if(!placementReady || compact || WindowState!=FormWindowState.Normal)return;
        var r=Bounds;
        if(r.Width<MinimumSize.Width || r.Height<MinimumSize.Height)return;
        preferences.HasWindowPlacement=true;
        preferences.WindowLeft=r.Left;preferences.WindowTop=r.Top;
        preferences.WindowWidth=r.Width;preferences.WindowHeight=r.Height;
    }
    private void LoadPreferences()
    {
        try
        {
            if(File.Exists(SettingsFile))
                preferences=JsonSerializer.Deserialize<UiPreferences>(File.ReadAllText(SettingsFile,Encoding.UTF8))??new();
            darkMode=preferences.ThemeMode=="system"?SystemTheme.IsDark():preferences.DarkMode;
            if(string.IsNullOrWhiteSpace(preferences.AccentHex))preferences.AccentHex="#4990F4";
        }
        catch{preferences=new UiPreferences();}
    }
    private void SavePreferences()
    {
        try
        {
            Directory.CreateDirectory(storeDir);
            preferences.DarkMode=darkMode;
            preferences.SelectedAdapterId=picker.SelectedId;
            File.WriteAllText(SettingsFile,JsonSerializer.Serialize(preferences),new UTF8Encoding(false));
        }
        catch { /* UI preferences never block network operations. */ }
    }
    private void LoadProfiles()
    {
        try
        {
            Directory.CreateDirectory(storeDir);
            bool migration=false;
            string? source=File.Exists(StoreFile)?StoreFile:File.Exists(StoreFile+".bak")?StoreFile+".bak":null;
            if(source!=null)
            {
                string json;
                try
                {
                    json=File.ReadAllText(source,Encoding.UTF8);
                    using var probe=JsonDocument.Parse(json);
                    if(probe.RootElement.ValueKind!=JsonValueKind.Array)throw new JsonException("profiles.json is not an array");
                    migration=probe.RootElement.EnumerateArray().Any(e=>e.ValueKind!=JsonValueKind.Object||!e.TryGetProperty("Id",out _));
                }
                catch(JsonException)
                {
                    // Preserve the damaged file and fall back to the last good backup.
                    string stamp=DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    try{File.Copy(StoreFile,StoreFile+".corrupt-"+stamp,true);}catch{}
                    if(source==StoreFile&&File.Exists(StoreFile+".bak"))
                    {
                        json=File.ReadAllText(StoreFile+".bak",Encoding.UTF8);
                        migration=true;
                        Notice("profiles.json пошкоджено — відновлено з резервної копії (.bak)",1);
                    }
                    else throw;
                }
                data.AddRange(JsonSerializer.Deserialize<List<IpProfile>>(json)??new());
                foreach(var p in data)
                    if(string.IsNullOrWhiteSpace(p.Id) || data.Count(q=>q.Id==p.Id)>1)
                    {p.Id=Guid.NewGuid().ToString("N");migration=true;}
            }
            else migration=true;
            if(migration)Persist();
            LoadFolders();
            BindProfiles();
        }
        catch(Exception ex){Notice("Не вдалося прочитати профілі",2,ex.ToString());}
    }
    private void Persist()
    {
        Directory.CreateDirectory(storeDir);
        string temp=StoreFile+".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true}),new UTF8Encoding(false));
        // Never replace a known-good backup with an empty or corrupt JSON document.
        if (ProfileWorkspace.IsValidJsonFile(StoreFile))
        {
            try
            {
                using var json=JsonDocument.Parse(File.ReadAllText(StoreFile,Encoding.UTF8));
                if(json.RootElement.ValueKind==JsonValueKind.Array)
                    File.Copy(StoreFile, StoreFile + ".bak", true);
            }
            catch(JsonException) { /* Preserve the previous good backup. */ }
        }
        File.Move(temp,StoreFile,true);
    }

    private void LoadFolders()
    {
        folders.Clear();
        folders.AddRange(ProfileWorkspace.Read(GroupsFile,new List<ProfileGroup>())
            .Where(g=>!string.IsNullOrWhiteSpace(g.Id)&&!string.IsNullOrWhiteSpace(g.Name))
            .GroupBy(g=>g.Id,StringComparer.OrdinalIgnoreCase).Select(x=>x.First()));
        bool migrated=false;
        foreach(var p in data)
        {
            if(!string.IsNullOrWhiteSpace(p.GroupId))
            {
                var known=folders.FirstOrDefault(f=>f.Id==p.GroupId);
                if(known!=null){p.Group=known.Name;continue;}
                p.GroupId="";migrated=true;
            }
            if(string.IsNullOrWhiteSpace(p.Group))continue;
            var folder=folders.FirstOrDefault(f=>f.Name.Equals(p.Group,StringComparison.OrdinalIgnoreCase));
            if(folder==null)
            {
                folder=new ProfileGroup{Id=Guid.NewGuid().ToString("N"),Name=p.Group,
                    SortOrder=folders.Count,Expanded=true};
                folders.Add(folder);migrated=true;
            }
            p.GroupId=folder.Id;migrated=true;
        }
        if(migrated){PersistFolders();Persist();}
    }
    private void PersistFolders() => ProfileWorkspace.Write(GroupsFile,folders);

    private void CreateFolder()
    {
        using var form=new ProfileGroupDialog(null,theme);
        if(form.ShowDialog(this)!=DialogResult.OK||form.Result==null)return;
        if(folders.Any(x=>x.Name.Equals(form.Result.Name,StringComparison.OrdinalIgnoreCase)))
        {Notice("Папка з такою назвою вже існує",1);return;}
        form.Result.SortOrder=folders.Count;
        folders.Add(form.Result);PersistFolders();BindProfiles();
        Notice("Створено папку «"+form.Result.Name+"»",0);
    }
    private void EditFolder(ProfileGroup folder)
    {
        using var form=new ProfileGroupDialog(folder,theme);
        if(form.ShowDialog(this)!=DialogResult.OK||form.Result==null)return;
        if(folders.Any(x=>x.Id!=folder.Id&&x.Name.Equals(form.Result.Name,StringComparison.OrdinalIgnoreCase)))
        {Notice("Папка з такою назвою вже існує",1);return;}
        folder.Name=form.Result.Name;folder.Icon=form.Result.Icon;folder.Color=form.Result.Color;
        foreach(var p in data.Where(p=>p.GroupId==folder.Id))p.Group=folder.Name;
        PersistFolders();Persist();BindProfiles();
    }
    private void DeleteFolder(ProfileGroup folder)
    {
        if(!UiDialogs.Confirm(this,theme,"Видалити папку",
            $"Видалити папку «{folder.Name}»? Усі профілі залишаться в розділі «Без групи». Історія та пристрої збережуться.","Видалити папку"))return;
        foreach(var p in data.Where(p=>p.GroupId==folder.Id)){p.GroupId="";p.Group="";}
        folders.Remove(folder);PersistFolders();Persist();BindProfiles();
    }
    private void ToggleFolderHeader(IpProfile header)
    {
        if(header.Id==FavoriteHeader)preferences.FavoritesExpanded=!preferences.FavoritesExpanded;
        else if(header.Id==UngroupedHeader)preferences.UngroupedExpanded=!preferences.UngroupedExpanded;
        else if(IsFolder(header))
        {
            var folder=folders.FirstOrDefault(f=>f.Id==header.Id[FolderPrefix.Length..]);
            if(folder==null)return;
            folder.Expanded=!folder.Expanded;PersistFolders();
        }
        else return;
        SavePreferences();BindProfiles();
    }
    private void ShowFolderMenu(ProfileGroup? group,Point location)
    {
        var menu=Menu();
        menu.Items.Add("+ Нова папка",null,(_,_)=>CreateFolder());
        if(group!=null)
        {
            menu.Items.Add("Редагувати папку",null,(_,_)=>EditFolder(group));
            menu.Items.Add("Папку вище",null,(_,_)=>MoveFolder(group,-1));
            menu.Items.Add("Папку нижче",null,(_,_)=>MoveFolder(group,1));
            menu.Items.Add("Видалити папку (зберегти профілі)",null,(_,_)=>DeleteFolder(group));
        }
        menu.Closed+=(_,_)=>{if(IsHandleCreated&&!IsDisposed)BeginInvoke((MethodInvoker)(()=>menu.Dispose()));};
        menu.Show(profiles,location);
    }
    private void MoveFolder(ProfileGroup folder,int step)
    {
        var ordered=folders.OrderBy(g=>g.SortOrder).ThenBy(g=>g.Name).ToList();
        int index=ordered.IndexOf(folder),next=index+step;
        if(index<0||next<0||next>=ordered.Count)return;
        (ordered[index],ordered[next])=(ordered[next],ordered[index]);
        for(int i=0;i<ordered.Count;i++)ordered[i].SortOrder=i;
        PersistFolders();BindProfiles();
    }
    // A profile can appear both as a Favorite shortcut and in its real folder.
    // Both rows refer to the *same* IpProfile object and stable ProfileID.
    private void BindProfiles(int? desired=null)
    {
        var previousId=SelectedProfile()?.Id;
        visibleProfiles.Clear();
        string search=profileSearch.Text.Trim();
        bool Match(IpProfile p) => !p.Archived && (search.Length==0 ||
            p.Name.Contains(search,StringComparison.OrdinalIgnoreCase) ||
            p.Address.Contains(search,StringComparison.OrdinalIgnoreCase) ||
            p.Group.Contains(search,StringComparison.OrdinalIgnoreCase));
        var candidates=data.Where(Match).ToList();
        var favorites=candidates.Where(p=>p.Favorite)
            .OrderBy(p=>p.FavoriteOrder).ThenBy(p=>p.SortOrder).ThenBy(p=>p.Name).ToList();
        if(favorites.Count>0)
        {
            visibleProfiles.Add(new IpProfile{Id=FavoriteHeader,Name=$"★ ОБРАНІ  ({favorites.Count})"});
            if(preferences.FavoritesExpanded||search.Length>0)visibleProfiles.AddRange(favorites);
        }
        foreach(var folder in folders.OrderBy(g=>g.SortOrder).ThenBy(g=>g.Name))
        {
            var entries=candidates.Where(p=>p.GroupId==folder.Id)
                .OrderBy(p=>p.SortOrder).ThenBy(p=>p.Name).ToList();
            if(search.Length>0&&entries.Count==0)continue;
            visibleProfiles.Add(new IpProfile{Id=FolderPrefix+folder.Id,Name=folder.Name,
                Icon=folder.Icon,Color=folder.Color});
            if(folder.Expanded||search.Length>0)visibleProfiles.AddRange(entries);
        }
        var ungrouped=candidates.Where(p=>string.IsNullOrWhiteSpace(p.GroupId)||
            !folders.Any(g=>g.Id==p.GroupId)).OrderBy(p=>p.SortOrder).ThenBy(p=>p.Name).ToList();
        if(ungrouped.Count>0)
        {
            bool showHeader=folders.Count>0||favorites.Count>0;
            if(showHeader)visibleProfiles.Add(new IpProfile{Id=UngroupedHeader,Name="БЕЗ ГРУПИ"});
            if(!showHeader||preferences.UngroupedExpanded||search.Length>0)visibleProfiles.AddRange(ungrouped);
        }
        profiles.BeginUpdate();profiles.Items.Clear();
        foreach(var p in visibleProfiles)profiles.Items.Add(p.Name);
        int index=visibleProfiles.FindIndex(p=>p.Id==previousId && !IsHeader(p));
        if(index<0&&desired.HasValue&&visibleProfiles.Count>0)
            index=Math.Clamp(desired.Value,0,visibleProfiles.Count-1);
        if(index<0)index=visibleProfiles.FindIndex(p=>!IsHeader(p));
        if(index>=0)profiles.SelectedIndex=index;
        profiles.EndUpdate();profiles.Invalidate();RefreshActionButtons();
    }
    private IpProfile? SelectedProfile()
    {
        int i=profiles.SelectedIndex;
        return i>=0&&i<visibleProfiles.Count&&!IsHeader(visibleProfiles[i])?visibleProfiles[i]:null;
    }
    private static readonly Font HeaderFont=new("Segoe UI Semibold",9);
    private static readonly Font BadgeFont=new("Segoe UI Semibold",7.5f);
    private void DrawProfile(object? sender,DrawItemEventArgs e)
    {
        if(e.Index<0||e.Index>=visibleProfiles.Count)return;
        IpProfile p=visibleProfiles[e.Index];
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        bool header=IsHeader(p);
        bool selected=!header&&(e.State&DrawItemState.Selected)!=0;
        using(var bg=new SolidBrush(header?theme.Card:selected?theme.Selected:theme.Input))
            g.FillRectangle(bg,e.Bounds);
        if(header)
        {
            bool expanded=p.Id==FavoriteHeader?preferences.FavoritesExpanded:
                p.Id==UngroupedHeader?preferences.UngroupedExpanded:
                folders.FirstOrDefault(f=>f.Id==p.Id[FolderPrefix.Length..])?.Expanded??true;
            var headerFont=HeaderFont;
            UiIcons.Draw(g,expanded?"chevron-down":"chevron-right",
                new Rectangle(e.Bounds.X+9,e.Bounds.Y+(e.Bounds.Height-14)/2,14,14),theme.Muted,2.4f);
            if(IsFolder(p))
                IconPainter.Paint(g,p.Icon,ProfileRules.ParseColor(p.Color),
                    new Rectangle(e.Bounds.X+33,e.Bounds.Y+8,18,18));
            TextRenderer.DrawText(g,p.Name,headerFont,
                new Rectangle(e.Bounds.X+(IsFolder(p)?57:33),e.Bounds.Y,e.Bounds.Width-(IsFolder(p)?62:38),e.Bounds.Height),
                IsFolder(p)?ProfileRules.ParseColor(p.Color):theme.Muted,
                TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            using var linePen=new Pen(theme.Border,1);
            g.DrawLine(linePen,e.Bounds.Left+10,e.Bounds.Bottom-1,e.Bounds.Right-10,e.Bounds.Bottom-1);
            return;
        }
        using(var strip=new SolidBrush(selected?theme.Accent:ProfileRules.ParseColor(p.Color)))
            g.FillRectangle(strip,e.Bounds.X,e.Bounds.Y+(selected?0:6),selected?4:3,selected?e.Bounds.Height:e.Bounds.Height-12);
        using(var handleBrush=new SolidBrush(theme.Muted))
            for(int y=0;y<3;y++)for(int x=0;x<2;x++)
                g.FillEllipse(handleBrush,e.Bounds.X+9+x*4,e.Bounds.Y+14+y*5,2,2);
        IconPainter.Paint(g,p.Icon,ProfileRules.ParseColor(p.Color),
            new Rectangle(e.Bounds.X+24,e.Bounds.Y+9,23,23));
        bool active=ProfileRules.IsActive(p,current);
        int left=e.Bounds.X+53;
        if(p.Favorite)
        {
            UiIcons.Draw(g,"star-filled",new Rectangle(left,e.Bounds.Y+(e.Bounds.Height-14)/2,14,14),theme.Amber,2f);
            left+=20;
        }
        int end=active?e.Bounds.Right-69:e.Bounds.Right-7;
        TextRenderer.DrawText(g,p.Name,profiles.Font,
            new Rectangle(left,e.Bounds.Y,Math.Max(15,end-left),e.Bounds.Height),
            theme.Foreground,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|
            TextFormatFlags.Left|TextFormatFlags.NoPrefix);
        if(active)
        {
            var badge=new Rectangle(e.Bounds.Right-64,e.Bounds.Y+(e.Bounds.Height-20)/2,58,20);
            using(var fill=new SolidBrush(theme.Dark?Color.FromArgb(28,79,65):Color.FromArgb(218,244,229)))
                g.FillRectangle(fill,badge);
            TextRenderer.DrawText(g,"ACTIVE",BadgeFont,badge,theme.Green,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }
        if(dragTargetIndex==e.Index)
        {
            int y=dragTargetAfter?e.Bounds.Bottom-2:e.Bounds.Y+1;
            using var pen=new Pen(theme.Accent,2);
            g.DrawLine(pen,e.Bounds.Left+4,y,e.Bounds.Right-4,y);
        }
    }

    private void ProfilesMouseDown(object? sender,MouseEventArgs e)
    {
        int i=profiles.IndexFromPoint(e.Location);
        if(e.Button==MouseButtons.Left)
        {
            dragStart=e.Location;
            dragProfileId=profileSearch.TextLength==0&&i>=0&&i<visibleProfiles.Count&&
                !IsHeader(visibleProfiles[i])?visibleProfiles[i].Id:"";
            dragFromFavorite=IsFavoriteRow(i);
            return;
        }
        if(e.Button!=MouseButtons.Right||i<0||i>=visibleProfiles.Count)return;
        var p=visibleProfiles[i];
        if(IsHeader(p))
        {
            var group=IsFolder(p)?folders.FirstOrDefault(g=>g.Id==p.Id[FolderPrefix.Length..]):null;
            ShowFolderMenu(group,e.Location);return;
        }
        profiles.SelectedIndex=i;
        var menu=Menu();
        menu.Items.Add("Застосувати цей профіль",null,async(_,_)=>await ApplyProfileAsync(p));
        menu.Items.Add("Відкрити основний MGMT",null,(_,_)=>OpenPrimaryManagement(p));
        menu.Items.Add("Сканувати мережу",null,(_,_)=>OpenScanner());
        menu.Items.Add("Збережені пристрої",null,(_,_)=>OpenRegistry(p));
        menu.Items.Add("Історія сканувань",null,(_,_)=>OpenHistory(p));
        menu.Items.Add("Експорт профілю",null,(_,_)=>ExportProfile(p));
        var move=new ToolStripMenuItem("Перемістити до папки");
        move.DropDownItems.Add("Без групи",null,(_,_)=>MoveProfileToFolder(p,""));
        foreach(var folder in folders.OrderBy(f=>f.SortOrder))
        {
            string folderId=folder.Id;
            move.DropDownItems.Add(folder.Name,null,(_,_)=>MoveProfileToFolder(p,folderId));
        }
        menu.Items.Add(move);
        menu.Items.Add("Редагувати",null,(_,_)=>EditProfile());
        menu.Items.Add(p.Favorite?"Прибрати з обраних":"Додати до обраних",null,(_,_)=>ToggleFavorite(p));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Архівувати",null,(_,_)=>ArchiveProfile(p));
        menu.Items.Add("Видалити назавжди",null,(_,_)=>DeleteProfile());
        menu.Closed+=(_,_)=>
        {
            if(IsHandleCreated&&!IsDisposed)
                BeginInvoke((MethodInvoker)(() => menu.Dispose()));
        };
        menu.Show(profiles,e.Location);
    }
    private void MoveProfileToFolder(IpProfile p,string folderId)
    {
        var folder=folders.FirstOrDefault(g=>g.Id==folderId);
        p.GroupId=folder?.Id??"";p.Group=folder?.Name??"";
        if(folder!=null){folder.Expanded=true;PersistFolders();}
        p.SortOrder=data.Where(x=>x.Id!=p.Id&&x.GroupId==p.GroupId)
            .Select(x=>x.SortOrder).Where(x=>x<int.MaxValue).DefaultIfEmpty(-1).Max()+1;
        Persist();BindProfiles();
        int index=visibleProfiles.FindIndex(x=>x.Id==p.Id&&!IsHeader(x));
        if(index>=0)profiles.SelectedIndex=index;
        Notice("Профіль переміщено: "+(folder?.Name??"Без групи"),0);
    }
    private void ProfilesMouseMove(object? sender,MouseEventArgs e)
    {
        if(e.Button!=MouseButtons.Left||dragProfileId.Length==0||profileSearch.TextLength>0)return;
        var limit=SystemInformation.DragSize;
        if(Math.Abs(e.X-dragStart.X)<limit.Width/2 && Math.Abs(e.Y-dragStart.Y)<limit.Height/2)return;
        var id=dragProfileId;dragProfileId="";
        draggingProfiles=true;
        try{profiles.DoDragDrop(id,DragDropEffects.Move);}
        finally{draggingProfiles=false;ChangeDropMarker(-1,false);}
    }
    private void InvalidateProfileIndex(int index)
    {
        if(index<0||index>=profiles.Items.Count)return;
        profiles.Invalidate(profiles.GetItemRectangle(index),false);
    }
    private void ChangeDropMarker(int index,bool after)
    {
        if(index==dragTargetIndex&&(index<0||after==dragTargetAfter))return;
        int previous=dragTargetIndex;
        dragTargetIndex=index;dragTargetAfter=after;
        InvalidateProfileIndex(previous);InvalidateProfileIndex(index);
    }
    private void ProfilesDragEnter(object? sender,DragEventArgs e)
    {
        e.Effect=e.Data?.GetDataPresent(typeof(string))==true&&profileSearch.TextLength==0
            ?DragDropEffects.Move:DragDropEffects.None;
    }
    private void ProfilesDragOver(object? sender,DragEventArgs e)
    {
        var id=e.Data?.GetData(typeof(string)) as string;
        int index=profiles.IndexFromPoint(profiles.PointToClient(new Point(e.X,e.Y)));
        if(!data.Any(p=>p.Id==id)||profileSearch.TextLength>0||index<0||index>=visibleProfiles.Count)
        {e.Effect=DragDropEffects.None;ChangeDropMarker(-1,false);return;}
        var target=visibleProfiles[index];
        var rect=profiles.GetItemRectangle(index);
        var pt=profiles.PointToClient(new Point(e.X,e.Y));
        bool after=!IsHeader(target)&&pt.Y>rect.Top+rect.Height/2;
        e.Effect=DragDropEffects.Move;
        ChangeDropMarker(index,after);
    }
    private void ProfilesDragDrop(object? sender,DragEventArgs e)
    {
        try
        {
            var id=e.Data?.GetData(typeof(string)) as string;
            var source=data.FirstOrDefault(p=>p.Id==id);
            if(source==null||dragTargetIndex<0||dragTargetIndex>=visibleProfiles.Count)return;
            var target=visibleProfiles[dragTargetIndex];
            if(target.Id==FavoriteHeader||(!IsHeader(target)&&IsFavoriteRow(dragTargetIndex)))
            {
                source.Favorite=true;
                var ordered=data.Where(p=>p.Favorite)
                    .OrderBy(p=>p.FavoriteOrder).ThenBy(p=>p.SortOrder).ToList();
                ordered.Remove(source);
                int targetIndex=target.Id==FavoriteHeader?0:ordered.FindIndex(p=>p.Id==target.Id);
                if(targetIndex<0)targetIndex=ordered.Count;
                if(dragTargetAfter)targetIndex++;
                ordered.Insert(Math.Clamp(targetIndex,0,ordered.Count),source);
                for(int i=0;i<ordered.Count;i++)ordered[i].FavoriteOrder=i;
                preferences.FavoritesExpanded=true;
            }
            else
            {
                string destinationId=target.Id==UngroupedHeader?"":
                    IsFolder(target)?target.Id[FolderPrefix.Length..]:target.GroupId;
                var folder=folders.FirstOrDefault(f=>f.Id==destinationId);
                source.GroupId=folder?.Id??"";source.Group=folder?.Name??"";
                if(folder!=null){folder.Expanded=true;PersistFolders();}
                else preferences.UngroupedExpanded=true;
                var ordered=data.Where(p=>p.GroupId==source.GroupId)
                    .OrderBy(p=>p.SortOrder).ThenBy(p=>p.Name).ToList();
                ordered.Remove(source);
                int destinationIndex=IsHeader(target)?0:ordered.FindIndex(p=>p.Id==target.Id);
                if(destinationIndex<0)destinationIndex=ordered.Count;
                if(dragTargetAfter)destinationIndex++;
                ordered.Insert(Math.Clamp(destinationIndex,0,ordered.Count),source);
                for(int i=0;i<ordered.Count;i++)ordered[i].SortOrder=i;
            }
            Persist();SavePreferences();BindProfiles();
            int newIndex=visibleProfiles.FindIndex(p=>p.Id==source.Id&&!IsHeader(p));
            if(newIndex>=0)profiles.SelectedIndex=newIndex;
            Notice("Порядок і папка профілю збережені",0);
        }
        catch(Exception ex){Notice("Не вдалося перемістити профіль",2,ex.ToString());}
        finally{dragProfileId="";ChangeDropMarker(-1,false);}
    }

    private ContextMenuStrip Menu()=>new(){BackColor=theme.Card,ForeColor=theme.Foreground,
        ShowImageMargin=false,Renderer=new FlatMenuRenderer(theme),Font=new Font("Segoe UI",9.5f)};

    private void OpenEditor(int? index)
    {
        if(busy)return;
        var old=index.HasValue&&index.Value>=0&&index.Value<visibleProfiles.Count?
            visibleProfiles[index.Value]:null;
        if(old!=null&&IsHeader(old))return;
        var devices=old==null?new List<DiscoveredDevice>():new ProfileWorkspace(storeDir,old.Id).Devices();
        using var editor=new ProfileEditorDialog(old,theme,folders,devices);
        if(editor.ShowDialog(this)!=DialogResult.OK||editor.ResultProfile is not IpProfile result)return;
        if(data.Any(p=>p.Id!=result.Id&&p.GroupId==result.GroupId&&
            p.Name.Equals(result.Name,StringComparison.OrdinalIgnoreCase)))
        {Notice("Профіль із такою назвою вже є в цій папці",1);return;}
        try
        {
            int target;
            if(index.HasValue)
            { var oldItem=visibleProfiles[index.Value];target=index.Value;data[data.IndexOf(oldItem)]=result; }
            else{target=visibleProfiles.Count;data.Add(result);}
            Persist();BindProfiles(target);
            int selectedIndex=visibleProfiles.FindIndex(p=>p.Id==result.Id&&!IsHeader(p));
            if(selectedIndex>=0)profiles.SelectedIndex=selectedIndex;
            Notice("Профіль «"+result.Name+"» збережено",0);
        }
        catch(Exception ex){Notice("Не вдалося зберегти профіль",2,ex.ToString());}
    }
    private void EditProfile()
    {
        if(SelectedProfile()==null){Notice("Спочатку вибери профіль",1);return;}
        OpenEditor(profiles.SelectedIndex);
    }
    private void ToggleFavorite(IpProfile p)
    {
        p.Favorite=!p.Favorite;
        if(p.Favorite)
            p.FavoriteOrder=data.Where(x=>x.Id!=p.Id&&x.Favorite)
                .Select(x=>x.FavoriteOrder).Where(x=>x<int.MaxValue).DefaultIfEmpty(-1).Max()+1;
        try{Persist();BindProfiles();
            int selected=visibleProfiles.FindIndex(x=>x.Id==p.Id&&!IsHeader(x));
            if(selected>=0)profiles.SelectedIndex=selected;
            Notice(p.Favorite?"Додано до обраних":"Прибрано з обраних",0);}
        catch(Exception ex){Notice("Не вдалося зберегти",2,ex.ToString());}
    }
    private void DeleteProfile()
    {
        int i=profiles.SelectedIndex;
        var selected=SelectedProfile();
        if(selected==null){Notice("Вибери профіль для видалення",1);return;}
        if(!UiDialogs.Confirm(this,theme,"Видалити профіль",$"Видалити «{selected.Name}» разом з історією та пристроями назавжди?\nРекомендується спочатку архівувати.","Видалити"))return;
        try
        {
            var workspace=new ProfileWorkspace(storeDir,selected.Id);
            if(Directory.Exists(workspace.DirectoryPath))Directory.Delete(workspace.DirectoryPath,true);
            data.Remove(selected);Persist();BindProfiles(Math.Max(0,i-1));Notice("Профіль видалено",0);
        }
        catch(Exception ex){Notice("Не вдалося видалити профіль",2,ex.ToString());}
    }

    private void ScanAdapters(bool keepSelection=false)
    {
        try
        {
            var list=NetworkInterface.GetAllNetworkInterfaces()
                .Where(x=>x.NetworkInterfaceType!=NetworkInterfaceType.Loopback)
                .Select(x=>new AdapterInfo{Id=x.Id,Name=x.Name,Type=x.NetworkInterfaceType.ToString(),
                    Connected=x.OperationalStatus==OperationalStatus.Up})
                .OrderByDescending(x=>x.Connected).ThenBy(x=>x.Name).ToArray();
            string signature=string.Join("|",list.Select(x=>$"{x.Id}:{x.Connected}"));
            if(keepSelection && signature==lastListSignature){RefreshStatus();return;}
            lastListSignature=signature;
            picker.SetAdapters(list);
            RefreshStatus();
        }
        catch(Exception ex){Notice("Не вдалося прочитати адаптери",2,ex.ToString());}
    }
    // Reading adapter state can take tens of milliseconds; never do it on the UI thread after start-up.
    private void RefreshStatus(bool sync=false)
    {
        if(busy)return;
        if(sync){ApplyStatus(picker.SelectedId.Length>0?NetworkSnapshot.Read(picker.SelectedId):null);return;}
        if(statusReading){statusAgain=true;return;}
        statusReading=true;
        string id=picker.SelectedId;
        Task.Run(()=>{try{return id.Length>0?NetworkSnapshot.Read(id):null;}catch{return null;}})
            .ContinueWith(t=>
            {
                statusReading=false;
                if(IsDisposed||!IsHandleCreated)return;
                if(id!=picker.SelectedId||statusAgain){statusAgain=false;RefreshStatus();return;}
                ApplyStatus(t.Result);
            },TaskScheduler.FromCurrentSynchronizationContext());
    }
    private void ApplyStatus(NetworkSnapshot? snapshot)
    {
        if(busy)return;
        try
        {
            current=snapshot;
            bool connected=current?.Connected==true;
            if (lastStatusAdapterId != picker.SelectedId || lastLinkConnected != connected || linkTrackedAdapterId != picker.SelectedId)
            {
                // Never carry a green Ping result across adapter changes or a link-down event.
                foreach (var key in new[] { "IPv4", "Шлюз", "DNS 1", "DNS 2" })
                    tiles[key].SetReach(ReachState.None);
                ResetLiveMonitor();
                lastStatusAdapterId=picker.SelectedId;
                linkTrackedAdapterId=picker.SelectedId;
                lastLinkConnected=connected;
            }
            // Windows keeps configured static IPv4 and DNS after unplugging a cable.
            // These are not *active connectivity* readings, so clear the cards until link-up.
            Fill("IPv4",connected?current?.IPv4:null);
            Fill("Маска",connected?current?.Mask:null);
            Fill("Шлюз",connected?current?.Gateway:null);
            Fill("Режим роботи",current?.Dhcp switch{true=>"DHCP",false=>"Статичний",_=>"—"});
            Fill("DNS 1",connected?current?.Dns1:null);
            Fill("DNS 2",connected?current?.Dns2:null);
            Fill("MAC",current?.Mac);Fill("Адаптер",current?.Name);
            LayoutTiles(true);
            bool ethernet=picker.Selected?.Type is "Ethernet" or "GigabitEthernet" or "FastEthernetT" or "FastEthernetFx";
            bool wireless=picker.Selected?.Type?.Contains("Wireless",StringComparison.OrdinalIgnoreCase)==true;
            string speedText="";
            try
            {
                var nic=NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n=>n.Id==picker.SelectedId);
                if(connected&&nic!=null&&nic.Speed>0)
                    speedText=nic.Speed>=1_000_000_000?(nic.Speed/1_000_000_000.0).ToString("0.#")+" Гбіт/с":(nic.Speed/1_000_000)+" Мбіт/с";
            }
            catch{}
            linkStatus.SetState(connected,wireless?"wifi":"switch",
                current==null?"Адаптер не вибрано":connected?"Підключено":ethernet?"Кабель відключено":"Немає з'єднання",
                current==null?"":current.Name+(speedText.Length>0?"  ·  "+speedText:""));
            var activeProfile=current==null?null:data.FirstOrDefault(x=>!x.Archived&&ProfileRules.IsActive(x,current));
            activeCard.SetState(activeProfile,current,connected);
            UpdateWindowState(activeProfile,current,connected);
            RefreshActionButtons();
            footer.Text=current!=null&&!connected
                ?"Немає активного підключення · статичні налаштування збережені у Windows · "+DateTime.Now.ToString("HH:mm:ss")
                :"Оновлено: "+DateTime.Now.ToString("HH:mm:ss")+
                    (current?.Mixed==true?"  ·  Увага: DHCP і ручна IPv4 одночасно":"")+
                    (current?.AddressCount>1?"  ·  IPv4-адрес: "+current.AddressCount:"");
            string activeSignature=string.Join(",",visibleProfiles.Where(x=>!IsHeader(x)&&ProfileRules.IsActive(x,current)).Select(x=>x.Id));
            if(!draggingProfiles&&activeSignature!=lastActiveSignature){lastActiveSignature=activeSignature;profiles.Invalidate();}
        }
        catch(Exception ex){Notice("Не вдалося прочитати параметри адаптера",2,ex.ToString());}
    }
    private void Fill(string key,string? value)
    {
        if(tiles.TryGetValue(key,out var tile))tile.SetValue(value??"");
    }

    private void RefreshActionButtons()
    {
        // During the constructor these controls are not created until BuildUi() runs.
        if(!IsHandleCreated || mainAction==null || dhcpAction==null)return;
        var selected=SelectedProfile();
        bool validAdapter=current!=null&&current.Dhcp.HasValue;
        bool active=selected!=null&&ProfileRules.IsActive(selected,current);
        mainAction.Text=active?"Активний профіль":"Застосувати профіль";
        mainAction.Enabled=validAdapter&&selected!=null&&!busy&&!active;
        mainAction.BackColor=mainAction.Enabled?theme.Accent:theme.Input;
        mainAction.ForeColor=mainAction.Enabled?theme.OnAccent:theme.Muted;
        dhcpAction.Enabled=validAdapter&&!busy&&current?.Dhcp==false;
        dhcpAction.BackColor=theme.Input;
        dhcpAction.ForeColor=dhcpAction.Enabled?theme.Foreground:theme.Muted;
        if(mgmtAction!=null)
        {
            mgmtAction.Enabled=selected!=null&&!busy&&
                !string.IsNullOrWhiteSpace(selected.PrimaryDeviceId);
            mgmtAction.BackColor=theme.Input;
            mgmtAction.ForeColor=mgmtAction.Enabled?theme.Foreground:theme.Muted;
        }
    }
    private async Task ApplyProfileAsync(IpProfile? profile,bool fromTray=false)
    {
        if(busy)return;
        if(profile==null){ReportOperation("Спочатку вибери профіль",1,null,fromTray);return;}
        if(!ProfileRules.Validate(profile,out var err)){ReportOperation(err,1,null,fromTray);return;}
        string adapterId=picker.SelectedId;
        var snap=NetworkSnapshot.Read(adapterId);
        if(snap==null){ReportOperation("Вибери мережевий адаптер",1,null,fromTray);return;}
        string confirmation=$"Адаптер: {snap.Name}\nПрофіль: {profile.Name}\nIPv4: {profile.Address}   Маска: {profile.Mask}\n\nМережеве підключення може тимчасово перерватися.";
        if(!(fromTray?UiDialogs.ConfirmBackground(theme,"Застосувати статичну IPv4",confirmation,"Застосувати"):
            UiDialogs.Confirm(this,theme,"Застосувати статичну IPv4",confirmation,"Застосувати")))return;
        SetBusy(true);
        try
        {
            var result=await NetworkOps.SetStaticAsync(adapterId,profile);
            RefreshNow();
            ReportOperation(result.Success?"Профіль застосовано: "+profile.Name:"Помилка застосування статики",
                result.Success?0:2,result.Details,fromTray);
        }
        catch(Exception ex){ReportOperation("Помилка застосування статики",2,ex.ToString(),fromTray);}
        finally{SetBusy(false);RefreshNow();}
    }
    private async Task EnableDhcpAsync(bool fromTray=false)
    {
        if(busy)return;
        string adapterId=picker.SelectedId;
        var snap=NetworkSnapshot.Read(adapterId);
        if(snap==null){ReportOperation("Вибери мережевий адаптер",1,null,fromTray);return;}
        string confirmation=$"Адаптер: {snap.Name}\nБуде ввімкнено DHCP, видалено ручні IPv4-адреси й залишкові статичні шлюзи (маршрути 0.0.0.0/0) лише цього адаптера. DNS повернеться в автоматичний режим.\n\nПідключення може тимчасово перерватися.";
        if(!(fromTray?UiDialogs.ConfirmBackground(theme,"Увімкнути DHCP",confirmation,"Увімкнути DHCP"):
            UiDialogs.Confirm(this,theme,"Увімкнути DHCP",confirmation,"Увімкнути DHCP")))return;
        SetBusy(true);
        try
        {
            var result=await NetworkOps.EnableDhcpAsync(adapterId);
            RefreshNow();
            ReportOperation(result.Success?"DHCP увімкнено. DNS — автоматично.":"Не вдалося підтвердити DHCP",
                result.Success?0:2,result.Details,fromTray);
        }
        catch(Exception ex){ReportOperation("Помилка DHCP",2,ex.ToString(),fromTray);}
        finally{SetBusy(false);RefreshNow();}
    }
    private void SetBusy(bool value)
    {
        busy=value;
        Cursor=value?Cursors.WaitCursor:Cursors.Default;
        foreach(var b in new[]{newButton,editButton,deleteButton,registryButton,historyButton,archivedButton,scanButton,refreshAdaptersButton,mainAction,dhcpAction,searchToggle})b.Enabled=!value;
        if(!value)RefreshActionButtons();
    }
    private void RefreshNow()
    {
        // UI thread only. Do not discard the adapter selection after applying changes.
        ScanAdapters(keepSelection:true);
    }
    private async Task CheckReachAsync(StatusTile tile,string method)
    {
        string address=tile.Target;
        tile.SetReach(ReachState.Checking);
        try
        {
            var result=await NetworkOps.ProbeAsync(address,method);
            if(tile.IsDisposed||tile.Target!=address)return;
            tile.SetReach(result.State);
            string label=method=="ping"?"Ping":"Tracert";
            Notice($"{label} {address}: "+(result.State==ReachState.Reachable?"доступно":"немає відповіді"),
                result.State==ReachState.Reachable?0:1,result.Details);
            if(method=="tracert")UiDialogs.Details(this,theme,$"Tracert — {address}",result.Details);
        }
        catch(Exception ex){tile.SetReach(ReachState.Unreachable);Notice("Помилка перевірки мережі",2,ex.ToString());}
    }

    private void ReportOperation(string message,int kind,string? details,bool fromTray)
    {
        Notice(message,kind,details);
        if(!fromTray)return;
        try
        {
            tray.BalloonTipTitle=kind==2?"Network Manager — помилка":"Network Manager";
            tray.BalloonTipText=message+(kind==2&&details?.Length>0?". Відкрий програму для подробиць.":"");
            tray.BalloonTipIcon=kind==2?ToolTipIcon.Error:ToolTipIcon.Info;
            tray.ShowBalloonTip(3500);
        }
        catch { }
    }
    private void TrayNote(string message)
    {
        try { tray.ShowBalloonTip(2500,"Network Manager",message,ToolTipIcon.Info); }
        catch { }
    }
    private void Notice(string message,int kind,string? details=null)
    {
        toastKind=kind;toastDetails=details??message;
        toast.Text=(kind==0?"✓  ":kind==1?"⚠  ":"✕  ")+message;
        if(!toast.Visible)toast.Visible=true;
        SetToastColors();
        toastTimer.Stop();toastTimer.Interval=kind==2?12000:6500;toastTimer.Start();
        footer.Text=DateTime.Now.ToString("HH:mm:ss")+"  ·  "+message;
        noticeTip.SetToolTip(toast,"Натисни, щоб переглянути деталі");
    }
    private void SetToastColors()
    {
        var foreColor=toastKind switch{0=>theme.Green,1=>theme.Amber,_=>theme.Red};
        if(toast.ForeColor!=foreColor)toast.ForeColor=foreColor;
        if(toast.BackColor!=theme.Card)toast.BackColor=theme.Card;
    }

    private void InitTray()
    {
        try{tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath)??SystemIcons.Application;}
        catch{tray.Icon=SystemIcons.Application;}
        tray.Visible=preferences.TrayEnabled;
        tray.DoubleClick+=(_,_)=>ShowWindow();
        // The menu is rebuilt BEFORE it is shown. Rebuilding inside ContextMenuStrip.Opening made the
        // first right-click show a stale/empty menu that closed at once; the second click worked.
        tray.MouseUp+=(_,e)=>{if(e.Button==MouseButtons.Right)ShowTrayMenu();};
    }
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    private void ShowTrayMenu()
    {
        try
        {
            RebuildTrayMenu();
            // Without foreground focus the menu would not close when clicking elsewhere.
            SetForegroundWindow(Handle);
            trayMenu.Show(Cursor.Position);
        }
        catch(Exception ex){Notice("Не вдалося відкрити меню трея",2,ex.ToString());}
    }
    private void RebuildTrayMenu()
    {
        trayMenu.Items.Clear();
        // Cache icons for the lifetime of a visible profile; do not allocate a new
        // Bitmap every time Windows opens the tray menu.
        var relevant=data.Where(p=>!p.Archived).OrderByDescending(p=>p.Favorite)
            .ThenBy(p=>p.SortOrder)
            .Select(p=>p.Icon+"|"+p.Color).ToHashSet(StringComparer.Ordinal);
        foreach(var key in trayImages.Keys.Where(k=>!relevant.Contains(k)).ToList())
        {
            trayImages[key].Dispose();trayImages.Remove(key);
        }
        trayMenu.BackColor=theme.Card;trayMenu.ForeColor=theme.Foreground;
        trayMenu.Renderer=new FlatMenuRenderer(theme);
        NetworkSnapshot? snap=null;
        try{if(picker.SelectedId.Length>0)snap=NetworkSnapshot.Read(picker.SelectedId);}catch{}
        void Disabled(string title)=>trayMenu.Items.Add(new ToolStripMenuItem(title){Enabled=false,ForeColor=theme.Muted});
        Disabled("NETWORK MANAGER");
        trayMenu.Items.Add(new ToolStripSeparator());
        var adaptersMenu=new ToolStripMenuItem("Адаптер: "+(snap?.Name??"—"));
        try
        {
            foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces()
                .Where(x=>x.NetworkInterfaceType!=NetworkInterfaceType.Loopback)
                .OrderBy(x=>x.Name))
            {
                string id=adapter.Id;
                var item=new ToolStripMenuItem(adapter.Name)
                { Checked=id==picker.SelectedId,CheckOnClick=false };
                item.Click+=(_,_)=>
                {
                    ScanAdapters(keepSelection:true);
                    picker.SelectById(id);SavePreferences();
                    TrayNote("Обрано адаптер: "+adapter.Name);
                };
                adaptersMenu.DropDownItems.Add(item);
            }
        }
        catch{}
        trayMenu.Items.Add(adaptersMenu);
        Disabled("IP: "+Display(snap?.IPv4)+"    Маска: "+Display(snap?.Mask));
        Disabled("Gateway: "+Display(snap?.Gateway));
        Disabled("DNS1: "+Display(snap?.Dns1));
        Disabled("DNS2: "+Display(snap?.Dns2));
        Disabled("Режим: "+(snap?.Dhcp switch{true=>"DHCP",false=>"Статичний",_=>"Невідомо"}));
        trayMenu.Items.Add(new ToolStripSeparator());
        // Favorites are shortcuts. Folder entries refer to the same profile objects.
        // No cloned ProfileIDs and no duplicated workspace directories.
        var available=data.Where(p=>!p.Archived).ToList();
        ToolStripMenuItem ProfileItem(IpProfile profile)
        {
            bool active=ProfileRules.IsActive(profile,snap);
            var entry=new ToolStripMenuItem(profile.Name+(active?"   Active":""))
            { ForeColor=active?theme.Green:theme.Foreground,Image=ProfileIcon(profile),Enabled=!busy };
            entry.Click+=async(_,_)=>await ApplyProfileAsync(profile,true);
            return entry;
        }
        var favorites=available.Where(p=>p.Favorite)
            .OrderBy(p=>p.FavoriteOrder).ThenBy(p=>p.SortOrder).Take(TrayProfileLimit).ToList();
        if(favorites.Count>0)
        {
            var favoriteMenu=new ToolStripMenuItem("★ Обрані");
            foreach(var p in favorites)favoriteMenu.DropDownItems.Add(ProfileItem(p));
            trayMenu.Items.Add(favoriteMenu);
        }
        foreach(var folder in folders.OrderBy(g=>g.SortOrder))
        {
            var items=available.Where(p=>p.GroupId==folder.Id)
                .OrderBy(p=>p.SortOrder).ThenBy(p=>p.Name).Take(TrayProfileLimit).ToList();
            if(items.Count==0)continue;
            var folderMenu=new ToolStripMenuItem("▸ "+folder.Name);
            foreach(var p in items)folderMenu.DropDownItems.Add(ProfileItem(p));
            trayMenu.Items.Add(folderMenu);
        }
        var ungrouped=available.Where(p=>string.IsNullOrWhiteSpace(p.GroupId)||
            !folders.Any(g=>g.Id==p.GroupId)).OrderBy(p=>p.SortOrder).Take(TrayProfileLimit).ToList();
        if(ungrouped.Count>0)
        {
            var ungroupedMenu=new ToolStripMenuItem("Без групи");
            foreach(var p in ungrouped)ungroupedMenu.DropDownItems.Add(ProfileItem(p));
            trayMenu.Items.Add(ungroupedMenu);
        }
        if(available.Count>TrayProfileLimit)Disabled("У кожній папці показано до 24 профілів");
        var mgmt=trayMenu.Items.Add("↗ MGMT вибраного профілю");
        mgmt.Enabled=SelectedProfile()!=null&&!string.IsNullOrWhiteSpace(SelectedProfile()?.PrimaryDeviceId);
        mgmt.Click+=(_,_)=>OpenPrimaryManagement(SelectedProfile());
        trayMenu.Items.Add(new ToolStripSeparator());
        var mode=trayMenu.Items.Add("Увімкнути DHCP");
        mode.Enabled=snap?.Dhcp==false&&!busy;
        mode.Click+=async(_,_)=>await EnableDhcpAsync(true);
        trayMenu.Items.Add("Відкрити програму",null,(_,_)=>ShowWindow());
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Вихід",null,(_,_)=>{exiting=true;Close();});
    }
    private static string Display(string? text)=>string.IsNullOrWhiteSpace(text)?"—":text;
    private Bitmap ProfileIcon(IpProfile p)
    {
        string key=p.Icon+"|"+p.Color;
        if(trayImages.TryGetValue(key,out var existing))return existing;
        var bmp=new Bitmap(20,20);
        using(var g=Graphics.FromImage(bmp))
            IconPainter.Paint(g,p.Icon,ProfileRules.ParseColor(p.Color),new Rectangle(0,0,20,20));
        trayImages[key]=bmp;
        return bmp;
    }
    private void HideToTray()
    {
        if(!preferences.TrayEnabled)return;
        placementTimer.Stop();RememberWindowPlacement();SavePreferences();
        tray.Visible=true;Hide();ShowInTaskbar=false;
    }
    private void UpdateTrayVisibility()
    {
        tray.Visible=preferences.TrayEnabled;
        if(!preferences.TrayEnabled && !Visible)
        { Show();WindowState=FormWindowState.Normal;ShowInTaskbar=true; }
    }
    protected override void WndProc(ref Message m)
    {
        // A second launch asks the running instance to come back from the tray.
        if(m.Msg==(int)Program.ShowMessage&&Program.ShowMessage!=0&&!exiting)
        {
            if(IsHandleCreated&&!IsDisposed)ShowWindow();
            return;
        }
        base.WndProc(ref m);
    }
    private void ShowWindow()
    {
        Show();WindowState=FormWindowState.Normal;ShowInTaskbar=true;
        Activate();BringToFront();RefreshStatus();
    }
}
