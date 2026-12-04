using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Forms;

namespace TheVault.Wpf;

internal static class MaximizedWindowBounds
{
    private const int WmGetMinMaxInfo = 0x0024;

    internal static void Attach(Window window)
    {
        window.SourceInitialized += (_, _) =>
        {
            if (PresentationSource.FromVisual(window) is HwndSource source)
                source.AddHook(ApplyWorkArea);
        };
    }

    private static IntPtr ApplyWorkArea(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WmGetMinMaxInfo)
            return IntPtr.Zero;

        Screen screen = Screen.FromHandle(hwnd);
        var monitor = screen.Bounds;
        var work = screen.WorkingArea;
        var info = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        info.MaxPosition = new NativePoint(work.Left - monitor.Left, work.Top - monitor.Top);
        info.MaxSize = new NativePoint(work.Width, work.Height);
        Marshal.StructureToPtr(info, lParam, false);

        // Let WPF continue to apply the window's normal resize limits.
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NativePoint(int x, int y)
    {
        public readonly int X = x;
        public readonly int Y = y;
    }
}
