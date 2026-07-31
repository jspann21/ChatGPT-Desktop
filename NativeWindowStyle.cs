using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ChatGPTDesktop;

internal static class NativeWindowStyle
{
    private const int WindowMessageNonClientHitTest = 0x0084;
    private const int HitTestBottom = 15;
    private const int HitTestBottomLeft = 16;
    private const int HitTestBottomRight = 17;
    private const double BottomResizeHeight = 16;
    private const double BottomCornerWidth = 24;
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

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr windowHandle, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr windowHandle);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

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

    public static void EnableAccessibleBottomResize(Window window)
    {
        if (!OperatingSystem.IsWindows()) return;

        try
        {
            var source = (HwndSource?)PresentationSource.FromVisual(window);
            if (source == null) return;

            source.AddHook((IntPtr windowHandle, int message, IntPtr _, IntPtr parameter, ref bool handled) =>
            {
                if (message != WindowMessageNonClientHitTest ||
                    window.WindowState != WindowState.Normal ||
                    (window.ResizeMode != ResizeMode.CanResize &&
                     window.ResizeMode != ResizeMode.CanResizeWithGrip) ||
                    !GetWindowRect(windowHandle, out NativeRect bounds))
                {
                    return IntPtr.Zero;
                }

                uint dpi = GetDpiForWindow(windowHandle);
                double scale = dpi > 0 ? dpi / 96d : 1d;
                int bottomHeight = (int)Math.Ceiling(BottomResizeHeight * scale);
                int cornerWidth = (int)Math.Ceiling(BottomCornerWidth * scale);

                long packedPosition = parameter.ToInt64();
                int pointerX = unchecked((short)(packedPosition & 0xFFFF));
                int pointerY = unchecked((short)((packedPosition >> 16) & 0xFFFF));

                if (pointerX < bounds.Left || pointerX >= bounds.Right ||
                    pointerY < bounds.Bottom - bottomHeight || pointerY >= bounds.Bottom)
                {
                    return IntPtr.Zero;
                }

                handled = true;
                if (pointerX < bounds.Left + cornerWidth) return new IntPtr(HitTestBottomLeft);
                if (pointerX >= bounds.Right - cornerWidth) return new IntPtr(HitTestBottomRight);
                return new IntPtr(HitTestBottom);
            });
        }
        catch
        {
            // WindowChrome's standard resize border remains available as a fallback.
        }
    }
}
