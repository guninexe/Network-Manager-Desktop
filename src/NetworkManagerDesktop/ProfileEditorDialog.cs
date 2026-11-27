using System;
using System.Drawing;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

internal sealed class ProfileEditorDialog : Form
{
    private readonly Theme theme;
    private readonly TextBox name = new(), address = new(), mask = new(), gateway = new(), dns1 = new(), dns2 = new();
    private readonly Label warning = new() { AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly TableLayoutPanel icons = new() { Dock = DockStyle.Fill, Margin = new Padding(0),
        ColumnCount = 8, RowCount = 3, BackColor = Color.Transparent };
    private readonly FlowLayoutPanel colors = new() { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
    private readonly CheckBox favorite = new() { Text = "★ Обраний профіль (зірочка у списку та треї)", AutoSize = true };
    private readonly ComboBox group = new();
    private readonly ComboBox managementDevice = new();
    private readonly List<ProfileGroup> availableGroups;
    private readonly List<DiscoveredDevice> availableDevices;
    private readonly string existingId;
    private readonly string previousPrimaryDeviceId;
    private readonly bool isArchived;
    private readonly int previousSortOrder;
    private readonly int previousFavoriteOrder;
    private string iconKey = "circle";
    private Color iconColor;
    public IpProfile? ResultProfile { get; private set; }
    private static readonly string[] Presets = { "#57A2FF", "#54D5A0", "#FFBF74", "#D5A1FF", "#FF7F92", "#7FD4E2", "#E9D46A" };

    public ProfileEditorDialog(IpProfile? old, Theme theme,
        IEnumerable<ProfileGroup>? groups = null, IEnumerable<DiscoveredDevice>? devices = null)
    {
        this.theme = theme;existingId=old?.Id??Guid.NewGuid().ToString("N");isArchived=old?.Archived==true;previousSortOrder=old?.SortOrder??int.MaxValue;
        previousFavoriteOrder=old?.FavoriteOrder??int.MaxValue;
        previousPrimaryDeviceId=old?.PrimaryDeviceId??"";
        availableGroups=groups?.OrderBy(g=>g.SortOrder).ToList()??new();
        availableDevices=devices?.ToList()??new();
        iconColor = ProfileRules.ParseColor(old?.Color);
        iconKey = IconPainter.Icons.Any(i => i.Key == old?.Icon) ? old!.Icon : "circle";
        Text = old == null ? "Новий мережевий профіль" : "Редагувати мережевий профіль";
        ClientSize = new Size(665, 712);
        MinimumSize = new Size(630, 675);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        BackColor = theme.Card; ForeColor = theme.Foreground;
        WinTitlebar.Apply(this, theme.Dark);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 13, Padding = new Padding(19,15,19,13) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 155));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        for(int i=0;i<8;i++) root.RowStyles.Add(new RowStyle(SizeType.Absolute,39));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,28));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,145));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,49));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,37));
        root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        Controls.Add(root);
        AddField(root,0,"Назва профілю",name,old?.Name);
        AddField(root,1,"IPv4-адреса",address,old?.Address);
        AddField(root,2,"Маска підмережі",mask,old?.Mask ?? "255.255.255.0");
        AddField(root,3,"Шлюз (необов.)",gateway,old?.Gateway);
        AddField(root,4,"DNS 1 (необов.)",dns1,old?.Dns1);
        AddField(root,5,"DNS 2 (необов.)",dns2,old?.Dns2);
        root.Controls.Add(RowLabel("Папка профілю"),0,6);
        group.DropDownStyle=ComboBoxStyle.DropDownList;group.FlatStyle=FlatStyle.Flat;
        group.BackColor=theme.Input;group.ForeColor=theme.Foreground;
        group.Dock=DockStyle.Fill;group.Margin=new Padding(0,4,0,7);
        group.Items.Add("Без групи");
        foreach(var folder in availableGroups)group.Items.Add(folder.Name);
        int selectedGroup=availableGroups.FindIndex(g=>g.Id==old?.GroupId);
        group.SelectedIndex=selectedGroup+1;root.Controls.Add(group,1,6);
        root.Controls.Add(RowLabel("Основний MGMT"),0,7);
        managementDevice.DropDownStyle=ComboBoxStyle.DropDownList;
        managementDevice.FlatStyle=FlatStyle.Flat;managementDevice.BackColor=theme.Input;
        managementDevice.ForeColor=theme.Foreground;managementDevice.Dock=DockStyle.Fill;
        managementDevice.Margin=new Padding(0,4,0,7);
        managementDevice.Items.Add("Не вибрано · додай пристрій у реєстр");
        foreach(var device in availableDevices)
            managementDevice.Items.Add($"{device.DisplayName} · {device.IPv4}");
        managementDevice.SelectedIndex=Math.Max(0,availableDevices.FindIndex(d=>d.Id==previousPrimaryDeviceId)+1);
        root.Controls.Add(managementDevice,1,7);
        var note = new Label { Text = "Значок та колір відображаються у списку профілів", Dock = DockStyle.Fill,
            ForeColor = theme.Muted, Font = new Font("Segoe UI",9) };
        root.Controls.Add(note,0,8); root.SetColumnSpan(note,2);
        root.Controls.Add(RowLabel("Значок"),0,9);
        root.Controls.Add(icons,1,9);
        root.Controls.Add(RowLabel("Колір"),0,10);
        root.Controls.Add(colors,1,10);
        favorite.Checked = old?.Favorite == true;
        favorite.ForeColor = theme.Foreground;
        root.Controls.Add(favorite,1,11);
        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2,RowCount=1,Margin=new Padding(0,5,0,0) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,242));
        warning.ForeColor = theme.Red;
        bottom.Controls.Add(warning,0,0);
        var actions = new FlowLayoutPanel { Dock=DockStyle.Fill, FlowDirection=FlowDirection.RightToLeft, WrapContents=false };
        var save = MakeButton("Зберегти", true, 113);
        var cancel = MakeButton("Скасувати", false, 105);
        cancel.DialogResult = DialogResult.Cancel;
        save.Click += (_,_)=>Commit();
        actions.Controls.Add(save);actions.Controls.Add(cancel);
        bottom.Controls.Add(actions,1,0);
        root.Controls.Add(bottom,0,12);root.SetColumnSpan(bottom,2);
        RenderIcons(); RenderColors();
        AcceptButton=save;CancelButton=cancel;
    }
    private Label RowLabel(string text) => new() { Text=text, Dock=DockStyle.Fill,
        TextAlign=ContentAlignment.MiddleLeft, ForeColor=theme.Foreground };
    private void AddField(TableLayoutPanel root,int row,string label,TextBox box,string? val)
    {
        root.Controls.Add(RowLabel(label),0,row);
        box.Text=val??"";box.Dock=DockStyle.Fill;
        box.BackColor=theme.Input;box.ForeColor=theme.Foreground;
        box.BorderStyle=BorderStyle.FixedSingle;
        box.Margin=new Padding(0,4,0,7);
        root.Controls.Add(box,1,row);
    }
    private Button MakeButton(string text,bool main,int width)
    {
        var b=new Button { Text=text, Width=width, Height=36, Margin=new Padding(4,0,0,0),
            FlatStyle=FlatStyle.Flat,BackColor=main?theme.Accent:theme.Input,
            ForeColor=main?theme.OnAccent:theme.Foreground,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderSize=0;
        return b;
    }
    private readonly ToolTip iconTips = new();
    private void RenderIcons()
    {
        icons.SuspendLayout();
        foreach(Control old in icons.Controls.Cast<Control>().ToArray())old.Dispose();
        icons.Controls.Clear();icons.ColumnStyles.Clear();icons.RowStyles.Clear();
        icons.ColumnCount=9;
        icons.RowCount=(IconPainter.Icons.Length+8)/9;
        for(int i=0;i<9;i++)icons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/9));
        for(int i=0;i<icons.RowCount;i++)icons.RowStyles.Add(new RowStyle(SizeType.Percent,100f/icons.RowCount));
        int index=0;
        foreach(var choice in IconPainter.Icons)
        {
            var item=new PictureBox{Dock=DockStyle.Fill,Margin=new Padding(2,2,4,3),Cursor=Cursors.Hand,
                BackColor=theme.Input,Tag=choice.Key};
            item.Paint+=(_,e)=>
            {
                bool selected=(string)item.Tag! == iconKey;
                using var pen=new Pen(selected?theme.Accent:theme.Border,selected?2.2f:1f);
                e.Graphics.DrawRectangle(pen,1,1,item.Width-3,item.Height-3);
                int size=Math.Min(27,Math.Min(item.Width-10,item.Height-8));
                IconPainter.Paint(e.Graphics,(string)item.Tag!,iconColor,
                    new Rectangle((item.Width-size)/2,(item.Height-size)/2,size,size));
            };
            string key=choice.Key;
            item.Click+=(_,_)=>{iconKey=key;RenderIcons();};
            iconTips.SetToolTip(item,choice.Name);
            icons.Controls.Add(item,index%9,index/9);index++;
        }
        icons.ResumeLayout();
    }
    private void RenderColors()
    {
        colors.SuspendLayout();colors.Controls.Clear();
        foreach(var color in Presets)
        {
            var c=ColorTranslator.FromHtml(color);
            var swatch=new Panel { Width=33,Height=33,Margin=new Padding(0,3,7,0),BackColor=c,Cursor=Cursors.Hand };
            swatch.Paint+=(_,e)=>{ if(c.ToArgb()==iconColor.ToArgb()) using(var pen=new Pen(theme.Foreground,2))
                e.Graphics.DrawRectangle(pen,2,2,swatch.Width-5,swatch.Height-5);};
            swatch.Click+=(_,_)=>{iconColor=c;RenderIcons();RenderColors();};
            colors.Controls.Add(swatch);
        }
        var custom=MakeButton("Інший…",false,76);custom.Height=33;custom.Margin=new Padding(0,2,0,0);
        custom.Click+=(_,_)=>
        {
            using var dlg=new ColorDialog{Color=iconColor,FullOpen=true};
            if(dlg.ShowDialog(this)==DialogResult.OK){iconColor=dlg.Color;RenderIcons();RenderColors();}
        };
        colors.Controls.Add(custom);
        colors.ResumeLayout();
    }
    private void Commit()
    {
        var p=new IpProfile
        {
            Id=existingId,Archived=isArchived,SortOrder=previousSortOrder,FavoriteOrder=previousFavoriteOrder,
            Group=group.SelectedIndex>0?availableGroups[group.SelectedIndex-1].Name:"",
            GroupId=group.SelectedIndex>0?availableGroups[group.SelectedIndex-1].Id:"",
            PrimaryDeviceId=managementDevice.SelectedIndex>0?availableDevices[managementDevice.SelectedIndex-1].Id:"",
            Name=name.Text.Trim(),Address=address.Text.Trim(),Mask=mask.Text.Trim(),
            Gateway=gateway.Text.Trim(),Dns1=dns1.Text.Trim(),Dns2=dns2.Text.Trim(),
            Icon=iconKey,Color=ColorTranslator.ToHtml(iconColor),Favorite=favorite.Checked
        };
        if(!ProfileRules.Validate(p,out var error)){warning.Text=error;return;}
        ResultProfile=p;DialogResult=DialogResult.OK;Close();
    }
}
