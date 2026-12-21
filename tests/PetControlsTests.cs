using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Microsoft.Win32;
using RainbowDashDesktop;

internal static class PetControlsTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private static int checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        checks++;
    }

    private static T Field<T>(PetWindow window, string name)
    {
        return (T)typeof(PetWindow).GetField(name, Hidden).GetValue(window);
    }

    private static bool Property(PetWindow window, string name)
    {
        return (bool)typeof(PetWindow).GetProperty(name, Hidden).GetValue(window, null);
    }

    private static void Call(PetWindow window, string name, params object[] args)
    {
        Type[] types = Array.ConvertAll(args, argument => argument.GetType());
        typeof(PetWindow).GetMethod(name, Hidden, null, types, null).Invoke(window, args);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length != 1) return 2;
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        App app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        PetWindow window = new PetWindow(new[] { "--demo", "--smoke-test", "--assets-dir", args[0] }, null);
        int result = 1;
        window.Loaded += delegate
        {
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                UiSettings old = serializer.Deserialize<UiSettings>("{\"QuotaCollapsed\":true}");
                Check(old.KeepOnTop && !old.ReduceMotion && old.QuotaCollapsed, "Older settings keep their original defaults and preferences.");
                Check(Field<IntPtr>(window, "visibilityHotkeyWindow") == IntPtr.Zero, "Test and preview windows leave the system shortcut free.");

                Call(window, "SetKeepOnTop", false);
                Call(window, "SetReduceMotion", true);
                UiSettings saved = serializer.Deserialize<UiSettings>(serializer.Serialize(Field<UiSettings>(window, "settings")));
                Check(old.GameWindowLayer == FullscreenPetLayer.FollowDesktop, "Old settings retain the desktop z-order policy during fullscreen.");
                Check(PetWindow.ResolveGameWindowLayer(FullscreenPetLayer.Top, true) == FullscreenPetLayer.Top &&
                    PetWindow.ResolveGameWindowLayer(FullscreenPetLayer.Bottom, true) == FullscreenPetLayer.Bottom &&
                    PetWindow.ResolveGameWindowLayer(FullscreenPetLayer.Bottom, false) == FullscreenPetLayer.FollowDesktop &&
                    PetWindow.ResolveGameWindowLayer((FullscreenPetLayer)55, true) == FullscreenPetLayer.FollowDesktop,
                    "Game z-order overrides apply only on the fullscreen window's monitor.");
                Call(window, "SetGameWindowLayer", FullscreenPetLayer.Top);
                UiSettings savedGame = serializer.Deserialize<UiSettings>(serializer.Serialize(Field<UiSettings>(window, "settings")));
                Check(savedGame.GameWindowLayer == FullscreenPetLayer.Top && !window.Topmost && !savedGame.KeepOnTop,
                    "The saved game preference does not override normal desktop ordering.");
                Check(!window.Topmost && !saved.KeepOnTop && saved.ReduceMotion, "Topmost and reduced motion round-trip through the normal settings representation.");

                Call(window, "CyclePetVisibility");
                Check(window.IsVisible && Property(window, "IsDocked") && !Field<bool>(window, "dockTransition"), "The shortcut cycle starts with an immediate reduced-motion dock.");
                Call(window, "CyclePetVisibility");
                Check(!window.IsVisible, "The next cycle hides the whole pet.");
                Call(window, "CyclePetVisibility");
                Check(window.IsVisible && !Property(window, "IsDocked") && !window.Topmost, "The hidden pet can return without restoring the old topmost preference.");

                long now = Field<Stopwatch>(window, "interactionClock").ElapsedMilliseconds;
                SpritePresenter presenter = Field<SpritePresenter>(window, "spritePresenter");
                Call(window, "ApplyState", "working", true);
                BitmapSource hold = presenter.Output;
                Call(window, "PresentSprite", now + 6000);
                Call(window, "PresentSprite", now + 18000);
                Check(presenter.Sequence == "state:working" && Object.ReferenceEquals(hold, presenter.Output) && !presenter.IsTransitioning,
                    "Reading stays on the same cel through the usual blink and page-turn windows.");
                Call(window, "ApplyState", "completed", false);
                Check(presenter.Sequence == "state:completed" && !presenter.IsTransitioning,
                    "Completion stays visible and skips the book-closing bridge in reduced motion.");

                EdgeExpressionController edge = new EdgeExpressionController();
                edge.Sample("idle", 0, true);
                Check(edge.Sample("idle", 3650, true) == 0 && edge.Sample("working", 4000, true) == 2,
                    "Reduced motion leaves the edge expression still while showing actual task changes.");
                Call(window, "SetReduceMotion", false);
                Check(!Property(window, "ReducedMotionActive"), "The normal animation mode can be restored.");
                Call(window, "CyclePetVisibility");
                typeof(PetWindow).GetField("dockTransitionAt", Hidden).SetValue(window,
                    Field<Stopwatch>(window, "interactionClock").ElapsedMilliseconds - 600L);
                Call(window, "AdvanceEdge");
                Call(window, "CyclePetVisibility");
                Call(window, "CyclePetVisibility");
                Call(window, "AdvanceDockExit", Field<long>(window, "dockLeavingAt") + 1000L);
                Check(window.IsVisible && !Property(window, "IsDocked"),
                    "Finding the hidden pet finishes expanding it with normal motion enabled.");

                TestGameWindowLayer(window);
                TestWindowsAutoStart(window);
                TestElevationRestartControls(window);

                Console.WriteLine("PASS PetControlsTests " + checks + " checks");
                result = 0;
            }
            catch (Exception error) { Console.WriteLine(error); }
            finally { app.Shutdown(result); }
        };
        app.Run(window);
        return result;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();

    private static bool IsAbove(IntPtr upper, IntPtr lower)
    {
        for (int i = 0; i < 512 && lower != IntPtr.Zero; i++)
        {
            lower = GetWindow(lower, 3); // GW_HWNDPREV
            if (lower == upper) return true;
        }
        return false;
    }

    private static void TestGameWindowLayer(PetWindow window)
    {
        Window peer = new Window { Width = 12, Height = 12, Left = window.Left + 4, Top = window.Top + 4,
            WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize, Topmost = true };
        UiSettings settings = Field<UiSettings>(window, "settings");
        MenuItem display = Field<Grid>(window, "root").ContextMenu.Items.OfType<MenuItem>().Single(m => (string)m.Header == "窗口与显示");
        MenuItem layers = display.Items.OfType<MenuItem>().Single(m => (string)m.Header == "全屏游戏窗口层级");
        MenuItem[] choices = layers.Items.OfType<MenuItem>().ToArray();
        Check(choices.Select(m => (string)m.Header).SequenceEqual(new[] { "跟随桌面设置", "游戏时置顶", "游戏时置底" }),
            "The right-click menu offers all fullscreen layers.");
        try
        {
            peer.Show();
            IntPtr other = new WindowInteropHelper(peer).Handle, own = new WindowInteropHelper(window).Handle;
            IntPtr foreground = GetForegroundWindow();
            Check(DesktopInterop.IsOnSameMonitor(own, other), "Test windows share the pet's monitor.");
            DesktopInterop.SetClickThrough(own, true);
            Call(window, "ApplyFullscreenSample", true);
            Check(window.Topmost && IsAbove(own, other), "Game top raises the pet above a competing topmost HWND.");
            Check(!DesktopInterop.IsClickThrough(own), "A first press can land immediately after entering fullscreen.");
            Check(!(bool)typeof(PetWindow).GetMethod("IsInteractiveAt", Hidden).Invoke(window, new object[] { new Point(1, 1) }),
                "Game top leaves transparent corners available to the game.");
            Call(window, "SetManualFocus", true);
            Check(Property(window, "IsDocked") && window.Topmost, "Manual focus is still available while game top is selected.");
            Call(window, "SetManualFocus", false);
            Check(!Property(window, "IsDocked") && settings.AutoFocusWhenFullscreen,
                "Leaving manual focus restores the pet without changing the automatic docking preference.");
            Call(window, "UserIntervened");
            Check(window.Topmost && !Property(window, "IsDocked"), "Manual interaction leaves the fullscreen override in effect.");
            peer.Topmost = false;
            choices[2].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, choices[2]));
            Check(!window.Topmost && IsAbove(other, own) && DesktopInterop.IsClickThrough(own) && window.IsVisible,
                "Game bottom stays behind a normal window and passes all input without hiding the pet.");
            Call(window, "SetKeepOnTop", true);
            Check(!window.Topmost && settings.KeepOnTop, "Changing the desktop preference cannot lift a game-bottom pet.");
            using (Forms.ContextMenuStrip tray = new Forms.ContextMenuStrip())
            {
                Call(window, "AddGameWindowLayerTrayMenu", tray);
                Forms.ToolStripMenuItem trayLayers = (Forms.ToolStripMenuItem)tray.Items[0];
                Check(trayLayers.Text == (string)layers.Header &&
                    trayLayers.DropDownItems.Cast<Forms.ToolStripMenuItem>().Select(m => m.Text).SequenceEqual(choices.Select(m => (string)m.Header)),
                    "The tray offers the same layers while the pet is behind the game.");
                trayLayers.DropDownItems[1].PerformClick();
                window.Dispatcher.Invoke(DispatcherPriority.Background, new Action(delegate { }));
                Check(settings.GameWindowLayer == FullscreenPetLayer.Top && window.Topmost && !DesktopInterop.IsClickThrough(own),
                    "The tray returns the pet to the top and restores input.");
            }
            choices[2].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, choices[2]));
            Call(window, "ApplyFullscreenSample", false);
            Check(window.Topmost && !DesktopInterop.IsClickThrough(own), "Leaving fullscreen restores desktop topmost and input.");
            Call(window, "SetKeepOnTop", false);
            Call(window, "ApplyFullscreenSample", true);
            Check(!window.Topmost && IsAbove(other, own), "The next fullscreen session remembers bottom.");
            Call(window, "ApplyFullscreenSample", false);
            Check(!window.Topmost && IsAbove(own, other) && GetForegroundWindow() == foreground,
                "Leaving bottom restores a normal desktop window without activating it.");
        }
        finally
        {
            Call(window, "ApplyFullscreenSample", false);
            peer.Close();
            Call(window, "SetGameWindowLayer", FullscreenPetLayer.FollowDesktop);
        }
    }

    private static void TestWindowsAutoStart(PetWindow window)
    {
        Check(WindowsAutoStart.FormatCommand(@"C:\My Folder\RainbowDash.exe") == "\"C:\\My Folder\\RainbowDash.exe\"",
            "FormatCommand quotes executable paths containing spaces.");
        Check(WindowsAutoStart.ExtractExecutablePath("\"C:\\My Folder\\RainbowDash.exe\" --demo") == @"C:\My Folder\RainbowDash.exe" &&
            WindowsAutoStart.ExtractExecutablePath(@"C:\Tools\RainbowDash.exe") == @"C:\Tools\RainbowDash.exe",
            "ExtractExecutablePath parses quoted and unquoted Windows Run commands.");

        string testSubKey = @"Software\RainbowDashDesktop\TestAutoStart_" + Guid.NewGuid().ToString("N");
        string tempDir = Path.Combine(Path.GetTempPath(), "rd-autostart-test-" + Guid.NewGuid().ToString("N"));
        string fakeExeA = Path.Combine(tempDir, "Space Folder", "RainbowDash.exe");
        string fakeExeB = Path.Combine(tempDir, "Moved Folder", "RainbowDash.exe");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(fakeExeA));
            Directory.CreateDirectory(Path.GetDirectoryName(fakeExeB));
            File.WriteAllText(fakeExeA, "stub-a");
            File.WriteAllText(fakeExeB, "stub-b");

            string err;
            Check(!WindowsAutoStart.IsEnabled(testSubKey, fakeExeA), "Unregistered auto-start key reports disabled.");
            Check(WindowsAutoStart.TrySetEnabled(testSubKey, fakeExeA, true, out err) && err == null,
                "Enabling auto-start writes cleanly to the isolated HKCU test key.");
            Check(WindowsAutoStart.IsEnabled(testSubKey, fakeExeA), "Enabled auto-start matches the current executable path.");
            Check(!WindowsAutoStart.IsEnabled(testSubKey, fakeExeB),
                "A moved executable path reports disabled until updated.");
            Check(WindowsAutoStart.TrySetEnabled(testSubKey, fakeExeB, true, out err) &&
                WindowsAutoStart.IsEnabled(testSubKey, fakeExeB) && !WindowsAutoStart.IsEnabled(testSubKey, fakeExeA),
                "Re-enabling from a new location updates the startup target cleanly.");
            Check(WindowsAutoStart.TrySetEnabled(testSubKey, fakeExeB, false, out err) &&
                !WindowsAutoStart.IsEnabled(testSubKey, fakeExeB),
                "Disabling auto-start deletes the startup registry value.");
            Check(!WindowsAutoStart.TrySetEnabled(testSubKey, Path.Combine(tempDir, "missing.exe"), true, out err) &&
                !String.IsNullOrEmpty(err),
                "Missing executable path is rejected cleanly without writing a broken startup entry.");

            bool demoWrite = (bool)typeof(PetWindow).GetMethod("SetAutoStartEnabled", Hidden).Invoke(window, new object[] { true });
            Check(!demoWrite, "Demo/smoke-test windows never modify the real Windows startup registry.");
        }
        finally
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(testSubKey, false); } catch { }
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static void TestElevationRestartControls(PetWindow window)
    {
        Check(App.ParseWaitPid(new string[] { "--wait-pid", "4321" }) == 4321 &&
            App.ParseWaitPid(new string[] { "--demo", "--wait-pid", "99" }) == 99 &&
            App.ParseWaitPid(new string[] { "--wait-pid", "-5" }) == 0 &&
            App.ParseWaitPid(new string[] { "--wait-pid" }) == 0 &&
            App.ParseWaitPid(null) == 0,
            "App.ParseWaitPid parses valid handoff PIDs and rejects malformed arguments.");

        string tempExe = Path.Combine(Path.GetTempPath(), "rd-elev-test-" + Guid.NewGuid().ToString("N") + ".exe");
        try
        {
            File.WriteAllText(tempExe, "stub");
            ProcessStartInfo psi = PetWindow.BuildElevatedRestartStartInfo(tempExe, 777);
            Check(psi != null && psi.Verb == "runas" && psi.UseShellExecute &&
                psi.FileName == Path.GetFullPath(tempExe) && psi.Arguments == "--wait-pid 777",
                "BuildElevatedRestartStartInfo constructs a standard UAC runas handoff command.");
            Check(PetWindow.BuildElevatedRestartStartInfo(tempExe + ".missing", 777) == null,
                "BuildElevatedRestartStartInfo rejects non-existent executable paths.");
        }
        finally
        {
            try { if (File.Exists(tempExe)) File.Delete(tempExe); } catch { }
        }

        bool demoElevated = (bool)typeof(PetWindow).GetMethod("RestartAsAdministrator", Hidden).Invoke(window, null);
        Check(!demoElevated, "Demo/smoke-test windows never trigger a real UAC prompt.");

        MenuItem display = Field<Grid>(window, "root").ContextMenu.Items.OfType<MenuItem>().Single(m => (string)m.Header == "窗口与显示");
        string[] displayHeaders = display.Items.OfType<MenuItem>().Select(m => (string)m.Header).ToArray();
        Check(displayHeaders.Contains("以管理员身份重启") || displayHeaders.Contains("已以管理员身份运行"),
            "Window & Display menu exposes the administrator restart/status item.");

        using (Forms.ContextMenuStrip tray = new Forms.ContextMenuStrip())
        {
            Call(window, "AddRestartElevatedTrayItem", tray);
            Check(tray.Items.Count == 1 && (tray.Items[0].Text == "以管理员身份重启" || tray.Items[0].Text == "已以管理员身份运行"),
                "System tray menu exposes the administrator restart/status item.");
        }

        // Verify ApplyFullscreenSample ignores calls before a window handle exists without mutating Topmost.
        PetWindow unshown = new PetWindow(new[] { "--demo", "--smoke-test" }, null);
        bool initialTop = unshown.Topmost;
        UiSettings unshownSettings = Field<UiSettings>(unshown, "settings");
        unshownSettings.GameWindowLayer = FullscreenPetLayer.Bottom;
        Call(unshown, "ApplyFullscreenSample", true);
        Check(unshown.Topmost == initialTop && !Field<bool>(unshown, "fullscreenOnPetMonitor"),
            "ApplyFullscreenSample before HWND creation leaves Topmost and layer state unchanged.");
    }
}
