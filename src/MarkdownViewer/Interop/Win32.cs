using System.Runtime.InteropServices;

namespace MarkdownViewer.Interop;

internal static class Win32
{
    public const int WM_SETTINGCHANGE = 0x001A;

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    private const int SW_RESTORE = 9;

    // DllImport rather than LibraryImport: the source generator would require unsafe
    // code across the whole project for these blittable calls.
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hwnd);

    /// <summary>
    /// Lets <paramref name="processId"/> take the foreground. Windows only honours this
    /// from a process that currently holds the foreground right, which a process just
    /// launched by the shell does — that is exactly the handoff case.
    /// </summary>
    public static void GrantForegroundTo(int processId) => AllowSetForegroundWindow(processId);

    /// <summary>Raises a window, un-minimising it first if necessary.</summary>
    public static void BringToFront(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        if (IsIconic(hwnd))
        {
            ShowWindow(hwnd, SW_RESTORE);
        }

        SetForegroundWindow(hwnd);
    }

    /// <summary>
    /// Paints the title bar and window border to match the theme. Without this a dark
    /// document sits under a bright white caption, which is the most obvious way to look
    /// like an app that does not support dark mode.
    /// </summary>
    public static void SetTitleBarTheme(IntPtr handle, bool dark)
    {
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var value = dark ? 1 : 0;
        DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int));
    }
}
