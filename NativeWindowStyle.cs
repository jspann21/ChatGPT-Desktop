using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ChatGPTDesktop;

internal static class NativeWindowStyle
{
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmWindowCornerPreference = 33;
    private const int DwmBorderColor = 34;
    private const int RoundedCorners = 2;
    private const int NoBorderColor = unchecked((int)0xFFFFFFFE);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr windowHandle,
        int attribute,
        ref int value,
        int valueSize);

    public static void Apply(Window window)
    {
        if (!OperatingSystem.IsWindows()) return;

        try
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;

            int enabled = 1;
            DwmSetWindowAttribute(handle, DwmUseImmersiveDarkMode, ref enabled, sizeof(int));

            int corners = RoundedCorners;
            DwmSetWindowAttribute(handle, DwmWindowCornerPreference, ref corners, sizeof(int));

            int border = NoBorderColor;
            DwmSetWindowAttribute(handle, DwmBorderColor, ref border, sizeof(int));
        }
        catch
        {
            // Older Windows versions simply keep their default window treatment.
        }
    }
}
