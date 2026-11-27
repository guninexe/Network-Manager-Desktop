using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

internal sealed class DeviceEditorDialog : Form
{
    private readonly TextBox name=new(),notes=new(),group=new(),url=new();
    private readonly CheckBox favorite=new();
    private string selectedType="auto";
    public string DeviceType=>selectedType;
    public string DeviceName=>name.Text.Trim();
    public string Notes=>notes.Text.Trim();
    public string Group=>group.Text.Trim();
    public string ManagementUrl=>url.Text.Trim();
    public bool Favorite=>favorite.Checked;
    public DeviceEditorDialog(DiscoveredDevice device,Theme t)
    {
        Text="Пристрій — "+device.IPv4;ClientSize=new Size(600,580);MinimumSize=new Size(530,530);
        StartPosition=FormStartPosition.CenterParent;Font=new Font("Segoe UI",10);
        BackColor=t.Card;ForeColor=t.Foreground;WinTitlebar.Apply(this,t.Dark);
        var outer=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(18),RowCount=12,ColumnCount=1};
        foreach(int h in new[]{26,36,25,36,25,38,25,38,25,100,37,50})
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        Controls.Add(outer);
        void Header(string title,int row)=>outer.Controls.Add(new Label{Text=title,Dock=DockStyle.Fill,
            ForeColor=t.Foreground,TextAlign=ContentAlignment.MiddleLeft},0,row);
        void TextField(TextBox input,int row,string initial)
        {input.Text=initial;input.Dock=DockStyle.Fill;input.BackColor=t.Input;
            input.ForeColor=t.Foreground;input.Margin=new Padding(0,0,0,5);outer.Controls.Add(input,0,row);}
        Header("Власна назва",0);TextField(name,1,device.CustomName);
        Header("Група / категорія",2);TextField(group,3,device.Group);
        Header("Тип обладнання",4);
        selectedType=DeviceTypes.Choices.Any(x=>x.Key==device.DeviceType)?device.DeviceType:"auto";
        var typeButton=Make(DeviceTypes.Label(selectedType)+"  ▾",t);
        typeButton.Dock=DockStyle.Fill;typeButton.TextAlign=ContentAlignment.MiddleLeft;
        typeButton.Click+=(_,_)=>
        {
            var menu=new ContextMenuStrip{BackColor=t.Card,ForeColor=t.Foreground,ShowImageMargin=false};
            menu.Renderer=new FlatMenuRenderer(t);
            foreach(var option in DeviceTypes.Choices)
            {
                string value=option.Key,caption=option.Label;
                menu.Items.Add(new ToolStripMenuItem(caption,null,(_,_)=>
                {selectedType=value;typeButton.Text=caption+"  ▾";}){Checked=value==selectedType});
            }
            menu.Closed+=(_,_)=>{if(IsHandleCreated&&!IsDisposed)BeginInvoke((MethodInvoker)(()=>menu.Dispose()));};
            menu.Show(typeButton,new Point(0,typeButton.Height));
        };
        outer.Controls.Add(typeButton,0,5);
        Header("MGMT URL (https/http/ssh/rdp/telnet, необов.)",6);TextField(url,7,device.ManagementUrl);
        Header("Примітки",8);notes.Multiline=true;TextField(notes,9,device.Notes);
        favorite.Text="★ Обраний пристрій";favorite.Checked=device.Favorite;
        favorite.ForeColor=t.Foreground;favorite.Margin=new Padding(0,5,0,0);outer.Controls.Add(favorite,0,10);
        var rowPanel=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false};
        var ok=Make("Зберегти",t,true);
        var no=Make("Скасувати",t,false);no.DialogResult=DialogResult.Cancel;
        ok.Click+=(_,_)=>{ DialogResult=ValidUrl()?DialogResult.OK:DialogResult.None; };
        rowPanel.Controls.Add(ok);rowPanel.Controls.Add(no);outer.Controls.Add(rowPanel,0,11);
        AcceptButton=ok;CancelButton=no;
    }
    private bool ValidUrl()
    {
        if(url.Text.Trim().Length==0)return true;
        if(Uri.TryCreate(url.Text.Trim(),UriKind.Absolute,out var u)
            && u.Scheme is "http" or "https" or "ssh" or "rdp" or "telnet")return true;
        MessageBox.Show(this,"Вкажи повну адресу https://, http://, ssh://, rdp:// або telnet://, або залиш поле порожнім.");
        return false;
    }
    internal static Button Make(string title,Theme t,bool primary=false)
    {
        var b=new Button{Text=title,Width=115,Height=33,Margin=new Padding(5),FlatStyle=FlatStyle.Flat,
            BackColor=primary?t.Accent:t.Input,ForeColor=primary?t.OnAccent:t.Foreground};
        b.FlatAppearance.BorderSize=0;return b;
    }
}

internal sealed class DeviceRegistryForm : Form
{
    private readonly ProfileWorkspace workspace;
    private readonly Theme theme;
    private readonly IpProfile profile;
    private readonly Action<DiscoveredDevice>? setPrimary;
    private readonly DataGridView grid=new();
    private readonly List<DiscoveredDevice> devices;
    public DeviceRegistryForm(IpProfile p,string root,Theme t,Action<DiscoveredDevice>? setPrimary=null)
    {
        profile=p;this.setPrimary=setPrimary;
        workspace=new ProfileWorkspace(root,p.Id);theme=t;devices=workspace.Devices();
        Text="Реєстр обладнання — "+p.Name;ClientSize=new Size(990,630);MinimumSize=new Size(740,450);
        Font=new Font("Segoe UI",10);BackColor=t.Background;ForeColor=t.Foreground;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)??SystemIcons.Application;
        WinTitlebar.Apply(this,t.Dark);
        var actions=new FlowLayoutPanel{Dock=DockStyle.Top,Height=57,Padding=new Padding(14,10,0,0),BackColor=t.Card};
        Button Add(string caption,Action click)
        {
            var b=DeviceEditorDialog.Make(caption,t);b.Width=caption.Contains("MGMT")?168:caption.Length>16?170:125;
            b.Click+=(_,_)=>click();actions.Controls.Add(b);return b;
        }
        Add("+ Новий пристрій",NewDevice);Add("Змінити",Edit);Add("Видалити",Delete);
        Add("★ Основний MGMT",SetPrimary);Add("Відкрити MGMT",OpenWeb);Controls.Add(actions);
        grid.Dock=DockStyle.Fill;grid.ReadOnly=true;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;
        grid.RowHeadersVisible=false;grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
        grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.MultiSelect=false;
        grid.BackgroundColor=t.Card;grid.GridColor=t.Border;grid.EnableHeadersVisualStyles=false;
        grid.ColumnHeadersDefaultCellStyle.BackColor=t.Input;grid.ColumnHeadersDefaultCellStyle.ForeColor=t.Foreground;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=t.Input;
        grid.DefaultCellStyle.BackColor=t.Card;grid.DefaultCellStyle.ForeColor=t.Foreground;
        grid.DefaultCellStyle.SelectionBackColor=t.Selected;grid.DefaultCellStyle.SelectionForeColor=t.Foreground;
        StyledGrid.Apply(grid,t);
        foreach(var (n,h) in new[]{("Name","Назва"),("Ip","IPv4"),("Mac","MAC"),("Vendor","Виробник"),("Note","Примітки")})
            grid.Columns.Add(new DataGridViewTextBoxColumn{Name=n,HeaderText=h});
        Controls.Add(grid);grid.BringToFront();grid.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0)Edit();};
        RefreshGrid();
    }
    private DiscoveredDevice? Selected()=>grid.SelectedRows.Count>0?grid.SelectedRows[0].Tag as DiscoveredDevice:null;
    private void RefreshGrid()
    {
        grid.Rows.Clear();
        foreach(var d in devices.OrderByDescending(x=>x.Id==profile.PrimaryDeviceId).ThenByDescending(x=>x.Favorite)
            .ThenBy(x=>IPAddress.TryParse(x.IPv4,out var ip)?NetworkScannerForm.Number(ip):0u))
        {int i=grid.Rows.Add((d.Id==profile.PrimaryDeviceId?"↗  ":d.Favorite?"★  ":"")+d.DisplayName,d.IPv4,d.Mac,d.Vendor,d.Notes);grid.Rows[i].Tag=d;}
    }
    private void Persist(){workspace.SaveDevices(devices);RefreshGrid();}
    private void NewDevice()
    {
        using var w=new Form{Text="Додати пристрій",ClientSize=new Size(420,200),StartPosition=FormStartPosition.CenterParent,BackColor=theme.Card,ForeColor=theme.Foreground};
        var label=new Label{Text="IPv4-адреса пристрою",Dock=DockStyle.Top,Height=32};
        var ip=new TextBox{Dock=DockStyle.Top,BackColor=theme.Input,ForeColor=theme.Foreground};
        var accept=DeviceEditorDialog.Make("Продовжити",theme,true);accept.Dock=DockStyle.Bottom;accept.DialogResult=DialogResult.OK;
        w.Controls.Add(accept);w.Controls.Add(ip);w.Controls.Add(label);
        if(w.ShowDialog(this)!=DialogResult.OK)return;
        if(ip.Text.Split('.').Length!=4 || !IPAddress.TryParse(ip.Text,out var a)||a.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork)
        {MessageBox.Show(this,"Введи коректну IPv4-адресу.");return;}
        if(devices.Any(x=>x.IPv4==a.ToString())){MessageBox.Show(this,"Пристрій із цією IP-адресою вже збережено.");return;}
        var item=new DiscoveredDevice{IPv4=a.ToString()};
        using var e=new DeviceEditorDialog(item,theme);
        if(e.ShowDialog(this)!=DialogResult.OK)return;
        item.CustomName=e.DeviceName;item.Notes=e.Notes;item.Group=e.Group;item.Favorite=e.Favorite;item.ManagementUrl=e.ManagementUrl;item.DeviceType=e.DeviceType;
        devices.Add(item);Persist();
    }
    private void Edit()
    {
        var d=Selected();if(d==null)return;
        using var e=new DeviceEditorDialog(d,theme);
        if(e.ShowDialog(this)!=DialogResult.OK)return;
        d.CustomName=e.DeviceName;d.Notes=e.Notes;d.Group=e.Group;d.Favorite=e.Favorite;d.ManagementUrl=e.ManagementUrl;d.DeviceType=e.DeviceType;Persist();
    }
    private void Delete()
    {
        var d=Selected();if(d==null)return;
        if(!UiDialogs.Confirm(this,theme,"Видалити з реєстру","Видалити «"+d.DisplayName+"» із реєстру профілю?","Видалити"))return;
        devices.Remove(d);Persist();
    }
    private void SetPrimary()
    {
        var device=Selected();if(device==null)return;
        if(setPrimary==null)return;
        setPrimary(device);RefreshGrid();
    }
    private void OpenWeb()
    {
        var d=Selected();if(d==null)return;
        try{ManagementLauncher.Open(this,d);}
        catch(Exception ex){MessageBox.Show(this,ex.Message);}
    }
}

internal sealed class ScanHistoryForm : Form
{
    private readonly ProfileWorkspace workspace;
    private readonly Theme theme;
    private readonly DataGridView runs=new(),hosts=new();
    private readonly Label differences=new();
    private List<ScanRecord> records=new();
    public ScanHistoryForm(IpProfile p,string root,Theme t)
    {
        workspace=new ProfileWorkspace(root,p.Id);theme=t;
        Text="Історія сканувань — "+p.Name;ClientSize=new Size(1050,690);MinimumSize=new Size(800,520);
        BackColor=t.Background;ForeColor=t.Foreground;Font=new Font("Segoe UI",10);
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)??SystemIcons.Application;
        WinTitlebar.Apply(this,t.Dark);
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(13)};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,44));layout.RowStyles.Add(new RowStyle(SizeType.Percent,43));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));layout.RowStyles.Add(new RowStyle(SizeType.Percent,57));
        Controls.Add(layout);
        var top=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
        var profileScope=new Label{Text="ІСТОРІЯ ПРОФІЛЮ: "+p.Name,
            AutoSize=false,Width=420,Height=32,TextAlign=ContentAlignment.MiddleLeft,
            ForeColor=t.Foreground,Font=new Font("Segoe UI",9,FontStyle.Bold)};
        top.Controls.Add(profileScope);
        var del=DeviceEditorDialog.Make("Видалити запис",t);del.Width=153;del.Click+=(_,_)=>DeleteRun();
        var compare=DeviceEditorDialog.Make("Порівняти 2",t,true);compare.Width=148;compare.Click+=(_,_)=>Compare();
        top.Controls.Add(compare);top.Controls.Add(del);layout.Controls.Add(top,0,0);
        Setup(runs,t);runs.MultiSelect=true;
        foreach(var (n,h) in new[]{("Time","Час"),("Mode","Режим"),("Status","Статус"),("Range","Діапазон"),("Count","Пристроїв")})
            runs.Columns.Add(new DataGridViewTextBoxColumn{Name=n,HeaderText=h});
        runs.SelectionChanged+=(_,_)=>ShowScan();layout.Controls.Add(runs,0,1);
        differences.Text="Вибери сканування для перегляду. Натисни «Порівняти 2» та вибери дати в окремому вікні.";
        differences.Dock=DockStyle.Fill;differences.ForeColor=t.Muted;layout.Controls.Add(differences,0,2);
        Setup(hosts,t);
        foreach(var (n,h) in new[]{("Ip","IPv4"),("Name","Назва"),("Mac","MAC"),("Vendor","Виробник"),("Ports","Порти")})
            hosts.Columns.Add(new DataGridViewTextBoxColumn{Name=n,HeaderText=h});
        layout.Controls.Add(hosts,0,3);LoadHistory();
    }
    private static void Setup(DataGridView d,Theme t)
    {
        d.Dock=DockStyle.Fill;d.ReadOnly=true;d.RowHeadersVisible=false;
        d.AllowUserToAddRows=false;d.AllowUserToDeleteRows=false;d.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
        d.SelectionMode=DataGridViewSelectionMode.FullRowSelect;d.BackgroundColor=t.Card;d.GridColor=t.Border;
        d.EnableHeadersVisualStyles=false;d.ColumnHeadersDefaultCellStyle.BackColor=t.Input;
        d.ColumnHeadersDefaultCellStyle.ForeColor=t.Foreground;d.DefaultCellStyle.BackColor=t.Card;
        d.DefaultCellStyle.ForeColor=t.Foreground;d.DefaultCellStyle.SelectionBackColor=t.Selected;
        d.DefaultCellStyle.SelectionForeColor=t.Foreground;
        StyledGrid.Apply(d,t);
    }
    private ScanRecord? Selected()=>runs.SelectedRows.Count>0?runs.SelectedRows[0].Tag as ScanRecord:null;
    private void LoadHistory()
    {
        records=workspace.Scans();runs.Rows.Clear();
        foreach(var r in records)
        {
            int i=runs.Rows.Add(r.StartedUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss"),r.Mode,r.Status,
                r.RangeStart+" – "+r.RangeEnd,r.Devices.Count);
            runs.Rows[i].Tag=r;
        }
        ShowScan();
    }
    private void ShowScan()
    {
        hosts.Rows.Clear();var r=Selected();if(r==null)return;
        foreach(var d in r.Devices)
            hosts.Rows.Add(d.IPv4,d.DisplayName,d.Mac,d.Vendor,string.Join(", ",d.Ports));
    }
    private void DeleteRun()
    {
        var r=Selected();if(r==null)return;
        if(!UiDialogs.Confirm(this,theme,"Видалити сканування","Видалити вибраний запис історії?","Видалити"))return;
        workspace.DeleteScan(r.Id);LoadHistory();
    }
    private void Compare()
    {
        // Compare dates explicitly in a separate window; Ctrl+click is optional.
        // This also works when DataGridView clears multi-selection on a refresh.
        if (records.Count(r => r.Status == "Завершено") < 2)
        {
            MessageBox.Show(this,"Для порівняння потрібно зберегти щонайменше два завершені сканування цього профілю.",
                "Історія сканувань",MessageBoxButtons.OK,MessageBoxIcon.Information);
            return;
        }
        using var dialog = new ScanComparisonForm(Text.Replace("Історія сканувань — ",""),records,theme);
        dialog.ShowDialog(this);
    }
}
