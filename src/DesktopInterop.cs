using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainbowDashDesktop
{
    internal sealed class PhysicalMonitor
    {
        public readonly string Id;
        public readonly Rect Bounds;
        public readonly Rect WorkArea;
        public readonly bool IsPrimary;
        public readonly double ScaleX;
        public readonly double ScaleY;
        internal PhysicalMonitor(string id, Rect bounds, Rect workArea, bool isPrimary, double scaleX, double scaleY)
        {
            Id = id ?? "";
            Bounds = bounds;
            WorkArea = workArea;
            IsPrimary = isPrimary;
            ScaleX = scaleX > 0.1 && !Double.IsNaN(scaleX) && !Double.IsInfinity(scaleX) ? scaleX : 1.0;
            ScaleY = scaleY > 0.1 && !Double.IsNaN(scaleY) && !Double.IsInfinity(scaleY) ? scaleY : 1.0;
        }
    }
    internal sealed class FullscreenInfo
    {
        public readonly IntPtr WindowHandle;
        public readonly string MonitorId;
        public readonly Rect MonitorBounds, WorkArea, WindowBounds;
        internal FullscreenInfo(IntPtr window, string monitor, Rect bounds, Rect work, Rect windowBounds)
        { WindowHandle = window; MonitorId = monitor; MonitorBounds = bounds; WorkArea = work; WindowBounds = windowBounds; }
    }

    internal static class DesktopInterop
    {
        private const int GwlExStyle = -20, GwlStyle = -16;
        private const long WsExTransparent = 0x20, WsExToolWindow = 0x00000080, WsExNoActivate = 0x08000000, WsCaption = 0x00C00000, WsThickFrame = 0x00040000, WsMinimize = 0x20000000;
        private const uint SwpNoSize = 0x0001, SwpNoMove = 0x0002, SwpNoActivate = 0x0010, SwpNoOwnerZOrder = 0x0200, SwpNoZOrder = 0x0004;
        private static readonly IntPtr HwndTopMost = new IntPtr(-1), HwndBottom = new IntPtr(1);
        [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct MonitorInfo
        {
            public int Size; public NativeRect Monitor, Work; public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        }
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int virtualKey);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect bounds);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int count);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)] private static extern int GetWindowLong32(IntPtr window, int index);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)] private static extern IntPtr GetWindowLong64(IntPtr window, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)] private static extern int SetWindowLong32(IntPtr window, int index, int value);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)] private static extern IntPtr SetWindowLong64(IntPtr window, int index, IntPtr value);
        [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
        [DllImport("kernel32.dll")] private static extern void SetLastError(uint value);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, uint processId);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);
        [DllImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetTokenInformation(IntPtr tokenHandle, int tokenInformationClass, out uint tokenInformation, int tokenInformationLength, out int returnLength);
        private const uint ProcessQueryLimitedInformation = 0x1000, TokenQuery = 0x0008;
        private const int TokenElevationClass = 20, ErrorAccessDenied = 5;
        private static readonly HashSet<string> WindowedGameClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "UnityWndClass",
            "UnrealWindow",
            "LaunchUnrealUWindowsClient",
            "SDL_app",
            "GLFW30",
            "LWJGL",
            "RiotWindowClass",
            "Valve001",
            "CryENGINE"
        };
        private static long Style(IntPtr window, int index)
        { return IntPtr.Size == 8 ? GetWindowLong64(window, index).ToInt64() : (uint)GetWindowLong32(window, index); }
        private static Rect RectOf(NativeRect value)
        { return value.Right <= value.Left || value.Bottom <= value.Top ? Rect.Empty : new Rect(value.Left, value.Top, value.Right - value.Left, value.Bottom - value.Top); }

        public static bool TryGetCursor(out Point physicalPixels)
        {
            NativePoint point;
            if (!GetCursorPos(out point)) { physicalPixels = new Point(); return false; }
            physicalPixels = new Point(point.X, point.Y); return true;
        }
        internal static bool TryGetWindowPosition(IntPtr window, out Point screenPixels)
        {
            NativeRect bounds;
            if (window != IntPtr.Zero && GetWindowRect(window, out bounds))
            {
                screenPixels = new Point(bounds.Left, bounds.Top);
                return true;
            }
            screenPixels = new Point();
            return false;
        }

        internal static bool TryMoveWindowToPixels(IntPtr window, Point screenPixels)
        {
            return window != IntPtr.Zero && SetWindowPos(window, IntPtr.Zero,
                (int)Math.Round(screenPixels.X), (int)Math.Round(screenPixels.Y), 0, 0,
                SwpNoSize | SwpNoZOrder | SwpNoActivate);
        }

        // Used only while this pet already owns an ongoing pointer gesture. It
        // prevents a background no-activate window losing an outside mouse-up.
        public static bool IsLeftButtonDown() { return (GetAsyncKeyState(1) & 0x8000) != 0; }
        public static bool TryGetForegroundFullscreen(IntPtr ownWindow, out FullscreenInfo info)
        { return TryGetForegroundGame(ownWindow, false, out info); }

        public static bool TryGetForegroundGame(IntPtr ownWindow, bool includeWindowedPlayer, out FullscreenInfo info)
        {
            info = null;
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero || foreground == ownWindow || !IsWindowVisible(foreground) || IsIconic(foreground)) return false;
            uint process; GetWindowThreadProcessId(foreground, out process);
            if (process == (uint)Process.GetCurrentProcess().Id) return false;
            StringBuilder name = new StringBuilder(256);
            if (GetClassName(foreground, name, name.Capacity) == 0 || IsExcludedClass(name.ToString())) return false;
            NativeRect window;
            if (!GetWindowRect(foreground, out window)) return false;
            IntPtr monitor = MonitorFromWindow(foreground, 2);
            MonitorInfo monitorInfo = new MonitorInfo(); monitorInfo.Size = Marshal.SizeOf(typeof(MonitorInfo));
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref monitorInfo)) return false;
            Rect bounds = RectOf(monitorInfo.Monitor), work = RectOf(monitorInfo.Work), windowBounds = RectOf(window);
            if (!IsGameCandidate(windowBounds, bounds, work, name.ToString(), IsZoomed(foreground), Style(foreground, GwlStyle), includeWindowedPlayer)) return false;
            info = new FullscreenInfo(foreground, monitorInfo.Device ?? "", bounds, work, windowBounds);
            return true;
        }
        internal static bool IsExcludedClass(string name)
        {
            return String.Equals(name, "Progman", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name, "WorkerW", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name, "Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase);
        }
        internal static bool IsWindowedGameClass(string name)
        {
            return !String.IsNullOrEmpty(name) && WindowedGameClasses.Contains(name);
        }
        internal static bool IsGameCandidate(Rect window, Rect monitor, Rect work, string name, bool zoomed, long style, bool includeWindowedPlayer)
        {
            if ((style & WsMinimize) != 0) return false;
            if (includeWindowedPlayer && IsWindowedGameClass(name) && window.Width > 0 && window.Height > 0 && window.IntersectsWith(monitor))
                return true;
            return IsFullscreenCandidate(window, monitor, work, name, zoomed, style);
        }
        internal static bool IsFullscreenCandidate(Rect window, Rect monitor, Rect work, string name, bool zoomed, long style)
        {
            if (window.IsEmpty || monitor.IsEmpty || IsExcludedClass(name)) return false;
            // A normal captioned/resizable maximized window is still a work window,
            // including on systems whose taskbar happens to auto-hide.
            if ((style & (WsCaption | WsThickFrame)) != 0) return false;
            const double tolerance = 2;
            return window.Left <= monitor.Left + tolerance && window.Top <= monitor.Top + tolerance &&
                window.Right >= monitor.Right - tolerance && window.Bottom >= monitor.Bottom - tolerance;
        }
        public static bool SetClickThrough(IntPtr ownWindow, bool transparent)
        {
            return UpdateOwnExStyle(ownWindow, transparent ? WsExTransparent : 0, transparent ? 0 : WsExTransparent);
        }
        internal static bool IsClickThrough(IntPtr ownWindow)
        { return ownWindow != IntPtr.Zero && (Style(ownWindow, GwlExStyle) & WsExTransparent) != 0; }

        internal static bool PlaceBehind(IntPtr targetWindow, IntPtr insertAfterWindow)
        {
            if (targetWindow == IntPtr.Zero || insertAfterWindow == IntPtr.Zero || targetWindow == insertAfterWindow ||
                !IsWindow(targetWindow) || !IsWindow(insertAfterWindow)) return false;
            return SetWindowPos(targetWindow, insertAfterWindow, 0, 0, 0, 0,
                SwpNoSize | SwpNoMove | SwpNoActivate | SwpNoOwnerZOrder);
        }

        internal static bool IsOnSameMonitor(IntPtr first, IntPtr second)
        {
            IntPtr monitor = MonitorFromWindow(first, 0);
            return monitor != IntPtr.Zero && monitor == MonitorFromWindow(second, 0);
        }

        internal static bool IsCurrentProcessElevated()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    return identity != null && new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        internal static bool IsWindowElevatedAboveSelf(IntPtr targetWindow)
        {
            if (targetWindow == IntPtr.Zero || IsCurrentProcessElevated() || !IsWindow(targetWindow)) return false;
            uint pid;
            if (GetWindowThreadProcessId(targetWindow, out pid) == 0 || pid == 0 || pid == (uint)Process.GetCurrentProcess().Id)
                return false;

            IntPtr processHandle = IntPtr.Zero;
            IntPtr tokenHandle = IntPtr.Zero;
            try
            {
                processHandle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
                if (processHandle == IntPtr.Zero)
                    return Marshal.GetLastWin32Error() == ErrorAccessDenied;

                if (!OpenProcessToken(processHandle, TokenQuery, out tokenHandle))
                    return Marshal.GetLastWin32Error() == ErrorAccessDenied;

                uint elevated;
                int returned;
                return GetTokenInformation(tokenHandle, TokenElevationClass, out elevated, sizeof(uint), out returned) && elevated != 0;
            }
            catch { return false; }
            finally
            {
                if (tokenHandle != IntPtr.Zero) CloseHandle(tokenHandle);
                if (processHandle != IntPtr.Zero) CloseHandle(processHandle);
            }
        }

        internal static bool LowerPetNoActivate(IntPtr ownWindow)
        { return PlaceOwnWindowNoActivate(ownWindow, HwndBottom); }

        internal static bool RestoreNormalPetLayer(IntPtr ownWindow)
        { return PlaceOwnWindowNoActivate(ownWindow, IntPtr.Zero); }

        internal static bool BringToTopmostNoActivate(IntPtr ownWindow)
        { return PlaceOwnWindowNoActivate(ownWindow, HwndTopMost); }

        private static bool PlaceOwnWindowNoActivate(IntPtr ownWindow, IntPtr layer)
        {
            uint process;
            if (ownWindow == IntPtr.Zero || !IsWindow(ownWindow) || GetWindowThreadProcessId(ownWindow, out process) == 0 ||
                process != (uint)Process.GetCurrentProcess().Id) return false;
            return SetWindowPos(ownWindow, layer, 0, 0, 0, 0,
                SwpNoSize | SwpNoMove | SwpNoActivate | SwpNoOwnerZOrder);
        }

        internal static bool ApplyPetWindowStyles(IntPtr window)
        {
            return UpdateOwnExStyle(window, WsExToolWindow | WsExNoActivate, 0);
        }

        internal static bool ApplyClickThroughOverlayStyles(IntPtr window)
        {
            return UpdateOwnExStyle(window, WsExToolWindow | WsExNoActivate | WsExTransparent, 0);
        }

        internal static bool TryGetMonitorDpiScale(IntPtr monitor, out double scaleX, out double scaleY)
        {
            scaleX = 1.0;
            scaleY = 1.0;
            if (monitor == IntPtr.Zero) return false;
            try
            {
                uint dpiX, dpiY;
                if (GetDpiForMonitor(monitor, 0, out dpiX, out dpiY) == 0 && dpiX >= 48 && dpiY >= 48 && dpiX <= 960 && dpiY <= 960)
                {
                    scaleX = dpiX / 96.0;
                    scaleY = dpiY / 96.0;
                    return true;
                }
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            return false;
        }

        internal static bool TryGetWindowDpiScale(IntPtr window, PresentationSource source, out double scaleX, out double scaleY)
        {
            scaleX = 1.0;
            scaleY = 1.0;
            if (source != null && source.CompositionTarget != null)
            {
                double sx = source.CompositionTarget.TransformToDevice.M11;
                double sy = source.CompositionTarget.TransformToDevice.M22;
                if (!Double.IsNaN(sx) && !Double.IsInfinity(sx) && sx > 0.1 &&
                    !Double.IsNaN(sy) && !Double.IsInfinity(sy) && sy > 0.1)
                {
                    scaleX = sx;
                    scaleY = sy;
                    return true;
                }
            }
            if (window != IntPtr.Zero)
            {
                IntPtr monitor = MonitorFromWindow(window, 2);
                if (TryGetMonitorDpiScale(monitor, out scaleX, out scaleY))
                    return true;
            }
            IList<PhysicalMonitor> monitors = EnumerateMonitors();
            for (int i = 0; i < monitors.Count; i++)
            {
                if (monitors[i].IsPrimary)
                {
                    scaleX = monitors[i].ScaleX;
                    scaleY = monitors[i].ScaleY;
                    return true;
                }
            }
            return false;
        }

        internal static IList<PhysicalMonitor> EnumerateMonitors()
        {
            List<PhysicalMonitor> list = new List<PhysicalMonitor>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data)
            {
                MonitorInfo info = new MonitorInfo();
                info.Size = Marshal.SizeOf(typeof(MonitorInfo));
                if (!GetMonitorInfo(monitor, ref info)) return true;
                Rect bounds = RectOf(info.Monitor);
                Rect work = RectOf(info.Work);
                if (bounds.IsEmpty) return true;
                if (work.IsEmpty) work = bounds;
                double sx, sy;
                TryGetMonitorDpiScale(monitor, out sx, out sy);
                list.Add(new PhysicalMonitor(info.Device ?? "", bounds, work, (info.Flags & 1) != 0, sx, sy));
                return true;
            }, IntPtr.Zero);
            if (list.Count > 1)
            {
                int primaryIndex = list.FindIndex(delegate(PhysicalMonitor item) { return item.IsPrimary; });
                if (primaryIndex > 0)
                {
                    PhysicalMonitor primary = list[primaryIndex];
                    list.RemoveAt(primaryIndex);
                    list.Insert(0, primary);
                }
            }
            return list;
        }

        private static bool UpdateOwnExStyle(IntPtr ownWindow, long addMask, long removeMask)
        {
            uint process;
            if (ownWindow == IntPtr.Zero || !IsWindow(ownWindow) || GetWindowThreadProcessId(ownWindow, out process) == 0 ||
                process != (uint)Process.GetCurrentProcess().Id) return false;
            long current = Style(ownWindow, GwlExStyle);
            long desired = (current | addMask) & ~removeMask;
            if (current == desired) return true;
            SetLastError(0);
            long old = IntPtr.Size == 8 ? SetWindowLong64(ownWindow, GwlExStyle, new IntPtr(desired)).ToInt64() :
                SetWindowLong32(ownWindow, GwlExStyle, unchecked((int)desired));
            return old != 0 || Marshal.GetLastWin32Error() == 0;
        }
    }

    // The window maps the pointer through its current Image transform, including
    // mirroring and Uniform letterboxing, before passing normalized coordinates.
    internal static class AlphaMaskCache
    {
        private sealed class Mask
        {
            public readonly int Width, Height;
            public readonly bool[] Bits;
            public Mask(BitmapSource source)
            {
                Width = source.PixelWidth; Height = source.PixelHeight;
                Bits = new bool[Width * Height];
                FormatConvertedBitmap rgba = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
                byte[] pixels = new byte[Width * Height * 4]; rgba.CopyPixels(pixels, Width * 4, 0);
                // A summed-area table computes the two-source-pixel safety halo
                // in linear time, avoiding 25 writes per opaque pixel on the UI thread.
                int integralStride = Width + 1;
                int[] integral = new int[integralStride * (Height + 1)];
                for (int y = 0; y < Height; y++)
                {
                    int row = 0;
                    for (int x = 0; x < Width; x++)
                    {
                        if (pixels[(y * Width + x) * 4 + 3] >= 24) row++;
                        integral[(y + 1) * integralStride + x + 1] = integral[y * integralStride + x + 1] + row;
                    }
                }
                for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++)
                {
                    int left = Math.Max(0, x - 2), right = Math.Min(Width, x + 3);
                    int top = Math.Max(0, y - 2), bottom = Math.Min(Height, y + 3);
                    Bits[y * Width + x] = integral[bottom * integralStride + right] - integral[top * integralStride + right] -
                        integral[bottom * integralStride + left] + integral[top * integralStride + left] > 0;
                }
            }
        }
        private static readonly ConditionalWeakTable<BitmapSource, Mask> Cache = new ConditionalWeakTable<BitmapSource, Mask>();
        public static bool Hit(BitmapSource source, double normalizedX, double normalizedY)
        {
            if (source == null || Double.IsNaN(normalizedX) || Double.IsNaN(normalizedY) || normalizedX < 0 || normalizedY < 0 || normalizedX >= 1 || normalizedY >= 1) return false;
            Mask mask = Cache.GetValue(source, delegate(BitmapSource key) { return new Mask(key); });
            return mask.Bits[(int)(normalizedY * mask.Height) * mask.Width + (int)(normalizedX * mask.Width)];
        }
    }
}
