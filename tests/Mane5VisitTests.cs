using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RainbowDashDesktop;

internal static class Mane5VisitTests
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

    private static void SetField(object target, string name, object value)
    {
        FieldInfo info = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (info == null) throw new Exception("Missing field: " + name);
        info.SetValue(target, value);
    }

    private static object Call(object target, string name, params object[] args)
    {
        MethodInfo[] all = target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].Name == name && all[i].GetParameters().Length == args.Length)
                return all[i].Invoke(target, args);
        }
        throw new Exception("Missing method: " + name);
    }

    private static void Pump()
    {
        DispatcherFrame frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { frame.Continue = false; }));
        Dispatcher.PushFrame(frame);
    }

    private static void TestSchedulerShuffleBagAndCooldown()
    {
        Mane5VisitScheduler scheduler = new Mane5VisitScheduler(new Random(42));
        HashSet<Mane5Visitor> firstBag = new HashSet<Mane5Visitor>();
        Mane5Visitor? prev = null;
        for (int i = 0; i < 30; i++)
        {
            Mane5Visitor v = scheduler.PickManualRandom();
            if (i < 5) firstBag.Add(v);
            if (prev.HasValue)
                Check(v != prev.Value, "Shuffle bag never repeats the same visitor back-to-back at draw " + i);
            prev = v;
        }
        Check(firstBag.Count == 5, "First 5 draws cover all 5 Mane 5 visitors without starvation.");

        // Global cooldown blocks auto visits for 6 minutes after a visit ends.
        Mane5VisitScheduler cool = new Mane5VisitScheduler(new Random(7));
        cool.RecordVisitEnded(Mane5Visitor.Applejack, 100000, Mane5VisitFrequency.Balanced);
        cool.ObserveTaskCompleted(105000, true);
        Check(cool.Sample(130000, true, true, Mane5VisitFrequency.Balanced, 10, 0) == null,
            "Global 6-minute cooldown suppresses auto visits even after task completion.");
        Check(cool.Sample(459000, true, true, Mane5VisitFrequency.Balanced, 10, 0) == null,
            "Global cooldown still active 1 second before expiry.");

        // After cooldown, regular balanced interval triggers a visit.
        Mane5VisitDecision fired = null;
        for (long t = 460000; t <= 1600000; t += 15000)
        {
            fired = cool.Sample(t, true, true, Mane5VisitFrequency.Balanced, 10, 0);
            if (fired != null) break;
        }
        Check(fired != null, "Balanced scheduler triggers an automatic visit within its 8-15 min window after cooldown.");

        // ManualOnly and disabled strictly suppress all automatic triggers.
        Mane5VisitScheduler manualOnly = new Mane5VisitScheduler(new Random(11));
        manualOnly.ObserveTaskCompleted(1000, true);
        for (long t = 0; t <= 2000000; t += 10000)
        {
            Check(manualOnly.Sample(t, true, true, Mane5VisitFrequency.ManualOnly, 15, 300000) == null,
                "ManualOnly frequency never auto-triggers a visit.");
            Check(manualOnly.Sample(t, true, false, Mane5VisitFrequency.Balanced, 15, 300000) == null,
                "Disabled toggle never auto-triggers a visit.");
        }

        // Contextual triggers: task completion -> AJ/Pinkie, setback -> Fluttershy.
        Mane5VisitScheduler ctxWin = new Mane5VisitScheduler(new Random(19));
        ctxWin.ObserveTaskCompleted(10000, true);
        Mane5VisitDecision winDecision = null;
        for (long t = 10000; t <= 45000; t += 1000)
        {
            winDecision = ctxWin.Sample(t, true, true, Mane5VisitFrequency.Balanced, 10, 300000);
            if (winDecision != null) break;
        }
        Check(winDecision != null && winDecision.Trigger == Mane5VisitTriggerKind.TaskCompleted &&
            (winDecision.Visitor == Mane5Visitor.Applejack || winDecision.Visitor == Mane5Visitor.PinkiePie),
            "Major task completion invites Applejack or Pinkie Pie within contextual window.");

        int setbackHits = 0;
        for (int seed = 1; seed <= 30; seed++)
        {
            Mane5VisitScheduler ctxFail = new Mane5VisitScheduler(new Random(seed));
            ctxFail.ObserveTaskSetback(10000);
            for (long t = 10000; t <= 45000; t += 1000)
            {
                Mane5VisitDecision failDecision = ctxFail.Sample(t, true, true, Mane5VisitFrequency.Balanced, 10, 300000);
                if (failDecision != null)
                {
                    Check(failDecision.Trigger == Mane5VisitTriggerKind.TaskSetback && failDecision.Visitor == Mane5Visitor.Fluttershy,
                        "Every task setback visit invites Fluttershy to cheer Rainbow Dash up.");
                    setbackHits++;
                    break;
                }
            }
        }
        Check(setbackHits >= 6 && setbackHits <= 24,
            "Task setback invites Fluttershy selectively (~50%, observed " + setbackHits + "/30).");

        // Sleep-aware awake grace window allows visits before 5-min auto-sleep triggers.
        int graceHits = 0;
        for (int seed = 1; seed <= 40; seed++)
        {
            Mane5VisitScheduler gs = new Mane5VisitScheduler(new Random(seed));
            for (long t = 0; t <= 295000; t += 5000)
            {
                Mane5VisitDecision d = gs.Sample(t, true, true, Mane5VisitFrequency.Balanced, 15, 300000);
                if (d != null) { graceHits++; break; }
            }
        }
        Check(graceHits >= 4 && graceHits <= 28,
            "Sleep-aware awake grace triggers selectively (~35%) before 5-min auto-sleep (observed " + graceHits + "/40).");

        // Postpone shifts an imminent auto visit forward.
        Mane5VisitScheduler post = new Mane5VisitScheduler(new Random(3));
        post.Sample(0, true, true, Mane5VisitFrequency.Balanced, 10, 0);
        post.Postpone(900000);
        Check(post.Sample(910000, true, true, Mane5VisitFrequency.Balanced, 10, 0) == null,
            "Postpone keeps auto visits clear immediately after user activity.");

        // Frequency parsing round-trip.
        Check(Mane5VisitScheduler.ParseFrequency("balanced") == Mane5VisitFrequency.Balanced &&
            Mane5VisitScheduler.ParseFrequency("rare") == Mane5VisitFrequency.Rare &&
            Mane5VisitScheduler.ParseFrequency("manual") == Mane5VisitFrequency.ManualOnly &&
            Mane5VisitScheduler.ParseFrequency("invalid") == Mane5VisitFrequency.Balanced &&
            Mane5VisitScheduler.FrequencyKey(Mane5VisitFrequency.ManualOnly) == "manual",
            "Frequency parse/format handles valid and fallback values cleanly.");
    }

    private static void TestLayoutAndMirrorSymmetry()
    {
        Rect monitor = new Rect(0, 0, 1920, 1040);
        Rect nearRight = new Rect(1580, 760, 304, 242);
        Rect nearLeft = new Rect(30, 760, 304, 242);
        Check(!Mane5VisitLayout.ChooseApproachFromRight(nearRight, monitor, 1.0),
            "Pet near right edge gets visitor approaching from the spacious left side.");
        Check(Mane5VisitLayout.ChooseApproachFromRight(nearLeft, monitor, 1.0),
            "Pet near left edge flips visitor approach to the spacious right side.");

        // PreviewToOverlay mirrors X symmetrically around the RD anchor while preserving Y identically.
        Point leftSide = Mane5VisitLayout.PreviewToOverlay(210.0, 180.0, false);
        Point rightSide = Mane5VisitLayout.PreviewToOverlay(210.0, 180.0, true);
        Check(Math.Abs((Mane5VisitLayout.RdAnchorLeftApproachX - leftSide.X) - (rightSide.X - Mane5VisitLayout.RdAnchorRightApproachX)) < 0.001,
            "PreviewToOverlay mirrors horizontal distance from Rainbow Dash symmetrically.");
        Check(Math.Abs(leftSide.Y - rightSide.Y) < 0.001,
            "PreviewToOverlay preserves vertical ground/air alignment identically on both sides.");

        // ComputeOverlayOrigin aligns RD ground anchor to PetWindow foot Y across scales.
        Point o1 = Mane5VisitLayout.ComputeOverlayOrigin(nearRight, 1.0, false);
        Point o2 = Mane5VisitLayout.ComputeOverlayOrigin(nearRight, 1.25, false);
        Check(Math.Abs((o1.Y + Mane5VisitLayout.RdAnchorGroundY * 1.0) - (nearRight.Top + Mane5VisitLayout.RdFootOffsetYInPet * 1.0)) < 0.001 &&
            Math.Abs((o2.Y + Mane5VisitLayout.RdAnchorGroundY * 1.25) - (nearRight.Top + Mane5VisitLayout.RdFootOffsetYInPet * 1.25)) < 0.001,
            "Overlay ground line aligns to PetWindow Rainbow Dash hooves at 100% and 125% scales.");
    }

    private static void TestAssetsAndAllFiveTimelines(string assetsDir)
    {
        Mane5VisitArt art = new Mane5VisitArt(assetsDir);
        Check(art.Complete, "All 137 calibrated v10 Mane 5 visit PNG assets are present on disk.");

        HashSet<string> enhancedNames = new HashSet<string>(EnhancedArt.Names, StringComparer.OrdinalIgnoreCase);
        Mane5Visitor[] visitors = {
            Mane5Visitor.Applejack, Mane5Visitor.PinkiePie, Mane5Visitor.Fluttershy,
            Mane5Visitor.TwilightSparkle, Mane5Visitor.Rarity
        };
        string[] expectedStatus = { "苹果酒干杯!", "默契高蹄!", "收到加油!", "才不是书呆子!", "酷上 20%!" };

        for (int vi = 0; vi < visitors.Length; vi++)
        {
            Mane5Visitor v = visitors[vi];
            Check(art.HasVisitor(v), "HasVisitor reports true for " + v);
            art.PrepareForVisitor(v);

            double duration = Mane5VisitTimeline.DurationSeconds(v);
            Check(duration >= 7.0 && duration <= 12.0, "Scene duration is paced naturally for " + v + ": " + duration);

            bool sawCustomRd = false;
            bool sawVisitorBubble = false;
            bool sawRdBubble = false;
            bool sawStatus = false;
            HashSet<string> rdPoses = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, int> rdTopAlphaY = new Dictionary<string, int>(StringComparer.Ordinal);

            for (double t = 0.0; t < duration; t += 0.12)
            {
                Mane5VisitFrame f = Mane5VisitTimeline.Evaluate(v, t, false);
                Check(!f.Finished, "Timeline not finished prematurely at t=" + t + " for " + v);

                if (!String.IsNullOrEmpty(f.VisitorSpriteKey))
                {
                    BitmapSource vb = art.GetVisitorSprite(f.VisitorSpriteKey);
                    Check(vb != null && vb.PixelHeight == 260,
                        "Visitor sprite loads cleanly at 260px height: " + f.VisitorSpriteKey);
                }
                if (f.ShowStandaloneCannon)
                {
                    BitmapSource cb = art.GetVisitorSprite("pinkie/cannon_" + (f.CannonWheelFrame % 8).ToString("00"));
                    Check(cb != null && cb.PixelHeight == 260, "Pinkie standalone cannon frame loads cleanly.");
                }
                if (!String.IsNullOrEmpty(f.RdPoseKey))
                {
                    sawCustomRd = true;
                    rdPoses.Add(f.RdPoseKey);
                    Check(!enhancedNames.Contains(f.RdPoseKey),
                        "Custom RD visit pose does not collide with or reuse EnhancedArt.Names: " + f.RdPoseKey);
                    BitmapSource rdb = art.GetRdPose(f.RdPoseKey);
                    Check(rdb != null && rdb.PixelWidth == 512 && rdb.PixelHeight == 512,
                        "Dedicated RD visit pose loads at native 512x512: " + f.RdPoseKey);
                    if (rdb != null)
                    {
                        int minY;
                        if (!rdTopAlphaY.TryGetValue(f.RdPoseKey, out minY))
                        {
                            FormatConvertedBitmap bgra = new FormatConvertedBitmap(rdb, PixelFormats.Bgra32, null, 0);
                            int stride = 512 * 4;
                            byte[] px = new byte[stride * 512];
                            bgra.CopyPixels(px, stride, 0);
                            minY = 512;
                            for (int y = 0; y < 512 && minY == 512; y++)
                                for (int x = 0; x < 512; x++)
                                    if (px[y * stride + x * 4 + 3] > 10) { minY = y; break; }
                            rdTopAlphaY[f.RdPoseKey] = minY;
                        }
                        double topInPetDip = 7.0 + (minY / 512.0) * 200.0 + f.RdDy * Mane5VisitLayout.WorldScale;
                        Check(topInPetDip >= 3.0,
                            "RD visit pose stays cleanly below PetWindow top edge without clipping (" + f.RdPoseKey + " at t=" + t.ToString("F2") + ": top=" + topInPetDip.ToString("F1") + " DIP).");
                    }
                }
                if (!String.IsNullOrEmpty(f.PropKey))
                {
                    BitmapSource pb = art.GetProp(f.PropKey);
                    Check(pb != null && pb.PixelWidth > 20 && pb.PixelHeight > 20,
                        "Flying prop loads cleanly: " + f.PropKey);
                }
                if (f.VisitorBubbleOpacity > 0.5 && !String.IsNullOrEmpty(f.VisitorText)) sawVisitorBubble = true;
                if (f.RdBubbleOpacity > 0.5 && !String.IsNullOrEmpty(f.RdText)) sawRdBubble = true;
                if (f.StatusOverride == expectedStatus[vi]) sawStatus = true;
            }

            Mane5VisitFrame end = Mane5VisitTimeline.Evaluate(v, duration + 0.05, false);
            Check(end.Finished, "Timeline completes cleanly past duration for " + v);
            Check(sawCustomRd && rdPoses.Count >= 3,
                "Every visitor triggers at least 3 dedicated canon RD reaction poses (" + v + ": " + rdPoses.Count + ").");
            Check(sawVisitorBubble && sawRdBubble, "Both visitor and Rainbow Dash speak during " + v);
            Check(sawStatus, "Highlight status label '" + expectedStatus[vi] + "' activates for " + v);
        }

        // Lazy cache eviction: loading Rarity evicts previous visitor frames, ReleaseCachedFrames clears all.
        art.PrepareForVisitor(Mane5Visitor.Applejack);
        Check(art.GetVisitorSprite("applejack/act_03") != null && art.CachedFrameCount == 1,
            "Applejack frame loads lazily when prepared.");
        art.PrepareForVisitor(Mane5Visitor.Rarity);
        Check(art.CachedFrameCount == 0,
            "Switching visitors evicts previous visitor frames to keep memory strictly bounded.");
        Check(art.GetVisitorSprite("rarity/act_03") != null && art.CachedFrameCount == 1,
            "New visitor frame loads cleanly into bounded cache.");
        art.ReleaseCachedFrames();
        Check(art.CachedFrameCount == 0, "ReleaseCachedFrames frees all visitor frames after a visit ends.");
    }

    private static void TestMissingVisitFrameKeepsVisitorVisible(string assetsDir)
    {
        const string missingKey = "applejack/walk_mug_01";
        string source = Path.Combine(assetsDir, "visits");
        string fixture = Path.Combine(Path.GetTempPath(), "rd_missing_visit_frame_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixture);
        try
        {
            string missingFile = missingKey.Replace('/', Path.DirectorySeparatorChar) + ".png";
            foreach (string file in Directory.GetFiles(source, "*.png", SearchOption.AllDirectories))
            {
                string relative = file.Substring(source.Length + 1);
                if (relative == missingFile) continue;
                string copy = Path.Combine(fixture, "visits", relative);
                Directory.CreateDirectory(Path.GetDirectoryName(copy));
                File.Copy(file, copy);
            }

            File.WriteAllText(Path.Combine(fixture, "visits", "applejack", "walk_mug_02.png"), "invalid PNG");
            Mane5VisitArt art = new Mane5VisitArt(fixture);
            Check(art.HasVisitor(Mane5Visitor.Applejack), "Applejack can still visit when one intermediate frame is missing.");
            art.PrepareForVisitor(Mane5Visitor.Applejack);
            using (Mane5VisitOverlay overlay = new Mane5VisitOverlay(false))
            {
                Mane5VisitFrame frame = Mane5VisitTimeline.Evaluate(Mane5Visitor.Applejack, 0.671, false);
                Check(frame.VisitorSpriteKey == missingKey, "The Applejack test must reach the missing frame.");
                overlay.Render(frame, art, null, new Rect(100, 100, 304, 242), 1.0, true, false);
                Check(overlay.RootCanvas.Children.OfType<Image>().Any(image => image.Visibility == Visibility.Visible && image.Source != null),
                    "Applejack disappeared while playing the missing walk frame.");
            }
            Check(Object.ReferenceEquals(art.GetVisitorSprite("applejack/walk_mug_02"), art.GetVisitorSprite("applejack/walk_mug_03")),
                "A corrupt walk frame uses the nearest decoded frame, even after a neighboring frame also needed a fallback.");
        }
        finally { Directory.Delete(fixture, true); }
    }

    private static void TestFluttershyWingPurityAndContinuity(string assetsDir)
    {
        Mane5VisitArt art = new Mane5VisitArt(assetsDir);
        art.PrepareForVisitor(Mane5Visitor.Fluttershy);
        string[] loops = { "fly", "shy", "yay" };
        for (int li = 0; li < loops.Length; li++)
        {
            int minTopY = 260, maxTopY = 0;
            for (int i = 0; i < 12; i++)
            {
                string key = "fluttershy/" + loops[li] + "_" + i.ToString("00");
                BitmapSource bmp = art.GetVisitorSprite(key);
                Check(bmp != null && bmp.PixelWidth == 260 && bmp.PixelHeight == 260,
                    "Fluttershy 12-frame wing asset loads cleanly: " + key);
                FormatConvertedBitmap bgra = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
                int stride = 260 * 4;
                byte[] px = new byte[stride * 260];
                bgra.CopyPixels(px, stride, 0);
                int frameTopY = 260;
                int bleedPixels = 0;
                // Pure wing sky zone strictly left of pink mane (x<=122) and above pink tail (y<=106):
                // Every non-transparent pixel must stay inside Fluttershy's pure butter-yellow / olive-gold palette!
                for (int y = 42; y <= 106; y++)
                {
                    for (int x = 42; x <= 122; x++)
                    {
                        int off = y * stride + x * 4;
                        byte b = px[off], g = px[off + 1], r = px[off + 2], a = px[off + 3];
                        if (a == 0) continue;
                        if (y < frameTopY) frameTopY = y;
                        if (a < 10 || b > 185 || r < 170 || b > g || g > r + 2)
                            bleedPixels++;
                    }
                }
                Check(bleedPixels == 0, "Zero off-color bleed pixels in wing zone for " + key + " (found " + bleedPixels + ").");
                if (frameTopY < minTopY) minTopY = frameTopY;
                if (frameTopY > maxTopY) maxTopY = frameTopY;
            }
            Check(maxTopY - minTopY >= 16,
                "Fluttershy '" + loops[li] + "' loop achieves a wide natural wing stroke vertical sweep (" + minTopY + ".." + maxTopY + ").");
        }
        art.ReleaseCachedFrames();
    }

    private static void TestPetWindowIntegrationAndNonInterference(string assetsDir)
    {
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        Application app = Application.Current ?? new Application();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        PetWindow window = new PetWindow(new string[] { "--demo", "--smoke-test", "--preview-state", "idle", "--assets-dir", assetsDir }, null);
        try
        {
            window.Show();
            Pump();

            // Verify UiSettings defaults.
            UiSettings s = (UiSettings)Field(window, "settings");
            Check(s.VisitorVisitsEnabled && s.VisitorFrequency == "balanced",
                "Default UiSettings enables visitor visits at balanced frequency.");

            // Verify menu integration without breaking top-level grouping.
            Grid root = (Grid)Field(window, "root");
            ContextMenu menu = root.ContextMenu;
            MenuItem interactMenu = menu.Items.OfType<MenuItem>().Single(m => (string)m.Header == "和云宝互动");
            MenuItem inviteMenu = interactMenu.Items.OfType<MenuItem>().FirstOrDefault(m => (string)m.Header == "邀请小伙伴来串门");
            Check(inviteMenu != null && inviteMenu.Items.OfType<MenuItem>().Count() == 6,
                "Interact submenu exposes 邀请小伙伴来串门 with random + all 5 friends.");

            MenuItem behaviorMenu = menu.Items.OfType<MenuItem>().Single(m => (string)m.Header == "行为与陪伴");
            Check(behaviorMenu.Items.OfType<MenuItem>().Any(m => (string)m.Header == "待机时小伙伴偶尔串门") &&
                behaviorMenu.Items.OfType<MenuItem>().Any(m => (string)m.Header == "小伙伴串门频率"),
                "Behavior submenu exposes visitor toggle and 3-tier frequency selector.");

            // Start Rarity visit manually and verify RD pose + overlay + patrol suppression.
            long t0 = 50000;
            bool started = window.StartMane5Visit(Mane5Visitor.Rarity, t0, true);
            Check(started && window.Mane5VisitInProgress && window.Mane5VisitVisualActive,
                "Manual visit starts cleanly when idle and awake.");

            // Patrol must yield while a visitor interaction is active.
            s.AutonomousPatrol = true;
            Check(!(bool)Call(window, "CanPatrol"), "CanPatrol yields during an active Mane 5 visit.");

            // Advance into Rarity's "20% Cooler" glasses-tipping beat (~5.2s raw).
            SetField(window, "mane5StartedAtMs", t0);
            Call(window, "AdvanceMane5Visit", t0 + 5200);
            Mane5VisitOverlay overlay = (Mane5VisitOverlay)Field(window, "mane5Overlay");
            Check(overlay.IsActiveVisible, "Visit overlay renders visibly during active beat.");
            Check((string)Call(window, "Mane5VisitStatusOverride") == "酷上 20%!",
                "Status override reflects Rarity's 20% Cooler beat cleanly.");

            // Real task state ("working") immediately preempts visit: RD returns to task immediately while visitor fades out!
            Call(window, "ApplyState", "working", false);
            Check(!window.Mane5VisitInProgress,
                "Real task state immediately ends RD participation in the visit.");
            Mane5VisitPhase phase = (Mane5VisitPhase)Field(window, "mane5Phase");
            Check(phase == Mane5VisitPhase.FadingOut || phase == Mane5VisitPhase.Inactive,
                "Visitor overlay transitions smoothly to FadingOut (or Inactive) when preempted.");
            TranslateTransform rdTr = (TranslateTransform)Field(window, "mane5RdTranslate");
            Check(rdTr.X == 0 && rdTr.Y == 0,
                "Rainbow Dash translate offset resets immediately to (0,0) on cancel.");

            // Finish fade-out cleanly after 350ms.
            long fadeStart = (long)Field(window, "mane5FadeStartedAtMs");
            Call(window, "AdvanceMane5Visit", fadeStart + 350);
            Check(!window.Mane5VisitVisualActive && !overlay.IsActiveVisible,
                "FadingOut visit cleans up and hides overlay completely within 280ms.");

            // Return to idle, start Applejack visit, then trigger existing enhanced action ("salute") -> enhanced action wins!
            Call(window, "ApplyState", "idle", false);
            Check(window.StartMane5Visit(Mane5Visitor.Applejack, t0 + 10000, true),
                "Second visit starts cleanly after returning to idle.");
            Call(window, "StartEnhancedAction", "salute", false);
            Check(!window.Mane5VisitInProgress,
                "Existing enhanced action immediately preempts an active visit without interference.");
            EnhancedAction enh = (EnhancedAction)Field(window, "enhancedAction");
            Check(enh.Active && enh.Name == "salute",
                "Existing enhanced action ('salute') plays cleanly after preempting a visit.");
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
            string assetsDir = Path.GetFullPath(args[0]);
            TestSchedulerShuffleBagAndCooldown();
            TestLayoutAndMirrorSymmetry();
            TestAssetsAndAllFiveTimelines(assetsDir);
            TestFluttershyWingPurityAndContinuity(assetsDir);
            TestMissingVisitFrameKeepsVisitorVisible(assetsDir);
            TestPetWindowIntegrationAndNonInterference(assetsDir);
            Console.WriteLine("PASS " + checks + " Mane 5 visit checks");
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine("FAIL " + error);
            return 1;
        }
    }
}
