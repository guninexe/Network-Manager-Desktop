using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

internal static class Program
{
    // Broadcast to an already running instance so it restores itself from the tray.
    internal static readonly uint ShowMessage=RegisterWindowMessage("NetworkManagerDesktop.ShowExisting");
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd,uint msg,IntPtr wParam,IntPtr lParam);

    [STAThread]
    private static void Main()
    {
        using var singleInstance=new Mutex(true,@"Local\NetworkManagerDesktop.SingleInstance",out bool firstInstance);
        if(!firstInstance)
        {
            PostMessage(new IntPtr(0xFFFF),ShowMessage,IntPtr.Zero,IntPtr.Zero); // HWND_BROADCAST
            return;
        }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException += (_,e) =>
        {
            Log(e.Exception);
            MessageBox.Show("Неочікувана помилка програми. Подробиці збережено у Logs\\errors.log у папці даних.",
                "Network Manager",MessageBoxButtons.OK,MessageBoxIcon.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_,e) =>
        {
            if(e.ExceptionObject is Exception ex)Log(ex);
        };
        try{Application.Run(new MainForm());}
        catch(Exception ex)
        {
            Log(ex);
            MessageBox.Show("Не вдалося запустити Network Manager. Подробиці записано до Logs\\errors.log у папці даних.",
                "Network Manager",MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
    }
    private static void Log(Exception ex)
    {
        try
        {
            var directory=Path.Combine(DataLocation.Load(),"Logs");
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory,"errors.log"),
                $"[{DateTimeOffset.Now:O}] {ex}\r\n\r\n",new UTF8Encoding(false));
        }
        catch { }
    }
}
