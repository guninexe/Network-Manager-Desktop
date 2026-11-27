using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

// Group editing intentionally has no effect on device registries or scan history.
internal sealed class ProfileGroupDialog : Form
{
    private readonly TextBox name = new();
    private readonly ComboBox icon = new();
    private readonly Button colorButton = new();
    private readonly Theme theme;
    private Color selectedColor;
    public ProfileGroup? Result { get; private set; }

    public ProfileGroupDialog(ProfileGroup? old, Theme theme)
    {
        this.theme = theme;
        selectedColor = ProfileRules.ParseColor(old?.Color);
        Text = old == null ? "Нова група профілів" : "Редагувати групу";
        ClientSize = new Size(440,240); MinimumSize = new Size(410,260);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI",10); BackColor = theme.Card; ForeColor = theme.Foreground;
        WinTitlebar.Apply(this,theme.Dark);
        var layout = new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(18), ColumnCount=2, RowCount=4 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,110));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        for (int i=0;i<3;i++)layout.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        Controls.Add(layout);
        Label Label(string text)=>new(){Text=text,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=theme.Foreground};
        layout.Controls.Add(Label("Назва папки"),0,0);
        name.Text=old?.Name??""; name.Dock=DockStyle.Fill;
        name.BackColor=theme.Input;name.ForeColor=theme.Foreground;
        name.BorderStyle=BorderStyle.FixedSingle;name.Margin=new Padding(0,7,0,10);
        layout.Controls.Add(name,1,0);
        layout.Controls.Add(Label("Значок"),0,1);
        icon.DropDownStyle=ComboBoxStyle.DropDownList;icon.FlatStyle=FlatStyle.Flat;
        icon.BackColor=theme.Input;icon.ForeColor=theme.Foreground;
        icon.Dock=DockStyle.Fill;icon.Margin=new Padding(0,7,0,10);
        foreach(var choice in IconPainter.Icons)icon.Items.Add(choice.Name);
        int index=Array.FindIndex(IconPainter.Icons,x=>x.Key==(old?.Icon??"network"));
        icon.SelectedIndex=Math.Max(0,index);layout.Controls.Add(icon,1,1);
        layout.Controls.Add(Label("Колір"),0,2);
        colorButton.Text="Обрати колір";colorButton.Dock=DockStyle.Fill;
        colorButton.FlatStyle=FlatStyle.Flat;colorButton.ForeColor=theme.Foreground;
        colorButton.BackColor=selectedColor; colorButton.Margin=new Padding(0,6,0,8);
        colorButton.Click+=(_,_)=>{using var dialog=new ColorDialog{FullOpen=true,Color=selectedColor};
            if(dialog.ShowDialog(this)==DialogResult.OK){selectedColor=dialog.Color;colorButton.BackColor=selectedColor;}};
        layout.Controls.Add(colorButton,1,2);
        var footer=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false};
        var save=new Button{Text="Зберегти",Width=110,Height=36,FlatStyle=FlatStyle.Flat,
            BackColor=theme.Accent,ForeColor=theme.OnAccent};
        var cancel=new Button{Text="Скасувати",Width=110,Height=36,FlatStyle=FlatStyle.Flat,
            BackColor=theme.Input,ForeColor=theme.Foreground,DialogResult=DialogResult.Cancel};
        footer.Controls.Add(save);footer.Controls.Add(cancel);layout.Controls.Add(footer,0,3);layout.SetColumnSpan(footer,2);
        save.Click+=(_,_)=>
        {
            var title=name.Text.Trim();
            if(title.Length is < 1 or > 64){MessageBox.Show(this,"Назва папки повинна містити від 1 до 64 символів.");return;}
            Result=new ProfileGroup{Id=old?.Id??Guid.NewGuid().ToString("N"),Name=title,
                Icon=IconPainter.Icons[icon.SelectedIndex].Key,Color=ColorTranslator.ToHtml(selectedColor),
                SortOrder=old?.SortOrder??int.MaxValue,Expanded=old?.Expanded??true};
            DialogResult=DialogResult.OK;Close();
        };
        AcceptButton=save;CancelButton=cancel;
    }
}

internal static class ManagementLauncher
{
    // Only recognized protocols. This merely opens clients; no credentials stored.
    public static void Open(IWin32Window owner,DiscoveredDevice device)
    {
        string url=string.IsNullOrWhiteSpace(device.ManagementUrl)
            ?"https://"+device.IPv4+"/":device.ManagementUrl.Trim();
        if(!Uri.TryCreate(url,UriKind.Absolute,out var uri) ||
            uri.Scheme is not ("https" or "http" or "ssh" or "rdp" or "telnet"))
            throw new InvalidOperationException("Некоректний MGMT URL. Дозволені HTTP, HTTPS, SSH, RDP, Telnet.");
        if(uri.UserInfo.Length>0)
            throw new InvalidOperationException("Не додавай логін або пароль у MGMT URL.");
        if(uri.Scheme is "http" or "https")
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});
        else if(uri.Scheme=="rdp")
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("mstsc.exe",$"/v:{uri.Host}:{(uri.Port>0?uri.Port:3389)}")
                {UseShellExecute=true});
        else if(uri.Scheme=="ssh")
        {
            string exe=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"System32","OpenSSH","ssh.exe");
            if(!System.IO.File.Exists(exe))exe="ssh.exe";
            string args=(uri.Port>0&&uri.Port!=22?$"-p {uri.Port} ":"")+uri.Host;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe,args){UseShellExecute=true});
        }
        else
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("telnet.exe",uri.Host+(uri.Port>0?" "+uri.Port:""))
                {UseShellExecute=true});
    }
}
