using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace RainbowDashDesktop
{
    internal sealed class RainbowFxOverlay : IDisposable
    {
        public const double CanvasWidth = 760.0;
        public const double CanvasHeight = 540.0;
        public const double PadX = (CanvasWidth - PetWindow.BaseWidth) / 2.0;
        public const double PadY = (CanvasHeight - PetWindow.NormalHeight) / 2.0;
        public const double StageOriginX = PadX + PetWindow.StageMarginLeft;
        public const double StageOriginY = PadY + PetWindow.StageMarginTop;

        private const int WmMouseActivate = 0x0021;
        private const int WmNcHitTest = 0x0084;
        private static readonly IntPtr MaNoActivate = new IntPtr(3);
        private static readonly IntPtr HtTransparent = new IntPtr(-1);

        private readonly bool enableLiveWindows;
        private readonly Canvas backCanvas;
        private readonly Canvas frontCanvas;
        private readonly ScaleTransform backScale = new ScaleTransform(1.0, 1.0);
        private readonly ScaleTransform frontScale = new ScaleTransform(1.0, 1.0);

        private Window backWindow;
        private Window frontWindow;
        private IntPtr backHandle;
        private IntPtr ownerHandle;
        private Rect lastBackBounds = Rect.Empty;
        private Rect lastFrontBounds = Rect.Empty;
        private double appliedScale = 1.0;
        private bool disposed;

        public Canvas BackCanvas { get { return backCanvas; } }
        public Canvas FrontCanvas { get { return frontCanvas; } }
        public bool BackVisible { get { return backCanvas.Visibility == Visibility.Visible; } }
        public bool FrontVisible { get { return frontCanvas.Visibility == Visibility.Visible; } }

        public RainbowFxOverlay(bool enableLiveWindows)
        {
            this.enableLiveWindows = enableLiveWindows;
            backCanvas = CreateLayerCanvas(backScale);
            frontCanvas = CreateLayerCanvas(frontScale);
        }

        private static Canvas CreateLayerCanvas(ScaleTransform scale)
        {
            return new Canvas
            {
                Width = CanvasWidth,
                Height = CanvasHeight,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Background = Brushes.Transparent,
                IsHitTestVisible = false,
                ClipToBounds = true,
                Visibility = Visibility.Collapsed,
                LayoutTransform = scale
            };
        }

        public void SyncPlacement(Window owner, double scale, bool visible)
        {
            double safeScale = Double.IsNaN(scale) || Double.IsInfinity(scale) || scale <= 0.0 ? 1.0 : scale;
            if (Math.Abs(appliedScale - safeScale) > 0.0001)
            {
                appliedScale = safeScale;
                backScale.ScaleX = safeScale;
                backScale.ScaleY = safeScale;
                frontScale.ScaleX = safeScale;
                frontScale.ScaleY = safeScale;
            }

            if (!enableLiveWindows) return;

            bool showBack = !disposed && visible && BackVisible && owner != null && owner.IsVisible;
            bool showFront = !disposed && visible && FrontVisible && owner != null && owner.IsVisible;
            if ((!showBack && !showFront) || Double.IsNaN(owner.Left) || Double.IsNaN(owner.Top))
            {
                HideLiveWindows();
                return;
            }

            IntPtr currentOwnerHandle = new WindowInteropHelper(owner).Handle;
            if (currentOwnerHandle == IntPtr.Zero)
            {
                HideLiveWindows();
                return;
            }
            ownerHandle = currentOwnerHandle;

            double targetLeft = owner.Left - PadX * safeScale;
            double targetTop = owner.Top - PadY * safeScale;
            double targetWidth = CanvasWidth * safeScale;
            double targetHeight = CanvasHeight * safeScale;
            bool topmost = owner.Topmost;

            if (showBack)
            {
                if (backWindow == null)
                {
                    backWindow = CreateOverlayWindow(backCanvas, null, topmost, true);
                    lastBackBounds = Rect.Empty;
                }
                ApplyWindowBounds(backWindow, ref lastBackBounds, targetLeft, targetTop, targetWidth, targetHeight, topmost);
                if (!backWindow.IsVisible)
                    backWindow.Show();
                if (backHandle == IntPtr.Zero)
                    backHandle = new WindowInteropHelper(backWindow).Handle;
                DesktopInterop.PlaceBehind(backHandle, ownerHandle);
            }
            else if (backWindow != null && backWindow.IsVisible)
            {
                backWindow.Hide();
            }

            if (showFront)
            {
                if (frontWindow == null)
                {
                    frontWindow = CreateOverlayWindow(frontCanvas, owner, topmost, false);
                    lastFrontBounds = Rect.Empty;
                }
                ApplyWindowBounds(frontWindow, ref lastFrontBounds, targetLeft, targetTop, targetWidth, targetHeight, topmost);
                if (!frontWindow.IsVisible)
                    frontWindow.Show();
            }
            else if (frontWindow != null && frontWindow.IsVisible)
            {
                frontWindow.Hide();
            }
        }

        private Window CreateOverlayWindow(Canvas content, Window owner, bool topmost, bool isBackLayer)
        {
            Window win = new Window
            {
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.Manual,
                WindowStartupLocation = WindowStartupLocation.Manual,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                ShowActivated = false,
                Focusable = false,
                IsHitTestVisible = false,
                Topmost = topmost,
                UseLayoutRounding = true,
                SnapsToDevicePixels = true,
                Content = content
            };
            if (owner != null)
                win.Owner = owner;
            win.SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(win).Handle;
                DesktopInterop.ApplyClickThroughOverlayStyles(hwnd);
                HwndSource source = HwndSource.FromHwnd(hwnd);
                if (source != null) source.AddHook(OverlayWindowMessage);
                if (isBackLayer)
                {
                    backHandle = hwnd;
                    if (ownerHandle != IntPtr.Zero)
                        DesktopInterop.PlaceBehind(hwnd, ownerHandle);
                }
            };
            return win;
        }

        private static void ApplyWindowBounds(Window win, ref Rect lastBounds, double left, double top, double width, double height, bool topmost)
        {
            if (win.Topmost != topmost) win.Topmost = topmost;
            if (lastBounds.IsEmpty || Math.Abs(lastBounds.X - left) > 0.01) win.Left = left;
            if (lastBounds.IsEmpty || Math.Abs(lastBounds.Y - top) > 0.01) win.Top = top;
            if (lastBounds.IsEmpty || Math.Abs(lastBounds.Width - width) > 0.01) win.Width = width;
            if (lastBounds.IsEmpty || Math.Abs(lastBounds.Height - height) > 0.01) win.Height = height;
            lastBounds = new Rect(left, top, width, height);
        }

        private static IntPtr OverlayWindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmMouseActivate)
            {
                handled = true;
                return MaNoActivate;
            }
            if (msg == WmNcHitTest)
            {
                handled = true;
                return HtTransparent;
            }
            return IntPtr.Zero;
        }

        private void HideLiveWindows()
        {
            if (backWindow != null && backWindow.IsVisible) backWindow.Hide();
            if (frontWindow != null && frontWindow.IsVisible) frontWindow.Hide();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            CloseOverlayWindow(ref backWindow);
            CloseOverlayWindow(ref frontWindow);
            backHandle = IntPtr.Zero;
            ownerHandle = IntPtr.Zero;
        }

        private static void CloseOverlayWindow(ref Window win)
        {
            if (win == null) return;
            Window target = win;
            win = null;
            try
            {
                target.Content = null;
                target.Close();
            }
            catch (InvalidOperationException) { }
            catch (Exception ex) { App.Log("RainbowFxOverlay", ex); }
        }
    }
}
