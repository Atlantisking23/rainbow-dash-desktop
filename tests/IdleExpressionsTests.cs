using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using RainbowDashDesktop;

internal static class IdleExpressionsTests
{
    private static int checks;

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    private static object Field(object target, string name)
    {
        FieldInfo info = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (info == null) throw new Exception("Missing field: " + name);
        return info.GetValue(target);
    }

    private static object Call(object target, string name, params object[] args)
    {
        Type[] types = new Type[args.Length];
        for (int i = 0; i < args.Length; i++) types[i] = args[i].GetType();
        MethodInfo info = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, types, null);
        if (info == null)
        {
            MethodInfo[] all = target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].Name == name && all[i].GetParameters().Length == args.Length)
                {
                    info = all[i];
                    break;
                }
            }
        }
        if (info == null) throw new Exception("Missing method: " + name);
        return info.Invoke(target, args);
    }

    private static void Pump()
    {
        DispatcherFrame frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { frame.Continue = false; }));
        Dispatcher.PushFrame(frame);
    }

    private static string SnapshotFile(string path)
    {
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    private static void TestCatalogAndEnhancedAction()
    {
        RainbowCue[] newCues = new RainbowCue[] {
            RainbowCue.WingStretch,
            RainbowCue.ImpatientWait,
            RainbowCue.HoverKick,
            RainbowCue.SleepyYawn
        };
        for (int i = 0; i < newCues.Length; i++)
        {
            RainbowLineSpec spec = RainbowLineCatalog.Get(newCues[i]);
            Check(spec != null && spec.Lines.Length >= 2, "New cue has authentic Rainbow Dash lines: " + newCues[i]);
            for (int j = 0; j < spec.Lines.Length; j++)
            {
                string line = spec.Lines[j];
                Check(!String.IsNullOrWhiteSpace(line) && line.Length <= 26, "Line fits <= 26 chars: " + line);
                Check(line.IndexOf("音速彩虹", StringComparison.Ordinal) < 0, "Canon wording excludes old phrase: " + line);
            }
        }

        string[] expectedNames = new string[] {
            "wing-stretch", "impatient", "hover-kick", "sneak-read",
            "yawn", "cider", "salute", "ear-tail", "sleep-roll", "brohoof"
        };
        for (int i = 0; i < expectedNames.Length; i++)
            Check(Array.IndexOf(EnhancedArt.Names, expectedNames[i]) >= 0, "EnhancedArt.Names registers " + expectedNames[i]);
        Check(EnhancedArt.Names.Length == 20, "EnhancedArt.Names holds all 20 enhanced action clips.");

        EnhancedAction action = new EnhancedAction();
        action.Start("sneak-read", 1000, 2500, null, false, 24);
        Check(action.FrameCount == 24, "EnhancedAction stores 24-frame clip count.");
        Check(action.Frame(1000) == 0, "sneak-read starts at frame 0.");
        Check(action.Frame(1900) >= 4 && action.Frame(1900) <= 15, "sneak-read enters reading frames 4..15.");
        action.JumpToFrame(16, 1900);
        Check(action.Frame(1900) == 16, "JumpToFrame lands directly on startled hop frame 16.");
        Check(!action.Finished(1900), "JumpToFrame keeps action active through remaining hide frames.");
    }

    private static void TestScheduler()
    {
        IdleExpressionScheduler microSched = new IdleExpressionScheduler(7);
        Check(microSched.SampleAwake(0, true, 10, 0, -1) == null, "Quiet idle does not trigger immediately at t=0.");
        IdleExpressionDecision micro = null;
        for (long t = 1000; t <= 31000; t += 1000)
        {
            micro = microSched.SampleAwake(t, true, 10, 0, -1);
            if (micro != null) break;
        }
        Check(micro != null && micro.ActionName == "ear-tail" && micro.Silent && micro.Cue == RainbowCue.None,
            "ear-tail fires silently within 15..30s quiet awake idle.");

        IdleExpressionScheduler poolSched = new IdleExpressionScheduler(42);
        HashSet<string> seenMid = new HashSet<string>();
        string previousMid = null;
        int midCount = 0;
        for (long t = 0; t <= 3600000; t += 5000)
        {
            IdleExpressionDecision d = poolSched.SampleAwake(t, true, 10, 0, -1);
            if (d == null) continue;
            if (d.ActionName == "hair" || d.ActionName == "preen" || d.ActionName == "proud" ||
                d.ActionName == "wing-stretch" || d.ActionName == "hover-kick" || d.ActionName == "salute")
            {
                Check(d.ActionName != previousMid, "Mid-frequency personality pool never repeats consecutively.");
                previousMid = d.ActionName;
                seenMid.Add(d.ActionName);
                midCount++;
            }
        }
        Check(midCount >= 20 && seenMid.Count == 6, "Mid-frequency pool visits all 6 standing expressions.");

        IdleExpressionScheduler impatientSched = new IdleExpressionScheduler(11);
        bool sawImpatient = false;
        for (long t = 0; t <= 250000; t += 2000)
        {
            IdleExpressionDecision d = impatientSched.SampleAwake(t, true, 10, 0, -1);
            if (d != null && d.ActionName == "impatient")
            {
                Check(t >= IdleExpressionScheduler.ImpatientMinMs && d.Cue == RainbowCue.ImpatientWait,
                    "impatient fires between 2..4 min idle with ImpatientWait cue.");
                sawImpatient = true;
                break;
            }
        }
        Check(sawImpatient, "impatient triggers during 2..4 min idle with 0 active tasks.");

        IdleExpressionScheduler busySched = new IdleExpressionScheduler(11);
        for (long t = 0; t <= 300000; t += 5000)
        {
            IdleExpressionDecision d = busySched.SampleAwake(t, true, 10, 1, -1);
            Check(d == null || d.ActionName != "impatient", "impatient never fires while active tasks exist.");
        }

        IdleExpressionScheduler preSleepSched = new IdleExpressionScheduler(3);
        Check(preSleepSched.SampleAwake(0, true, 10, 0, 120000) == null, "No pre-sleep yawn at 120s remaining.");
        IdleExpressionDecision preSleepYawn = preSleepSched.SampleAwake(5000, true, 10, 0, 45000);
        Check(preSleepYawn != null && preSleepYawn.ActionName == "yawn" && preSleepYawn.Cue == RainbowCue.SleepyYawn,
            "yawn triggers as pre-sleep warning when 30..60s remain before auto-sleep.");
        Check(preSleepSched.SampleAwake(6000, true, 10, 0, 44000) == null,
            "Pre-sleep yawn fires once per wake cycle.");

        IdleExpressionScheduler nightSched = new IdleExpressionScheduler(5);
        bool sawNightYawn = false;
        for (long t = 0; t <= 310000; t += 5000)
        {
            IdleExpressionDecision d = nightSched.SampleAwake(t, true, 23, 0, -1);
            if (d != null && d.ActionName == "yawn") { sawNightYawn = true; break; }
        }
        Check(sawNightYawn, "yawn triggers during late-night idle (23:00).");

        IdleExpressionScheduler sneakSched = new IdleExpressionScheduler(19);
        bool sawSneak = false;
        for (long t = 0; t <= 740000; t += 5000)
        {
            IdleExpressionDecision d = sneakSched.SampleAwake(t, true, 10, 0, -1);
            if (d != null && d.ActionName == "sneak-read")
            {
                Check(t >= IdleExpressionScheduler.SneakReadMinMs && d.Silent,
                    "sneak-read fires silently in the 8..12 min low-frequency window.");
                sawSneak = true;
                break;
            }
        }
        Check(sawSneak, "sneak-read triggers during 8..12 min quiet idle.");

        IdleExpressionScheduler ciderSched = new IdleExpressionScheduler(23);
        bool sawMorningCider = false;
        for (long t = 0; t <= 950000; t += 10000)
        {
            IdleExpressionDecision d = ciderSched.SampleAwake(t, true, 9, 0, -1);
            if (d != null && d.ActionName == "cider") { sawMorningCider = true; break; }
        }
        Check(!sawMorningCider, "Afternoon tea cider does not trigger at 09:00.");

        IdleExpressionScheduler afternoonSched = new IdleExpressionScheduler(23);
        bool sawAfternoonCider = false;
        for (long t = 0; t <= 950000; t += 10000)
        {
            IdleExpressionDecision d = afternoonSched.SampleAwake(t, true, 15, 0, -1);
            if (d != null && d.ActionName == "cider")
            {
                Check(d.Cue == RainbowCue.AppleCider, "Afternoon idle cider uses AppleCider cue.");
                sawAfternoonCider = true;
                break;
            }
        }
        Check(sawAfternoonCider, "cider triggers at ultra-low frequency during afternoon tea (14:00..17:00).");

        IdleExpressionScheduler wakeSched = new IdleExpressionScheduler(9);
        wakeSched.OnWokeFromSleep(10000, true);
        IdleExpressionDecision wakeStretch = null;
        for (long t = 10500; t <= 16000; t += 500)
        {
            wakeStretch = wakeSched.SampleAwake(t, true, 10, 0, -1);
            if (wakeStretch != null) break;
        }
        Check(wakeStretch != null && wakeStretch.ActionName == "wing-stretch",
            "OnWokeFromSleep schedules post-wake wing-stretch.");

        IdleExpressionScheduler sleepSched = new IdleExpressionScheduler(31);
        Check(sleepSched.SampleSleeping(0, true) == null, "sleep-roll waits before firing after falling asleep.");
        IdleExpressionDecision roll = null;
        for (long t = 10000; t <= 190000; t += 5000)
        {
            roll = sleepSched.SampleSleeping(t, true);
            if (roll != null)
            {
                Check(t >= IdleExpressionScheduler.SleepRollMinMs, "sleep-roll waits at least 2 minutes.");
                break;
            }
        }
        Check(roll != null && roll.ActionName == "sleep-roll" && roll.Silent,
            "SampleSleeping triggers silent sleep-roll within 2..3 minutes.");

        IdleExpressionScheduler postponeSched = new IdleExpressionScheduler(13);
        postponeSched.SampleAwake(0, true, 10, 0, -1);
        postponeSched.Postpone(10000, 25000);
        Check(postponeSched.SampleAwake(20000, true, 10, 0, -1) == null,
            "Postpone delays awake idle expressions after user/patrol activity.");
    }

    private static void TestPetWindowIntegration(string assetsDir)
    {
        string settingsPath = Path.Combine(App.UserDirectory, "settings.json");
        string companionPath = Path.Combine(App.UserDirectory, "companion.json");
        string settingsBefore = SnapshotFile(settingsPath);
        string companionBefore = SnapshotFile(companionPath);

        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        Application app = Application.Current ?? new Application();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        PetWindow window = new PetWindow(new string[] { "--demo", "--smoke-test", "--preview-state", "idle", "--assets-dir", assetsDir }, null);
        try
        {
            window.Show();
            Pump();

            EnhancedArt art = (EnhancedArt)Field(window, "enhancedArt");
            Check(art.Complete, "All 19 enhanced action clips load completely.");
            for (int i = 0; i < EnhancedArt.Names.Length; i++)
                Check(art.Has(EnhancedArt.Names[i]), "EnhancedArt loaded all frames for " + EnhancedArt.Names[i]);
            string[] smoothClips = new string[] {
                "wing-stretch", "impatient", "hover-kick", "sneak-read",
                "yawn", "cider", "salute", "ear-tail", "sleep-roll", "brohoof"
            };
            for (int i = 0; i < smoothClips.Length; i++)
            {
                Check(art.FrameCount(smoothClips[i]) == 24, smoothClips[i] + " loads all 24 smooth frames.");
                Check(art.Get(smoothClips[i], 23) != null, smoothClips[i] + " exposes frame 23 cleanly.");
            }

            Grid root = (Grid)Field(window, "root");
            MenuItem interactMenu = null;
            for (int i = 0; i < root.ContextMenu.Items.Count; i++)
            {
                MenuItem item = root.ContextMenu.Items[i] as MenuItem;
                if (item != null && (item.Header as string) == "和云宝互动")
                {
                    interactMenu = item;
                    break;
                }
            }
            Check(interactMenu != null, "Context menu exposes 和云宝互动 submenu.");
            MenuItem actionsMenu = null;
            for (int i = 0; i < interactMenu.Items.Count; i++)
            {
                MenuItem item = interactMenu.Items[i] as MenuItem;
                if (item != null && (item.Header as string) == "云宝的小动作")
                {
                    actionsMenu = item;
                    break;
                }
            }
            Check(actionsMenu != null, "和云宝互动 exposes 云宝的小动作 submenu.");
            HashSet<string> headers = new HashSet<string>();
            for (int i = 0; i < actionsMenu.Items.Count; i++)
            {
                MenuItem sub = actionsMenu.Items[i] as MenuItem;
                if (sub != null && sub.Header is string) headers.Add((string)sub.Header);
            }
            string[] requiredHeaders = new string[] {
                "甩一下刘海", "整理羽毛", "抱臂得意",
                "展翅热身", "不耐烦刨蹄", "低空悬停踢云",
                "偷看《无畏天马》", "打哈欠强撑",
                "耳朵听风摆尾", "云上翻身蹬腿"
            };
            for (int i = 0; i < requiredHeaders.Length; i++)
                Check(headers.Contains(requiredHeaders[i]), "云宝的小动作 menu includes " + requiredHeaders[i]);
            Check(!headers.Contains("捧杯喝苹果酒") && !headers.Contains("闪电飞马敬礼"),
                "云宝的小动作 omits cider and salute duplicates already offered in 和云宝互动.");

            Stopwatch clock = (Stopwatch)Field(window, "interactionClock");
            EnhancedAction action = (EnhancedAction)Field(window, "enhancedAction");
            RainbowBubbleController bubble = (RainbowBubbleController)Field(window, "rainbowBubble");
            Canvas burstCanvas = (Canvas)Field(window, "burstCanvas");

            Call(window, "StartEnhancedAction", "hover-kick", false);
            Check(action.Active && action.Name == "hover-kick", "hover-kick starts cleanly.");
            Call(window, "AdvanceRainbowEffects", clock.ElapsedMilliseconds + 40);
            Check(burstCanvas.Visibility == Visibility.Visible, "hover-kick emits visible CloudPuffs on burstCanvas.");

            Call(window, "StartEnhancedAction", "sneak-read", false);
            Check(action.Active && action.Name == "sneak-read" && action.FrameCount == 24, "sneak-read starts cleanly at 24 frames.");
            long catchNow = clock.ElapsedMilliseconds + 600;
            bool caughtFirst = window.TryTriggerSneakReadCaught(catchNow, true);
            Check(caughtFirst, "TryTriggerSneakReadCaught catches Rainbow Dash while sneak-reading.");
            Check(action.Frame(catchNow) == 16, "Caught reaction jumps immediately to startled-hop frame 16.");
            Check(bubble.ActiveCue == RainbowCue.EggheadCaught && bubble.Text == "我才不是书呆子，我是在查资料！",
                "Caught reaction pops the exact Daring Do defense bubble.");
            Check(!window.TryTriggerSneakReadCaught(catchNow + 10, true), "Caught reaction fires only once per sneak-read.");

            long now = catchNow + 6000;
            Call(window, "PerformAppleCider", now);
            Check(action.Active && action.Name == "cider", "PerformAppleCider plays the dedicated cider animation.");
            Check(bubble.ActiveCue == RainbowCue.AppleCider, "PerformAppleCider displays AppleCider cue.");

            Call(window, "PerformComplimentCool", now + 4000);
            Check(action.Active && action.Name == "salute", "PerformComplimentCool plays the dedicated salute animation.");
            Check(bubble.ActiveCue == RainbowCue.ComplimentCool, "PerformComplimentCool displays ComplimentCool cue.");

            Call(window, "CancelEnhancedAction", false);
            Call(window, "PerformBrohoof", now + 8000);
            Check(action.Active && action.Name == "brohoof" && action.FrameCount == 24,
                "PerformBrohoof plays the dedicated 24-frame brohoof animation distinct from salute.");

            Call(window, "ApplyState", "working", true);
            Call(window, "PerformBrohoof", now + 12000);
            Check(action.Active && action.Name == "brohoof",
                "PerformBrohoof still plays its dedicated animation while an AI task is working.");
            Call(window, "PerformAppleCider", now + 16000);
            Check(action.Active && action.Name == "cider",
                "PerformAppleCider still plays its dedicated animation while an AI task is working.");
            Call(window, "PerformComplimentCool", now + 20000);
            Check(action.Active && action.Name == "salute",
                "PerformComplimentCool still plays its dedicated animation while an AI task is working.");
            Call(window, "ApplyState", "completed", true);
            Call(window, "PerformBrohoof", now + 24000);
            Check(action.Active && action.Name == "brohoof",
                "Post-task completion brohoof plays brohoof animation even during completed state.");
            Call(window, "ApplyState", "idle", true);

            FocusController focus = (FocusController)Field(window, "focus");
            UiSettings uiSettings = (UiSettings)Field(window, "settings");
            Call(window, "SetManualFocus", true);
            Check(focus.IsActive && uiSettings.ManualFocus, "SetManualFocus activates focus mode.");
            Call(window, "UserIntervened");
            if (Field(window, "dockTarget") != null) Call(window, "ExpandDock", false);
            Check(!focus.IsActive && !uiSettings.ManualFocus,
                "UserIntervened exits manual focus so expanded pet is never stuck silently muted.");
            Call(window, "PerformBrohoof", now + 28000);
            Check(action.Active && action.Name == "brohoof" && bubble.ActiveCue == RainbowCue.Brohoof,
                "After UserIntervened exits manual focus, brohoof animation and speech bubble work immediately.");

            RestController rest = (RestController)Field(window, "rest");
            SpritePresenter presenter = (SpritePresenter)Field(window, "spritePresenter");
            Call(window, "LetPetSleep");
            long sleepDoneNow = clock.ElapsedMilliseconds + RestController.FallDurationMs + 500;
            rest.Advance(sleepDoneNow);
            Call(window, "AdvanceRestState", sleepDoneNow);
            Check(rest.Stage == RestStage.Sleeping, "Pet enters RestStage.Sleeping cleanly.");
            Call(window, "StartEnhancedAction", "sleep-roll", false);
            Check(rest.Stage == RestStage.Sleeping, "sleep-roll keeps Rainbow Dash in RestStage.Sleeping.");
            Check(action.Active && action.Name == "sleep-roll", "sleep-roll runs during RestStage.Sleeping.");
            Call(window, "PresentNormalSprite", sleepDoneNow);
            Check(presenter.Sequence == "enhanced:sleep-roll", "PresentNormalSprite renders enhanced:sleep-roll during sleep.");

            Check(SnapshotFile(settingsPath) == settingsBefore, "Smoke/demo run leaves settings.json untouched.");
            Check(SnapshotFile(companionPath) == companionBefore, "Smoke/demo run leaves companion.json untouched.");
        }
        finally
        {
            window.Close();
        }
    }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.WriteLine("Pass the runtime assets directory.");
            return 2;
        }
        try
        {
            TestCatalogAndEnhancedAction();
            TestScheduler();
            TestPetWindowIntegration(Path.GetFullPath(args[0]));
            Console.WriteLine("PASS " + checks + " idle expression checks");
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine("FAIL " + error);
            return 1;
        }
    }
}
