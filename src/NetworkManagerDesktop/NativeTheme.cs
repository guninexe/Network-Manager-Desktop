using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NetworkManagerDesktop;

// Gives native scrollbars of lists and grids the dark/light look of the active theme.
internal static class NativeTheme
{
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string? appName, string? idList);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, object> Hooked = new();

    public static void Apply(Control control, bool dark)
    {
        void Go()
        {
            try { SetWindowTheme(control.Handle, dark ? "DarkMode_Explorer" : "Explorer", null); }
            catch { }
        }
        // DataGridView draws its scrollbars as child controls that need the theme themselves.
        if (control is DataGridView)
        {
            foreach (Control child in control.Controls) if (child is ScrollBar) Apply(child, dark);
            if (!Hooked.TryGetValue(control, out _))
                control.ControlAdded += (_, e) => { if (e.Control is ScrollBar) Apply(e.Control, dark); };
        }
        if (control.IsHandleCreated) Go();
        if (!Hooked.TryGetValue(control, out _))
        {
            Hooked.Add(control, new object());
            control.HandleCreated += (_, _) => Go();
        }
    }
}
