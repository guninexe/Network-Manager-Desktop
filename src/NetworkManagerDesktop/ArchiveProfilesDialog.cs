using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

internal sealed class ArchiveProfilesDialog : Form
{
    private readonly ListBox list=new();
    private readonly List<IpProfile> items;
    public string SelectedId {get;private set;}="";
    public bool Restore {get;private set;}=true;
    public ArchiveProfilesDialog(List<IpProfile> archived,Theme theme)
    {
        items=archived;
        Text="Архів мережевих профілів";ClientSize=new Size(530,405);
        MinimumSize=new Size(460,330);StartPosition=FormStartPosition.CenterParent;
        BackColor=theme.Background;ForeColor=theme.Foreground;
        Font=new Font("Segoe UI",10);WinTitlebar.Apply(this,theme.Dark);
        var root=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(18),ColumnCount=1,RowCount=3};
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
        root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,61));Controls.Add(root);
        var title=new Label{Text="Архівовані профілі · дані сканувань збережено",Dock=DockStyle.Fill,
            TextAlign=ContentAlignment.MiddleLeft,ForeColor=theme.Foreground,Font=new Font("Segoe UI",10,FontStyle.Bold)};
        root.Controls.Add(title,0,0);
        list.Dock=DockStyle.Fill;list.BackColor=theme.Input;list.ForeColor=theme.Foreground;
        list.BorderStyle=BorderStyle.None;list.ItemHeight=29;
        foreach(var p in items)list.Items.Add((p.Favorite?"★  ":"   ")+p.Name+(p.Group.Length>0?"   ·   "+p.Group:""));
        if(list.Items.Count>0)list.SelectedIndex=0;
        root.Controls.Add(list,0,1);
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false};
        Button Make(string label,bool primary=false)
        {var b=new Button{Text=label,Height=37,Width=146,Margin=new Padding(5,10,0,0),FlatStyle=FlatStyle.Flat,
            BackColor=primary?theme.Accent:theme.Input,ForeColor=primary?theme.OnAccent:theme.Foreground};
            b.FlatAppearance.BorderSize=0;return b;}
        var cancel=Make("Закрити");cancel.Click+=(_,_)=>Close();
        var remove=Make("Видалити назавжди");remove.ForeColor=theme.Red;
        var restore=Make("Відновити",true);
        void Select(bool restoring)
        {if(list.SelectedIndex<0)return;SelectedId=items[list.SelectedIndex].Id;Restore=restoring;DialogResult=DialogResult.OK;Close();}
        restore.Click+=(_,_)=>Select(true);remove.Click+=(_,_)=>Select(false);
        actions.Controls.Add(cancel);actions.Controls.Add(remove);actions.Controls.Add(restore);
        root.Controls.Add(actions,0,2);
    }
}
