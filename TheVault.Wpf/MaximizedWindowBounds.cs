using System.Runtime.InteropServices;
using System.Windows.Interop;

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
        if (message != WmGetMinMaxInfo || WindowMonitor.GetBounds(hwnd) is not { } screen)
            return IntPtr.Zero;

        var (monitor, work) = screen;
        var info = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        info.MaxPosition = new NativePoint((int)(work.Left - monitor.Left), (int)(work.Top - monitor.Top));
        info.MaxSize = new NativePoint((int)work.Width, (int)work.Height);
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
