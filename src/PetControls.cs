using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace RainbowDashDesktop
{
    internal static class WindowsAutoStart
    {
        public const string DefaultRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string ValueName = "RainbowDashDesktop";

        public static string FormatCommand(string executablePath)
        {
            if (String.IsNullOrWhiteSpace(executablePath)) return "";
            string full = Path.GetFullPath(executablePath.Trim().Trim('"'));
            return "\"" + full + "\"";
        }

        public static string ExtractExecutablePath(string command)
        {
            if (String.IsNullOrWhiteSpace(command)) return null;
            string trimmed = command.Trim();
            if (trimmed.StartsWith("\"", StringComparison.Ordinal))
            {
                int closing = trimmed.IndexOf('"', 1);
                if (closing > 1) return trimmed.Substring(1, closing - 1);
                return trimmed.Trim('"');
            }
            int exeIdx = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx > 0) return trimmed.Substring(0, exeIdx + 4);
            int space = trimmed.IndexOf(' ');
            return space > 0 ? trimmed.Substring(0, space) : trimmed;
        }

        public static bool IsEnabled(string executablePath)
        { return IsEnabled(DefaultRunKeyPath, executablePath); }

        internal static bool IsEnabled(string runKeyPath, string executablePath)
        {
            if (String.IsNullOrWhiteSpace(runKeyPath) || String.IsNullOrWhiteSpace(executablePath)) return false;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(runKeyPath, false))
                {
                    if (key == null) return false;
                    string raw = key.GetValue(ValueName) as string;
                    string registered = ExtractExecutablePath(raw);
                    if (String.IsNullOrWhiteSpace(registered)) return false;
                    return String.Equals(Path.GetFullPath(registered), Path.GetFullPath(executablePath), StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex)
            {
                App.Log("AutoStart read", ex);
                return false;
            }
        }

        public static bool TrySetEnabled(string executablePath, bool enabled, out string errorMessage)
        { return TrySetEnabled(DefaultRunKeyPath, executablePath, enabled, out errorMessage); }

        internal static bool TrySetEnabled(string runKeyPath, string executablePath, bool enabled, out string errorMessage)
        {
            errorMessage = null;
            if (String.IsNullOrWhiteSpace(runKeyPath))
            { errorMessage = "启动项路径无效。"; return false; }
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(runKeyPath))
                {
                    if (key == null) { errorMessage = "无法打开当前用户的 Windows 启动项。"; return false; }
                    if (enabled)
                    {
                        if (String.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
                        { errorMessage = "未找到当前可执行文件，无法设置开机自启。"; return false; }
                        key.SetValue(ValueName, FormatCommand(executablePath), RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(ValueName, false);
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                App.Log("AutoStart write", ex);
                errorMessage = ex.Message;
                return false;
            }
        }
    }

    internal enum FullscreenPetLayer { FollowDesktop = 0, Top = 1, Bottom = 2 }

    internal sealed partial class UiSettings
    {
        public bool KeepOnTop = true;
        public FullscreenPetLayer GameWindowLayer = FullscreenPetLayer.FollowDesktop;
        public bool ReduceMotion;
    }

    internal sealed partial class PetWindow
    {
        private const int VisibilityHotkeyMessage = 0x0312;
        private const int VisibilityHotkeyId = 0x5244;
        private const uint VisibilityHotkeyModifiers = 0x4003; // Ctrl + Alt, without auto-repeat.
        private const uint VisibilityHotkeyKey = 0x79; // F10.
        private const string VisibilityHotkeyDisplay = "Ctrl+Alt+F10";
        private IntPtr visibilityHotkeyWindow;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnregisterHotKey(IntPtr window, int id);

        private bool ReduceMotionEnabled { get { return settings.ReduceMotion; } }

        private bool ReducedMotionActive
        {
            get
            {
                return ReduceMotionEnabled && EffectiveRestPreview == null && previewState == null &&
                    previewAction == null && previewEdge == null && (manualState == null || manualInteraction);
            }
        }

        private void RegisterVisibilityShortcut(IntPtr window)
        {
            if (demo || smokeTest || window == IntPtr.Zero || visibilityHotkeyWindow != IntPtr.Zero) return;
            if (RegisterHotKey(window, VisibilityHotkeyId, VisibilityHotkeyModifiers, VisibilityHotkeyKey))
                visibilityHotkeyWindow = window;
        }

        private void UnregisterVisibilityShortcut()
        {
            if (visibilityHotkeyWindow == IntPtr.Zero) return;
            UnregisterHotKey(visibilityHotkeyWindow, VisibilityHotkeyId);
            visibilityHotkeyWindow = IntPtr.Zero;
        }

        private bool HandleVisibilityShortcut(int message, IntPtr id)
        {
            if (message != VisibilityHotkeyMessage || id.ToInt64() != VisibilityHotkeyId || visibilityHotkeyWindow == IntPtr.Zero)
                return false;
            if (positioned && !closing && !drag.IsPressed && !edgePressed && !MenuIsOpen())
                Dispatcher.BeginInvoke(new Action(delegate { if (!closing) CyclePetVisibility(); }));
            return true;
        }

        private void CyclePetVisibility()
        {
            if (!IsVisible) { Restore(); return; }
            if (IsDocked && !dockLeaving || !DockPetForControls()) Hide();
        }

        private bool DockPetForControls()
        {
            if (IsDocked && !dockLeaving)
            {
                if (!IsVisible) Show();
                return true;
            }
            if (!edgeArt.Complete) return false;
            EdgeDockTarget target = dockLeaving ? dockTarget : NearestFocusDock();
            if (target == null) return false;
            UserIntervened();
            if (!IsVisible) Show();
            EnterDock(target, true);
            return IsDocked;
        }

        private void SetKeepOnTop(bool enabled)
        {
            settings.KeepOnTop = enabled;
            ApplyFullscreenSample(fullscreenOnPetMonitor);
            SaveSettings();
        }

        private bool fullscreenOnPetMonitor;
        private FullscreenPetLayer activeGameWindowLayer;
        private bool IsGameBottom { get { return activeGameWindowLayer == FullscreenPetLayer.Bottom; } }

        internal static FullscreenPetLayer ResolveGameWindowLayer(FullscreenPetLayer choice, bool fullscreenOnPetMonitor)
        {
            return fullscreenOnPetMonitor && (choice == FullscreenPetLayer.Top || choice == FullscreenPetLayer.Bottom)
                ? choice : FullscreenPetLayer.FollowDesktop;
        }

        private void SetGameWindowLayer(FullscreenPetLayer layer)
        {
            settings.GameWindowLayer = layer;
            if (!drag.IsPressed && !edgePressed) ApplyFullscreenSample(fullscreenOnPetMonitor);
            SaveSettings();
        }

        private void ApplyFullscreenSample(bool fullscreen)
        {
            FullscreenPetLayer layer = ResolveGameWindowLayer(settings.GameWindowLayer, fullscreen);
            bool topmost = layer == FullscreenPetLayer.Top || (layer == FullscreenPetLayer.FollowDesktop && settings.KeepOnTop);
            if (fullscreenOnPetMonitor != fullscreen || activeGameWindowLayer != layer || Topmost != topmost)
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                bool wasBottom = IsGameBottom;
                if (Topmost != topmost) Topmost = topmost;
                if (layer == FullscreenPetLayer.Bottom && !DesktopInterop.LowerPetNoActivate(handle)) return;
                fullscreenOnPetMonitor = fullscreen;
                activeGameWindowLayer = layer;
                DesktopInterop.SetClickThrough(handle, IsGameBottom);
                if (IsGameBottom)
                {
                    CancelPatrol(interactionClock.ElapsedMilliseconds);
                    CancelMane5Visit(interactionClock.ElapsedMilliseconds, false);
                }
                else if (topmost) DesktopInterop.BringToTopmostNoActivate(handle);
                else if (wasBottom) DesktopInterop.RestoreNormalPetLayer(handle);
                SyncRainbowFxPlacement();
                SyncMane5VisitPlacement();
            }
            UpdateFocusMode();
        }

        private const string GameLayerMenuTitle = "全屏游戏窗口层级";
        private static readonly string[] GameLayerLabels = { "跟随桌面设置", "游戏时置顶", "游戏时置底" };

        private MenuItem BuildGameWindowLayerMenu()
        {
            MenuItem menu = new MenuItem { Header = GameLayerMenuTitle, ToolTip = "置顶和置底也适用于同屏的 Unity 窗口化游戏。置底后可从托盘切回置顶。" };
            for (int i = 0; i < GameLayerLabels.Length; i++)
            {
                FullscreenPetLayer layer = (FullscreenPetLayer)i;
                MenuItem item = new MenuItem { Header = GameLayerLabels[i], IsCheckable = true, IsChecked = layer == settings.GameWindowLayer, Tag = layer };
                item.Click += delegate { SetGameWindowLayer(layer); };
                menu.Items.Add(item);
            }
            menu.SubmenuOpened += delegate
            {
                foreach (MenuItem item in menu.Items)
                    item.IsChecked = (FullscreenPetLayer)item.Tag == settings.GameWindowLayer;
            };
            return menu;
        }

        private void AddGameWindowLayerTrayMenu(Forms.ContextMenuStrip trayMenu)
        {
            Forms.ToolStripMenuItem menu = new Forms.ToolStripMenuItem(GameLayerMenuTitle);
            for (int i = 0; i < GameLayerLabels.Length; i++)
            {
                FullscreenPetLayer layer = (FullscreenPetLayer)i;
                Forms.ToolStripMenuItem item = new Forms.ToolStripMenuItem(GameLayerLabels[i]) { Tag = layer, Checked = layer == settings.GameWindowLayer };
                item.Click += delegate { Dispatcher.BeginInvoke(new Action(delegate { SetGameWindowLayer(layer); })); };
                menu.DropDownItems.Add(item);
            }
            menu.DropDownOpening += delegate
            {
                foreach (Forms.ToolStripMenuItem item in menu.DropDownItems)
                    item.Checked = (FullscreenPetLayer)item.Tag == settings.GameWindowLayer;
            };
            trayMenu.Items.Add(menu);
        }

        private void SetReduceMotion(bool enabled)
        {
            if (ReduceMotionEnabled == enabled) return;
            settings.ReduceMotion = enabled;
            long now = interactionClock.ElapsedMilliseconds;
            if (enabled)
            {
                CancelPatrol(now);
                CancelSittingIdle(now);
                CancelPetTouch();
                CancelEnhancedAction(true);
                gazeFrame = -1;
                gaze.Reset(now);
                if (dockLeaving) ExpandDock(dockLeaveSave);
                else if (dockTransition) EnterDock(dockTarget, false);
            }
            else
            {
                restIdle.Reset(now);
                PostponeIdleBehavior(now);
                playback.RestartQuietCadence(now);
            }
            AdvanceAnimation();
            AdvanceEdge();
            AdvanceRainbowEffects(now);
            UpdateRenderCadence();
            SaveSettings();
        }

        private void ApplyReducedMotionPose(ref BitmapSource source, ref string family)
        {
            if (family == "rest:awake-idle" || family == "rest:wake-up")
            {
                source = restArt.Get("awake-idle", 0) ?? source;
                family = "rest:awake-idle";
                return;
            }

            if (family == "rest:fall-asleep") family = "state:idle";
            if (family == null || !family.StartsWith("state:", StringComparison.Ordinal)) return;
            string state = family.Substring("state:".Length);
            AnimationClip clip;
            if (!clips.TryGetValue(state, out clip) || clip.Frames.Count == 0) return;
            int frame = state == "idle" || state == "dragging" ? 0 :
                clip.PlaybackMode == "quiet" ? clip.RestFrame : clip.HoldFrame;
            source = clip.Frames[Math.Max(0, Math.Min(clip.Frames.Count - 1, frame))];
        }

        private void AddPetControlMenuItems(MenuItem parent, ContextMenu rootMenu)
        {
            MenuItem dockToggle = new MenuItem { Header = "收边" };
            dockToggle.Click += delegate
            {
                if (IsDocked && !dockLeaving)
                {
                    UserIntervened();
                    ExpandDockAnimated(true);
                }
                else
                {
                    DockPetForControls();
                }
            };
            MenuItem cycle = new MenuItem { Header = "切换显示状态", ToolTip = "依次展开、收边和隐藏" };
            cycle.Click += delegate { CyclePetVisibility(); };
            MenuItem reduce = new MenuItem { Header = "减少动效", IsCheckable = true, IsChecked = ReduceMotionEnabled };
            reduce.Click += delegate { SetReduceMotion(reduce.IsChecked); };
            Action syncState = delegate
            {
                dockToggle.Header = IsDocked && !dockLeaving ? "展开云宝" : "收边";
                cycle.InputGestureText = visibilityHotkeyWindow != IntPtr.Zero ? VisibilityHotkeyDisplay : "";
                reduce.IsChecked = ReduceMotionEnabled;
            };
            rootMenu.Opened += delegate { syncState(); };
            parent.SubmenuOpened += delegate { syncState(); };
            parent.Items.Add(dockToggle);
            parent.Items.Add(cycle);
            parent.Items.Add(reduce);
        }

        private static string CurrentAutoStartExecutablePath()
        {
            try
            {
                string path = Assembly.GetExecutingAssembly().Location;
                return String.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path);
            }
            catch { return null; }
        }

        private bool IsAutoStartEnabled()
        { return WindowsAutoStart.IsEnabled(CurrentAutoStartExecutablePath()); }

        private bool SetAutoStartEnabled(bool enabled)
        {
            if (demo || smokeTest) return false;
            string error;
            bool ok = WindowsAutoStart.TrySetEnabled(CurrentAutoStartExecutablePath(), enabled, out error);
            if (!ok)
            {
                MessageBox.Show(this,
                    "无法更改开机自动启动设置：" + (String.IsNullOrWhiteSpace(error) ? "请检查安全软件拦截或改用 shell:startup 快捷方式。" : error),
                    "云宝 · 开机自动启动", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            return ok;
        }

        private MenuItem BuildAutoStartMenuItem(MenuItem parent)
        {
            MenuItem autoStart = new MenuItem {
                Header = "开机自动启动",
                IsCheckable = true,
                IsChecked = IsAutoStartEnabled(),
                ToolTip = "登录 Windows 时自动启动云宝桌宠（写入当前用户启动项，无需管理员权限）"
            };
            autoStart.Click += delegate
            {
                SetAutoStartEnabled(autoStart.IsChecked);
                autoStart.IsChecked = IsAutoStartEnabled();
            };
            parent.SubmenuOpened += delegate { autoStart.IsChecked = IsAutoStartEnabled(); };
            return autoStart;
        }

        private void AddPetControlTrayItems(Forms.ContextMenuStrip menu)
        {
            Forms.ToolStripMenuItem dock = new Forms.ToolStripMenuItem("收边");
            dock.Click += delegate { Dispatcher.BeginInvoke(new Action(delegate { DockPetForControls(); })); };
            Forms.ToolStripMenuItem cycle = new Forms.ToolStripMenuItem("切换显示状态");
            cycle.Click += delegate { Dispatcher.BeginInvoke(new Action(CyclePetVisibility)); };
            Forms.ToolStripMenuItem reduce = new Forms.ToolStripMenuItem("减少动效") { Checked = ReduceMotionEnabled, CheckOnClick = true };
            reduce.Click += delegate
            {
                bool enabled = reduce.Checked;
                Dispatcher.BeginInvoke(new Action(delegate { SetReduceMotion(enabled); }));
            };
            Forms.ToolStripMenuItem autoStart = new Forms.ToolStripMenuItem("开机自动启动") { Checked = IsAutoStartEnabled(), CheckOnClick = true };
            autoStart.Click += delegate
            {
                bool enabled = autoStart.Checked;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    SetAutoStartEnabled(enabled);
                    autoStart.Checked = IsAutoStartEnabled();
                }));
            };
            menu.Opening += delegate
            {
                dock.Enabled = !IsDocked || dockLeaving || !IsVisible;
                cycle.ShortcutKeyDisplayString = visibilityHotkeyWindow != IntPtr.Zero ? VisibilityHotkeyDisplay : "";
                reduce.Checked = ReduceMotionEnabled;
                autoStart.Checked = IsAutoStartEnabled();
            };
            menu.Items.Add(dock);
            menu.Items.Add(cycle);
            menu.Items.Add(reduce);
            menu.Items.Add(autoStart);
        }
    }
}
