using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Shapes = System.Windows.Shapes;
using RainbowDashDesktop;

internal static class CompanionBondTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        checks++;
    }

    private static object Field(object owner, string name)
    {
        return owner.GetType().GetField(name, Hidden).GetValue(owner);
    }

    private static object Call(object owner, string name, params object[] args)
    {
        return owner.GetType().GetMethods(Hidden)
            .First(m => m.Name == name && m.GetParameters().Length == args.Length)
            .Invoke(owner, args);
    }

    private static void TestGreetingScheduler()
    {
        Check(GreetingScheduler.ResolveTimeSlot(new DateTime(2026, 11, 29, 8, 0, 0)) == CompanionTimeSlot.Morning,
            "08:00 resolves to Morning slot.");
        Check(GreetingScheduler.ResolveTimeSlot(new DateTime(2026, 11, 29, 14, 30, 0)) == CompanionTimeSlot.Afternoon,
            "14:30 resolves to Afternoon slot.");
        Check(GreetingScheduler.ResolveTimeSlot(new DateTime(2026, 11, 29, 20, 15, 0)) == CompanionTimeSlot.Evening,
            "20:15 resolves to Evening slot.");
        Check(GreetingScheduler.ResolveTimeSlot(new DateTime(2026, 11, 29, 23, 45, 0)) == CompanionTimeSlot.LateNight,
            "23:45 resolves to LateNight slot.");
        Check(GreetingScheduler.ResolveTimeSlot(new DateTime(2026, 11, 30, 2, 0, 0)) == CompanionTimeSlot.LateNight,
            "02:00 resolves to LateNight slot.");

        GreetingScheduler scheduler = new GreetingScheduler();
        RainbowCue cue;
        DateTime morning = new DateTime(2026, 11, 29, 9, 0, 0);
        Check(!scheduler.TryPeriodGreeting(morning, 2499, true, true, out cue) && cue == RainbowCue.None,
            "Period greeting waits for launch grace period.");
        Check(!scheduler.TryPeriodGreeting(morning, 3000, false, true, out cue),
            "Disabled greeting scheduler suppresses period greeting.");
        Check(!scheduler.TryPeriodGreeting(morning, 3000, true, false, out cue),
            "Non-quiet state suppresses period greeting.");
        Check(scheduler.TryPeriodGreeting(morning, 3000, true, true, out cue) && cue == RainbowCue.GreetingMorning,
            "Eligible morning quiet state emits GreetingMorning.");
        Check(!scheduler.TryPeriodGreeting(morning.AddMinutes(30), 10000, true, true, out cue),
            "Same time slot does not greet twice in one day.");

        DateTime afternoon = new DateTime(2026, 11, 29, 13, 0, 0);
        Check(scheduler.TryPeriodGreeting(afternoon, 20000, true, true, out cue) && cue == RainbowCue.GreetingAfternoon,
            "Transitioning into afternoon slot allows afternoon greeting.");

        DateTime evening = new DateTime(2026, 11, 29, 19, 0, 0);
        Check(!scheduler.TryReturnGreeting(GreetingScheduler.BriefAwayThresholdMs - 1, evening, 30000, true, out cue),
            "Away time under 5 minutes does not trigger return greeting.");
        Check(scheduler.TryReturnGreeting(GreetingScheduler.BriefAwayThresholdMs, evening, 30000, true, out cue) && cue == RainbowCue.ReturnBrief,
            "5-to-29-minute away time emits ReturnBrief.");
        Check(!scheduler.TryPeriodGreeting(evening, 35000, true, true, out cue),
            "Return greeting marks current time slot to avoid back-to-back period greeting.");
        Check(!scheduler.TryReturnGreeting(GreetingScheduler.LongAwayThresholdMs, evening, 30000 + GreetingScheduler.ReturnCooldownMs - 1, true, out cue),
            "Return greeting enforces 30-minute cooldown.");

        long afterCooldown = 30000 + GreetingScheduler.ReturnCooldownMs;
        Check(scheduler.TryReturnGreeting(GreetingScheduler.LongAwayThresholdMs, evening.AddHours(1), afterCooldown, true, out cue) && cue == RainbowCue.ReturnLong,
            "30+ minute away time emits ReturnLong after cooldown.");

        DateTime nextDayMorning = new DateTime(2026, 11, 30, 8, 30, 0);
        Check(scheduler.TryPeriodGreeting(nextDayMorning, afterCooldown + 5000, true, true, out cue) && cue == RainbowCue.GreetingMorning,
            "Next local calendar day resets greeted time slots.");
    }

    private static void TestTaskRitualTrackerParity()
    {
        Check(TaskRitualTracker.ParseProvider("codex") == CompanionProvider.Codex &&
            TaskRitualTracker.ParseProvider("Gemini") == CompanionProvider.Gemini &&
            TaskRitualTracker.ParseProvider("deepseek") == CompanionProvider.DeepSeek &&
            TaskRitualTracker.ParseProvider(" DeepSeek ") == CompanionProvider.DeepSeek &&
            TaskRitualTracker.ParseProvider("both") == CompanionProvider.Both &&
            TaskRitualTracker.ParseProvider("") == CompanionProvider.None,
            "ParseProvider maps Codex, Gemini, DeepSeek, Both, and empty cleanly.");

        TaskRitualTracker tracker = new TaskRitualTracker();

        TaskRitualReaction codexQuick = tracker.ObserveTerminalEvent(CompanionProvider.Codex, "completed", "codex:1:100", 12, 1000);
        Check(codexQuick.IsNewEvent && codexQuick.IsCompleted && codexQuick.Provider == CompanionProvider.Codex &&
            codexQuick.Cue == RainbowCue.QuickVictory && codexQuick.TriggerRainboom &&
            codexQuick.Sound == CompanionSoundCue.Rainboom && codexQuick.OpenBrohoofWindow,
            "Quick Codex completion triggers QuickVictory + Rainboom + brohoof window.");
        Check(tracker.ActiveBrohoofProvider == CompanionProvider.Codex && tracker.IsBrohoofWindowActive(6999),
            "Brohoof window stays active for 6000ms for Codex.");

        TaskRitualReaction codexDup = tracker.ObserveTerminalEvent(CompanionProvider.Codex, "completed", "codex:1:100", 12, 1200);
        Check(!codexDup.IsNewEvent, "Duplicate Codex event key is deduplicated.");

        TaskRitualReaction geminiMid = tracker.ObserveTerminalEvent(CompanionProvider.Gemini, "completed", "gemini:1:100", 40, 1200);
        Check(geminiMid.IsNewEvent && geminiMid.IsCompleted && geminiMid.Provider == CompanionProvider.Gemini &&
            geminiMid.Cue == RainbowCue.QuickVictory && !geminiMid.TriggerRainboom &&
            geminiMid.Sound == CompanionSoundCue.TaskCompleted && geminiMid.OpenBrohoofWindow,
            "Simultaneous Gemini completion is processed symmetrically without masking by Codex.");
        Check(tracker.ActiveBrohoofProvider == CompanionProvider.Gemini,
            "Brohoof provider tracks latest completing provider symmetrically.");

        TaskRitualReaction deepSeekQuick = tracker.ObserveTerminalEvent(CompanionProvider.DeepSeek, "completed", "deepseek:1:100", 12, 1200);
        Check(deepSeekQuick.IsNewEvent && deepSeekQuick.IsCompleted && deepSeekQuick.Provider == CompanionProvider.DeepSeek &&
            deepSeekQuick.Cue == RainbowCue.QuickVictory && deepSeekQuick.TriggerRainboom &&
            deepSeekQuick.Sound == CompanionSoundCue.Rainboom && deepSeekQuick.OpenBrohoofWindow,
            "Simultaneous DeepSeek quick completion triggers QuickVictory + Rainboom + brohoof window without shadowing.");
        Check(tracker.ActiveBrohoofProvider == CompanionProvider.DeepSeek && tracker.IsBrohoofWindowActive(7199),
            "Brohoof window stays active for 6000ms for DeepSeek.");
        TaskRitualReaction deepSeekDup = tracker.ObserveTerminalEvent(CompanionProvider.DeepSeek, "completed", "deepseek:1:100", 12, 1500);
        Check(!deepSeekDup.IsNewEvent, "Duplicate DeepSeek event key is deduplicated.");
        Check(tracker.TryConsumeBrohoof(4000) && !tracker.TryConsumeBrohoof(4100),
            "TryConsumeBrohoof consumes the active DeepSeek window once.");

        TaskRitualReaction deepSeekMid = tracker.ObserveTerminalEvent(CompanionProvider.DeepSeek, "completed", "deepseek:2:150", 40, 8000);
        Check(deepSeekMid.IsNewEvent && deepSeekMid.IsCompleted && deepSeekMid.Provider == CompanionProvider.DeepSeek &&
            deepSeekMid.Cue == RainbowCue.QuickVictory && !deepSeekMid.TriggerRainboom &&
            deepSeekMid.Sound == CompanionSoundCue.TaskCompleted && deepSeekMid.OpenBrohoofWindow,
            "Medium DeepSeek completion triggers QuickVictory + TaskCompleted cue without Rainboom.");

        TaskRitualReaction geminiLong = tracker.ObserveTerminalEvent(CompanionProvider.Gemini, "completed", "gemini:2:200", 125, 10000);
        Check(geminiLong.IsNewEvent && geminiLong.Cue == RainbowCue.BigVictory &&
            geminiLong.TriggerRainboom && geminiLong.Sound == CompanionSoundCue.Rainboom,
            "Long Gemini task (>= 90s) triggers BigVictory + Rainboom.");
        Check(!tracker.IsBrohoofWindowActive(10000 + TaskRitualTracker.BrohoofWindowMs),
            "Brohoof window expires cleanly at 6000ms.");

        TaskRitualReaction deepSeekLong = tracker.ObserveTerminalEvent(CompanionProvider.DeepSeek, "completed", "deepseek:3:250", 125, 17000);
        Check(deepSeekLong.IsNewEvent && deepSeekLong.IsCompleted && deepSeekLong.Provider == CompanionProvider.DeepSeek &&
            deepSeekLong.Cue == RainbowCue.BigVictory && deepSeekLong.TriggerRainboom &&
            deepSeekLong.Sound == CompanionSoundCue.Rainboom && deepSeekLong.OpenBrohoofWindow,
            "Long DeepSeek task (>= 90s) triggers BigVictory + Rainboom + brohoof window.");
        Check(tracker.ActiveBrohoofProvider == CompanionProvider.DeepSeek &&
            tracker.IsBrohoofWindowActive(17000 + TaskRitualTracker.BrohoofWindowMs - 1) &&
            !tracker.IsBrohoofWindowActive(17000 + TaskRitualTracker.BrohoofWindowMs),
            "DeepSeek brohoof window spans 6000ms and expires cleanly.");

        TaskRitualReaction simCodex = tracker.ObserveTerminalEvent(CompanionProvider.Codex, "completed", "codex:sim:1", 20, 24000);
        TaskRitualReaction simGemini = tracker.ObserveTerminalEvent(CompanionProvider.Gemini, "completed", "gemini:sim:1", 20, 24000);
        TaskRitualReaction simDeepSeek = tracker.ObserveTerminalEvent(CompanionProvider.DeepSeek, "completed", "deepseek:sim:1", 20, 24000);
        Check(simCodex.IsNewEvent && simCodex.IsCompleted &&
            simGemini.IsNewEvent && simGemini.IsCompleted &&
            simDeepSeek.IsNewEvent && simDeepSeek.IsCompleted,
            "Simultaneous Codex + Gemini + DeepSeek completions emit independent reactions without shadowing.");

        TaskRitualReaction fail1 = tracker.ObserveTerminalEvent(CompanionProvider.Codex, "interrupted", "codex:2:300", 18, 26000);
        Check(fail1.IsNewEvent && fail1.IsInterrupted && fail1.ConsecutiveFailures == 1 && fail1.Cue == RainbowCue.DefiantRetry,
            "First interruption (Codex) triggers DefiantRetry.");
        TaskRitualReaction fail2 = tracker.ObserveTerminalEvent(CompanionProvider.Gemini, "interrupted", "gemini:3:400", 22, 28000);
        Check(fail2.IsNewEvent && fail2.IsInterrupted && fail2.ConsecutiveFailures == 2 && fail2.Cue == RainbowCue.LoyaltyComfort,
            "Second consecutive interruption across mixed Codex + Gemini triggers LoyaltyComfort.");

        TaskRitualReaction recovered = tracker.ObserveTerminalEvent(CompanionProvider.Codex, "completed", "codex:3:500", 30, 30000);
        Check(recovered.IsCompleted, "Completion after interruptions succeeds.");
        TaskRitualReaction failReset = tracker.ObserveTerminalEvent(CompanionProvider.Gemini, "error", "gemini:4:600", 10, 32000);
        Check(failReset.IsInterrupted && failReset.ConsecutiveFailures == 1 && failReset.Cue == RainbowCue.DefiantRetry,
            "Completion resets consecutive failure count.");

        TaskRitualReaction failDeepSeek = tracker.ObserveTerminalEvent(CompanionProvider.DeepSeek, "interrupted", "deepseek:4:650", 14, 34000);
        Check(failDeepSeek.IsNewEvent && failDeepSeek.IsInterrupted && failDeepSeek.ConsecutiveFailures == 2 &&
            failDeepSeek.Cue == RainbowCue.LoyaltyComfort,
            "Consecutive interruption across mixed Gemini + DeepSeek triggers LoyaltyComfort.");

        TaskRitualReaction deepSeekRecovered = tracker.ObserveTerminalEvent(CompanionProvider.DeepSeek, "completed", "deepseek:5:700", 25, 36000);
        Check(deepSeekRecovered.IsCompleted, "DeepSeek completion after interruptions succeeds.");
        TaskRitualReaction afterDeepSeekReset = tracker.ObserveTerminalEvent(CompanionProvider.Codex, "interrupted", "codex:4:750", 9, 38000);
        Check(afterDeepSeekReset.IsInterrupted && afterDeepSeekReset.ConsecutiveFailures == 1 &&
            afterDeepSeekReset.Cue == RainbowCue.DefiantRetry,
            "DeepSeek completion resets consecutive failure count symmetrically.");

        DateTime baseUtc = new DateTime(2026, 11, 29, 10, 0, 0, DateTimeKind.Utc);
        Check(tracker.ObserveActiveTasks(1, baseUtc, baseUtc.AddSeconds(179), 40000) == RainbowCue.None,
            "Active task under 180s does not trigger mid-task check-in.");
        Check(tracker.ObserveActiveTasks(1, baseUtc, baseUtc.AddSeconds(180), 41000) == RainbowCue.MidTaskCheckIn,
            "Active task reaching 180s triggers MidTaskCheckIn.");
        Check(tracker.ObserveActiveTasks(1, baseUtc, baseUtc.AddSeconds(240), 42000) == RainbowCue.None,
            "Same long-running task does not repeat MidTaskCheckIn.");
        Check(tracker.ObserveActiveTasks(0, null, baseUtc.AddSeconds(250), 43000) == RainbowCue.None,
            "Zero active tasks clears run notification flag.");
        Check(tracker.ObserveActiveTasks(1, baseUtc, baseUtc.AddSeconds(500), 44000) == RainbowCue.None,
            "Mid-task check-in respects 10-minute cooldown across back-to-back runs.");
        Check(tracker.ObserveActiveTasks(1, baseUtc, baseUtc.AddSeconds(900), 41000 + TaskRitualTracker.MidTaskCheckInCooldownMs) == RainbowCue.MidTaskCheckIn,
            "Mid-task check-in re-arms after cooldown.");

        Check(tracker.ObserveQuota(60.0, 50000) == RainbowCue.None, "Healthy quota triggers no alert.");
        Check(tracker.ObserveQuota(14.0, 51000) == RainbowCue.QuotaLow, "Quota <= 15% emits QuotaLow once.");
        Check(tracker.ObserveQuota(10.0, 52000) == RainbowCue.None, "QuotaLow does not repeat while still low.");
        Check(tracker.ObserveQuota(96.0, 53000) == RainbowCue.QuotaFull, "Recovering from < 50% to >= 95% emits QuotaFull once.");
        Check(tracker.ObserveQuota(100.0, 54000) == RainbowCue.None, "QuotaFull does not repeat at 100%.");
        Check(tracker.ObserveQuota(12.0, 55000) == RainbowCue.QuotaLow, "QuotaLow re-arms after rising above 30%.");

        Check(TaskRitualTracker.QuotaFlavorLine(null, null).Contains("同步"), "Unknown quota has sync flavor line.");
        Check(TaskRitualTracker.QuotaFlavorLine(10.0, 80.0).Contains("见底"), "Low quota flavor line reflects low energy.");
        Check(TaskRitualTracker.QuotaFlavorLine(95.0, 92.0).Contains("满格"), "High quota flavor line reflects full charge.");
        Check(TaskRitualTracker.QuotaFlavorLine(35.0, 70.0).Contains("过半以下"), "Sub-40% quota flavor line reflects careful flight.");
        Check(TaskRitualTracker.QuotaFlavorLine(72.0, 86.0).Contains("充足"), "Normal healthy quota flavor line is positive.");
    }

    private static void TestHeadPetBreakAndFocus()
    {
        HeadPetTracker pet = new HeadPetTracker();
        Check(!pet.Sample(false, 100, 80, 0), "Off-head sample does not trigger.");
        bool mono = false;
        for (int i = 0; i < 6; i++)
            mono |= pet.Sample(true, 100 + i * 25, 80, 100 + i * 60);
        Check(!mono, "One-way hover sweep across head without reversals does not trigger petting.");

        pet.Reset();
        bool triggered = false;
        double[] xs = new double[] { 100, 130, 102, 134, 104 };
        for (int i = 0; i < xs.Length; i++)
            triggered |= pet.Sample(true, xs[i], 82, 1000 + i * 120);
        Check(triggered, "Back-and-forth head stroke (>= 2 reversals, >= 85 DIP) triggers head-petting.");

        bool duringCooldown = false;
        for (int i = 0; i < xs.Length; i++)
            duringCooldown |= pet.Sample(true, xs[i], 82, 2000 + i * 120);
        Check(!duringCooldown, "Head-petting respects 5500ms cooldown.");

        bool afterCooldown = false;
        long rearmAt = 1000 + 4 * 120 + HeadPetTracker.CooldownMs + 50;
        for (int i = 0; i < xs.Length; i++)
            afterCooldown |= pet.Sample(true, xs[i], 82, rearmAt + i * 120);
        Check(afterCooldown, "Head-petting re-arms cleanly after cooldown.");
        Check(!pet.Sample(true, Double.NaN, 80, rearmAt + 10000), "NaN coordinate resets stroke safely.");

        BreakReminderController brk = new BreakReminderController();
        long t = 0;
        Check(brk.Sample(500, t, 45, false) == 0, "Initial break sample establishes baseline without firing.");
        int fired = 0;
        for (int sec = 0; sec < 60 * 45 - 1; sec++)
        {
            t += 1000;
            int res = brk.Sample(500, t, 45, false);
            if (res > 0) fired = res;
        }
        Check(fired == 0, "Break reminder does not fire before reaching 45 minutes.");
        t += 1000;
        Check(brk.Sample(500, t, 45, true) == 0, "Suppressed break reminder defers firing while busy/focused.");
        t += 1000;
        fired = brk.Sample(500, t, 45, false);
        Check(fired == 45, "Break reminder fires at 45 minutes once unsuppressed.");
        Check(brk.ActiveMinutes(t) == 0, "Break reminder resets accumulator after firing.");

        for (int sec = 0; sec < 60 * 10; sec++)
        {
            t += 1000;
            brk.Sample(500, t, 45, false);
        }
        Check(brk.ActiveMinutes(t) >= 9, "Active minutes accumulate during work.");
        t += 1000;
        brk.Sample(BreakReminderController.RestResetIdleMs, t, 45, false);
        Check(brk.ActiveMinutes(t) == 0, "Four minutes of user idle resets break reminder accumulator.");

        t += 1000;
        Check(brk.Sample(500, t, 0, false) == 0, "Zero interval disables break reminders.");

        FocusSprintController sprint = new FocusSprintController();
        Check(!sprint.IsRunning && sprint.FormatStatusLabel(0) == "", "Focus sprint starts idle.");
        sprint.Start(15, 1000);
        Check(sprint.IsRunning && sprint.DurationMinutes == 15 && sprint.RemainingSeconds(1000) == 900,
            "Starting a 15-minute focus sprint initializes countdown accurately.");
        Check(sprint.FormatStatusLabel(1000) == "专注 15:00", "Focus sprint formats initial status label as 专注 15:00.");
        Check(sprint.FormatStatusLabel(61500) == "专注 14:00", "Focus sprint rounds remaining seconds up cleanly.");
        Check(!sprint.Advance(1000 + 15L * 60000L - 1), "Focus sprint does not complete early.");
        Check(sprint.Advance(1000 + 15L * 60000L) && !sprint.IsRunning, "Focus sprint completes once at target time.");
        Check(!sprint.Advance(1000 + 15L * 60000L + 1000), "Completed focus sprint does not fire twice.");
        sprint.Start(25, 2000000);
        sprint.Cancel();
        Check(!sprint.IsRunning && sprint.RemainingSeconds(2000500) == 0, "Cancel stops running focus sprint cleanly.");
    }

    private static void TestCompanionMemoryAndStore()
    {
        DateTime day1 = new DateTime(2026, 11, 28, 10, 0, 0);
        DateTime day2 = new DateTime(2026, 11, 29, 10, 0, 0);

        CompanionMemory memory = new CompanionMemory();
        memory.Sanitize(day1);
        Check(memory.ActiveDays == 1 && memory.PartnerDays(day1) == 1, "Fresh memory starts at day 1.");

        List<CompanionMilestone> u1 = memory.RecordTaskCompleted(CompanionProvider.Codex, 45, day1);
        Check(u1.Count == 1 && u1[0].Id == "first_partner" &&
            memory.CodexTasksCompleted == 1 && memory.GeminiTasksCompleted == 0 &&
            memory.TotalTasksCompleted == 1 && memory.TodayCodexTasks == 1,
            "First Codex task unlocks first_partner and updates Codex split.");

        List<CompanionMilestone> u2 = memory.RecordTaskCompleted(CompanionProvider.Gemini, 130, day1);
        Check(u2.Count == 1 && u2[0].Id == "dual_engine_ace" &&
            memory.CodexTasksCompleted == 1 && memory.GeminiTasksCompleted == 1 && memory.DeepSeekTasksCompleted == 0 &&
            memory.TotalTasksCompleted == 2 && memory.TodayGeminiTasks == 1 && memory.TodayDeepSeekTasks == 0 &&
            memory.LongestTaskSeconds == 130 && memory.TodayLongestTaskSeconds == 130 &&
            !memory.HasMilestone("triple_engine_master"),
            "First Gemini task after Codex unlocks dual_engine_ace without unlocking triple_engine_master.");

        memory.RecordBrohoof(day1);
        memory.RecordBrohoof(day1);
        List<CompanionMilestone> u3 = memory.RecordBrohoof(day1);
        Check(u3.Count == 1 && u3[0].Id == "brohoof_buddy" && memory.TotalBrohoofs == 3 && memory.TodayBrohoofs == 3,
            "Three brohoofs unlock brohoof_buddy.");

        List<CompanionMilestone> u4 = memory.RecordFocusSprint(day1);
        Check(u4.Count == 1 && u4[0].Id == "focus_flyer" && memory.TotalFocusSprints == 1,
            "Completing a focus sprint unlocks focus_flyer.");

        memory.RecordHeadPet(day1);
        string wrap1 = memory.BuildDailyWrapUp(day1);
        Check(wrap1.Contains("2 个任务") && wrap1.Contains("（Codex 1 / Gemini 1）") && !wrap1.Contains("DeepSeek") &&
            wrap1.Contains("2 分 10 秒") && wrap1.Contains("碰蹄 3 次") && wrap1.Contains("完成 1 轮专注冲刺") &&
            wrap1.Contains("顺毛 1 次"),
            "Daily wrap-up preserves exact dual-provider formatting when DeepSeek is 0.");

        List<CompanionMilestone> u5 = memory.RecordTaskCompleted(CompanionProvider.DeepSeek, 85, day1);
        Check(u5.Count == 1 && u5[0].Id == "triple_engine_master" &&
            memory.DeepSeekTasksCompleted == 1 && memory.TodayDeepSeekTasks == 1 &&
            memory.TotalTasksCompleted == 3 && memory.TodayTasksCompleted == 3 &&
            memory.HasMilestone("triple_engine_master"),
            "Completing a DeepSeek task alongside Codex + Gemini unlocks triple_engine_master and tracks DeepSeek counts.");

        string wrapTriple = memory.BuildDailyWrapUp(day1);
        Check(wrapTriple.Contains("3 个任务") && wrapTriple.Contains("（Codex 1 / Gemini 1 / DeepSeek 1）"),
            "Daily wrap-up includes DeepSeek cleanly in 3-provider format.");

        CompanionMemory codexDeepSeek = new CompanionMemory();
        codexDeepSeek.RecordTaskCompleted(CompanionProvider.Codex, 20, day1);
        List<CompanionMilestone> cdUnlocks = codexDeepSeek.RecordTaskCompleted(CompanionProvider.DeepSeek, 30, day1);
        Check(cdUnlocks.Count == 1 && cdUnlocks[0].Id == "dual_engine_ace" &&
            !codexDeepSeek.HasMilestone("triple_engine_master") &&
            codexDeepSeek.BuildDailyWrapUp(day1).Contains("（Codex 1 / DeepSeek 1）"),
            "Codex + DeepSeek unlocks dual_engine_ace and formats 2-provider daily wrap-up.");

        CompanionMemory geminiDeepSeek = new CompanionMemory();
        geminiDeepSeek.RecordTaskCompleted(CompanionProvider.Gemini, 20, day1);
        List<CompanionMilestone> gdUnlocks = geminiDeepSeek.RecordTaskCompleted(CompanionProvider.DeepSeek, 30, day1);
        Check(gdUnlocks.Count == 1 && gdUnlocks[0].Id == "dual_engine_ace" &&
            !geminiDeepSeek.HasMilestone("triple_engine_master") &&
            geminiDeepSeek.BuildDailyWrapUp(day1).Contains("（Gemini 1 / DeepSeek 1）"),
            "Gemini + DeepSeek unlocks dual_engine_ace and formats 2-provider daily wrap-up.");

        CompanionMemory deepSeekOnly = new CompanionMemory();
        List<CompanionMilestone> dsOnlyUnlocks = deepSeekOnly.RecordTaskCompleted(CompanionProvider.DeepSeek, 25, day1);
        Check(dsOnlyUnlocks.Count == 1 && dsOnlyUnlocks[0].Id == "first_partner" &&
            !deepSeekOnly.HasMilestone("dual_engine_ace") && !deepSeekOnly.HasMilestone("triple_engine_master") &&
            deepSeekOnly.BuildDailyWrapUp(day1).Contains("（DeepSeek 1）"),
            "Single-provider DeepSeek day unlocks first_partner only and formats DeepSeek wrap-up cleanly.");

        memory.EnsureToday(day2);
        Check(memory.TodayTasksCompleted == 0 && memory.TodayCodexTasks == 0 && memory.TodayGeminiTasks == 0 &&
            memory.TodayDeepSeekTasks == 0 && memory.TodayBrohoofs == 0 && memory.TodayHeadPets == 0 &&
            memory.TodayFocusSprints == 0 && memory.TotalTasksCompleted == 3 && memory.DeepSeekTasksCompleted == 1 &&
            memory.ActiveDays == 2 && memory.PartnerDays(day2) == 2,
            "Day rollover resets Today counters including TodayDeepSeekTasks while preserving cumulative stats.");

        string tempDir = Path.Combine(Path.GetTempPath(), "RainbowDashCompanionTest_" + Guid.NewGuid().ToString("N"));
        try
        {
            string filePath = Path.Combine(tempDir, "companion.json");
            Exception saveError;
            CompanionMemoryStore disabledStore = new CompanionMemoryStore(filePath, false);
            Check(disabledStore.TrySave(memory, out saveError) && saveError == null,
                "Disabled CompanionMemoryStore TrySave returns true with no error.");
            Check(!File.Exists(filePath), "Disabled CompanionMemoryStore writes nothing to disk.");

            CompanionMemoryStore store = new CompanionMemoryStore(filePath, true);
            Check(store.TrySave(memory, out saveError) && saveError == null,
                "Enabled CompanionMemoryStore TrySave persists companion.json with no error.");
            Check(File.Exists(filePath), "Enabled CompanionMemoryStore persists companion.json atomically.");
            Check(store.TrySave(memory, out saveError) && saveError == null,
                "Overwriting existing companion.json via TrySave succeeds with no error.");

            CompanionMemory reloaded = store.Load(day2);
            Check(reloaded.TotalTasksCompleted == 3 && reloaded.CodexTasksCompleted == 1 &&
                reloaded.GeminiTasksCompleted == 1 && reloaded.DeepSeekTasksCompleted == 1 &&
                reloaded.TodayDeepSeekTasks == 0 && reloaded.TotalBrohoofs == 3 &&
                reloaded.HasMilestone("first_partner") && reloaded.HasMilestone("dual_engine_ace") &&
                reloaded.HasMilestone("triple_engine_master") && reloaded.HasMilestone("brohoof_buddy") &&
                reloaded.HasMilestone("focus_flyer"),
                "Reloaded CompanionMemory preserves DeepSeek counters and all unlocked milestones.");

            string blockedPath = Path.Combine(tempDir, "blocked_dir");
            Directory.CreateDirectory(blockedPath);
            CompanionMemoryStore blockedStore = new CompanionMemoryStore(blockedPath, true);
            Exception blockedError;
            Check(!blockedStore.TrySave(memory, out blockedError) && blockedError is IOException,
                "TrySave returns false with IOException when target path is an existing directory.");
            Check(Directory.GetFiles(tempDir, "blocked_dir.tmp.*").Length == 0,
                "Failed TrySave removes temporary file.");

            CompanionMemoryStore invalidPathStore = new CompanionMemoryStore(tempDir + "\\bad|path.json", true);
            Exception invalidPathError;
            Check(!invalidPathStore.TrySave(memory, out invalidPathError) && invalidPathError is ArgumentException,
                "TrySave returns false with ArgumentException on an invalid file path.");

            CompanionMemoryStore emptyPathStore = new CompanionMemoryStore("", true);
            Exception emptyPathError;
            Check(!emptyPathStore.TrySave(memory, out emptyPathError) && emptyPathError is ArgumentException,
                "TrySave returns false with ArgumentException when enabled with an empty file path.");

            File.WriteAllText(filePath, "{ invalid json !!!", Encoding.UTF8);
            CompanionMemory recovered = store.Load(day2);
            Check(recovered != null && recovered.ActiveDays == 1 && recovered.TotalTasksCompleted == 0,
                "Corrupt companion.json recovers cleanly without throwing.");

            File.WriteAllText(filePath, "{\"ActiveDays\":2,\"CodexTasksCompleted\":1,\"GeminiTasksCompleted\":1,\"TotalTasksCompleted\":2,\"TodayDate\":\"2026-11-29\",\"TodayTasksCompleted\":1,\"TodayCodexTasks\":1}", Encoding.UTF8);
            CompanionMemory legacyMem = store.Load(day2);
            Check(legacyMem.DeepSeekTasksCompleted == 0 && legacyMem.TodayDeepSeekTasks == 0 &&
                legacyMem.HasMilestone("dual_engine_ace") && !legacyMem.HasMilestone("triple_engine_master"),
                "Legacy companion.json without DeepSeek fields loads with DeepSeek counts defaulted to 0.");

            File.WriteAllText(filePath, "{\"ActiveDays\":-5,\"CodexTasksCompleted\":-2,\"GeminiTasksCompleted\":3,\"DeepSeekTasksCompleted\":4,\"TotalTasksCompleted\":1,\"TodayDate\":\"2026-11-29\",\"TodayTasksCompleted\":1,\"TodayDeepSeekTasks\":5,\"UnlockedMilestones\":[\"first_partner\",\"first_partner\",\"  \"]}", Encoding.UTF8);
            CompanionMemory sanitized = store.Load(day2);
            Check(sanitized.ActiveDays >= 1 && sanitized.CodexTasksCompleted == 0 &&
                sanitized.GeminiTasksCompleted == 3 && sanitized.DeepSeekTasksCompleted == 4 &&
                sanitized.TotalTasksCompleted >= 4 && sanitized.TodayTasksCompleted >= 5 &&
                sanitized.HasMilestone("dual_engine_ace") && !sanitized.HasMilestone("triple_engine_master") &&
                sanitized.UnlockedMilestones.Count(id => String.Equals(id, "first_partner", StringComparison.OrdinalIgnoreCase)) == 1,
                "Malformed negative fields, DeepSeek totals, and duplicate milestones are sanitized cleanly.");
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static void TestPetSoundPlayer()
    {
        Check(PetSoundPlayer.BuildWavBytes(CompanionSoundCue.None).Length == 0, "None sound cue returns empty WAV.");

        CompanionSoundCue[] cues = new CompanionSoundCue[] {
            CompanionSoundCue.TaskCompleted,
            CompanionSoundCue.Brohoof,
            CompanionSoundCue.Rainboom,
            CompanionSoundCue.FocusSprintDone,
            CompanionSoundCue.Petting,
            CompanionSoundCue.PageTurn
        };

        for (int i = 0; i < cues.Length; i++)
        {
            byte[] wav = PetSoundPlayer.BuildWavBytes(cues[i]);
            Check(wav.Length > 44, "Sound cue produces valid WAV bytes: " + cues[i]);
            Check(Encoding.ASCII.GetString(wav, 0, 4) == "RIFF" &&
                Encoding.ASCII.GetString(wav, 8, 4) == "WAVE" &&
                Encoding.ASCII.GetString(wav, 12, 4) == "fmt " &&
                Encoding.ASCII.GetString(wav, 36, 4) == "data",
                "WAV header has valid RIFF/WAVE/fmt/data chunks for " + cues[i]);

            int sampleRate = BitConverter.ToInt32(wav, 24);
            short channels = BitConverter.ToInt16(wav, 22);
            short bits = BitConverter.ToInt16(wav, 34);
            int dataBytes = BitConverter.ToInt32(wav, 40);
            Check(sampleRate == PetSoundPlayer.SampleRate && channels == 1 && bits == 16 && dataBytes == wav.Length - 44,
                "WAV format matches 22050Hz mono PCM16 for " + cues[i]);

            int maxAbs = 0;
            for (int offset = 44; offset + 1 < wav.Length; offset += 2)
            {
                short sample = BitConverter.ToInt16(wav, offset);
                int abs = Math.Abs((int)sample);
                if (abs > maxAbs) maxAbs = abs;
            }
            double peak = (double)maxAbs / Int16.MaxValue;
            Check(peak > 0.01 && peak <= PetSoundPlayer.MaxPeakRatio + 0.002,
                "WAV peak amplitude stays gentle (<= 0.28) for " + cues[i]);
        }

        using (PetSoundPlayer player = new PetSoundPlayer())
        {
            Check(!player.Play(CompanionSoundCue.Brohoof, false, false), "Disabled sound player stays silent.");
            Check(!player.Play(CompanionSoundCue.Brohoof, true, true), "Muted sound player stays silent.");
            Check(!player.Play(CompanionSoundCue.None, true, false), "None sound cue plays nothing.");
            player.Dispose();
            player.Dispose();
            checks++;
        }
    }

    private static int TestUiIntegration(string assetsDir)
    {
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        string settingsPath = Path.Combine(App.UserDirectory, "settings.json");
        string companionPath = Path.Combine(App.UserDirectory, "companion.json");
        bool settingsExistedBefore = File.Exists(settingsPath);
        string settingsBefore = settingsExistedBefore ? File.ReadAllText(settingsPath) : null;
        bool companionExistedBefore = File.Exists(companionPath);
        string companionBefore = companionExistedBefore ? File.ReadAllText(companionPath) : null;

        JavaScriptSerializer serializer = new JavaScriptSerializer();
        UiSettings legacy = serializer.Deserialize<UiSettings>("{\"QuotaCollapsed\":true}");
        Check(legacy.QuotaCollapsed && !legacy.SoundEffectsEnabled &&
            legacy.BreakReminderMinutes == 60 && legacy.GreetingEnabled,
            "Legacy UiSettings JSON defaults SoundEffectsEnabled=false, BreakReminderMinutes=60, GreetingEnabled=true.");

        App app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int result = 1;
        PetWindow window = new PetWindow(new string[] { "--demo", "--smoke-test", "--preview-state", "idle", "--assets-dir", assetsDir }, null);
        window.Loaded += delegate
        {
            try
            {
                window.UpdateLayout();

                CompanionMemoryStore store = (CompanionMemoryStore)Field(window, "companionStore");
                Check(store != null && !store.PersistenceEnabled,
                    "Demo/smoke UI window disables companion.json persistence.");

                Canvas burst = (Canvas)Field(window, "burstCanvas");
                Border bubble = (Border)Field(window, "speechBubble");
                Check(burst.Visibility == Visibility.Collapsed && bubble.Visibility == Visibility.Collapsed &&
                    !(bool)Call(window, "HasActiveRainbowEffects"),
                    "Startup idle keeps burstCanvas and speechBubble collapsed with no active cadence.");
                Check(window.Title == "云宝 · Codex / Gemini / DeepSeek 桌宠",
                    "Main PetWindow title reflects Codex / Gemini / DeepSeek parity.");
                Check(Math.Abs(window.Width - 304) < 0.5 && !(bool)Call(window, "IsInteractiveAt", new Point(1, 1)),
                    "Window width stays 304 and corner remains transparent click-through.");

                ContextMenu menu = ((FrameworkElement)Field(window, "root")).ContextMenu;
                MenuItem[] topItems = menu.Items.OfType<MenuItem>().ToArray();
                Check(topItems.Any(m => (string)m.Header == "额度") &&
                    topItems.Any(m => (string)m.Header == "和云宝互动") &&
                    topItems.Any(m => (string)m.Header == "专注冲刺（番茄钟）") &&
                    topItems.Any(m => (string)m.Header == "休息与睡眠") &&
                    topItems.Any(m => (string)m.Header == "行为与陪伴") &&
                    topItems.Any(m => (string)m.Header == "窗口与显示") &&
                    topItems.Any(m => (string)m.Header == "检查更新") &&
                    !topItems.Any(m => (string)m.Header == "预览休息状态"),
                    "Grouped top-level context menu exposes clean categories and Check Updates.");

                MenuItem interactMenu = topItems.Single(m => (string)m.Header == "和云宝互动");
                string[] interactHeaders = interactMenu.Items.OfType<MenuItem>().Select(m => (string)m.Header).ToArray();
                Check(interactHeaders.Contains("和云宝碰蹄") && interactHeaders.Contains("递一杯苹果酒") &&
                    interactHeaders.Contains("夸她“酷上 20%”") &&
                    interactHeaders.Contains("云宝的小动作") &&
                    interactHeaders.Contains("预览专属动画") &&
                    interactHeaders.Contains("查看今日陪伴与战报"),
                    "Interact menu exposes Brohoof, Apple Cider, 20% Cooler, actions, previews, and summary.");

                MenuItem focusSprintMenu = topItems.Single(m => (string)m.Header == "专注冲刺（番茄钟）");
                string[] sprintHeaders = focusSprintMenu.Items.OfType<MenuItem>().Select(m => (string)m.Header).ToArray();
                Check(sprintHeaders.Contains("开始 15 分钟冲刺") && sprintHeaders.Contains("开始 25 分钟冲刺") &&
                    sprintHeaders.Contains("开始 45 分钟冲刺") && sprintHeaders.Contains("结束当前冲刺"),
                    "Focus sprint menu exposes 15/25/45 minute presets and cancel item.");

                MenuItem careMenu = topItems.Single(m => (string)m.Header == "行为与陪伴");
                string[] careHeaders = careMenu.Items.OfType<MenuItem>().Select(m => (string)m.Header).ToArray();
                Check(careHeaders.Contains("久坐与休息提醒") && careHeaders.Contains("时段问候与回来打招呼") &&
                    careHeaders.Contains("轻柔互动音效") && careHeaders.Contains("试听轻柔提示音"),
                    "Behavior and companion menu exposes break reminder, greetings, sound toggle, and sound preview.");

                MenuItem breakSubmenu = careMenu.Items.OfType<MenuItem>().Single(m => (string)m.Header == "久坐与休息提醒");
                int[] breakTags = breakSubmenu.Items.OfType<MenuItem>().Select(m => (int)m.Tag).ToArray();
                Check(breakTags.SequenceEqual(new int[] { 45, 60, 90, 0 }),
                    "Break reminder submenu offers 45, 60, 90 minutes, and Off.");

                long now = ((Stopwatch)Field(window, "interactionClock")).ElapsedMilliseconds + 10000L;
                DateTime utcNow = DateTime.UtcNow;
                RainbowBubbleController bubbleCtrl = (RainbowBubbleController)Field(window, "rainbowBubble");
                CompanionMemory mem = (CompanionMemory)Field(window, "companionMemory");

                PetSnapshot codexDone = new PetSnapshot
                {
                    State = "completed",
                    CodexTerminalEvent = new ProviderTaskEvent("codex", "completed", utcNow, 14, 1),
                    LatestTerminalEvent = new ProviderTaskEvent("codex", "completed", utcNow, 14, 1)
                };
                Call(window, "ObserveCompanionSnapshot", codexDone, now);
                Check(mem.CodexTasksCompleted == 1 && mem.GeminiTasksCompleted == 0 && mem.TotalTasksCompleted == 1 &&
                    mem.HasMilestone("first_partner"),
                    "ObserveCompanionSnapshot records Codex completion and unlocks first_partner.");
                Check(bubbleCtrl.ActiveCue == RainbowCue.MilestoneUnlocked && bubbleCtrl.Text.Contains("初遇搭档"),
                    "Unlocking first_partner shows MilestoneUnlocked custom line naming the badge.");

                PetSnapshot bothSnapshot = new PetSnapshot
                {
                    State = "completed",
                    CodexTerminalEvent = codexDone.CodexTerminalEvent,
                    GeminiTerminalEvent = new ProviderTaskEvent("gemini", "completed", utcNow.AddSeconds(2), 95, 1),
                    LatestTerminalEvent = new ProviderTaskEvent("gemini", "completed", utcNow.AddSeconds(2), 95, 1)
                };
                Call(window, "ObserveCompanionSnapshot", bothSnapshot, now + 500);
                Check(mem.CodexTasksCompleted == 1 && mem.GeminiTasksCompleted == 1 && mem.TotalTasksCompleted == 2 &&
                    mem.HasMilestone("dual_engine_ace"),
                    "ObserveCompanionSnapshot deduplicates repeated Codex event while symmetrically processing Gemini event to unlock dual_engine_ace.");

                TaskRitualTracker rituals = (TaskRitualTracker)Field(window, "taskRituals");
                Check(rituals.IsBrohoofWindowActive(now + 2000),
                    "Task completion opens the 6-second brohoof window.");

                bool brohoofHandled = (bool)Call(window, "TryHandleBrohoofClick", now + 2200);
                Check(brohoofHandled && mem.TotalBrohoofs == 1 && bubbleCtrl.ActiveCue == RainbowCue.Brohoof,
                    "TryHandleBrohoofClick consumes brohoof window, records brohoof, and triggers Brohoof cue.");
                Check(burst.Visibility == Visibility.Visible && !burst.IsHitTestVisible &&
                    !(bool)Call(window, "IsInteractiveAt", new Point(1, 1)),
                    "Brohoof displays non-hittestable particles inside burstCanvas without stealing click-through.");
                Check(!(bool)Call(window, "TryHandleBrohoofClick", now + 2300),
                    "Consumed brohoof window does not fire a second time.");

                Call(window, "AdvanceRainbowEffects", now + 5000);
                Check(burst.Visibility == Visibility.Collapsed,
                    "Brohoof particles collapse burstCanvas cleanly after their lifetime.");

                PetSnapshot deepSeekSnapshot = new PetSnapshot
                {
                    State = "completed",
                    CodexTerminalEvent = bothSnapshot.CodexTerminalEvent,
                    GeminiTerminalEvent = bothSnapshot.GeminiTerminalEvent,
                    DeepSeekTerminalEvent = new ProviderTaskEvent("deepseek", "completed", utcNow.AddSeconds(4), 98, 1),
                    LatestTerminalEvent = new ProviderTaskEvent("deepseek", "completed", utcNow.AddSeconds(4), 98, 1)
                };
                Call(window, "ObserveCompanionSnapshot", deepSeekSnapshot, now + 6000);
                Check(mem.CodexTasksCompleted == 1 && mem.GeminiTasksCompleted == 1 &&
                    mem.DeepSeekTasksCompleted == 1 && mem.TodayDeepSeekTasks == 1 &&
                    mem.TotalTasksCompleted == 3 && mem.HasMilestone("triple_engine_master"),
                    "ObserveCompanionSnapshot deduplicates prior Codex+Gemini events while processing DeepSeek to unlock triple_engine_master.");
                Check(bubbleCtrl.ActiveCue == RainbowCue.MilestoneUnlocked && bubbleCtrl.Text.Contains("三擎全能王"),
                    "Unlocking triple_engine_master shows MilestoneUnlocked custom line naming the badge.");
                Check(rituals.ActiveBrohoofProvider == CompanionProvider.DeepSeek && rituals.IsBrohoofWindowActive(now + 7500),
                    "DeepSeek completion opens the 6-second brohoof window.");
                bool deepSeekBrohoof = (bool)Call(window, "TryHandleBrohoofClick", now + 8000);
                Check(deepSeekBrohoof && mem.TotalBrohoofs == 2 && bubbleCtrl.ActiveCue == RainbowCue.Brohoof &&
                    !(bool)Call(window, "TryHandleBrohoofClick", now + 8100),
                    "TryHandleBrohoofClick consumes DeepSeek brohoof window once, records brohoof, and triggers Brohoof cue.");
                Call(window, "AdvanceRainbowEffects", now + 11000);
                Check(burst.Visibility == Visibility.Collapsed,
                    "DeepSeek brohoof particles collapse burstCanvas cleanly after their lifetime.");

                Call(window, "ObserveCompanionSnapshot", new PetSnapshot
                {
                    State = "interrupted",
                    CodexTerminalEvent = new ProviderTaskEvent("codex", "interrupted", utcNow.AddSeconds(10), 12, 2)
                }, now + 15000);
                Check(bubbleCtrl.ActiveCue == RainbowCue.DefiantRetry,
                    "Single interruption while idle triggers DefiantRetry.");
                Call(window, "ObserveCompanionSnapshot", new PetSnapshot
                {
                    State = "interrupted",
                    GeminiTerminalEvent = new ProviderTaskEvent("gemini", "interrupted", utcNow.AddSeconds(14), 15, 2)
                }, now + 17000);
                Check(bubbleCtrl.ActiveCue == RainbowCue.LoyaltyComfort,
                    "Second consecutive mixed Codex+Gemini interruption triggers LoyaltyComfort.");

                Call(window, "PerformAppleCider", now + 22000);
                Check(mem.TotalCiderTreats == 1 && bubbleCtrl.ActiveCue == RainbowCue.AppleCider &&
                    burst.Visibility == Visibility.Visible,
                    "PerformAppleCider triggers AppleCider line, records treat, and activates particles.");
                Call(window, "AdvanceRainbowEffects", now + 25000);
                Check(burst.Visibility == Visibility.Collapsed,
                    "Apple Cider particles collapse cleanly after their lifetime.");

                Call(window, "PerformComplimentCool", now + 26000);
                Check(mem.TotalCompliments == 1 && bubbleCtrl.ActiveCue == RainbowCue.ComplimentCool &&
                    burst.Visibility == Visibility.Visible,
                    "PerformComplimentCool triggers ComplimentCool line, records compliment, and activates particles.");
                Call(window, "AdvanceRainbowEffects", now + 29000);
                Check(burst.Visibility == Visibility.Collapsed,
                    "Compliment particles collapse cleanly after their lifetime.");

                Call(window, "SetReduceMotion", true);
                Call(window, "PerformAppleCider", now + 32000);
                Check(burst.Visibility == Visibility.Collapsed,
                    "ReduceMotion suppresses companion particles cleanly.");
                Call(window, "SetReduceMotion", false);

                Call(window, "StartFocusSprint", 15);
                TextBlock statusText = (TextBlock)Field(window, "statusText");
                Check(statusText.Text.StartsWith("专注 ", StringComparison.Ordinal),
                    "Active focus sprint shows countdown in status pill during awake idle.");
                FocusSprintController sprintCtrl = (FocusSprintController)Field(window, "focusSprint");
                long sprintEnd = sprintCtrl.EndsAtMs + 10L;
                Call(window, "AdvanceFocusSprint", sprintEnd);
                Check(!sprintCtrl.IsRunning && mem.TotalFocusSprints == 1 && mem.HasMilestone("focus_flyer") &&
                    statusText.Text == "清醒待机",
                    "Focus sprint completion records sprint, unlocks focus_flyer, and restores awake idle label.");
                Call(window, "AdvanceRainbowEffects", sprintEnd + 3000L);
                Check(burst.Visibility == Visibility.Collapsed,
                    "Focus sprint celebration particles collapse cleanly afterward.");

                Call(window, "OpenCompanionSummary");
                Window summaryWindow = (Window)Field(window, "companionSummaryWindow");
                TextBlock summaryBody = (TextBlock)Field(window, "companionSummaryBody");
                Check(summaryWindow != null && summaryWindow.IsVisible && summaryWindow.Title == "云宝 · 今日陪伴与战报" &&
                    summaryWindow.Width >= 550,
                    "Companion summary window opens with expected title and width fitting 3-provider lines.");
                Check(summaryBody.Text.Contains("Codex 1 · Gemini 1 · DeepSeek 1") &&
                    summaryBody.Text.Contains("[已解锁] 初遇搭档") && summaryBody.Text.Contains("[已解锁] 双擎王牌") &&
                    summaryBody.Text.Contains("[已解锁] 三擎全能王") && summaryBody.Text.Contains("[已解锁] 专注飞马") &&
                    summaryBody.Text.Contains("[未解锁] 彩虹音爆传奇"),
                    "Companion summary renders 3-provider Codex + Gemini + DeepSeek counts and milestone unlock statuses.");
                Call(window, "CloseCompanionSummary");
                Check(Field(window, "companionSummaryWindow") == null,
                    "Closing companion summary clears window reference.");

                long afterSummary = sprintEnd + 20000L;
                PetSnapshot tripleSimultaneous = new PetSnapshot
                {
                    State = "completed",
                    CodexTerminalEvent = new ProviderTaskEvent("codex", "completed", utcNow.AddSeconds(31), 22, 3),
                    GeminiTerminalEvent = new ProviderTaskEvent("gemini", "completed", utcNow.AddSeconds(32), 24, 3),
                    DeepSeekTerminalEvent = new ProviderTaskEvent("deepseek", "completed", utcNow.AddSeconds(30), 18, 2),
                    LatestTerminalEvent = new ProviderTaskEvent("gemini", "completed", utcNow.AddSeconds(32), 24, 3)
                };
                Call(window, "ObserveCompanionSnapshot", tripleSimultaneous, afterSummary);
                Check(mem.CodexTasksCompleted == 2 && mem.GeminiTasksCompleted == 2 &&
                    mem.DeepSeekTasksCompleted == 2 && mem.TotalTasksCompleted == 6 &&
                    rituals.ActiveBrohoofProvider == CompanionProvider.Gemini,
                    "Simultaneous 3-provider snapshot processes all three events sorted ascending by OccurredUtc without shadowing.");

                Call(window, "ObserveCompanionSnapshot", new PetSnapshot
                {
                    State = "interrupted",
                    GeminiTerminalEvent = new ProviderTaskEvent("gemini", "interrupted", utcNow.AddSeconds(40), 11, 4)
                }, afterSummary + 10000L);
                Check(bubbleCtrl.ActiveCue == RainbowCue.DefiantRetry,
                    "Single Gemini interruption after completion triggers DefiantRetry.");
                Call(window, "ObserveCompanionSnapshot", new PetSnapshot
                {
                    State = "interrupted",
                    DeepSeekTerminalEvent = new ProviderTaskEvent("deepseek", "interrupted", utcNow.AddSeconds(44), 16, 3)
                }, afterSummary + 12000L);
                Check(bubbleCtrl.ActiveCue == RainbowCue.LoyaltyComfort,
                    "Consecutive mixed Gemini+DeepSeek interruption triggers LoyaltyComfort.");

                Call(window, "OpenQuotaDetails");
                TextBlock quotaLabel = (TextBlock)Field(window, "quotaDetailsText");
                Check(quotaLabel.Text.Contains("演示数据") && quotaLabel.Text.Contains("72%") &&
                    quotaLabel.Text.Contains("86%") && quotaLabel.Text.Contains("云宝："),
                    "Quota details window includes Rainbow Dash's flavor line alongside existing quota text.");
                Call(window, "CloseQuotaDetails");

                window.Close();

                bool settingsExistsAfter = File.Exists(settingsPath);
                string settingsAfter = settingsExistsAfter ? File.ReadAllText(settingsPath) : null;
                bool companionExistsAfter = File.Exists(companionPath);
                string companionAfter = companionExistsAfter ? File.ReadAllText(companionPath) : null;
                Check(settingsExistsAfter == settingsExistedBefore && settingsAfter == settingsBefore,
                    "CompanionBond UI tests leave settings.json completely untouched.");
                Check(companionExistsAfter == companionExistedBefore && companionAfter == companionBefore,
                    "CompanionBond UI tests leave companion.json completely untouched.");

                Console.WriteLine("PASS CompanionBondTests " + checks + " checks");
                result = 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL UI " + error + "\n" + (error.InnerException == null ? "" : error.InnerException.ToString()));
            }
            finally
            {
                try { if (window.IsVisible) window.Close(); } catch { }
                app.Shutdown(result);
            }
        };
        app.Run(window);
        return result;
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            TestGreetingScheduler();
            TestTaskRitualTrackerParity();
            TestHeadPetBreakAndFocus();
            TestCompanionMemoryAndStore();
            TestPetSoundPlayer();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL " + ex);
            return 1;
        }
        if (args.Length >= 1) return TestUiIntegration(args[0]);
        Console.WriteLine("PASS CompanionBondTests " + checks + " checks");
        return 0;
    }
}
