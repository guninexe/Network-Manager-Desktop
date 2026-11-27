using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

// Native TabControl uses system-painted white tabs in dark mode. Use themed navigation instead.
internal sealed class SettingsDialog : Form
{
    public bool DarkMode { get; private set; }
    public string ThemeMode { get; private set; } = "";
    public string AccentHex { get; private set; }
    public bool TransparencyEnabled { get; private set; }
    public double WindowOpacity { get; private set; }
    public bool TrayEnabled { get; private set; }
    public string WorkspacePath { get; private set; }
    public bool CopyWorkspace { get; private set; }

    private readonly Theme theme;
    private readonly RadioButton darkRadio,lightRadio,systemRadio;
    private readonly CheckBox trayCheck;
    private readonly Panel content;
    private readonly Panel[] pages=new Panel[3];
    private readonly Button[] navigation=new Button[3];

    public SettingsDialog(UiPreferences current,Theme palette,string path)
    {
        theme=palette;
        DarkMode=current.DarkMode;ThemeMode=current.ThemeMode??"";AccentHex=current.AccentHex;
        TransparencyEnabled=current.TransparencyEnabled;
        WindowOpacity=Math.Clamp(current.WindowOpacity,.90,1.0);
        TrayEnabled=current.TrayEnabled;WorkspacePath=path;
        Text="Налаштування — Network Manager";
        Font=new Font("Segoe UI",10);
        ClientSize=new Size(730,555);MinimumSize=new Size(650,500);
        AutoScaleMode=AutoScaleMode.Dpi;
        StartPosition=FormStartPosition.CenterParent;
        BackColor=theme.Background;ForeColor=theme.Foreground;
        WinTitlebar.Apply(this,theme.Dark);

        var outer=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=new Padding(0)};
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute,57));
        outer.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute,69));
        Controls.Add(outer);
        var actions=new Panel{Dock=DockStyle.Fill,BackColor=theme.Card,Padding=new Padding(14,13,18,12)};
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Right,Width=278,FlowDirection=FlowDirection.RightToLeft,WrapContents=false};
        var save=Btn("Зберегти",true,127);
        var cancel=Btn("Скасувати",false,118);cancel.DialogResult=DialogResult.Cancel;
        buttons.Controls.Add(save);buttons.Controls.Add(cancel);actions.Controls.Add(buttons);outer.Controls.Add(actions,0,2);

        var nav=new FlowLayoutPanel{Dock=DockStyle.Fill,BackColor=theme.Background,
            Padding=new Padding(14,8,0,6),WrapContents=false};
        string[] names={"Оформлення","Трей","Дані"};
        for(int i=0;i<3;i++)
        {
            int target=i;
            navigation[i]=Btn(names[i],false,148);navigation[i].Height=39;
            navigation[i].Margin=new Padding(0,0,8,0);
            navigation[i].Click+=(_,_)=>ShowTab(target);
            nav.Controls.Add(navigation[i]);
        }
        outer.Controls.Add(nav,0,0);
        content=new Panel{Dock=DockStyle.Fill,BackColor=theme.Card,Padding=new Padding(22,15,18,10)};
        outer.Controls.Add(content,0,1);
        for(int i=0;i<3;i++)
        {
            pages[i]=new Panel{Dock=DockStyle.Fill,BackColor=theme.Card,AutoScroll=false,Visible=false};
            content.Controls.Add(pages[i]);
        }

        var a=Stack(pages[0]);
        a.Controls.Add(H("Тема оформлення"));
        var themes=new FlowLayoutPanel{Height=40,Width=580,WrapContents=false};
        bool followSystem=ThemeMode=="system";
        darkRadio=new RadioButton{Text="Graphite (темна)",AutoSize=true,Checked=!followSystem&&DarkMode,ForeColor=theme.Foreground,
            BackColor=theme.Card,Margin=new Padding(0,7,28,0)};
        lightRadio=new RadioButton{Text="Paper (світла)",AutoSize=true,Checked=!followSystem&&!DarkMode,ForeColor=theme.Foreground,
            BackColor=theme.Card,Margin=new Padding(0,7,28,0)};
        systemRadio=new RadioButton{Text="Як у Windows",AutoSize=true,Checked=followSystem,ForeColor=theme.Foreground,
            BackColor=theme.Card,Margin=new Padding(0,7,0,0)};
        themes.Controls.Add(darkRadio);themes.Controls.Add(lightRadio);themes.Controls.Add(systemRadio);a.Controls.Add(themes);
        a.Controls.Add(Info("Graphite — темна тема з бірюзовим акцентом для роботи в серверній і при слабкому світлі.\nPaper — світла тема з високим контрастом для яскравого офісу.\n«Як у Windows» — програма сама перемикається разом із темою системи.\n\nМоноширинний шрифт використовується для IP, MAC і портів.",110));

        var b=Stack(pages[1]);
        b.Controls.Add(H("Робота в системному треї"));
        trayCheck=new CheckBox{Text="Увімкнути системний трей",AutoSize=true,Checked=TrayEnabled,
            ForeColor=theme.Foreground,BackColor=theme.Card,Margin=new Padding(0,14,0,12)};
        b.Controls.Add(trayCheck);
        b.Controls.Add(Info("Увімкнено: × та Згорнути ховають вікно в трей.\nПовний вихід — через меню трея → Вихід.\n\nВимкнено: звичайна поведінка вікна Windows.",145));

        var c=Stack(pages[2]);
        c.Controls.Add(H("Де зберігаються дані"));
        c.Controls.Add(Info("Профілі, реєстри пристроїв, історія сканувань, OUI та налаштування лежать у папці NetworkManagerData поруч із програмою:\n"+path+"\n\nПапку можна переносити разом з EXE.",110));
        c.Controls.Add(H("Резервні копії робочого простору"));
        var backupActions=new FlowLayoutPanel{Height=48,Width=590,WrapContents=false,BackColor=theme.Card};
        var backup=Btn("Експорт усіх даних",false,207);
        var restore=Btn("Імпорт із ZIP",false,169);
        backupActions.Controls.Add(backup);backupActions.Controls.Add(restore);
        c.Controls.Add(backupActions);
        backup.Click+=(_,_)=>BackupWorkspace();
        restore.Click+=(_,_)=>RestoreWorkspace();

        save.Click+=(_,_)=>
        {
            ThemeMode=systemRadio.Checked?"system":"";
            DarkMode=systemRadio.Checked?SystemTheme.IsDark():darkRadio.Checked;TransparencyEnabled=false;
            WindowOpacity=1.0;TrayEnabled=trayCheck.Checked;
            DialogResult=DialogResult.OK;Close();
        };
        AcceptButton=save;CancelButton=cancel;ShowTab(0);
    }
    private void ShowTab(int index)
    {
        for(int i=0;i<pages.Length;i++)
        {
            pages[i].Visible=i==index;
            navigation[i].BackColor=i==index?theme.Selected:theme.Input;
            navigation[i].ForeColor=theme.Foreground;
        }
        pages[index].BringToFront();
    }
    private FlowLayoutPanel Stack(Control parent)
    {
        var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,
            AutoScroll=true,BackColor=theme.Card,Padding=new Padding(0,0,12,12)};
        parent.Controls.Add(panel);
        panel.Resize+=(_,_)=>
        {
            int width=Math.Max(340,panel.ClientSize.Width-35);
            foreach(Control child in panel.Controls)child.Width=width;
        };
        return panel;
    }
    private Label H(string text)=>new(){Text=text,Height=34,Font=new Font("Segoe UI",10,FontStyle.Bold),
        ForeColor=theme.Foreground,TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(0,7,0,0)};
    private Label Info(string text,int height)=>new(){Text=text,Height=height,ForeColor=theme.Muted,
        Font=new Font("Segoe UI",9),TextAlign=ContentAlignment.TopLeft,Margin=new Padding(0,8,0,0)};
    private Button Btn(string title,bool primary,int width)
    {
        var b=new Button{Text=title,Width=width,Height=35,FlatStyle=FlatStyle.Flat,
            BackColor=primary?theme.Accent:theme.Input,ForeColor=primary?theme.OnAccent:theme.Foreground,
            Cursor=Cursors.Hand,Margin=new Padding(0,0,8,0)};
        b.FlatAppearance.BorderColor=theme.Border;b.FlatAppearance.BorderSize=1;return b;
    }
    private void BackupWorkspace()
    {
        using var choose=new SaveFileDialog{Title="Експорт робочого простору",Filter="ZIP архів (*.zip)|*.zip",
            FileName="NetworkManager-Backup-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".zip"};
        if(choose.ShowDialog(this)!=DialogResult.OK)return;
        try{WorkspaceBackup.Create(WorkspacePath,choose.FileName);
            MessageBox.Show(this,"Резервну копію створено.\n"+choose.FileName,"Network Manager",MessageBoxButtons.OK,MessageBoxIcon.Information);}
        catch(Exception ex){MessageBox.Show(this,"Не вдалося створити резервну копію:\n"+ex.Message);}
    }
    private void RestoreWorkspace()
    {
        using var select=new OpenFileDialog{Title="Імпорт робочого простору",Filter="ZIP архів (*.zip)|*.zip"};
        if(select.ShowDialog(this)!=DialogResult.OK)return;
        using var folder=new FolderBrowserDialog{Description="Обери ПУСТУ папку для імпортованих даних"};
        if(folder.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            WorkspaceBackup.RestoreToEmpty(select.FileName,folder.SelectedPath);
            MessageBox.Show(this,"Дані розпаковано в окрему папку:\n"+folder.SelectedPath+
                "\n\nЩоб користуватись ними: закрий програму, скопіюй вміст цієї папки в\n"+WorkspacePath+"\nі запусти програму знову. Поточні дані автоматично не змінюються.",
                "Імпорт завершено",MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
        catch(Exception ex){MessageBox.Show(this,"Імпорт не виконано:\n"+ex.Message);}
    }
}
