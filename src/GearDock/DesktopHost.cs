using System.Runtime.InteropServices;

namespace GearDock;

// Keep a top-level tool window. Explorer can cloak foreign child windows of
// Progman on a desktop switch, even while IsWindowVisible still returns true.
internal sealed class DesktopHost(nint window)
{
    private const int ExStyle = -20, ToolWindow = 0x80, AppWindow = 0x40000, NoActivate = 0x08000000;
    private const uint NoSize = 1, NoMove = 2, NoZOrder = 4, NoFocus = 0x10;
    private const int Cloaked = 14, CloakedByShell = 2;
    private static readonly nint Bottom = 1, Topmost = -1, NotTopmost = -2;
    private bool? _raised;

    public bool ShellCloaked =>
        DwmGetWindowAttribute(window, Cloaked, out int flags, sizeof(int)) == 0 &&
        (flags & CloakedByShell) != 0;

    public void Configure()
    {
        // Avoid WPF's hidden owner window (created by ShowInTaskbar=false).
        int style = GetWindowLongW(window, ExStyle);
        SetWindowLongW(window, ExStyle, (style & ~AppWindow) | ToolWindow | NoActivate);
    }

    public void Move(DesktopPlacement position) =>
        SetWindowPos(window, 0, position.X, position.Y, 0, 0, NoSize | NoFocus | NoZOrder);

    public void UpdateLayer(bool reveal)
    {
        var foreground = GetForegroundWindow();
        // Explorer can put the shell itself above ordinary windows during Win+D.
        bool desktopActive = foreground != 0 && foreground == GetShellWindow();
        bool raise = reveal || desktopActive;
        if (IsIconic(window) && (raise || !ShellCloaked))
        {
            ShowWindow(window, 4); // SW_SHOWNOACTIVATE
            _raised = null;
        }

        if (_raised == raise) return;
        const uint flags = NoSize | NoMove | NoFocus;
        if (!raise && _raised == true)
            SetWindowPos(window, NotTopmost, 0, 0, 0, 0, flags);
        if (SetWindowPos(window, raise ? Topmost : Bottom, 0, 0, 0, 0, flags))
            _raised = raise;
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern nint GetShellWindow();
    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll")]
    private static extern int GetWindowLongW(nint window, int index);
    [DllImport("user32.dll")]
    private static extern int SetWindowLongW(nint window, int index, int value);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
}
