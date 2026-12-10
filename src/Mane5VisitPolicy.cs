using System;
using System.Collections.Generic;
using System.Windows;

namespace RainbowDashDesktop
{
    internal enum Mane5Visitor
    {
        Applejack,
        PinkiePie,
        Fluttershy,
        TwilightSparkle,
        Rarity
    }

    internal enum Mane5VisitFrequency
    {
        Rare,
        Balanced,
        ManualOnly
    }

    internal enum Mane5VisitTriggerKind
    {
        None,
        IdleRandom,
        TaskCompleted,
        TaskSetback,
        Afternoon,
        LateQuiet,
        Manual
    }

    internal enum Mane5VisitPhase
    {
        Inactive,
        Active,
        FadingOut
    }

    internal sealed class Mane5VisitDecision
    {
        public Mane5Visitor Visitor;
        public Mane5VisitTriggerKind Trigger;
    }

    internal sealed class Mane5VisitScheduler
    {
        public const long GlobalCooldownMs = 360000;        // 6 min minimum between auto visits
        public const long BalancedMinMs = 480000;           // 8 min
        public const long BalancedMaxMs = 900000;           // 15 min
        public const long RareMinMs = 900000;               // 15 min
        public const long RareMaxMs = 1500000;              // 25 min
        public const long SleepGraceMinMs = 150000;         // 2.5 min awake grace when auto-sleep <= 5 min
        public const long SleepGraceMaxMs = 240000;         // 4.0 min
        public const long ContextWindowMs = 90000;          // 90s idle window after task completion/setback
        public const long ContextDelayMinMs = 8000;         // Wait 8-18s after task finishes so task reaction settles first
        public const long ContextDelayMaxMs = 18000;

        private static readonly Mane5Visitor[] AllVisitors = {
            Mane5Visitor.Applejack,
            Mane5Visitor.PinkiePie,
            Mane5Visitor.Fluttershy,
            Mane5Visitor.TwilightSparkle,
            Mane5Visitor.Rarity
        };

        private readonly Random random;
        private readonly List<Mane5Visitor> bag = new List<Mane5Visitor>(5);
        private Mane5Visitor? lastVisitor;
        private long quietStartedAt = -1;
        private long lastVisitEndedAt = -GlobalCooldownMs;
        private long nextAutoAt = -1;
        private long sleepGraceAt = -1;
        private bool sleepGraceEvaluated;
        private Mane5VisitTriggerKind pendingContext = Mane5VisitTriggerKind.None;
        private long pendingContextReadyAt = -1;
        private long pendingContextExpiresAt = -1;

        public Mane5VisitScheduler() : this(new Random()) { }
        public Mane5VisitScheduler(int seed) : this(new Random(seed)) { }
        public Mane5VisitScheduler(Random rng) { random = rng ?? new Random(); }

        public static Mane5VisitFrequency ParseFrequency(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s == "rare") return Mane5VisitFrequency.Rare;
            if (s == "manual" || s == "manualonly") return Mane5VisitFrequency.ManualOnly;
            return Mane5VisitFrequency.Balanced;
        }

        public static string FrequencyKey(Mane5VisitFrequency freq)
        {
            if (freq == Mane5VisitFrequency.Rare) return "rare";
            if (freq == Mane5VisitFrequency.ManualOnly) return "manual";
            return "balanced";
        }

        public static string DisplayName(Mane5Visitor visitor)
        {
            switch (visitor)
            {
                case Mane5Visitor.Applejack: return "苹果嘉儿";
                case Mane5Visitor.PinkiePie: return "碧琪";
                case Mane5Visitor.Fluttershy: return "柔柔";
                case Mane5Visitor.TwilightSparkle: return "紫悦";
                case Mane5Visitor.Rarity: return "珍奇";
                default: return "小伙伴";
            }
        }

        public void ObserveTaskCompleted(long nowMs, bool majorOrSprint)
        {
            long now = Math.Max(0, nowMs);
            if (!majorOrSprint && random.Next(100) >= 45) return;
            pendingContext = Mane5VisitTriggerKind.TaskCompleted;
            pendingContextReadyAt = now + NextRange(ContextDelayMinMs, ContextDelayMaxMs);
            pendingContextExpiresAt = now + ContextWindowMs;
        }

        public void ObserveTaskSetback(long nowMs)
        {
            long now = Math.Max(0, nowMs);
            if (random.Next(100) >= 50) return;
            pendingContext = Mane5VisitTriggerKind.TaskSetback;
            pendingContextReadyAt = now + NextRange(ContextDelayMinMs, ContextDelayMaxMs);
            pendingContextExpiresAt = now + ContextWindowMs;
        }

        public void RecordVisitEnded(Mane5Visitor visitor, long nowMs, Mane5VisitFrequency frequency)
        {
            long now = Math.Max(0, nowMs);
            lastVisitor = visitor;
            bag.Remove(visitor);
            lastVisitEndedAt = now;
            pendingContext = Mane5VisitTriggerKind.None;
            pendingContextReadyAt = -1;
            pendingContextExpiresAt = -1;
            sleepGraceEvaluated = true;
            sleepGraceAt = -1;
            nextAutoAt = now + NextIntervalMs(frequency);
        }

        public void OnWokeFromSleep(long nowMs, Mane5VisitFrequency frequency)
        {
            long now = Math.Max(0, nowMs);
            quietStartedAt = now;
            sleepGraceEvaluated = false;
            sleepGraceAt = -1;
            if (nextAutoAt < now + 60000)
                nextAutoAt = now + NextIntervalMs(frequency);
        }

        public void Postpone(long nowMs, long delayMs = 45000)
        {
            long now = Math.Max(0, nowMs);
            long floor = now + Math.Max(10000, delayMs);
            if (nextAutoAt >= 0) nextAutoAt = Math.Max(nextAutoAt, floor);
            if (sleepGraceAt >= 0) sleepGraceAt = Math.Max(sleepGraceAt, floor);
        }

        public Mane5Visitor PickManualRandom()
        {
            return DrawFromShuffleBag(null);
        }

        public Mane5VisitDecision Sample(long nowMs, bool eligible, bool enabled, Mane5VisitFrequency frequency, int localHour, long sleepDelayMs)
        {
            long now = Math.Max(0, nowMs);
            if (!enabled || frequency == Mane5VisitFrequency.ManualOnly)
                return null;
            if (!eligible)
            {
                if (pendingContext != Mane5VisitTriggerKind.None && now > pendingContextExpiresAt)
                    pendingContext = Mane5VisitTriggerKind.None;
                return null;
            }

            if (quietStartedAt < 0)
            {
                quietStartedAt = now;
                sleepGraceEvaluated = false;
            }
            if (nextAutoAt < 0)
                nextAutoAt = now + NextIntervalMs(frequency);

            if (now - lastVisitEndedAt < GlobalCooldownMs)
                return null;

            // 1. Contextual bonus window after task completion or setback
            if (pendingContext != Mane5VisitTriggerKind.None)
            {
                if (now > pendingContextExpiresAt)
                {
                    pendingContext = Mane5VisitTriggerKind.None;
                }
                else if (now >= pendingContextReadyAt)
                {
                    Mane5VisitTriggerKind kind = pendingContext;
                    pendingContext = Mane5VisitTriggerKind.None;
                    Mane5Visitor[] preferred = kind == Mane5VisitTriggerKind.TaskCompleted
                        ? new Mane5Visitor[] { Mane5Visitor.Applejack, Mane5Visitor.PinkiePie }
                        : new Mane5Visitor[] { Mane5Visitor.Fluttershy };
                    return new Mane5VisitDecision { Visitor = DrawFromShuffleBag(preferred), Trigger = kind };
                }
            }

            // 2. Sleep-aware awake grace window so default 5-min auto-sleep users still encounter visitors
            if (frequency == Mane5VisitFrequency.Balanced && sleepDelayMs > 0 && sleepDelayMs <= 300000 && !sleepGraceEvaluated)
            {
                if (sleepGraceAt < 0)
                    sleepGraceAt = quietStartedAt + NextRange(SleepGraceMinMs, Math.Min(SleepGraceMaxMs, Math.Max(SleepGraceMinMs, sleepDelayMs - 45000)));
                if (now >= sleepGraceAt)
                {
                    sleepGraceEvaluated = true;
                    sleepGraceAt = -1;
                    if (random.Next(100) < 35)
                        return PickAmbientForHour(localHour);
                }
            }

            // 3. Regular low-frequency shuffle-bag visit
            if (now >= nextAutoAt)
                return PickAmbientForHour(localHour);

            return null;
        }

        private Mane5VisitDecision PickAmbientForHour(int localHour)
        {
            if (localHour >= 14 && localHour < 17 && random.Next(100) < 55)
            {
                Mane5Visitor[] afternoon = { Mane5Visitor.Applejack, Mane5Visitor.Rarity };
                return new Mane5VisitDecision { Visitor = DrawFromShuffleBag(afternoon), Trigger = Mane5VisitTriggerKind.Afternoon };
            }
            if ((localHour >= 21 || localHour < 5) && random.Next(100) < 55)
            {
                Mane5Visitor[] late = { Mane5Visitor.TwilightSparkle };
                return new Mane5VisitDecision { Visitor = DrawFromShuffleBag(late), Trigger = Mane5VisitTriggerKind.LateQuiet };
            }
            return new Mane5VisitDecision { Visitor = DrawFromShuffleBag(null), Trigger = Mane5VisitTriggerKind.IdleRandom };
        }

        private Mane5Visitor DrawFromShuffleBag(Mane5Visitor[] preferred)
        {
            if (bag.Count == 0)
            {
                for (int i = 0; i < AllVisitors.Length; i++) bag.Add(AllVisitors[i]);
                for (int i = bag.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    Mane5Visitor tmp = bag[i]; bag[i] = bag[j]; bag[j] = tmp;
                }
                if (lastVisitor.HasValue && bag.Count > 1 && bag[0] == lastVisitor.Value)
                {
                    int swap = 1 + random.Next(bag.Count - 1);
                    Mane5Visitor tmp = bag[0]; bag[0] = bag[swap]; bag[swap] = tmp;
                }
            }

            if (preferred != null && preferred.Length > 0)
            {
                List<int> matches = new List<int>(preferred.Length);
                for (int i = 0; i < bag.Count; i++)
                {
                    if (Array.IndexOf(preferred, bag[i]) >= 0 && (!lastVisitor.HasValue || bag[i] != lastVisitor.Value))
                        matches.Add(i);
                }
                if (matches.Count > 0)
                {
                    int pickIdx = matches[random.Next(matches.Count)];
                    Mane5Visitor picked = bag[pickIdx];
                    bag.RemoveAt(pickIdx);
                    lastVisitor = picked;
                    return picked;
                }
            }

            Mane5Visitor chosen = bag[0];
            bag.RemoveAt(0);
            lastVisitor = chosen;
            return chosen;
        }

        private long NextIntervalMs(Mane5VisitFrequency frequency)
        {
            return frequency == Mane5VisitFrequency.Rare
                ? NextRange(RareMinMs, RareMaxMs)
                : NextRange(BalancedMinMs, BalancedMaxMs);
        }

        private long NextRange(long minMs, long maxMs)
        {
            if (maxMs <= minMs) return minMs;
            return minMs + (long)(random.NextDouble() * (maxMs - minMs));
        }
    }

    internal static class Mane5VisitLayout
    {
        public const double OverlayWidth = 640.0;
        public const double OverlayHeight = 320.0;
        public const double WorldScale = 200.0 / 236.0;         // Exact preview->WPF logical ratio
        public const double VisitorRenderScale = 0.87 * WorldScale;
        public const double PreviewRdCenterX = 456.0;
        public const double PreviewGroundY = 280.0;
        public const double RdAnchorLeftApproachX = 480.0;      // Visitor approaches from left (480px runway)
        public const double RdAnchorRightApproachX = 160.0;     // Visitor approaches from right (480px runway)
        public const double RdAnchorGroundY = 276.0;
        public const double RdFootOffsetYInPet = 194.1;         // Exact awake-idle/000 foot Y in PetWindow logical coords
        public const double RdCenterLeftApproachInPet = 130.1;  // Facing LEFT torso cx in PetWindow
        public const double RdCenterRightApproachInPet = 173.9; // Facing RIGHT torso cx in PetWindow
        private const double PreferredRunwayPx = 330.0;

        public static bool ChooseApproachFromRight(Rect petBounds, Rect monitorWorkArea, double scale)
        {
            double s = scale > 0.1 ? scale : 1.0;
            double leftSpace = petBounds.Left - monitorWorkArea.Left;
            double rightSpace = monitorWorkArea.Right - petBounds.Right;
            if (leftSpace >= PreferredRunwayPx * s) return false;
            return rightSpace > leftSpace + 24.0 * s;
        }

        public static Point ComputeOverlayOrigin(Rect petBounds, double scale, bool approachFromRight)
        {
            double s = scale > 0.1 ? scale : 1.0;
            double petAnchorX = approachFromRight ? RdCenterRightApproachInPet : RdCenterLeftApproachInPet;
            double overlayAnchorX = approachFromRight ? RdAnchorRightApproachX : RdAnchorLeftApproachX;
            double left = petBounds.Left + (petAnchorX - overlayAnchorX) * s;
            double top = petBounds.Top + (RdFootOffsetYInPet - RdAnchorGroundY) * s;
            return new Point(left, top);
        }

        public static Point PreviewToOverlay(double previewX, double previewY, bool approachFromRight)
        {
            double dx = (previewX - PreviewRdCenterX) * WorldScale;
            double dy = (previewY - PreviewGroundY) * WorldScale;
            double anchorX = approachFromRight ? RdAnchorRightApproachX : RdAnchorLeftApproachX;
            return new Point(anchorX + (approachFromRight ? -dx : dx), RdAnchorGroundY + dy);
        }
    }

    internal enum Mane5FxKind
    {
        None,
        CiderSparkle,
        CiderCatchBurst,
        CiderBubbles,
        CannonBoom,
        ShockLines,
        HighHoofBurst,
        FluttershyButterflies,
        FluttershyHeartsNotes,
        TwilightMagicRibbon,
        TwilightCatchBurst,
        TwilightSweatDrop,
        RarityHornAndRibbon,
        RarityLensGlint,
        RarityGlamStars
    }

    internal sealed class Mane5VisitFrame
    {
        public Mane5Visitor Visitor;
        public double ElapsedSec;
        public double DurationSec;
        public bool Finished;
        public bool ApproachFromRight;
        public double FadeOpacity = 1.0;

        // Rainbow Dash pose (null = default awake-idle)
        public string RdPoseKey;
        public double RdDx;             // Preview-space dx (scaled by WorldScale, flipped if ApproachFromRight)
        public double RdDy;             // Preview-space dy (scaled by WorldScale)
        public string StatusOverride;

        // Visitor sprite
        public string VisitorSpriteKey;
        public double VisitorPreviewX;
        public double VisitorLift;
        public bool VisitorMirror;

        // Optional standalone Party Cannon
        public bool ShowStandaloneCannon;
        public double CannonPreviewX;
        public int CannonWheelFrame;

        // Optional flying/floating prop
        public string PropKey;
        public double PropPreviewX;
        public double PropPreviewY;
        public double PropScale = 1.0;
        public double PropAngleDeg;

        // Speech bubbles
        public string VisitorSpeaker;
        public string VisitorText;
        public double VisitorBubbleOpacity;
        public bool VisitorWhisper;
        public string VisitorAccentHex;

        public string RdText;
        public double RdBubbleOpacity;

        // Active FX flags (bitmask-like simple list-free booleans for zero-GC 60fps tick)
        public bool FxCiderStars;
        public double FxBurstProgress;      // > 0 when burst ring active
        public double FxBurstPreviewX;
        public double FxBurstPreviewY;
        public string FxBurstPrimaryHex;
        public string FxBurstSecondaryHex;
        public bool FxCiderBubbles;
        public double FxCiderBubbleAge;
        public bool FxCannonBoom;
        public double FxCannonBoomAge;
        public bool FxShockLines;
        public double FxShockAlpha;
        public bool FxButterflies;
        public double FxButterflySwirl;
        public bool FxHeartsNotes;
        public double FxHeartsNotesAge;
        public bool FxMagicRibbon;
        public double FxRibbonProgress;
        public double FxRibbonFade;
        public double FxRibbonP0X, FxRibbonP0Y, FxRibbonP1X, FxRibbonP1Y, FxRibbonP2X, FxRibbonP2Y;
        public string FxRibbonHex;
        public bool FxSweatDrop;
        public double FxSweatAge;
        public bool FxRarityHornGlow;
        public double FxRarityHornX, FxRarityHornY, FxRarityHornFade;
        public bool FxRarityGlamLeft, FxRarityGlamRight;
        public double FxRarityGlamLeftFade, FxRarityGlamRightFade;
        public double FxLensGlintAge;
        public double FxLensGlintX, FxLensGlintY;
    }

    internal static class Mane5VisitTimeline
    {
        private const double ZeroSlideRadPerPx = (2.0 * Math.PI) / 74.4;
        private const double OffPc0 = 54.7 * 0.87;
        private const double OffPc1 = 46.1 * 0.87;
        private const double OffPc2 = 28.2 * 0.87;
        private const double OffPc5 = -42.6 * 0.87;

        public static double DurationSeconds(Mane5Visitor visitor)
        {
            switch (visitor)
            {
                case Mane5Visitor.Applejack: return 8.35;
                case Mane5Visitor.PinkiePie: return 9.01;
                case Mane5Visitor.Fluttershy: return 7.40;
                case Mane5Visitor.TwilightSparkle: return 8.40;
                case Mane5Visitor.Rarity: return 9.10;
                default: return 8.0;
            }
        }

        public static Mane5VisitFrame Evaluate(Mane5Visitor visitor, double elapsedSec, bool approachFromRight)
        {
            double dur = DurationSeconds(visitor);
            Mane5VisitFrame f = new Mane5VisitFrame
            {
                Visitor = visitor,
                ElapsedSec = Math.Max(0.0, elapsedSec),
                DurationSec = dur,
                Finished = elapsedSec >= dur,
                ApproachFromRight = approachFromRight
            };
            switch (visitor)
            {
                case Mane5Visitor.Applejack: EvalApplejack(f, f.ElapsedSec); break;
                case Mane5Visitor.PinkiePie: EvalPinkie(f, f.ElapsedSec); break;
                case Mane5Visitor.Fluttershy: EvalFluttershy(f, f.ElapsedSec); break;
                case Mane5Visitor.TwilightSparkle: EvalTwilight(f, f.ElapsedSec); break;
                case Mane5Visitor.Rarity: EvalRarity(f, f.ElapsedSec); break;
            }
            return f;
        }

        private static double Smoothstep(double u)
        {
            u = Math.Max(0.0, Math.Min(1.0, u));
            return u * u * (3.0 - 2.0 * u);
        }

        private static double WalkInEase(double u)
        {
            u = Math.Max(0.0, Math.Min(1.0, u));
            const double a = 0.72;
            const double v = 2.0 / (1.0 + a);
            if (u <= a) return v * u;
            const double k = v / (2.0 * (1.0 - a));
            double d = 1.0 - u;
            return 1.0 - k * d * d;
        }

        private static double WalkOutEase(double u)
        {
            return 1.0 - WalkInEase(1.0 - Math.Max(0.0, Math.Min(1.0, u)));
        }

        private static double BubbleAlpha(double t, double t0, double t1)
        {
            if (t < t0 || t > t1) return 0.0;
            double fi = Math.Min(1.0, (t - t0) / 0.16);
            double fo = Math.Min(1.0, (t1 - t) / 0.20);
            return Math.Max(0.0, Math.Min(fi, fo));
        }

        private static int WalkFrame12(double stridePhaseRad)
        {
            double cyc = (stridePhaseRad / (2.0 * Math.PI)) % 1.0;
            if (cyc < 0.0) cyc += 1.0;
            return ((int)Math.Floor(cyc * 12.0)) % 12;
        }

        private static void EvalApplejack(Mane5VisitFrame f, double tRaw)
        {
            const double tIn = 2.40;
            const double tExtra = tIn - 1.55;
            const double tExit = 2.05;
            double t = tRaw < tIn ? (tRaw * (1.55 / tIn)) : (tRaw - tExtra);
            f.VisitorSpeaker = "苹果嘉儿";
            f.VisitorAccentHex = "#FFF5B256";

            if (tRaw < tIn)
            {
                double u = WalkInEase(tRaw / tIn);
                double vx = -38.0 + (210.0 - (-38.0)) * u;
                f.VisitorPreviewX = vx;
                f.VisitorSpriteKey = "applejack/walk_mug_" + WalkFrame12((vx + 38.0) * ZeroSlideRadPerPx).ToString("00");
            }
            else if (t < 2.08)
            {
                double vx = 210.0;
                if (t > 1.88) vx = 210.0 - Math.Sin(((t - 1.88) / 0.20) * Math.PI * 0.5) * 6.0;
                f.VisitorPreviewX = vx;
                f.VisitorSpriteKey = "applejack/act_03";
            }
            else if (t < 2.28)
            {
                double lu = Smoothstep((t - 2.08) / 0.20);
                f.VisitorPreviewX = 204.0 + 20.0 * lu;
                f.VisitorLift = Math.Sin(lu * Math.PI) * 3.5;
                f.VisitorSpriteKey = "applejack/act_04";
            }
            else if (t < 5.45)
            {
                double settle = Smoothstep(Math.Min(1.0, (t - 2.28) / 0.22));
                f.VisitorPreviewX = 224.0 - 6.0 * settle;
                f.VisitorSpriteKey = "applejack/act_05";
            }
            else
            {
                double u = WalkOutEase((t - 5.45) / tExit);
                double vx = 218.0 + (-80.0 - 218.0) * u;
                f.VisitorPreviewX = vx;
                f.VisitorMirror = true;
                f.VisitorSpriteKey = "applejack/walk_exit_" + WalkFrame12((218.0 - vx) * ZeroSlideRadPerPx).ToString("00");
            }

            if (t < 1.15)
            {
                f.RdPoseKey = null;
            }
            else if (t < 2.66)
            {
                f.RdPoseKey = "aj_0_catch_ready";
                f.RdDx = -10.0 * Smoothstep(Math.Min(1.0, (t - 1.15) / 0.30));
                f.RdDy = -Math.Abs(Math.Sin((t - 1.15) * 7.5)) * 3.0;
            }
            else if (t < 3.30)
            {
                f.RdPoseKey = "aj_1_mug_caught";
                f.RdDx = -6.0 + 4.0 * Smoothstep(Math.Min(1.0, (t - 2.66) / 0.35));
                f.RdDy = -Math.Sin(Math.Min(1.0, (t - 2.66) / 0.24) * Math.PI) * 5.0;
            }
            else if (t < 4.55)
            {
                f.RdPoseKey = "aj_2_chug_back";
                f.RdDx = -2.0;
                f.RdDy = -Math.Abs(Math.Sin((t - 3.30) * 12.0)) * 3.5;
            }
            else if (t < 5.75)
            {
                f.RdPoseKey = "aj_3_foam_toast";
                f.RdDx = -4.0;
                f.RdDy = -Math.Sin(Math.Min(1.0, (t - 4.55) / 0.32) * Math.PI) * 6.5;
            }
            else
            {
                f.RdPoseKey = null;
            }

            if (t >= 2.66 && t < 5.65) f.StatusOverride = "苹果酒干杯!";
            if (t >= 1.15 && t < 2.35) f.FxCiderStars = true;
            if (t >= 2.28 && t < 2.66)
            {
                double u = (t - 2.28) / 0.38;
                double omt = 1.0 - u;
                f.PropKey = "cider_mug";
                f.PropPreviewX = omt * omt * 299.0 + 2.0 * omt * u * 332.0 + u * u * 364.0;
                f.PropPreviewY = omt * omt * 195.0 + 2.0 * omt * u * 114.0 + u * u * 198.0;
                f.PropScale = 0.87;
                f.PropAngleDeg = -14.0 + 22.0 * u;
            }
            if (t >= 2.62 && t < 2.96)
            {
                f.FxBurstProgress = (t - 2.62) / 0.34;
                f.FxBurstPreviewX = 364.0;
                f.FxBurstPreviewY = 198.0;
                f.FxBurstPrimaryHex = "#FFFFE06C";
                f.FxBurstSecondaryHex = "#FFFFF091";
            }
            if (t >= 3.25 && t < 5.30)
            {
                f.FxCiderBubbles = true;
                f.FxCiderBubbleAge = t - 3.25;
            }

            double a1 = BubbleAlpha(t, 1.45, 3.25);
            double a4 = BubbleAlpha(t, 4.65, 5.95);
            if (a1 > 0) { f.VisitorText = "刚榨好的苹果酒，接稳咯，云宝！"; f.VisitorBubbleOpacity = a1; }
            else if (a4 > 0) { f.VisitorText = "哈哈，慢点喝，明天再来！"; f.VisitorBubbleOpacity = a4; }

            double a2 = BubbleAlpha(t, 2.60, 4.75);
            double a3 = BubbleAlpha(t, 4.82, 6.20);
            if (a3 > 0) { f.RdText = "谢啦苹果嘉儿，喝完直接酷上 20%！"; f.RdBubbleOpacity = a3; }
            else if (a2 > 0) { f.RdText = "苹果酒！！香甜苹果园的果然最棒！"; f.RdBubbleOpacity = a2; }
        }

        private static void EvalPinkie(Mane5VisitFrame f, double tRaw)
        {
            const double tIn = 2.40;
            const double tExtra = tIn - 1.55;
            const double tExit = 1.90;
            double t = tRaw < tIn ? (tRaw * (1.55 / tIn)) : (tRaw - tExtra);
            f.VisitorSpeaker = "碧琪";
            f.VisitorAccentHex = "#FFF576B2";

            if (tRaw < tIn)
            {
                double u = WalkInEase(tRaw / tIn);
                double cwx = -8.0 + (248.0 - (-8.0)) * u;
                f.VisitorPreviewX = cwx - OffPc0;
                f.VisitorSpriteKey = "pinkie/walk_push_" + WalkFrame12((cwx + 8.0) * ZeroSlideRadPerPx).ToString("00");
            }
            else if (t < 2.18)
            {
                double cwx = 248.0 + Math.Sin((t - 1.55) * 42.0) * 1.4;
                f.VisitorPreviewX = cwx - OffPc1;
                f.VisitorSpriteKey = "pinkie/act_01";
            }
            else if (t < 3.32)
            {
                double dt = t - 2.18;
                double cwx = 248.0 - 30.0 * Smoothstep(Math.Min(1.0, dt / 0.35));
                f.VisitorPreviewX = cwx - OffPc2;
                f.VisitorLift = Math.Abs(Math.Sin(dt * 7.5)) * 4.0;
                f.VisitorSpriteKey = "pinkie/act_02";
            }
            else if (t < 3.74)
            {
                double hu = (t - 3.32) / 0.42;
                double cwx = 218.0 + (128.0 - 218.0) * Smoothstep(hu);
                f.ShowStandaloneCannon = true;
                f.CannonPreviewX = cwx - OffPc5;
                f.CannonWheelFrame = Math.Abs((int)Math.Floor((218.0 - cwx) * 0.16)) % 8;
                f.VisitorPreviewX = 160.0 + (282.0 - 160.0) * Smoothstep(hu);
                f.VisitorLift = Math.Sin(hu * Math.PI) * 32.0;
                f.VisitorSpriteKey = hu < 0.78 ? "pinkie/leap" : "pinkie/act_03";
            }
            else if (t < 5.18)
            {
                f.ShowStandaloneCannon = true;
                f.CannonPreviewX = 128.0 - OffPc5;
                f.CannonWheelFrame = 0;
                double vx = 282.0;
                if (t >= 4.10 && t < 4.58)
                {
                    double iu = (t - 4.10) / 0.48;
                    vx -= Math.Sin(iu * Math.PI) * 4.0;
                    f.VisitorLift = Math.Sin(iu * Math.PI) * 12.0;
                }
                f.VisitorPreviewX = vx;
                f.VisitorSpriteKey = "pinkie/act_03";
            }
            else if (t < 5.92)
            {
                f.ShowStandaloneCannon = true;
                f.CannonPreviewX = 128.0 - OffPc5;
                f.VisitorPreviewX = 278.0;
                f.VisitorLift = Math.Abs(Math.Sin((t - 5.18) * 8.0)) * 5.0;
                f.VisitorSpriteKey = "pinkie/act_04";
            }
            else if (t < 6.26)
            {
                double hu = (t - 5.92) / 0.34;
                f.ShowStandaloneCannon = true;
                f.CannonPreviewX = 128.0 - OffPc5;
                f.VisitorPreviewX = 278.0 + ((128.0 + OffPc0) - 278.0) * Smoothstep(hu);
                f.VisitorLift = Math.Sin(hu * Math.PI) * 28.0;
                f.VisitorMirror = true;
                f.VisitorSpriteKey = "pinkie/leap";
            }
            else
            {
                double u = WalkOutEase((t - 6.26) / tExit);
                double cwx = 128.0 + (-120.0 - 128.0) * u;
                f.VisitorPreviewX = cwx + OffPc0;
                f.VisitorMirror = true;
                f.VisitorSpriteKey = "pinkie/walk_push_" + WalkFrame12((128.0 - cwx) * ZeroSlideRadPerPx).ToString("00");
            }

            if (t < 2.22)
            {
                f.RdPoseKey = null;
            }
            else if (t < 2.94)
            {
                double su = (t - 2.22) / 0.72;
                f.RdPoseKey = "pk_0_shock_jump";
                f.RdDy = -Math.Sin(su * Math.PI) * 14.5;
                f.RdDx = Math.Sin(su * Math.PI) * 14.0;
            }
            else if (t < 3.92)
            {
                f.RdPoseKey = "pk_1_belly_laugh";
                f.RdDx = 4.0;
                f.RdDy = -Math.Abs(Math.Sin((t - 2.94) * 14.0)) * 3.5;
            }
            else if (t < 5.20)
            {
                f.RdPoseKey = "pk_2_high_hoof";
                double approach = Smoothstep(Math.Min(1.0, (t - 3.92) / 0.28));
                f.RdDx = 14.0 - 8.0 * approach;
                f.RdDy = -Math.Sin(Math.Min(1.0, (t - 3.92) / 1.28) * Math.PI) * 8.0 + 3.0;
                if (t >= 4.18 && t < 4.56)
                    f.RdDx += Math.Sin(((t - 4.18) / 0.38) * Math.PI) * 5.0;
            }
            else if (t < 6.15)
            {
                f.RdPoseKey = "pk_1_belly_laugh";
                f.RdDx = 4.0;
                f.RdDy = -Math.Abs(Math.Sin((t - 5.20) * 12.0)) * 3.0;
            }

            if (t >= 3.92 && t < 5.50) f.StatusOverride = "默契高蹄!";
            else if (t >= 2.22 && t < 2.96) f.StatusOverride = "吓一跳!";

            if (t >= 2.22 && t < 2.80)
            {
                f.FxShockLines = true;
                f.FxShockAlpha = Math.Min(1.0, (2.80 - t) / 0.16);
            }
            if (t >= 2.18 && t < 4.45)
            {
                f.FxCannonBoom = true;
                f.FxCannonBoomAge = t - 2.18;
            }
            if (t >= 4.16 && t < 4.66)
            {
                f.FxBurstProgress = (t - 4.16) / 0.50;
                f.FxBurstPreviewX = 364.0;
                f.FxBurstPreviewY = 168.0;
                f.FxBurstPrimaryHex = "#FFFFE05C";
                f.FxBurstSecondaryHex = "#FF60E0FF";
            }

            double a0 = BubbleAlpha(t, 1.45, 2.22);
            double a1 = BubbleAlpha(t, 2.24, 3.95);
            double a3 = BubbleAlpha(t, 4.85, 6.30);
            if (a3 > 0) { f.VisitorText = "耶！不愧是最棒的恶作剧搭档！"; f.VisitorBubbleOpacity = a3; }
            else if (a1 > 0) { f.VisitorText = "派对大炮——惊喜发射！！"; f.VisitorBubbleOpacity = a1; }
            else if (a0 > 0) { f.VisitorText = "嘿嘿，悄悄瞄准——"; f.VisitorBubbleOpacity = a0; }

            double a2 = BubbleAlpha(t, 3.30, 5.75);
            if (a2 > 0) { f.RdText = "哈哈！吓我一跳，这波恶作剧我给满分！"; f.RdBubbleOpacity = a2; }
        }

        private static void EvalFluttershy(Mane5VisitFrame f, double t)
        {
            f.VisitorSpeaker = "柔柔";
            f.VisitorAccentHex = "#FFF8B2CE";
            double bob = Math.Sin(t * 3.5) * 6.5;

            // Cumulative wingbeat cycles across all flight/hover segments so wing phase never jumps at beat transitions!
            double cycles;
            if (t < 1.55)
                cycles = t * 2.50;
            else if (t < 3.78)
                cycles = 1.55 * 2.50 + (t - 1.55) * 2.10;
            else if (t < 4.14)
                cycles = 1.55 * 2.50 + 2.23 * 2.10 + (t - 3.78) * 3.10;
            else if (t < 5.30)
                cycles = 1.55 * 2.50 + 2.23 * 2.10 + 0.36 * 3.10 + (t - 4.14) * 2.80;
            else
                cycles = Math.Max(0.0, t - 6.00) * 2.60;
            int wingFrame = ((int)Math.Floor(cycles * 12.0)) % 12;
            if (wingFrame < 0) wingFrame += 12;

            if (t < 1.55)
            {
                double u = Smoothstep(t / 1.55);
                f.VisitorPreviewX = -95.0 + (226.0 - (-95.0)) * u;
                f.VisitorSpriteKey = "fluttershy/fly_" + wingFrame.ToString("00");
                f.VisitorLift = 22.0 + bob;
            }
            else if (t < 2.75)
            {
                f.VisitorPreviewX = 226.0;
                f.VisitorSpriteKey = "fluttershy/shy_" + wingFrame.ToString("00");
                if (t >= 1.72 && t < 2.02)
                    f.VisitorLift = 20.0 + 6.0 * Math.Sin(((t - 1.72) / 0.30) * Math.PI);
                else if (t >= 2.02)
                    f.VisitorLift = 20.0 - 8.0 * Smoothstep(Math.Min(1.0, (t - 2.02) / 0.25)) + bob * 0.4;
                else
                    f.VisitorLift = 20.0 + bob * 0.5;
            }
            else if (t < 3.78)
            {
                f.VisitorPreviewX = 228.0;
                f.VisitorSpriteKey = "fluttershy/shy_" + wingFrame.ToString("00");
                f.VisitorLift = 14.0 + bob * 0.5;
            }
            else if (t < 4.14)
            {
                f.VisitorPreviewX = 232.0;
                f.VisitorSpriteKey = "fluttershy/shy_" + wingFrame.ToString("00");
                f.VisitorLift = 14.0 - 6.0 * Math.Sin(((t - 3.78) / 0.36) * Math.PI);
            }
            else if (t < 5.30)
            {
                f.VisitorPreviewX = 238.0;
                f.VisitorSpriteKey = "fluttershy/yay_" + wingFrame.ToString("00");
                f.VisitorLift = 14.0 + 18.0 * Smoothstep(Math.Min(1.0, (t - 4.14) / 0.26)) + Math.Sin((t - 4.14) * 5.5) * 4.0;
            }
            else if (t < 6.00)
            {
                f.VisitorPreviewX = 236.0;
                f.VisitorSpriteKey = "fluttershy/land";
                f.VisitorLift = (1.0 - Smoothstep(Math.Min(1.0, (t - 5.30) / 0.30))) * 24.0;
            }
            else
            {
                double u = Smoothstep((t - 6.00) / 1.38);
                f.VisitorPreviewX = 236.0 + (-110.0 - 236.0) * u;
                f.VisitorSpriteKey = "fluttershy/fly_" + wingFrame.ToString("00");
                f.VisitorLift = 22.0 * Math.Min(1.0, (t - 6.00) / 0.32) + bob;
                f.VisitorMirror = true;
            }

            if (t < 1.98) f.RdPoseKey = null;
            else if (t < 2.74)
            {
                f.RdPoseKey = "fs_0_facehoof";
                f.RdDy = 2.0 * Smoothstep(Math.Min(1.0, (t - 1.98) / 0.20));
            }
            else if (t < 4.14)
            {
                f.RdPoseKey = "fs_1_ear_cup";
                f.RdDx = -10.0 * Smoothstep(Math.Min(1.0, (t - 2.74) / 0.25));
                f.RdDy = -Math.Abs(Math.Sin((t - 2.74) * 5.0)) * 2.5;
            }
            else if (t < 5.12)
            {
                f.RdPoseKey = "fs_2_cheer_pump";
                f.RdDx = -12.0;
                f.RdDy = -14.0 * Smoothstep(Math.Min(1.0, (t - 4.14) / 0.22)) - Math.Sin((t - 4.14) * 9.0) * 4.5;
            }
            else if (t < 6.30)
            {
                f.RdPoseKey = "fs_3_tender_pat";
                f.RdDx = -16.0 * (1.0 - Smoothstep(Math.Max(0.0, (t - 5.85) / 0.45)));
            }

            if (t >= 4.15 && t < 6.20) f.StatusOverride = "收到加油!";
            else if (t >= 2.62 && t < 4.15) f.StatusOverride = "鼓励柔柔~";

            if (f.VisitorPreviewX > -55.0)
            {
                f.FxButterflies = true;
                f.FxButterflySwirl = (t >= 4.14 && t < 5.55) ? 1.6 : 1.0;
            }
            if (t >= 4.15 && t < 5.95)
            {
                f.FxHeartsNotes = true;
                f.FxHeartsNotesAge = t - 4.15;
            }

            double aw = BubbleAlpha(t, 1.98, 3.12);
            double ay = BubbleAlpha(t, 4.12, 5.90);
            if (ay > 0) { f.VisitorText = "Yay~！！云宝你一定能行的！"; f.VisitorBubbleOpacity = ay; f.VisitorWhisper = false; }
            else if (aw > 0) { f.VisitorText = "……那个……yay……"; f.VisitorBubbleOpacity = aw; f.VisitorWhisper = true; }

            double ac = BubbleAlpha(t, 2.65, 4.15);
            double ar = BubbleAlpha(t, 4.68, 6.55);
            if (ar > 0) { f.RdText = "太棒了柔柔！这声加油绝对酷上 20%！"; f.RdBubbleOpacity = ar; }
            else if (ac > 0) { f.RdText = "哈哈柔柔，声音太小啦，再来个大声点的！"; f.RdBubbleOpacity = ac; }
        }

        private static void EvalTwilight(Mane5VisitFrame f, double tRaw)
        {
            const double tIn = 2.35;
            const double tExtra = tIn - 1.50;
            const double tExit = 2.05;
            double t = tRaw < tIn ? (tRaw * (1.50 / tIn)) : (tRaw - tExtra);
            f.VisitorSpeaker = "紫悦";
            f.VisitorAccentHex = "#FFCE92F8";

            bool carryBook = false;
            if (tRaw < tIn)
            {
                double u = WalkInEase(tRaw / tIn);
                double vx = -38.0 + (212.0 - (-38.0)) * u;
                f.VisitorPreviewX = vx;
                f.VisitorSpriteKey = "twilight/walk_magic_" + WalkFrame12((vx + 38.0) * ZeroSlideRadPerPx).ToString("00");
                carryBook = true;
            }
            else if (t < 2.24)
            {
                f.VisitorPreviewX = 212.0;
                f.VisitorSpriteKey = "twilight/act_03";
            }
            else if (t < 2.44)
            {
                double lu = Smoothstep((t - 2.24) / 0.20);
                f.VisitorPreviewX = 212.0 + 10.0 * lu;
                f.VisitorSpriteKey = "twilight/act_04";
            }
            else if (t < 5.50)
            {
                f.VisitorPreviewX = 222.0;
                if (t > 3.90) f.VisitorLift = Math.Abs(Math.Sin((t - 3.90) * 10.0)) * 2.5;
                f.VisitorSpriteKey = "twilight/act_05";
            }
            else
            {
                double u = WalkOutEase((t - 5.50) / tExit);
                double vx = 222.0 + (-80.0 - 222.0) * u;
                f.VisitorPreviewX = vx;
                f.VisitorMirror = true;
                f.VisitorSpriteKey = "twilight/walk_exit_" + WalkFrame12((222.0 - vx) * ZeroSlideRadPerPx).ToString("00");
            }

            if (t < 2.94)
            {
                f.RdPoseKey = null;
                if (t >= 1.55) f.RdDx = -8.0 * Smoothstep(Math.Min(1.0, (t - 1.55) / 0.35));
            }
            else if (t < 3.74)
            {
                f.RdPoseKey = "tw_0_book_snatch";
                f.RdDx = -8.0;
                f.RdDy = -Math.Sin(Math.Min(1.0, (t - 2.94) / 0.28) * Math.PI) * 6.0;
            }
            else if (t < 4.54)
            {
                f.RdPoseKey = "tw_1_hide_flust";
                double ju = Math.Min(1.0, (t - 3.74) / 0.24);
                f.RdDx = -8.0 + 14.0 * Smoothstep(ju);
                f.RdDy = -Math.Sin(ju * Math.PI) * 10.0;
            }
            else if (t < 5.32)
            {
                f.RdPoseKey = "tw_2_hide_stand";
                f.RdDx = 6.0;
            }
            else if (t < 6.40)
            {
                f.RdPoseKey = "tw_3_peek_book";
                f.RdDx = 6.0 * (1.0 - Smoothstep(Math.Max(0.0, (t - 6.00) / 0.40)));
            }

            if (t >= 3.74 && t < 5.32) f.StatusOverride = "才不是书呆子!";
            else if (t >= 5.32 && t < 6.40) f.StatusOverride = "偷偷瞄两眼";

            if (t >= 3.78 && t < 4.60)
            {
                f.FxSweatDrop = true;
                f.FxSweatAge = (t - 3.78) / 0.82;
            }

            if (carryBook)
            {
                f.PropKey = "daring_do_book";
                f.PropPreviewX = f.VisitorPreviewX + 78.0;
                f.PropPreviewY = 280.0 - 98.0 - f.VisitorLift + Math.Sin(t * 7.0) * 4.5;
                f.PropScale = 0.86;
            }
            else if (t >= 2.44 && t < 2.94)
            {
                double u = Smoothstep((t - 2.44) / 0.50);
                double omt = 1.0 - u;
                f.FxMagicRibbon = true;
                f.FxRibbonProgress = u;
                f.FxRibbonFade = 1.0;
                f.FxRibbonP0X = 292.0; f.FxRibbonP0Y = 192.0;
                f.FxRibbonP1X = 346.0; f.FxRibbonP1Y = 130.0;
                f.FxRibbonP2X = 399.0; f.FxRibbonP2Y = 206.0;
                f.FxRibbonHex = "#FFEE70E8";
                f.PropKey = "daring_do_book";
                f.PropPreviewX = omt * omt * 292.0 + 2.0 * omt * u * 346.0 + u * u * 399.0;
                f.PropPreviewY = omt * omt * 192.0 + 2.0 * omt * u * 130.0 + u * u * 206.0;
                f.PropScale = 0.86;
                f.PropAngleDeg = -8.0 * Math.Sin(u * Math.PI);
            }
            if (t >= 2.90 && t < 3.30)
            {
                f.FxBurstProgress = (t - 2.90) / 0.40;
                f.FxBurstPreviewX = 399.0;
                f.FxBurstPreviewY = 206.0;
                f.FxBurstPrimaryHex = "#FFF286EE";
                f.FxBurstSecondaryHex = "#FFF8A6F5";
            }

            double a1 = BubbleAlpha(t, 1.45, 3.25);
            double a3 = BubbleAlpha(t, 4.10, 5.85);
            if (a3 > 0) { f.VisitorText = "好啦“战术专家”同学，看完记得还我~"; f.VisitorBubbleOpacity = a3; }
            else if (a1 > 0) { f.VisitorText = "嘘，新卷《无畏天马》借你先看，保密哦。"; f.VisitorBubbleOpacity = a1; }

            double a2 = BubbleAlpha(t, 3.50, 5.45);
            if (a2 > 0) { f.RdText = "咳！我才不是书呆子，是在研究飞行战术！"; f.RdBubbleOpacity = a2; }
        }

        private static void EvalRarity(Mane5VisitFrame f, double tRaw)
        {
            const double tIn = 2.40;
            const double tExtra = tIn - 1.55;
            const double tExit = 2.05;
            double t = tRaw < tIn ? (tRaw * (1.55 / tIn)) : (tRaw - tExtra);
            f.VisitorSpeaker = "珍奇";
            f.VisitorAccentHex = "#FF9CE0FF";

            if (tRaw < tIn)
            {
                double u = WalkInEase(tRaw / tIn);
                double vx = -38.0 + (212.0 - (-38.0)) * u;
                f.VisitorPreviewX = vx;
                f.VisitorSpriteKey = "rarity/walk_" + WalkFrame12((vx + 38.0) * ZeroSlideRadPerPx).ToString("00");
            }
            else if (t < 3.12)
            {
                f.VisitorPreviewX = 196.3;
                f.VisitorSpriteKey = "rarity/act_03";
            }
            else if (t < 3.36)
            {
                double lu = Smoothstep((t - 3.12) / 0.24);
                f.VisitorPreviewX = (222.0 + 10.0 * lu) - 32.2;
                f.VisitorSpriteKey = "rarity/act_04";
            }
            else if (t < 6.20)
            {
                f.VisitorPreviewX = 212.9;
                f.VisitorSpriteKey = "rarity/act_05";
            }
            else
            {
                double u = WalkOutEase((t - 6.20) / tExit);
                double vx = 242.0 + (-75.0 - 242.0) * u;
                f.VisitorPreviewX = vx;
                f.VisitorMirror = true;
                f.VisitorSpriteKey = "rarity/walk_" + WalkFrame12((242.0 - vx) * ZeroSlideRadPerPx).ToString("00");
            }

            if (t < 2.15) f.RdPoseKey = null;
            else if (t < 3.26)
            {
                f.RdPoseKey = "rr_0_mane_flinch";
                f.RdDx = 8.0 * Smoothstep(Math.Min(1.0, (t - 2.15) / 0.22));
                f.RdDy = -Math.Abs(Math.Sin((t - 2.15) * 10.0)) * 2.0;
            }
            else if (t < 3.74)
            {
                f.RdPoseKey = "rr_1_curious";
                f.RdDx = 8.0 * (1.0 - Smoothstep(Math.Min(1.0, (t - 3.26) / 0.22)));
            }
            else if (t < 3.98)
            {
                f.RdPoseKey = "rr_1_curious_shades";
            }
            else if (t < 4.92)
            {
                f.RdPoseKey = "rr_2_tip_shades";
                f.RdDy = -Math.Sin(Math.Min(1.0, (t - 3.98) / 0.26) * Math.PI) * 3.0;
            }
            else if (t < 6.38)
            {
                f.RdPoseKey = "rr_3_hover_cool";
                f.RdDy = -16.0 * Smoothstep(Math.Min(1.0, (t - 4.92) / 0.30)) + Math.Sin((t - 4.92) * 5.5) * 4.5;
            }

            if (t >= 3.74 && t < 6.40) f.StatusOverride = "酷上 20%!";

            if (t >= 3.12 && t < 4.02)
            {
                f.FxRarityHornGlow = true;
                f.FxRarityHornX = t < 3.36 ? (f.VisitorPreviewX + 35.7) : 244.2;
                f.FxRarityHornY = t < 3.36 ? 132.5 : 124.5;
                f.FxRarityHornFade = Math.Min(1.0, (4.02 - t) / 0.24);
            }
            if (t >= 3.36 && t < 3.92)
            {
                double u = Smoothstep(Math.Min(1.0, (t - 3.36) / 0.38));
                double omt = 1.0 - u;
                f.FxMagicRibbon = true;
                f.FxRibbonProgress = u;
                f.FxRibbonFade = t < 3.74 ? 1.0 : Math.Max(0.0, 1.0 - (t - 3.74) / 0.18);
                f.FxRibbonP0X = 290.5; f.FxRibbonP0Y = 189.1;
                f.FxRibbonP1X = 362.0; f.FxRibbonP1Y = 122.0;
                f.FxRibbonP2X = 427.5; f.FxRibbonP2Y = 157.0;
                f.FxRibbonHex = "#FF5CEEFF";
                if (t < 3.74)
                {
                    f.PropKey = "star_shades_fly";
                    f.PropPreviewX = omt * omt * 290.5 + 2.0 * omt * u * 362.0 + u * u * 427.5;
                    f.PropPreviewY = omt * omt * 189.1 + 2.0 * omt * u * 122.0 + u * u * 157.0;
                    f.PropScale = 0.90 + 0.14 * u;
                    f.PropAngleDeg = -8.0 * (1.0 - u);
                }
            }
            if (t >= 3.92 && t < 4.34)
            {
                f.FxLensGlintAge = (t - 3.92) / 0.42;
                f.FxLensGlintX = 444.0 + f.RdDx;
                f.FxLensGlintY = 146.0 + f.RdDy;
            }
            else if (t >= 5.15 && t < 5.65)
            {
                f.FxLensGlintAge = (t - 5.15) / 0.50;
                f.FxLensGlintX = 452.0 + f.RdDx;
                f.FxLensGlintY = 134.0 + f.RdDy;
            }
            if (t >= 1.70 && t < 6.35)
            {
                if (t < 4.10) { f.FxRarityGlamLeft = true; f.FxRarityGlamLeftFade = t < 3.65 ? 1.0 : Math.Max(0.0, (4.10 - t) / 0.45); }
                if (t >= 3.25) { f.FxRarityGlamRight = true; f.FxRarityGlamRightFade = Math.Min(1.0, (t - 3.25) / 0.25) * (t < 5.95 ? 1.0 : Math.Max(0.0, (6.35 - t) / 0.40)); }
            }

            double a1 = BubbleAlpha(t, 1.48, 3.35);
            double a4 = BubbleAlpha(t, 4.55, 6.45);
            if (a4 > 0) { f.VisitorText = "我就知道你会爱上它，亲爱的~"; f.VisitorBubbleOpacity = a4; }
            else if (a1 > 0) { f.VisitorText = "亲爱的，鬃毛吹乱啦，配副星光墨镜才闪耀！"; f.VisitorBubbleOpacity = a1; }

            double a2 = BubbleAlpha(t, 2.15, 3.45);
            double a3 = BubbleAlpha(t, 4.00, 6.40);
            if (a3 > 0) { f.RdText = "嗯……好吧，戴上确实酷上 20%！"; f.RdBubbleOpacity = a3; }
            else if (a2 > 0) { f.RdText = "嘿！别乱碰我的飞行员专属发型！"; f.RdBubbleOpacity = a2; }
        }
    }
}
