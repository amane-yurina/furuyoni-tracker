using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Furuyoni;

// Size in DIPs at 100%. Keep it even when the monitor clips the requested size.
internal sealed class WindowZoom
{
    readonly Window window;
    Size baseline;
    Size startOfDrag;
    int percent = 100;
    bool pendingRestore;

    public WindowZoom(Window window)
    {
        this.window = window;
        baseline = new Size(window.Width, window.Height);
        window.SourceInitialized += (_, _) =>
        {
            var source = (HwndSource)PresentationSource.FromVisual(window);
            source.AddHook(OnWindowMessage);
        };
        window.Loaded += (_, _) => Resize();
        window.StateChanged += (_, _) =>
        {
            if (pendingRestore && window.WindowState == WindowState.Normal)
                window.Dispatcher.InvokeAsync(Resize);
        };
    }

    public void Set(int value)
    {
        if (value == percent) return;
        percent = value;
        if (window.IsLoaded) Resize();
    }

    nint OnWindowMessage(nint hwnd, int message, nint wparam, nint lparam, ref bool handled)
    {
        if (message == 0x0231) // WM_ENTERSIZEMOVE includes caption dragging.
            startOfDrag = window.RenderSize;
        if (message == 0x0232 && window.WindowState == WindowState.Normal && startOfDrag != window.RenderSize)
            baseline = new Size(window.ActualWidth * 100 / percent, window.ActualHeight * 100 / percent);
        return 0;
    }

    void Resize()
    {
        pendingRestore = window.WindowState != WindowState.Normal;
        if (pendingRestore) return;
        var handle = new WindowInteropHelper(window).Handle;
        var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(handle, 2), ref monitor) || !GetWindowRect(handle, out var rect)) return;
        var work = monitor.Work;
        var dpi = VisualTreeHelper.GetDpi(window);
        int width = Math.Min(work.Right - work.Left, (int)Math.Round(Math.Max(window.MinWidth, baseline.Width * percent / 100) * dpi.DpiScaleX));
        int height = Math.Min(work.Bottom - work.Top, (int)Math.Round(Math.Max(window.MinHeight, baseline.Height * percent / 100) * dpi.DpiScaleY));
        int left = Math.Clamp(rect.Left, work.Left, work.Right - width);
        int top = Math.Clamp(rect.Top, work.Top, work.Bottom - height);
        SetWindowPos(handle, 0, left, top, width, height, 0x14); // Preserve focus and z order.
    }

    public static Size PreviewBounds(Visual visual)
    {
        var window = Window.GetWindow(visual);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (window != null && GetMonitorInfo(MonitorFromWindow(new WindowInteropHelper(window).Handle, 2), ref info))
        {
            var dpi = VisualTreeHelper.GetDpi(visual);
            return new Size((info.Work.Right-info.Work.Left)/dpi.DpiScaleX, (info.Work.Bottom-info.Work.Top)/dpi.DpiScaleY);
        }
        return SystemParameters.WorkArea.Size;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll")] static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll", EntryPoint="GetMonitorInfoW")] static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint hwnd, out NativeRect rect);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
}
