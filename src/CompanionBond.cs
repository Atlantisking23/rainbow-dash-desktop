using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace RainbowDashDesktop
{
    internal enum CompanionTimeSlot
    {
        Morning,
        Afternoon,
        Evening,
        LateNight
    }

    internal enum CompanionProvider
    {
        None,
        Codex,
        Gemini,
        DeepSeek,
        Both
    }

    internal enum CompanionParticleKind
    {
        None,
        BrohoofSparkles,
        PettingHearts,
        CiderBubbles,
        ComplimentStars,
        MilestoneRainbow,
        CloudPuffs
    }

    internal enum CompanionSoundCue
    {
        None,
        TaskCompleted,
        Brohoof,
        Rainboom,
        FocusSprintDone,
        Petting,
        PageTurn
    }

    internal sealed class GreetingScheduler
    {
        public const long LaunchGraceMs = 2500;
        public const uint BriefAwayThresholdMs = 5 * 60 * 1000;
        public const uint LongAwayThresholdMs = 30 * 60 * 1000;
        public const long ReturnCooldownMs = 30 * 60 * 1000;

        private readonly HashSet<CompanionTimeSlot> greetedSlots = new HashSet<CompanionTimeSlot>();
        private string greetedDate = "";
        private long nextReturnGreetingAtMs;
        private long lastNow;

        public static CompanionTimeSlot ResolveTimeSlot(DateTime localTime)
        {
            int hour = localTime.Hour;
            if (hour >= 5 && hour <= 11) return CompanionTimeSlot.Morning;
            if (hour >= 12 && hour <= 17) return CompanionTimeSlot.Afternoon;
            if (hour >= 18 && hour <= 22) return CompanionTimeSlot.Evening;
            return CompanionTimeSlot.LateNight;
        }

        public static RainbowCue CueForTimeSlot(CompanionTimeSlot slot)
        {
            switch (slot)
            {
                case CompanionTimeSlot.Morning: return RainbowCue.GreetingMorning;
                case CompanionTimeSlot.Afternoon: return RainbowCue.GreetingAfternoon;
                case CompanionTimeSlot.Evening: return RainbowCue.GreetingEvening;
                case CompanionTimeSlot.LateNight: return RainbowCue.GreetingLateNight;
                default: return RainbowCue.None;
            }
        }

        public bool TryPeriodGreeting(DateTime localNow, long nowMs, bool enabled, bool quietEligible, out RainbowCue cue)
        {
            long now = Clock(nowMs);
            cue = RainbowCue.None;
            if (!enabled || !quietEligible || now < LaunchGraceMs) return false;

            EnsureDate(localNow);
            CompanionTimeSlot slot = ResolveTimeSlot(localNow);
            if (greetedSlots.Contains(slot)) return false;

            greetedSlots.Add(slot);
            cue = CueForTimeSlot(slot);
            return cue != RainbowCue.None;
        }

        public bool TryReturnGreeting(uint awayMs, DateTime localNow, long nowMs, bool enabled, out RainbowCue cue)
        {
            long now = Clock(nowMs);
            cue = RainbowCue.None;
            if (!enabled || awayMs < BriefAwayThresholdMs || now < nextReturnGreetingAtMs) return false;

            EnsureDate(localNow);
            greetedSlots.Add(ResolveTimeSlot(localNow));
            nextReturnGreetingAtMs = now + ReturnCooldownMs;
            cue = awayMs >= LongAwayThresholdMs ? RainbowCue.ReturnLong : RainbowCue.ReturnBrief;
            return true;
        }

        private void EnsureDate(DateTime localNow)
        {
            string dateKey = localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (greetedDate != dateKey)
            {
                greetedDate = dateKey;
                greetedSlots.Clear();
            }
        }

        private long Clock(long nowMs)
        {
            lastNow = Math.Max(lastNow, Math.Max(0, nowMs));
            return lastNow;
        }
    }

    internal sealed class TaskRitualReaction
    {
        public bool IsNewEvent;
        public bool IsCompleted;
        public bool IsInterrupted;
        public CompanionProvider Provider;
        public int DurationSeconds;
        public bool OpenBrohoofWindow;
        public bool TriggerRainboom;
        public int ConsecutiveFailures;
        public RainbowCue Cue;
        public CompanionSoundCue Sound;
    }

    internal sealed class TaskRitualTracker
    {
        public const long BrohoofWindowMs = 6000;
        public const long FrustrationWindowMs = 15 * 60 * 1000;
        public const int MidTaskCheckInSeconds = 180;
        public const long MidTaskCheckInCooldownMs = 10 * 60 * 1000;

        private readonly Dictionary<CompanionProvider, string> lastEventKeys = new Dictionary<CompanionProvider, string>();
        private long lastNow;
        private long brohoofUntilMs = -1;
        private CompanionProvider brohoofProvider = CompanionProvider.None;
        private int consecutiveFailureCount;
        private long lastFailureAtMs = -1;
        private bool midTaskNotifiedForRun;
        private long nextMidTaskCheckInAtMs;
        private bool quotaLowAlerted;
        private bool seenQuotaBelowHalf;

        public CompanionProvider ActiveBrohoofProvider
        {
            get
            {
                if (brohoofUntilMs < 0 || lastNow >= brohoofUntilMs) return CompanionProvider.None;
                return brohoofProvider;
            }
        }

        public static CompanionProvider ParseProvider(string name)
        {
            if (String.IsNullOrWhiteSpace(name)) return CompanionProvider.None;
            string normalized = name.Trim().ToLowerInvariant();
            if (normalized == "codex") return CompanionProvider.Codex;
            if (normalized == "gemini") return CompanionProvider.Gemini;
            if (normalized == "deepseek") return CompanionProvider.DeepSeek;
            if (normalized == "both") return CompanionProvider.Both;
            return CompanionProvider.None;
        }

        public TaskRitualReaction ObserveTerminalEvent(CompanionProvider provider, string state, string eventKey, int durationSeconds, long nowMs)
        {
            long now = Clock(nowMs);
            if (String.IsNullOrWhiteSpace(state) || String.IsNullOrWhiteSpace(eventKey))
                return new TaskRitualReaction();

            string normalizedState = state.Trim().ToLowerInvariant();
            bool completed = normalizedState == "completed";
            bool failed = normalizedState == "interrupted" || normalizedState == "error";
            if (!completed && !failed) return new TaskRitualReaction();

            string key = eventKey.Trim();
            string previousKey;
            if (lastEventKeys.TryGetValue(provider, out previousKey) && String.Equals(previousKey, key, StringComparison.Ordinal))
                return new TaskRitualReaction();

            lastEventKeys[provider] = key;
            int safeDuration = Math.Max(0, durationSeconds);

            if (completed)
            {
                consecutiveFailureCount = 0;
                lastFailureAtMs = -1;
                brohoofUntilMs = now + BrohoofWindowMs;
                brohoofProvider = provider;

                RainbowCue cue = safeDuration <= 15
                    ? RainbowCue.QuickVictory
                    : safeDuration >= 90
                        ? RainbowCue.BigVictory
                        : RainbowCue.QuickVictory;
                bool triggerRainboom = safeDuration <= 15 || safeDuration >= 90;
                CompanionSoundCue sound = triggerRainboom ? CompanionSoundCue.Rainboom : CompanionSoundCue.TaskCompleted;

                return new TaskRitualReaction
                {
                    IsNewEvent = true,
                    IsCompleted = true,
                    Provider = provider,
                    DurationSeconds = safeDuration,
                    OpenBrohoofWindow = true,
                    TriggerRainboom = triggerRainboom,
                    Cue = cue,
                    Sound = sound
                };
            }

            if (lastFailureAtMs >= 0 && now - lastFailureAtMs <= FrustrationWindowMs)
                consecutiveFailureCount++;
            else
                consecutiveFailureCount = 1;
            lastFailureAtMs = now;

            return new TaskRitualReaction
            {
                IsNewEvent = true,
                IsInterrupted = true,
                Provider = provider,
                DurationSeconds = safeDuration,
                ConsecutiveFailures = consecutiveFailureCount,
                Cue = consecutiveFailureCount >= 2 ? RainbowCue.LoyaltyComfort : RainbowCue.DefiantRetry,
                Sound = CompanionSoundCue.None
            };
        }

        public bool IsBrohoofWindowActive(long nowMs)
        {
            long now = Clock(nowMs);
            if (brohoofUntilMs < 0) return false;
            if (now >= brohoofUntilMs)
            {
                brohoofUntilMs = -1;
                brohoofProvider = CompanionProvider.None;
                return false;
            }
            return true;
        }

        public bool TryConsumeBrohoof(long nowMs)
        {
            if (!IsBrohoofWindowActive(nowMs)) return false;
            brohoofUntilMs = -1;
            brohoofProvider = CompanionProvider.None;
            return true;
        }

        public RainbowCue ObserveActiveTasks(int activeCount, DateTime? oldestStartedUtc, DateTime utcNow, long nowMs)
        {
            long now = Clock(nowMs);
            if (activeCount <= 0)
            {
                midTaskNotifiedForRun = false;
                return RainbowCue.None;
            }

            if (oldestStartedUtc.HasValue &&
                (utcNow - oldestStartedUtc.Value).TotalSeconds >= MidTaskCheckInSeconds &&
                !midTaskNotifiedForRun &&
                now >= nextMidTaskCheckInAtMs)
            {
                midTaskNotifiedForRun = true;
                nextMidTaskCheckInAtMs = now + MidTaskCheckInCooldownMs;
                return RainbowCue.MidTaskCheckIn;
            }

            return RainbowCue.None;
        }

        public RainbowCue ObserveQuota(double? fiveHourRemaining, long nowMs)
        {
            Clock(nowMs);
            if (!fiveHourRemaining.HasValue || Double.IsNaN(fiveHourRemaining.Value) || Double.IsInfinity(fiveHourRemaining.Value))
                return RainbowCue.None;

            double remaining = Clamp(fiveHourRemaining.Value, 0.0, 100.0);
            if (remaining < 50.0) seenQuotaBelowHalf = true;

            if (remaining <= 15.0 && !quotaLowAlerted)
            {
                quotaLowAlerted = true;
                return RainbowCue.QuotaLow;
            }

            if (remaining >= 30.0)
                quotaLowAlerted = false;

            if (remaining >= 95.0 && seenQuotaBelowHalf)
            {
                seenQuotaBelowHalf = false;
                return RainbowCue.QuotaFull;
            }

            return RainbowCue.None;
        }

        public static string QuotaFlavorLine(double? fiveHourRemaining, double? weekRemaining)
        {
            double? fiveH = SanitizePercent(fiveHourRemaining);
            double? week = SanitizePercent(weekRemaining);
            if (!fiveH.HasValue && !week.HasValue)
                return "额度还在云端同步中，先照常起飞！";

            if ((fiveH.HasValue && fiveH.Value <= 15.0) || (week.HasValue && week.Value <= 15.0))
                return "能量条快见底了，留点体力给硬仗！";

            if ((fiveH.HasValue && fiveH.Value >= 90.0 && (!week.HasValue || week.Value >= 90.0)) ||
                (!fiveH.HasValue && week.HasValue && week.Value >= 90.0))
                return "额度几乎满格，随时都能全速起飞！";

            if ((fiveH.HasValue && fiveH.Value < 40.0) || (week.HasValue && week.Value < 40.0))
                return "余量过半以下啦，稳着飞照样酷！";

            return "能量充足，这波节奏稳得很！";
        }

        private static double? SanitizePercent(double? value)
        {
            if (!value.HasValue || Double.IsNaN(value.Value) || Double.IsInfinity(value.Value))
                return null;
            return Clamp(value.Value, 0.0, 100.0);
        }

        private static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        private long Clock(long nowMs)
        {
            lastNow = Math.Max(lastNow, Math.Max(0, nowMs));
            return lastNow;
        }
    }

    internal sealed class HeadPetTracker
    {
        public const long WindowMs = 1600;
        public const long GapResetMs = 900;
        public const long CooldownMs = 5500;
        public const int MinReversals = 2;
        public const double MinTravelDip = 85.0;
        public const double DirectionThresholdDip = 6.0;

        private struct StrokeStep
        {
            public long TimeMs;
            public double Distance;
            public bool Reversal;
        }

        private readonly List<StrokeStep> steps = new List<StrokeStep>();
        private bool hasLast;
        private double lastX;
        private double lastY;
        private double extremeX;
        private int direction;
        private long lastSampleAtMs = -1;
        private long cooldownUntilMs;
        private long lastNow;

        public bool Sample(bool overHead, double x, double y, long nowMs)
        {
            long now = Clock(nowMs);
            if (!overHead || Double.IsNaN(x) || Double.IsInfinity(x) || Double.IsNaN(y) || Double.IsInfinity(y))
            {
                ResetStroke();
                return false;
            }

            if (now < cooldownUntilMs)
            {
                ResetStroke();
                return false;
            }

            if (!hasLast || (lastSampleAtMs >= 0 && now - lastSampleAtMs > GapResetMs))
            {
                ResetStroke();
                hasLast = true;
                lastX = x;
                lastY = y;
                extremeX = x;
                lastSampleAtMs = now;
                return false;
            }

            double dx = x - lastX;
            double dy = y - lastY;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            lastX = x;
            lastY = y;
            lastSampleAtMs = now;

            bool reversal = false;
            if (direction == 0)
            {
                if (x - extremeX >= DirectionThresholdDip)
                {
                    direction = 1;
                    extremeX = x;
                }
                else if (extremeX - x >= DirectionThresholdDip)
                {
                    direction = -1;
                    extremeX = x;
                }
            }
            else if (direction > 0)
            {
                if (x > extremeX)
                    extremeX = x;
                else if (extremeX - x >= DirectionThresholdDip)
                {
                    direction = -1;
                    extremeX = x;
                    reversal = true;
                }
            }
            else
            {
                if (x < extremeX)
                    extremeX = x;
                else if (x - extremeX >= DirectionThresholdDip)
                {
                    direction = 1;
                    extremeX = x;
                    reversal = true;
                }
            }

            if (dist > 0.0 || reversal)
                steps.Add(new StrokeStep { TimeMs = now, Distance = dist, Reversal = reversal });

            PruneSteps(now);

            double accumulatedTravel = 0.0;
            int reversals = 0;
            for (int i = 0; i < steps.Count; i++)
            {
                accumulatedTravel += steps[i].Distance;
                if (steps[i].Reversal) reversals++;
            }

            if (reversals >= MinReversals && accumulatedTravel >= MinTravelDip && now >= cooldownUntilMs)
            {
                cooldownUntilMs = now + CooldownMs;
                ResetStroke();
                return true;
            }

            return false;
        }

        public void Reset()
        {
            ResetStroke();
        }

        private void ResetStroke()
        {
            steps.Clear();
            hasLast = false;
            direction = 0;
            lastSampleAtMs = -1;
        }

        private void PruneSteps(long now)
        {
            int removeCount = 0;
            while (removeCount < steps.Count && now - steps[removeCount].TimeMs > WindowMs)
                removeCount++;
            if (removeCount > 0)
                steps.RemoveRange(0, removeCount);
        }

        private long Clock(long nowMs)
        {
            lastNow = Math.Max(lastNow, Math.Max(0, nowMs));
            return lastNow;
        }
    }

    internal sealed class BreakReminderController
    {
        public const uint RestResetIdleMs = 4 * 60 * 1000;
        public const long MaxTickDeltaMs = 5000;
        private const uint ActiveIdleCeilingMs = 60 * 1000;

        private long lastNow;
        private long lastSampleAtMs = -1;
        private long activeMs;

        public int Sample(uint idleMs, long nowMs, int intervalMinutes, bool suppressNow)
        {
            long now = Clock(nowMs);
            long dt = lastSampleAtMs >= 0 ? Math.Min(MaxTickDeltaMs, Math.Max(0, now - lastSampleAtMs)) : 0;
            lastSampleAtMs = now;

            if (intervalMinutes <= 0 || idleMs >= RestResetIdleMs)
            {
                activeMs = 0;
                return 0;
            }

            if (idleMs < ActiveIdleCeilingMs)
                activeMs += dt;

            long thresholdMs = (long)intervalMinutes * 60000L;
            if (activeMs >= thresholdMs && !suppressNow)
            {
                int elapsedMinutes = (int)(activeMs / 60000L);
                activeMs = 0;
                return elapsedMinutes;
            }

            return 0;
        }

        public long ActiveMinutes(long nowMs)
        {
            Clock(nowMs);
            return activeMs / 60000L;
        }

        public void Reset()
        {
            activeMs = 0;
            lastSampleAtMs = -1;
        }

        private long Clock(long nowMs)
        {
            lastNow = Math.Max(lastNow, Math.Max(0, nowMs));
            return lastNow;
        }
    }

    internal sealed class FocusSprintController
    {
        private long lastNow;

        public bool IsRunning { get; private set; }
        public int DurationMinutes { get; private set; }
        public long EndsAtMs { get; private set; }

        public void Start(int minutes, long nowMs)
        {
            long now = Clock(nowMs);
            int clamped = Math.Max(1, Math.Min(180, minutes));
            IsRunning = true;
            DurationMinutes = clamped;
            EndsAtMs = now + (long)clamped * 60000L;
        }

        public void Cancel()
        {
            IsRunning = false;
            DurationMinutes = 0;
            EndsAtMs = 0;
        }

        public bool Advance(long nowMs)
        {
            long now = Clock(nowMs);
            if (!IsRunning || now < EndsAtMs) return false;
            IsRunning = false;
            EndsAtMs = 0;
            return true;
        }

        public int RemainingSeconds(long nowMs)
        {
            long now = Clock(nowMs);
            if (!IsRunning) return 0;
            long remainingMs = Math.Max(0, EndsAtMs - now);
            return (int)((remainingMs + 999L) / 1000L);
        }

        public string FormatStatusLabel(long nowMs)
        {
            if (!IsRunning) return "";
            int remainingSeconds = RemainingSeconds(nowMs);
            int minutes = remainingSeconds / 60;
            int seconds = remainingSeconds % 60;
            return String.Format(CultureInfo.InvariantCulture, "专注 {0:00}:{1:00}", minutes, seconds);
        }

        private long Clock(long nowMs)
        {
            lastNow = Math.Max(lastNow, Math.Max(0, nowMs));
            return lastNow;
        }
    }

    internal sealed class CompanionMilestone
    {
        public readonly string Id;
        public readonly string Title;
        public readonly string Description;

        public CompanionMilestone(string id, string title, string description)
        {
            Id = id ?? "";
            Title = title ?? "";
            Description = description ?? "";
        }
    }

    internal static class CompanionMilestoneCatalog
    {
        private sealed class MilestoneRule
        {
            public readonly CompanionMilestone Milestone;
            public readonly Func<CompanionMemory, bool> IsMet;

            public MilestoneRule(string id, string title, string description, Func<CompanionMemory, bool> isMet)
            {
                Milestone = new CompanionMilestone(id, title, description);
                IsMet = isMet;
            }
        }

        private static readonly MilestoneRule[] Rules = new MilestoneRule[]
        {
            new MilestoneRule("first_partner", "初遇搭档", "和云宝一起完成第 1 个任务",
                delegate(CompanionMemory m) { return m.TotalTasksCompleted >= 1; }),
            new MilestoneRule("dual_engine_ace", "双擎王牌", "在 Codex、Gemini、DeepSeek 中体验任意双引擎任务",
                delegate(CompanionMemory m) { return ((m.CodexTasksCompleted >= 1 ? 1 : 0) + (m.GeminiTasksCompleted >= 1 ? 1 : 0) + (m.DeepSeekTasksCompleted >= 1 ? 1 : 0)) >= 2; }),
            new MilestoneRule("triple_engine_master", "三擎全能王", "同时驾驭 Codex、Gemini 与 DeepSeek 三线任务",
                delegate(CompanionMemory m) { return m.CodexTasksCompleted >= 1 && m.GeminiTasksCompleted >= 1 && m.DeepSeekTasksCompleted >= 1; }),
            new MilestoneRule("brohoof_buddy", "碰蹄铁哥们", "和云宝累计碰蹄 3 次",
                delegate(CompanionMemory m) { return m.TotalBrohoofs >= 3; }),
            new MilestoneRule("focus_flyer", "专注飞马", "完成 1 次专注冲刺",
                delegate(CompanionMemory m) { return m.TotalFocusSprints >= 1; }),
            new MilestoneRule("sonic_rookie", "音速新星", "累计完成 10 个任务",
                delegate(CompanionMemory m) { return m.TotalTasksCompleted >= 10; }),
            new MilestoneRule("wonderbolt_reserve", "闪电飞马预备役", "累计完成 50 个任务",
                delegate(CompanionMemory m) { return m.TotalTasksCompleted >= 50; }),
            new MilestoneRule("rainbow_legend", "彩虹音爆传奇", "累计完成 100 个任务",
                delegate(CompanionMemory m) { return m.TotalTasksCompleted >= 100; })
        };

        private static readonly ReadOnlyCollection<CompanionMilestone> AllMilestones = BuildAll();

        public static IList<CompanionMilestone> All
        {
            get { return AllMilestones; }
        }

        public static CompanionMilestone Find(string id)
        {
            if (String.IsNullOrWhiteSpace(id)) return null;
            string trimmed = id.Trim();
            for (int i = 0; i < Rules.Length; i++)
            {
                if (String.Equals(Rules[i].Milestone.Id, trimmed, StringComparison.OrdinalIgnoreCase))
                    return Rules[i].Milestone;
            }
            return null;
        }

        public static List<CompanionMilestone> EvaluateNewUnlocks(CompanionMemory memory)
        {
            List<CompanionMilestone> unlocked = new List<CompanionMilestone>();
            if (memory == null) return unlocked;
            if (memory.UnlockedMilestones == null) memory.UnlockedMilestones = new List<string>();

            for (int i = 0; i < Rules.Length; i++)
            {
                MilestoneRule rule = Rules[i];
                if (!memory.HasMilestone(rule.Milestone.Id) && rule.IsMet(memory))
                {
                    memory.UnlockedMilestones.Add(rule.Milestone.Id);
                    unlocked.Add(rule.Milestone);
                }
            }
            return unlocked;
        }

        private static ReadOnlyCollection<CompanionMilestone> BuildAll()
        {
            List<CompanionMilestone> list = new List<CompanionMilestone>(Rules.Length);
            for (int i = 0; i < Rules.Length; i++)
                list.Add(Rules[i].Milestone);
            return new ReadOnlyCollection<CompanionMilestone>(list);
        }
    }

    public class CompanionMemory
    {
        public string FirstMetDate = "";
        public string LastActiveDate = "";
        public int ActiveDays;

        public int TotalTasksCompleted;
        public int CodexTasksCompleted;
        public int GeminiTasksCompleted;
        public int DeepSeekTasksCompleted;
        public int LongestTaskSeconds;

        public int TotalBrohoofs;
        public int TotalHeadPets;
        public int TotalFocusSprints;
        public int TotalCiderTreats;
        public int TotalCompliments;

        public string TodayDate = "";
        public int TodayTasksCompleted;
        public int TodayCodexTasks;
        public int TodayGeminiTasks;
        public int TodayDeepSeekTasks;
        public int TodayLongestTaskSeconds;
        public int TodayBrohoofs;
        public int TodayHeadPets;
        public int TodayFocusSprints;

        public List<string> UnlockedMilestones = new List<string>();

        public CompanionMemory() { }

        public void EnsureToday(DateTime localNow)
        {
            if (UnlockedMilestones == null)
                UnlockedMilestones = new List<string>();

            string today = FormatDate(localNow);
            if (!IsValidDateString(FirstMetDate))
                FirstMetDate = today;

            if (TodayDate != today)
            {
                TodayDate = today;
                TodayTasksCompleted = 0;
                TodayCodexTasks = 0;
                TodayGeminiTasks = 0;
                TodayDeepSeekTasks = 0;
                TodayLongestTaskSeconds = 0;
                TodayBrohoofs = 0;
                TodayHeadPets = 0;
                TodayFocusSprints = 0;
            }

            if (LastActiveDate != today)
            {
                LastActiveDate = today;
                ActiveDays = Math.Max(1, ActiveDays + 1);
            }
            else if (ActiveDays <= 0)
            {
                ActiveDays = 1;
            }
        }

        internal List<CompanionMilestone> RecordTaskCompleted(CompanionProvider provider, int durationSeconds, DateTime localNow)
        {
            EnsureToday(localNow);
            int safeDuration = Math.Max(0, durationSeconds);

            TotalTasksCompleted++;
            TodayTasksCompleted++;

            if (provider == CompanionProvider.Codex)
            {
                CodexTasksCompleted++;
                TodayCodexTasks++;
            }
            else if (provider == CompanionProvider.Gemini)
            {
                GeminiTasksCompleted++;
                TodayGeminiTasks++;
            }
            else if (provider == CompanionProvider.DeepSeek)
            {
                DeepSeekTasksCompleted++;
                TodayDeepSeekTasks++;
            }
            else if (provider == CompanionProvider.Both)
            {
                CodexTasksCompleted++;
                TodayCodexTasks++;
                GeminiTasksCompleted++;
                TodayGeminiTasks++;
            }

            if (safeDuration > LongestTaskSeconds) LongestTaskSeconds = safeDuration;
            if (safeDuration > TodayLongestTaskSeconds) TodayLongestTaskSeconds = safeDuration;

            return CompanionMilestoneCatalog.EvaluateNewUnlocks(this);
        }

        internal List<CompanionMilestone> RecordBrohoof(DateTime localNow)
        {
            EnsureToday(localNow);
            TotalBrohoofs++;
            TodayBrohoofs++;
            return CompanionMilestoneCatalog.EvaluateNewUnlocks(this);
        }

        internal List<CompanionMilestone> RecordHeadPet(DateTime localNow)
        {
            EnsureToday(localNow);
            TotalHeadPets++;
            TodayHeadPets++;
            return CompanionMilestoneCatalog.EvaluateNewUnlocks(this);
        }

        internal List<CompanionMilestone> RecordFocusSprint(DateTime localNow)
        {
            EnsureToday(localNow);
            TotalFocusSprints++;
            TodayFocusSprints++;
            return CompanionMilestoneCatalog.EvaluateNewUnlocks(this);
        }

        internal List<CompanionMilestone> RecordCider(DateTime localNow)
        {
            EnsureToday(localNow);
            TotalCiderTreats++;
            return CompanionMilestoneCatalog.EvaluateNewUnlocks(this);
        }

        internal List<CompanionMilestone> RecordCompliment(DateTime localNow)
        {
            EnsureToday(localNow);
            TotalCompliments++;
            return CompanionMilestoneCatalog.EvaluateNewUnlocks(this);
        }

        public bool HasMilestone(string id)
        {
            if (String.IsNullOrWhiteSpace(id) || UnlockedMilestones == null) return false;
            string trimmed = id.Trim();
            for (int i = 0; i < UnlockedMilestones.Count; i++)
            {
                if (String.Equals(UnlockedMilestones[i], trimmed, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public int PartnerDays(DateTime localNow)
        {
            DateTime firstMet;
            if (TryParseDate(FirstMetDate, out firstMet))
            {
                int span = (localNow.Date - firstMet.Date).Days + 1;
                return Math.Max(1, Math.Max(ActiveDays, span));
            }
            return Math.Max(1, ActiveDays);
        }

        public string BuildDailyWrapUp(DateTime localNow)
        {
            string today = FormatDate(localNow);
            bool sameDay = String.Equals(TodayDate, today, StringComparison.Ordinal);
            int tasks = sameDay ? Math.Max(0, TodayTasksCompleted) : 0;
            int codex = sameDay ? Math.Max(0, TodayCodexTasks) : 0;
            int gemini = sameDay ? Math.Max(0, TodayGeminiTasks) : 0;
            int deepseek = sameDay ? Math.Max(0, TodayDeepSeekTasks) : 0;
            int longest = sameDay ? Math.Max(0, TodayLongestTaskSeconds) : 0;
            int brohoofs = sameDay ? Math.Max(0, TodayBrohoofs) : 0;
            int sprints = sameDay ? Math.Max(0, TodayFocusSprints) : 0;
            int pets = sameDay ? Math.Max(0, TodayHeadPets) : 0;
            int days = PartnerDays(localNow);

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "相伴第 {0} 天！", days);

            if (tasks > 0)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, "今天并肩拿下 {0} 个任务", tasks);
                List<string> providerParts = new List<string>(3);
                if (codex > 0) providerParts.Add(String.Format(CultureInfo.InvariantCulture, "Codex {0}", codex));
                if (gemini > 0) providerParts.Add(String.Format(CultureInfo.InvariantCulture, "Gemini {0}", gemini));
                if (deepseek > 0) providerParts.Add(String.Format(CultureInfo.InvariantCulture, "DeepSeek {0}", deepseek));
                if (providerParts.Count > 0)
                    sb.AppendFormat(CultureInfo.InvariantCulture, "（{0}）", String.Join(" / ", providerParts.ToArray()));

                if (longest >= 60)
                    sb.AppendFormat(CultureInfo.InvariantCulture, "，最长冲刺 {0} 分 {1} 秒", longest / 60, longest % 60);
                else if (longest > 0)
                    sb.AppendFormat(CultureInfo.InvariantCulture, "，最长任务 {0} 秒", longest);
            }
            else
            {
                sb.Append("今天节奏轻松自在，我一直在云端陪你待命");
            }

            if (sprints > 0)
                sb.AppendFormat(CultureInfo.InvariantCulture, "，完成 {0} 轮专注冲刺", sprints);
            if (brohoofs > 0)
                sb.AppendFormat(CultureInfo.InvariantCulture, "，碰蹄 {0} 次", brohoofs);
            if (pets > 0)
                sb.AppendFormat(CultureInfo.InvariantCulture, "，顺毛 {0} 次", pets);

            sb.Append(tasks > 0 ? "，今天也是酷上 20% 的好搭档！" : "，随时准备一起全速起飞！");
            return sb.ToString();
        }

        internal void Sanitize(DateTime localNow)
        {
            ActiveDays = Math.Max(0, ActiveDays);
            TotalTasksCompleted = Math.Max(0, TotalTasksCompleted);
            CodexTasksCompleted = Math.Max(0, CodexTasksCompleted);
            GeminiTasksCompleted = Math.Max(0, GeminiTasksCompleted);
            DeepSeekTasksCompleted = Math.Max(0, DeepSeekTasksCompleted);
            LongestTaskSeconds = Math.Max(0, LongestTaskSeconds);

            TotalBrohoofs = Math.Max(0, TotalBrohoofs);
            TotalHeadPets = Math.Max(0, TotalHeadPets);
            TotalFocusSprints = Math.Max(0, TotalFocusSprints);
            TotalCiderTreats = Math.Max(0, TotalCiderTreats);
            TotalCompliments = Math.Max(0, TotalCompliments);

            TodayTasksCompleted = Math.Max(0, TodayTasksCompleted);
            TodayCodexTasks = Math.Max(0, TodayCodexTasks);
            TodayGeminiTasks = Math.Max(0, TodayGeminiTasks);
            TodayDeepSeekTasks = Math.Max(0, TodayDeepSeekTasks);
            TodayLongestTaskSeconds = Math.Max(0, TodayLongestTaskSeconds);
            TodayBrohoofs = Math.Max(0, TodayBrohoofs);
            TodayHeadPets = Math.Max(0, TodayHeadPets);
            TodayFocusSprints = Math.Max(0, TodayFocusSprints);

            TotalTasksCompleted = Math.Max(TotalTasksCompleted, Math.Max(CodexTasksCompleted, Math.Max(GeminiTasksCompleted, DeepSeekTasksCompleted)));
            TodayTasksCompleted = Math.Max(TodayTasksCompleted, Math.Max(TodayCodexTasks, Math.Max(TodayGeminiTasks, TodayDeepSeekTasks)));
            LongestTaskSeconds = Math.Max(LongestTaskSeconds, TodayLongestTaskSeconds);

            if (!IsValidDateString(FirstMetDate)) FirstMetDate = "";
            if (!IsValidDateString(LastActiveDate)) LastActiveDate = "";
            if (!IsValidDateString(TodayDate)) TodayDate = "";

            List<string> deduped = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (UnlockedMilestones != null)
            {
                for (int i = 0; i < UnlockedMilestones.Count; i++)
                {
                    string raw = UnlockedMilestones[i];
                    if (String.IsNullOrWhiteSpace(raw)) continue;
                    string cleaned = raw.Trim();
                    if (seen.Add(cleaned))
                        deduped.Add(cleaned);
                }
            }
            UnlockedMilestones = deduped;

            EnsureToday(localNow);
            CompanionMilestoneCatalog.EvaluateNewUnlocks(this);
        }

        private static string FormatDate(DateTime localNow)
        {
            return localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        private static bool IsValidDateString(string value)
        {
            DateTime parsed;
            return TryParseDate(value, out parsed);
        }

        private static bool TryParseDate(string value, out DateTime parsed)
        {
            parsed = DateTime.MinValue;
            if (String.IsNullOrWhiteSpace(value)) return false;
            return DateTime.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed);
        }
    }

    internal sealed class CompanionMemoryStore
    {
        private readonly string filePath;
        private readonly bool persistenceEnabled;

        public string FilePath { get { return filePath; } }
        public bool PersistenceEnabled { get { return persistenceEnabled; } }

        public CompanionMemoryStore(string filePath, bool persistenceEnabled)
        {
            this.filePath = filePath ?? "";
            this.persistenceEnabled = persistenceEnabled;
        }

        public CompanionMemory Load(DateTime localNow)
        {
            CompanionMemory memory = null;
            if (persistenceEnabled && !String.IsNullOrWhiteSpace(filePath))
            {
                try
                {
                    if (File.Exists(filePath))
                    {
                        string raw = File.ReadAllText(filePath, Encoding.UTF8);
                        if (!String.IsNullOrWhiteSpace(raw))
                            memory = new JavaScriptSerializer().Deserialize<CompanionMemory>(raw);
                    }
                }
                catch (IOException) { memory = null; }
                catch (UnauthorizedAccessException) { memory = null; }
                catch (ArgumentException) { memory = null; }
                catch (InvalidOperationException) { memory = null; }
                catch (NotSupportedException) { memory = null; }
                catch (System.Security.SecurityException) { memory = null; }
            }

            if (memory == null)
                memory = new CompanionMemory();

            memory.Sanitize(localNow);
            return memory;
        }

        public bool TrySave(CompanionMemory memory, out Exception error)
        {
            error = null;
            if (!persistenceEnabled)
                return true;
            if (memory == null)
            {
                error = new ArgumentNullException("memory");
                return false;
            }
            if (String.IsNullOrWhiteSpace(filePath))
            {
                error = new ArgumentException("Companion memory file path is empty.");
                return false;
            }

            string tempPath = null;
            try
            {
                string directory = Path.GetDirectoryName(filePath);
                if (!String.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                string json = new JavaScriptSerializer().Serialize(memory);
                tempPath = filePath + ".tmp." + Guid.NewGuid().ToString("N");
                File.WriteAllText(tempPath, json, new UTF8Encoding(false));

                if (File.Exists(filePath))
                {
                    try
                    {
                        File.Replace(tempPath, filePath, null, true);
                        tempPath = null;
                    }
                    catch (IOException)
                    {
                        File.Copy(tempPath, filePath, true);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        File.Copy(tempPath, filePath, true);
                    }
                    catch (NotSupportedException)
                    {
                        File.Copy(tempPath, filePath, true);
                    }
                }
                else
                {
                    File.Move(tempPath, filePath);
                    tempPath = null;
                }
                return true;
            }
            catch (IOException ex) { error = ex; return false; }
            catch (UnauthorizedAccessException ex) { error = ex; return false; }
            catch (ArgumentException ex) { error = ex; return false; }
            catch (NotSupportedException ex) { error = ex; return false; }
            catch (InvalidOperationException ex) { error = ex; return false; }
            catch (System.Security.SecurityException ex) { error = ex; return false; }
            finally
            {
                if (!String.IsNullOrEmpty(tempPath))
                {
                    try
                    {
                        if (File.Exists(tempPath)) File.Delete(tempPath);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }
    }
}
