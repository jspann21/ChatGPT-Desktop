using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using DrawingPoint = System.Drawing.Point;

namespace ChatGPTDesktop;

internal static class NativeWindowStyle
{
    private const int WindowMessageGetMinMaxInfo = 0x0024;
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmWindowCornerPreference = 33;
    private const int DwmBorderColor = 34;
    private const int RoundedCorners = 2;
    private const int NoBorderColor = unchecked((int)0xFFFFFFFE);

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public DrawingPoint Reserved;
        public DrawingPoint MaxSize;
        public DrawingPoint MaxPosition;
        public DrawingPoint MinTrackSize;
        public DrawingPoint MaxTrackSize;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr windowHandle,
        int attribute,
        ref int value,
        int valueSize);

    public static void Apply(Window window)
    {
        if (!OperatingSystem.IsWindows() || PresentationSource.FromVisual(window) is not HwndSource source) return;

        source.AddHook(UseMonitorWorkArea);

        try
        {
            IntPtr handle = source.Handle;

            SetWindowAttribute(handle, DwmUseImmersiveDarkMode, 1);
            SetWindowAttribute(handle, DwmWindowCornerPreference, RoundedCorners);
            SetWindowAttribute(handle, DwmBorderColor, NoBorderColor);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Debug.WriteLine(ex.Message);
        }
    }

    private static void SetWindowAttribute(IntPtr handle, int attribute, int value)
    {
        // Unsupported cosmetic attributes can fail independently on older versions of Windows.
        int result = DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int));
        if (result < 0) Debug.WriteLine($"Could not set DWM window attribute {attribute} (0x{result:X8}).");
    }

    private static IntPtr UseMonitorWorkArea(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WindowMessageGetMinMaxInfo) return IntPtr.Zero;

        // WindowChrome extends content into the frame Windows normally clips when maximized.
        // MAXPOSITION is relative to this monitor, including on displays left of the primary.
        var screen = System.Windows.Forms.Screen.FromHandle(handle);
        var work = screen.WorkingArea;
        var info = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        info.MaxPosition = new DrawingPoint(work.Left - screen.Bounds.Left, work.Top - screen.Bounds.Top);
        info.MaxSize = new DrawingPoint(work.Width, work.Height);
        Marshal.StructureToPtr(info, lParam, false);

        // Leave the message unhandled so WPF can still enforce the window's tracking limits.
        return IntPtr.Zero;
    }
}
