using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace RainbowDashDesktop
{
    internal enum SittingKind { None, Sunscreen, Newspaper }
    internal enum IdleStancePreference { Auto, Sunscreen, Newspaper, Standing }

    internal sealed class SittingArt
    {
        public const int FrameCount = 24;
        private readonly Dictionary<SittingKind, BitmapSource[]> clips = new Dictionary<SittingKind, BitmapSource[]>();
        public bool Complete { get; private set; }

        public SittingArt(string assets)
        {
            Complete = true;
            if (String.IsNullOrWhiteSpace(assets)) { Complete = false; return; }
            LoadClip(assets, SittingKind.Sunscreen, "sunscreen");
            LoadClip(assets, SittingKind.Newspaper, "newspaper");
        }

        private void LoadClip(string assets, SittingKind kind, string folderName)
        {
            BitmapSource[] frames = new BitmapSource[FrameCount];
            for (int i = 0; i < FrameCount; i++)
            {
                string file = Path.Combine(assets, "sit", folderName, "frame_" + i.ToString("00", CultureInfo.InvariantCulture) + ".png");
                if (!File.Exists(file)) { Complete = false; continue; }
                try
                {
                    BitmapImage bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.UriSource = new Uri(Path.GetFullPath(file), UriKind.Absolute);
                    bitmap.EndInit();
                    bitmap.Freeze();
                    if (bitmap.PixelWidth != 512 || bitmap.PixelHeight != 512) Complete = false;
                    frames[i] = bitmap;
                }
                catch (Exception ex)
                {
                    if (App.IsFatalRenderFailure(ex)) throw;
                    Complete = false;
                    App.Log("SittingArt " + folderName + " " + i.ToString(CultureInfo.InvariantCulture), ex);
                }
            }
            clips[kind] = frames;
        }

        public bool Has(SittingKind kind)
        {
            BitmapSource[] frames;
            if (!clips.TryGetValue(kind, out frames) || frames == null || frames.Length < FrameCount) return false;
            for (int i = 0; i < frames.Length; i++) if (frames[i] == null) return false;
            return true;
        }

        public BitmapSource Get(SittingKind kind, int frame)
        {
            BitmapSource[] frames;
            if (!clips.TryGetValue(kind, out frames) || frames == null || frames.Length == 0) return null;
            int idx = Math.Max(0, Math.Min(frames.Length - 1, frame));
            return frames[idx];
        }

        public static string FamilyName(SittingKind kind)
        {
            switch (kind)
            {
                case SittingKind.Sunscreen: return "sit:sunscreen";
                case SittingKind.Newspaper: return "sit:newspaper";
                default: return null;
            }
        }
    }

    // Long-stay sitting idle state controller:
    // Unlike a brief 3-second action, Rainbow Dash stays comfortably seated for 65-145s
    // (or indefinitely when pinned via IdleStance), breathing/blinking calmly and periodically
    // playing the full 24-frame sunscreen touch-up or newspaper surprise-and-peek sequence.
    internal sealed class SittingIdleController
    {
        public const long AutoIntervalMinMs = 22000;
        public const long AutoIntervalMaxMs = 44000;
        public const long StayDurationMinMs = 65000;
        public const long StayDurationMaxMs = 145000;
        public const long ManualStayDurationMs = 95000;
        public const long PinnedPatrolGraceMs = 55000;
        public const long SunscreenBeatMs = 3600;
        public const long NewspaperBeatMs = 4000;
        public const long BeatIntervalMinMs = 13000;
        public const long BeatIntervalMaxMs = 22000;
        public const long BlinkIntervalMinMs = 4500;
        public const long BlinkIntervalMaxMs = 7500;

        // Full 24-frame lively acting beats
        private static readonly int[] SunscreenBeatWeights = {
            115, 95, 85, 95, 165, 120, 105, 85,
            95, 165, 115, 85, 125, 110, 110, 85,
            135, 185, 140, 145, 90, 120, 130, 195
        };
        private static readonly int[] NewspaperBeatWeights = {
            150, 120, 90, 90, 145, 120, 115, 85,
            115, 160, 115, 85, 110, 190, 140, 135,
            85, 80, 155, 125, 85, 165, 135, 155
        };

        // Calm seated breathing / blinking loops between lively beats
        private static readonly int[] SunscreenCalmFrames = { 23, 22, 21, 22 };
        private static readonly int[] SunscreenCalmDurationsMs = { 1400, 1050, 1200, 1050 };
        private static readonly int[] NewspaperCalmFrames = { 0, 1 };
        private static readonly int[] NewspaperCalmDurationsMs = { 1550, 1350 };
        private static readonly int[] NewspaperBlinkFrames = { 17, 18, 19, 20 };
        private static readonly int[] NewspaperBlinkDurationsMs = { 65, 165, 85, 70 };

        private readonly Random random;
        private long nextAutoAt = -1;
        private long startedAt;
        private long stayDurationMs;
        private long beatStartedAt = -1;
        private long beatDurationMs;
        private long nextBeatAt = -1;
        private long blinkStartedAt = -1;
        private long nextBlinkAt = -1;
        private SittingKind lastKind = SittingKind.None;

        public SittingKind ActiveKind { get; private set; }
        public bool IsActive { get { return ActiveKind != SittingKind.None; } }
        public bool IsPinned { get; private set; }
        public bool IsManual { get; private set; }
        public bool IsBeatActive { get { return IsActive && beatStartedAt >= 0; } }
        public long StartedAt { get { return startedAt; } }
        public long StayDurationMs { get { return stayDurationMs; } }

        public SittingIdleController() : this(null) { }
        public SittingIdleController(int? seed)
        {
            random = seed.HasValue ? new Random(seed.Value) : new Random();
            ActiveKind = SittingKind.None;
        }

        public static IdleStancePreference ParseStance(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return IdleStancePreference.Auto;
            switch (value.Trim().ToLowerInvariant())
            {
                case "sunscreen": return IdleStancePreference.Sunscreen;
                case "newspaper": return IdleStancePreference.Newspaper;
                case "standing": return IdleStancePreference.Standing;
                default: return IdleStancePreference.Auto;
            }
        }

        public static string StanceKey(IdleStancePreference stance)
        {
            switch (stance)
            {
                case IdleStancePreference.Sunscreen: return "sunscreen";
                case IdleStancePreference.Newspaper: return "newspaper";
                case IdleStancePreference.Standing: return "standing";
                default: return "auto";
            }
        }

        public static SittingKind PinnedKindFor(IdleStancePreference stance)
        {
            if (stance == IdleStancePreference.Sunscreen) return SittingKind.Sunscreen;
            if (stance == IdleStancePreference.Newspaper) return SittingKind.Newspaper;
            return SittingKind.None;
        }

        public void Postpone(long nowMs, long minDelayMs = 15000)
        {
            long now = Math.Max(0, nowMs);
            nextAutoAt = Math.Max(nextAutoAt, now + Math.Max(4000, minDelayMs));
        }

        public void Cancel(long nowMs)
        {
            ActiveKind = SittingKind.None;
            IsPinned = false;
            IsManual = false;
            startedAt = 0;
            stayDurationMs = 0;
            beatStartedAt = -1;
            beatDurationMs = 0;
            nextBeatAt = -1;
            blinkStartedAt = -1;
            nextBlinkAt = -1;
            ScheduleNextAuto(Math.Max(0, nowMs));
        }

        public void Start(SittingKind kind, long nowMs, bool manual, bool pinned = false, long customStayDurationMs = 0)
        {
            if (kind == SittingKind.None) { Cancel(nowMs); return; }
            long now = Math.Max(0, nowMs);
            ActiveKind = kind;
            lastKind = kind;
            IsManual = manual;
            IsPinned = pinned;
            startedAt = now;
            if (pinned)
                stayDurationMs = 0; // Indefinite stay while idle
            else if (customStayDurationMs > 0)
                stayDurationMs = customStayDurationMs;
            else
                stayDurationMs = manual ? ManualStayDurationMs : NextRange(StayDurationMinMs, StayDurationMaxMs);

            // Play one full lively 24-frame performance on entry, then settle into the calm seated loop.
            StartBeat(now);
            blinkStartedAt = -1;
            nextBlinkAt = now + beatDurationMs + NextRange(BlinkIntervalMinMs, BlinkIntervalMaxMs);
        }

        public void UnpinToAutoStay(long nowMs)
        {
            if (!IsActive || !IsPinned) return;
            long now = Math.Max(0, nowMs);
            IsPinned = false;
            stayDurationMs = Math.Max(StayDurationMinMs, (now - startedAt) + NextRange(45000, 90000));
        }

        public bool AllowsPatrolBreak(long nowMs)
        {
            if (!IsActive) return true;
            if (!IsPinned) return false;
            return !IsBeatActive && (Math.Max(0, nowMs) - startedAt) >= PinnedPatrolGraceMs;
        }

        public bool OfferPostWalkSit(long nowMs, bool canStart, IdleStancePreference stance)
        {
            if (!canStart || IsActive || stance == IdleStancePreference.Standing) return false;
            SittingKind pinnedKind = PinnedKindFor(stance);
            if (pinnedKind != SittingKind.None)
            {
                Start(pinnedKind, nowMs, false, true);
                return true;
            }
            if (random.Next(100) >= 55) return false;
            Start(PickNextKind(), nowMs, false, false);
            return true;
        }

        // Returns the newly started SittingKind if a seated idle stay just began.
        public SittingKind Advance(long nowMs, bool eligible, IdleStancePreference stance)
        {
            long now = Math.Max(0, nowMs);
            SittingKind pinnedKind = PinnedKindFor(stance);

            if (IsActive)
            {
                // If user changed stance to another pinned posture, switch cleanly.
                if (pinnedKind != SittingKind.None && ActiveKind != pinnedKind && !IsManual)
                {
                    Start(pinnedKind, now, false, true);
                    return pinnedKind;
                }
                if (pinnedKind != SittingKind.None && ActiveKind == pinnedKind && !IsPinned)
                {
                    IsPinned = true;
                    stayDurationMs = 0;
                }
                if (!IsPinned && stayDurationMs > 0 && now - startedAt >= stayDurationMs)
                {
                    Cancel(now);
                    return SittingKind.None;
                }

                AdvanceSeatedTimeline(now);
                return SittingKind.None;
            }

            if (!eligible || stance == IdleStancePreference.Standing) return SittingKind.None;

            if (pinnedKind != SittingKind.None)
            {
                Start(pinnedKind, now, false, true);
                return pinnedKind;
            }

            if (nextAutoAt < 0)
            {
                ScheduleNextAuto(now);
                return SittingKind.None;
            }
            if (now < nextAutoAt) return SittingKind.None;

            SittingKind chosen = PickNextKind();
            Start(chosen, now, false, false);
            return chosen;
        }

        public int SampleFrame(long nowMs)
        {
            if (!IsActive) return 0;
            long now = Math.Max(0, nowMs);
            AdvanceSeatedTimeline(now);

            if (beatStartedAt >= 0)
            {
                long beatAge = Math.Max(0, now - beatStartedAt);
                int[] weights = ActiveKind == SittingKind.Sunscreen ? SunscreenBeatWeights : NewspaperBeatWeights;
                return SampleWeighted(beatAge, Math.Max(1, beatDurationMs), weights);
            }

            if (ActiveKind == SittingKind.Newspaper && blinkStartedAt >= 0)
            {
                long blinkAge = Math.Max(0, now - blinkStartedAt);
                return SampleSequence(blinkAge, NewspaperBlinkFrames, NewspaperBlinkDurationsMs, false);
            }

            long calmAge = Math.Max(0, now - startedAt);
            if (ActiveKind == SittingKind.Sunscreen)
                return SampleSequence(calmAge, SunscreenCalmFrames, SunscreenCalmDurationsMs, true);
            return SampleSequence(calmAge, NewspaperCalmFrames, NewspaperCalmDurationsMs, true);
        }

        public static string StatusLabel(SittingKind kind)
        {
            switch (kind)
            {
                case SittingKind.Sunscreen: return "墨镜晒太阳";
                case SittingKind.Newspaper: return "坐着看报纸";
                default: return null;
            }
        }

        public static string PickVoiceLine(SittingKind kind, Random rng)
        {
            string[] lines;
            if (kind == SittingKind.Sunscreen)
            {
                lines = new string[] {
                    "抹点防晒，照样酷上 20%！",
                    "今天太阳不错，戴上墨镜歇会儿～",
                    "一直站着太累啦，晒会儿太阳～"
                };
            }
            else if (kind == SittingKind.Newspaper)
            {
                lines = new string[] {
                    "坐下来看会儿小马谷早报～",
                    "嗯？头条居然不是闪电飞马？",
                    "歇会儿爪爪，顺便看看早报～"
                };
            }
            else return null;
            int idx = rng != null ? rng.Next(lines.Length) : 0;
            return lines[idx % lines.Length];
        }

        private void StartBeat(long now)
        {
            beatStartedAt = now;
            beatDurationMs = ActiveKind == SittingKind.Sunscreen ? SunscreenBeatMs : NewspaperBeatMs;
            nextBeatAt = now + beatDurationMs + NextRange(BeatIntervalMinMs, BeatIntervalMaxMs);
            blinkStartedAt = -1;
        }

        private void AdvanceSeatedTimeline(long now)
        {
            if (beatStartedAt >= 0 && now - beatStartedAt >= beatDurationMs)
            {
                beatStartedAt = -1;
                nextBlinkAt = Math.Max(nextBlinkAt, now + NextRange(BlinkIntervalMinMs, BlinkIntervalMaxMs));
            }
            if (beatStartedAt < 0 && nextBeatAt >= 0 && now >= nextBeatAt)
            {
                StartBeat(now);
                return;
            }
            if (ActiveKind == SittingKind.Newspaper && beatStartedAt < 0)
            {
                long blinkTotal = SequenceTotal(NewspaperBlinkDurationsMs);
                if (blinkStartedAt >= 0 && now - blinkStartedAt >= blinkTotal)
                {
                    blinkStartedAt = -1;
                    nextBlinkAt = now + NextRange(BlinkIntervalMinMs, BlinkIntervalMaxMs);
                }
                else if (blinkStartedAt < 0 && nextBlinkAt >= 0 && now >= nextBlinkAt)
                {
                    blinkStartedAt = now;
                }
            }
        }

        private SittingKind PickNextKind()
        {
            if (lastKind == SittingKind.Sunscreen) return SittingKind.Newspaper;
            if (lastKind == SittingKind.Newspaper) return SittingKind.Sunscreen;
            return random.Next(2) == 0 ? SittingKind.Sunscreen : SittingKind.Newspaper;
        }

        private static long SequenceTotal(int[] durations)
        {
            long total = 0;
            for (int i = 0; i < durations.Length; i++) total += durations[i];
            return total;
        }

        private static int SampleSequence(long ageMs, int[] frames, int[] durations, bool loop)
        {
            long total = SequenceTotal(durations);
            if (total <= 0) return frames[0];
            long tick = loop ? (ageMs % total) : Math.Min(total - 1, ageMs);
            for (int i = 0; i < durations.Length; i++)
            {
                if (tick < durations[i]) return frames[i];
                tick -= durations[i];
            }
            return frames[frames.Length - 1];
        }

        private static int SampleWeighted(long ageMs, long totalDurationMs, int[] weights)
        {
            int total = 0;
            for (int i = 0; i < weights.Length; i++) total += weights[i];
            if (total <= 0) return 0;
            double scaled = Math.Min(totalDurationMs, Math.Max(0, ageMs)) * (double)total / totalDurationMs;
            for (int i = 0; i < weights.Length; i++)
            {
                if (scaled < weights[i]) return i;
                scaled -= weights[i];
            }
            return weights.Length - 1;
        }

        private void ScheduleNextAuto(long now)
        { nextAutoAt = now + NextRange(AutoIntervalMinMs, AutoIntervalMaxMs); }

        private long NextRange(long min, long max)
        {
            if (max <= min) return min;
            return min + (long)(random.NextDouble() * (max - min));
        }
    }

    internal sealed partial class PetWindow
    {
        private SittingArt sittingArt;
        private readonly SittingIdleController sittingIdle = new SittingIdleController();
        private SittingKind pendingSittingKind;

        private bool SittingIdleInProgress { get { return sittingIdle.IsActive; } }
        private bool SittingBeatActive { get { return sittingIdle.IsBeatActive; } }

        private string SittingIdleStatusOverride()
        { return sittingIdle.IsActive ? SittingIdleController.StatusLabel(sittingIdle.ActiveKind) : null; }

        private IdleStancePreference CurrentIdleStance()
        { return SittingIdleController.ParseStance(settings.IdleStance); }

        private bool CanAutoSittingIdle()
        {
            IdleStancePreference stance = CurrentIdleStance();
            if (stance == IdleStancePreference.Standing) return false;
            bool pinned = SittingIdleController.PinnedKindFor(stance) != SittingKind.None;
            if (!pinned && !settings.PersonalityActions) return false;
            return sittingArt != null && sittingArt.Complete &&
                !ReduceMotionEnabled && !ReducedMotionActive && !demo && !smokeTest && positioned && IsVisible && !closing &&
                !IsDocked && !dockLeaving && !focus.IsActive && !drag.IsPressed && !MenuIsOpen() &&
                !PatrolInProgress && !Mane5VisitInProgress && !PetTouchInProgress && !enhancedAction.Active && gazeFrame < 0 &&
                rest.CanRunIdleExtras && wakeVisualHoldState == null && EffectiveRestPreview == null &&
                manualState == null && shownState == "idle" && playback.VisualState == "idle" &&
                (lastSnapshot == null || lastSnapshot.ActiveTasks == 0);
        }

        private bool CanKeepSittingIdle()
        {
            return sittingArt != null && sittingArt.Has(sittingIdle.ActiveKind) &&
                !ReduceMotionEnabled && !ReducedMotionActive && positioned && IsVisible && !closing &&
                !IsDocked && !dockLeaving && !focus.IsActive && !drag.IsPressed &&
                !PatrolInProgress && !Mane5VisitInProgress && !PetTouchInProgress && !enhancedAction.Active && gazeFrame < 0 &&
                rest.Stage == RestStage.Awake && wakeVisualHoldState == null && EffectiveRestPreview == null &&
                manualState == null && shownState == "idle" && playback.VisualState == "idle";
        }

        private void StartSittingAction(SittingKind kind, bool manual)
        {
            if (sittingArt == null || !sittingArt.Has(kind)) return;
            long now = interactionClock.ElapsedMilliseconds;
            if (manual)
            {
                UserIntervened();
                if (IsDocked) ExpandDock(false);
                manualRestPreview = null;
                manualState = null;
                manualInteraction = false;
                if (shownState != "idle") ApplyState("idle", false);
                if (rest.Stage != RestStage.Awake)
                {
                    pendingSittingKind = kind;
                    NotifyRestInteraction(RestAttentionKind.Menu);
                    return;
                }
            }
            else if (rest.Stage != RestStage.Awake)
            {
                return;
            }
            pendingSittingKind = SittingKind.None;
            CancelPatrol(now, false, false);
            CancelPetTouch();
            CancelMane5Visit(now, true);
            CancelEnhancedAction(false);
            gaze.Reset(now);
            gazeFrame = -1;
            bool pinned = SittingIdleController.PinnedKindFor(CurrentIdleStance()) == kind;
            sittingIdle.Start(kind, now, manual, pinned);
            if (manual)
            {
                PostponeIdleBehavior(now);
                string line = SittingIdleController.PickVoiceLine(kind, patrolTiming);
                if (!String.IsNullOrEmpty(line))
                    TriggerCustomRainbowCue(RainbowCue.PatrolShowoff, line, now);
            }
            PresentSprite(now);
            UpdateStatusText(lastSnapshot);
            UpdateRenderCadence();
        }

        private void TryStartPendingSittingAction()
        {
            if (pendingSittingKind == SittingKind.None) return;
            SittingKind kind = pendingSittingKind;
            pendingSittingKind = SittingKind.None;
            if (rest.RequestedTaskState == "idle" && shownState == "idle")
                StartSittingAction(kind, true);
        }

        private void CancelSittingIdle(long now)
        {
            pendingSittingKind = SittingKind.None;
            if (!sittingIdle.IsActive) return;
            sittingIdle.Cancel(now);
            restIdle.Reset(now);
            UpdateStatusText(lastSnapshot);
            UpdateRenderCadence();
        }

        private void OfferPostWalkSit(long now)
        {
            if (!CanAutoSittingIdle()) return;
            if (sittingIdle.OfferPostWalkSit(now, true, CurrentIdleStance()))
            {
                MaybeEmitSittingVoiceLine(sittingIdle.ActiveKind, now);
                UpdateStatusText(lastSnapshot);
                UpdateRenderCadence();
            }
        }

        private void AdvanceSittingIdle(long now)
        {
            if (sittingIdle.IsActive && !CanKeepSittingIdle())
            {
                CancelSittingIdle(now);
                return;
            }
            bool wasActive = sittingIdle.IsActive;
            bool wasBeat = sittingIdle.IsBeatActive;
            SittingKind started = sittingIdle.Advance(now, CanAutoSittingIdle(), CurrentIdleStance());
            if (started != SittingKind.None)
            {
                MaybeEmitSittingVoiceLine(started, now);
                UpdateStatusText(lastSnapshot);
                UpdateRenderCadence();
            }
            else if (wasActive != sittingIdle.IsActive || wasBeat != sittingIdle.IsBeatActive)
            {
                if (!sittingIdle.IsActive) restIdle.Reset(now);
                UpdateStatusText(lastSnapshot);
                UpdateRenderCadence();
            }
        }

        private void MaybeEmitSittingVoiceLine(SittingKind kind, long now)
        {
            if (demo || smokeTest) return;
            if (patrolTiming.Next(100) < 35)
            {
                string line = SittingIdleController.PickVoiceLine(kind, patrolTiming);
                if (!String.IsNullOrEmpty(line))
                    TriggerCustomRainbowCue(RainbowCue.PatrolShowoff, line, now);
            }
        }

        private bool TryGetSittingIdleSprite(long now, out BitmapSource source, out string family, out bool mirror, out bool softenCels)
        {
            source = null;
            family = null;
            mirror = false;
            softenCels = false;
            if (!sittingIdle.IsActive || sittingArt == null || !CanKeepSittingIdle()) return false;
            SittingKind kind = sittingIdle.ActiveKind;
            int frame = sittingIdle.SampleFrame(now);
            source = sittingArt.Get(kind, frame);
            if (source == null) return false;
            family = SittingArt.FamilyName(kind);
            mirror = PreferredInwardFacesRight();
            softenCels = false;
            return true;
        }

        private MenuItem BuildIdleStanceMenu()
        {
            MenuItem submenu = new MenuItem {
                Header = "待机姿态",
                ToolTip = "选择云宝待机时的长时间默认状态：自动轮换坐立，或一直坐着晒太阳/看报纸"
            };
            string[][] options = new string[][] {
                new string[] { "auto", "自动轮换（站立 / 墨镜 / 看报）", "在站立待机、坐着戴墨镜晒太阳与坐着看报纸之间自动长时间轮换（每次坐约 1–2.5 分钟）" },
                new string[] { "sunscreen", "常驻 · 戴墨镜晒太阳", "待机时长期坐着戴墨镜晒太阳，隔一会儿补涂防晒并闪镜片反光" },
                new string[] { "newspaper", "常驻 · 坐着看报纸", "待机时长期坐着悠闲翻看《小马谷早报》，偶尔眨眼、抖报与挑眉吃瓜" },
                new string[] { "standing", "仅站立待机", "待机时只保持经典站姿（仍可从“云宝的小动作”手动切换坐姿）" }
            };
            for (int i = 0; i < options.Length; i++)
            {
                string key = options[i][0];
                MenuItem entry = new MenuItem {
                    Header = options[i][1], ToolTip = options[i][2],
                    IsCheckable = true,
                    IsChecked = SittingIdleController.StanceKey(CurrentIdleStance()) == key,
                    Tag = key
                };
                entry.Click += delegate
                {
                    ApplyIdleStanceSelection(key);
                    SyncRangeSubmenuChecks(submenu, key);
                };
                submenu.Items.Add(entry);
            }
            submenu.SubmenuOpened += delegate
            { SyncRangeSubmenuChecks(submenu, SittingIdleController.StanceKey(CurrentIdleStance())); };
            return submenu;
        }

        private void ApplyIdleStanceSelection(string key)
        {
            IdleStancePreference stance = SittingIdleController.ParseStance(key);
            settings.IdleStance = SittingIdleController.StanceKey(stance);
            SaveSettings();
            long now = interactionClock.ElapsedMilliseconds;
            if (stance == IdleStancePreference.Standing)
            {
                CancelSittingIdle(now);
                PresentSprite(now);
                return;
            }
            SittingKind pinned = SittingIdleController.PinnedKindFor(stance);
            if (pinned != SittingKind.None)
            {
                StartSittingAction(pinned, true);
                return;
            }
            // Auto mode: convert pinned stay into normal long stay
            sittingIdle.UnpinToAutoStay(now);
        }

        private void AddSittingActionMenuItems(MenuItem actionsMenu)
        {
            actionsMenu.Items.Add(new Separator());
            MenuItem sunscreen = new MenuItem { Header = "戴墨镜抹防晒霜", ToolTip = "立刻坐下来戴上墨镜抹防晒霜并进入长待机晒太阳状态" };
            sunscreen.Click += delegate { StartSittingAction(SittingKind.Sunscreen, true); };
            MenuItem newspaper = new MenuItem { Header = "坐着看报纸", ToolTip = "立刻坐下来翻看《小马谷早报》并进入长待机看报状态" };
            newspaper.Click += delegate { StartSittingAction(SittingKind.Newspaper, true); };
            actionsMenu.Items.Add(sunscreen);
            actionsMenu.Items.Add(newspaper);
        }
    }
}
