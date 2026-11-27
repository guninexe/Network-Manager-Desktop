using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

internal static class WinTitlebar
{
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h,int attribute,ref int value,int size);
    public static void Apply(Form f,bool dark)
    {
        void Update(object? _,EventArgs __)
        {
            if(!f.IsHandleCreated || !OperatingSystem.IsWindows())return;
            int v=dark?1:0;
            try{if(DwmSetWindowAttribute(f.Handle,20,ref v,4)!=0)DwmSetWindowAttribute(f.Handle,19,ref v,4);}
            catch (DllNotFoundException) { }
        }
        f.HandleCreated+=Update;
        Update(f,EventArgs.Empty);
    }
    public static void Update(Form f,bool dark)
    {
        if(!f.IsHandleCreated||!OperatingSystem.IsWindows())return;
        int v=dark?1:0;
        try{if(DwmSetWindowAttribute(f.Handle,20,ref v,4)!=0)DwmSetWindowAttribute(f.Handle,19,ref v,4);}
        catch(DllNotFoundException) { }
    }
}

internal static class UiDialogs
{
    public static bool Confirm(Form owner,Theme theme,string title,string message,string accept="Підтвердити")
        => ConfirmInternal(owner,theme,title,message,accept,false);

    public static bool ConfirmBackground(Theme theme,string title,string message,string accept="Підтвердити")
        => ConfirmInternal(null,theme,title,message,accept,true);

    private static bool ConfirmInternal(Form? owner,Theme theme,string title,string message,string accept,bool background)
    {
        // Size the dialogue for long profile/network names and Windows DPI scaling.
        const int width=510;
        using var font=new Font("Segoe UI",10);
        var measured=TextRenderer.MeasureText(message,font,new Size(width-54,600),TextFormatFlags.WordBreak);
        int bodyHeight=Math.Clamp(measured.Height+43,122,390);
        using var dlg=Shell(theme,title,width,bodyHeight+62);
        dlg.AutoScaleMode=AutoScaleMode.Dpi;
        dlg.StartPosition=background?FormStartPosition.CenterScreen:FormStartPosition.CenterParent;
        dlg.TopMost=background;
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Padding=new Padding(0)};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,59));
        var body=new Label{Text=message,ForeColor=theme.Foreground,Font=font,
            Dock=DockStyle.Fill,Padding=new Padding(20,14,20,8),AutoEllipsis=false,
            TextAlign=ContentAlignment.TopLeft};
        // Explicit footer row prevents Dock overlap / clipped confirmations.
        var footer=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,
            Padding=new Padding(10,9,15,8),WrapContents=false,BackColor=theme.Card};
        var yes=Button(accept,theme,true);yes.DialogResult=DialogResult.Yes;
        var no=Button("Скасувати",theme,false);no.DialogResult=DialogResult.No;
        footer.Controls.Add(yes);footer.Controls.Add(no);
        layout.Controls.Add(body,0,0);layout.Controls.Add(footer,0,1);
        dlg.Controls.Add(layout);
        dlg.AcceptButton=yes;dlg.CancelButton=no;
        return (background?dlg.ShowDialog():dlg.ShowDialog(owner))==DialogResult.Yes;
    }
    public static void Details(Form owner,Theme theme,string title,string details)
    {
        using var dlg=Shell(theme,title,680,430);
        dlg.MinimumSize=new Size(470,300);dlg.FormBorderStyle=FormBorderStyle.Sizable;
        var text=new TextBox {Text=details,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,
            WordWrap=false,Dock=DockStyle.Fill,Font=new Font("Consolas",9),BackColor=theme.Input,
            ForeColor=theme.Foreground,BorderStyle=BorderStyle.None,Margin=new Padding(10)};
        var panel=new Panel {Dock=DockStyle.Fill,Padding=new Padding(15)};
        panel.Controls.Add(text);dlg.Controls.Add(panel);
        var footer=new FlowLayoutPanel {Dock=DockStyle.Bottom,Height=56,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(10,5,11,7)};
        var close=Button("Закрити",theme,true);close.DialogResult=DialogResult.OK;
        var copy=Button("Копіювати",theme,false);
        copy.Click+=(_,_)=>{try{Clipboard.SetText(details);}catch{} };
        footer.Controls.Add(close);footer.Controls.Add(copy);dlg.Controls.Add(footer);
        dlg.AcceptButton=close;
        dlg.ShowDialog(owner);
    }
    private static Button Button(string text,Theme t,bool primary)
    {
        var b=new Button{Text=text,Width=124,Height=34,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
            BackColor=primary?t.Accent:t.Input,ForeColor=primary?t.OnAccent:t.Foreground,Margin=new Padding(6,0,0,0)};
        b.FlatAppearance.BorderSize=0;return b;
    }
    private static Form Shell(Theme theme,string text,int width,int height)
    {
        var dialog=new Form{Text=text,ClientSize=new Size(width,height),ShowInTaskbar=false,
            StartPosition=FormStartPosition.CenterParent,Font=new Font("Segoe UI",10),
            BackColor=theme.Card,ForeColor=theme.Foreground,FormBorderStyle=FormBorderStyle.FixedDialog,
            MaximizeBox=false,MinimizeBox=false};
        WinTitlebar.Apply(dialog,theme.Dark);
        return dialog;
    }
}
