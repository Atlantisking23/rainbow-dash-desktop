using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using RainbowDashDesktop;

public static class GeminiTelemetryTests
{
    private static int tests;

    private static void Assert(bool condition, string message)
    {
        tests++;
        if (!condition) throw new Exception("FAIL: " + message);
    }

    private static string Serialize(Dictionary<string, object> map)
    {
        return new JavaScriptSerializer().Serialize(map) + "\n";
    }

    private static string GeminiRecord(int step, string source, string type, string status, DateTime createdUtc, object[] toolCalls)
    {
        Dictionary<string, object> map = new Dictionary<string, object>
        {
            { "step_index", step },
            { "source", source },
            { "type", type },
            { "status", status },
            { "created_at", createdUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ") }
        };
        if (toolCalls != null) map["tool_calls"] = toolCalls;
        else map["content"] = "sample";
        return Serialize(map);
    }

    private static string CodexMetadataLine()
    {
        return "{\"type\":\"session_meta\",\"payload\":{\"source\":\"vscode\",\"thread_source\":\"user\"}}\n";
    }

    private static string CodexEventLine(DateTime timestamp, string kind, string turn)
    {
        return Serialize(new Dictionary<string, object>
        {
            { "timestamp", timestamp.ToString("o") },
            { "type", "event_msg" },
            { "payload", new Dictionary<string, object> { { "type", kind }, { "turn_id", turn } } }
        });
    }

    private static string TranscriptPath(string brainRoot, string conversationId)
    {
        string dir = Path.Combine(brainRoot, conversationId, ".system_generated", "logs");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "transcript.jsonl");
    }

    private static void ParserAndStateMachineTests(DateTime now)
    {
        string userLine = GeminiRecord(0, "USER_EXPLICIT", "USER_INPUT", "DONE", now, null);
        string subagentLine = GeminiRecord(0, "SYSTEM", "SYSTEM_MESSAGE", "DONE", now, null);
        Assert(GeminiTranscriptParser.IsUserTranscriptFirstLine(userLine), "USER_INPUT first line identifies a user conversation");
        Assert(!GeminiTranscriptParser.IsUserTranscriptFirstLine(subagentLine), "SYSTEM_MESSAGE first line identifies a subagent conversation");
        Assert(!GeminiTranscriptParser.IsUserTranscriptFirstLine("{broken"), "corrupt first line fails closed");

        string hugeUserPrefix = "{\"step_index\":0,\"source\":\"USER_EXPLICIT\",\"type\":\"USER_INPUT\",\"status\":\"DONE\",\"created_at\":\"2026-11-28T04:11:50Z\",\"content\":\"" + new string('a', 40000);
        string hugeSubagentPrefix = "{\"step_index\":0,\"source\":\"SYSTEM\",\"type\":\"SYSTEM_MESSAGE\",\"status\":\"DONE\",\"created_at\":\"2026-11-28T04:11:50Z\",\"content\":\"" + new string('b', 40000);
        Assert(GeminiTranscriptParser.IsUserTranscriptFirstLine(hugeUserPrefix), "oversized USER_INPUT header prefix is still classified as a user conversation");
        Assert(!GeminiTranscriptParser.IsUserTranscriptFirstLine(hugeSubagentPrefix), "oversized SYSTEM_MESSAGE header prefix is still excluded as a subagent");

        Dictionary<string, object> withTools = GeminiTranscriptParser.ParseLine(GeminiRecord(1, "MODEL", "PLANNER_RESPONSE", "DONE", now, new object[] { new Dictionary<string, object> { { "name", "read_file" } } }));
        Dictionary<string, object> emptyTools = GeminiTranscriptParser.ParseLine(GeminiRecord(1, "MODEL", "PLANNER_RESPONSE", "DONE", now, new object[0]));
        Dictionary<string, object> noTools = GeminiTranscriptParser.ParseLine(GeminiRecord(1, "MODEL", "PLANNER_RESPONSE", "DONE", now, null));
        Assert(GeminiTranscriptParser.HasToolCalls(withTools), "non-empty tool_calls array is detected");
        Assert(!GeminiTranscriptParser.HasToolCalls(emptyTools), "empty tool_calls array counts as no tool calls");
        Assert(!GeminiTranscriptParser.HasToolCalls(noTools), "absent tool_calls counts as no tool calls");
        DateTime parsedTs = GeminiTranscriptParser.Timestamp(noTools, DateTime.MinValue);
        Assert(parsedTs.Kind == DateTimeKind.Utc && Math.Abs((parsedTs - now).TotalSeconds) < 2, "created_at parses into UTC DateTime");

        Assert(GeminiMonitor.IsAntigravityLanguageServerExecutable(@"C:\Users\11\AppData\Local\Programs\antigravity\resources\bin\language_server.exe"), "antigravity language_server path is accepted");
        Assert(!GeminiMonitor.IsAntigravityLanguageServerExecutable(@"C:\Users\11\AppData\Local\Programs\vscode\language_server.exe"), "unrelated language_server path is excluded");
        Assert(!GeminiMonitor.IsAntigravityLanguageServerExecutable(""), "blank executable path is excluded");

        Assert(!new GeminiSessionTrack { Baseline = true }.CanPrune(now), "baseline session survives until initial read");
        Assert(!new GeminiSessionTrack { Active = true, LastEventUtc = now.AddDays(-20) }.CanPrune(now), "active session is never pruned");
        Assert(new GeminiSessionTrack { Active = false, Baseline = false, LastEventUtc = now.AddDays(-8) }.CanPrune(now), "inactive session older than seven days can be pruned");

        GeminiSessionTrack track = new GeminiSessionTrack { IsUser = true };
        Assert(track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(0, "USER_EXPLICIT", "USER_INPUT", "DONE", now, null)), now) == null && track.Active && track.StartedUtc == now, "USER_INPUT starts an active turn");
        Assert(track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(1, "MODEL", "PLANNER_RESPONSE", "DONE", now.AddSeconds(2), new object[] { new Dictionary<string, object> { { "name", "run_command" } } })), now.AddSeconds(2)) == null && track.Active, "PLANNER_RESPONSE with tool_calls keeps the turn active");
        Assert(track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(2, "MODEL", "GENERIC", "RUNNING", now.AddSeconds(3), null)), now.AddSeconds(3)) == null && track.Active, "GENERIC RUNNING keeps the turn active");
        Assert(track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(3, "MODEL", "GENERIC", "ERROR", now.AddSeconds(4), null)), now.AddSeconds(4)) == null && track.Active && !track.ErrorStallUtc.HasValue, "GENERIC ERROR is a mid-turn tool failure that stays active without stalling");
        Assert(track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(4, "MODEL", "CHECKPOINT", "DONE", now.AddSeconds(5), null)), now.AddSeconds(5)) == null && track.Active, "CHECKPOINT keeps the turn active");
        Assert(track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(5, "MODEL", "PLANNER_RESPONSE", "DONE", now.AddSeconds(6), null)), now.AddSeconds(6)) == "completed" && !track.Active, "PLANNER_RESPONSE DONE without tool_calls completes the turn");

        Assert(track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(6, "SYSTEM", "SYSTEM_MESSAGE", "DONE", now.AddSeconds(20), null)), now.AddSeconds(20)) == null && track.Active && track.StartedUtc == now.AddSeconds(20), "SYSTEM_MESSAGE wakes an idle user conversation");
        Assert(track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(7, "SYSTEM", "SYSTEM_MESSAGE", "DONE", now.AddSeconds(25), null)), now.AddSeconds(25)) == null && track.Active && track.StartedUtc == now.AddSeconds(20), "SYSTEM_MESSAGE while already active preserves original StartedUtc");
        Assert(track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(8, "MODEL", "PLANNER_RESPONSE", "CANCELLED", now.AddSeconds(26), null)), now.AddSeconds(26)) == "interrupted" && !track.Active, "PLANNER_RESPONSE CANCELLED interrupts the turn");

        track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(9, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(30), null)), now.AddSeconds(30));
        Assert(track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(10, "MODEL", "GENERIC", "CANCELED", now.AddSeconds(31), null)), now.AddSeconds(31)) == "interrupted" && !track.Active, "GENERIC CANCELED interrupts the turn");

        track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(11, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(40), null)), now.AddSeconds(40));
        track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(12, "MODEL", "PLANNER_RESPONSE", "ERROR", now.AddSeconds(42), null)), now.AddSeconds(42));
        Assert(track.Active && track.ErrorStallUtc == now.AddSeconds(42), "PLANNER_RESPONSE ERROR keeps turn active and starts error stall clock");
        track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(13, "SYSTEM", "ERROR_MESSAGE", "DONE", now.AddSeconds(50), null)), now.AddSeconds(50));
        Assert(track.Active && track.ErrorStallUtc == now.AddSeconds(42), "follow-up ERROR_MESSAGE does not reset existing ErrorStallUtc");
        track.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(14, "MODEL", "PLANNER_RESPONSE", "DONE", now.AddSeconds(55), new object[] { new Dictionary<string, object> { { "name", "read_file" } } })), now.AddSeconds(55));
        Assert(track.Active && !track.ErrorStallUtc.HasValue, "recovery PLANNER_RESPONSE clears ErrorStallUtc");

        GeminiSessionTrack tail = new GeminiSessionTrack { IsUser = true };
        tail.Apply(GeminiTranscriptParser.ParseLine(GeminiRecord(50, "MODEL", "GENERIC", "DONE", now.AddSeconds(60), null)), now.AddSeconds(60));
        Assert(tail.Active && tail.StartedUtc == now.AddSeconds(57), "startup tail starting mid-turn marks session working without falsely playing received");
    }

    private static void MonitorLifecycleTests(DateTime baseNow)
    {
        // Truncate to whole seconds to match Antigravity's ISO-8601 second resolution.
        DateTime now = new DateTime(baseNow.Year, baseNow.Month, baseNow.Day, baseNow.Hour, baseNow.Minute, baseNow.Second, DateTimeKind.Utc);
        string fixtureParent = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "work", "gemini-tests"));
        string fixtureRoot = Path.Combine(fixtureParent, "gemini-fixtures-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixtureRoot);
        try
        {
            string brainRoot = Path.Combine(fixtureRoot, "brain");
            Directory.CreateDirectory(brainRoot);

            string userFile = TranscriptPath(brainRoot, "user-conv-1");
            string subagentFile = TranscriptPath(brainRoot, "subagent-conv-1");
            File.WriteAllText(userFile,
                GeminiRecord(0, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(-30), null) +
                GeminiRecord(1, "MODEL", "PLANNER_RESPONSE", "DONE", now.AddSeconds(-20), null));
            File.WriteAllText(subagentFile,
                GeminiRecord(0, "SYSTEM", "SYSTEM_MESSAGE", "DONE", now.AddSeconds(-5), null) +
                GeminiRecord(1, "MODEL", "GENERIC", "RUNNING", now.AddSeconds(-2), null));

            ProcessReading proc = new ProcessReading { Running = true, StartedUtc = now.AddMinutes(-10), Source = "Gemini (Antigravity)" };
            PetSnapshot idleCodex = new PetSnapshot { State = "idle", CodexRunning = false, ConnectionStatus = "waiting", Source = "Codex 本地日志", Detail = "等待 Codex 启动" };

            using (GeminiMonitor gemini = new GeminiMonitor(brainRoot, delegate { return proc; }))
            {
                ProviderObservation baseline = gemini.PollForTest(now);
                Assert(baseline.Running && baseline.SessionCount == 1 && baseline.ActiveTasks == 0 && baseline.ConnectionStatus == "connected",
                    "baseline tracks only user transcripts, ignores active subagents, and suppresses historical completion animations");
                PetSnapshot idleMerged = ProviderSnapshotMerger.Merge(idleCodex, baseline, now);
                Assert(idleMerged.State == "idle" && idleMerged.CodexRunning && idleMerged.Detail == "待机中，等你派任务",
                    "idle running Gemini puts Rainbow Dash in standby");

                File.AppendAllText(userFile, GeminiRecord(2, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(1), null));
                PetSnapshot received = ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(2)), now.AddSeconds(2));
                Assert(received.State == "received" && received.ActiveTasks == 1 && received.Detail == "收到 Gemini 任务，准备起飞！",
                    "fresh USER_INPUT triggers the two-second received animation with Gemini detail");

                PetSnapshot working = ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(4)), now.AddSeconds(4));
                Assert(working.State == "working" && working.ActiveTasks == 1 && working.Detail == "正在处理 1 个 Gemini 任务",
                    "active Gemini turn transitions smoothly to working");

                File.AppendAllText(userFile,
                    GeminiRecord(3, "MODEL", "PLANNER_RESPONSE", "DONE", now.AddSeconds(5), new object[] { new Dictionary<string, object> { { "name", "run_command" } } }) +
                    GeminiRecord(4, "MODEL", "GENERIC", "RUNNING", now.AddSeconds(6), null) +
                    GeminiRecord(5, "MODEL", "GENERIC", "DONE", now.AddSeconds(7), null));
                PetSnapshot midTools = ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(8)), now.AddSeconds(8));
                Assert(midTools.State == "working" && midTools.ActiveTasks == 1, "tool calls and GENERIC steps keep Rainbow Dash working");

                File.AppendAllText(userFile, GeminiRecord(6, "MODEL", "PLANNER_RESPONSE", "DONE", now.AddSeconds(10), null));
                PetSnapshot completed = ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(11)), now.AddSeconds(11));
                Assert(completed.State == "completed" && completed.ActiveTasks == 0 && completed.Detail == "Gemini 任务完成！",
                    "final PLANNER_RESPONSE without tool_calls triggers completed");
                Assert(ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(16)), now.AddSeconds(16)).State == "completed",
                    "completed animation lasts six seconds");
                Assert(ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(18)), now.AddSeconds(18)).State == "idle",
                    "completed expires back into idle");

                File.AppendAllText(userFile,
                    GeminiRecord(7, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(20), null) +
                    GeminiRecord(8, "MODEL", "PLANNER_RESPONSE", "DONE", now.AddSeconds(21), null));
                Assert(ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(21)), now.AddSeconds(21)).State == "completed",
                    "second turn completes normally");
                File.AppendAllText(userFile, GeminiRecord(9, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(21), null));
                Assert(ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(22)), now.AddSeconds(22)).State == "received",
                    "same-second follow-up USER_INPUT immediately transitions to received");

                File.AppendAllText(userFile, GeminiRecord(10, "MODEL", "PLANNER_RESPONSE", "CANCELLED", now.AddSeconds(25), null));
                PetSnapshot interrupted = ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(26)), now.AddSeconds(26));
                Assert(interrupted.State == "interrupted" && interrupted.ActiveTasks == 0 && interrupted.Detail == "Gemini 任务已中断，随时再出发",
                    "CANCELLED status triggers interrupted animation");
                Assert(ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(33)), now.AddSeconds(33)).State == "interrupted",
                    "interrupted holds for eight seconds");
                Assert(ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(35)), now.AddSeconds(35)).State == "idle",
                    "interrupted expires back to idle");

                File.AppendAllText(userFile, GeminiRecord(11, "SYSTEM", "SYSTEM_MESSAGE", "DONE", now.AddSeconds(40), null));
                Assert(ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(43)), now.AddSeconds(43)).State == "working",
                    "SYSTEM_MESSAGE wakeup in user conversation resumes working");
                File.AppendAllText(userFile, GeminiRecord(12, "MODEL", "PLANNER_RESPONSE", "DONE", now.AddSeconds(45), null));
                Assert(ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(46)), now.AddSeconds(46)).State == "completed",
                    "wakeup turn finishes with completed on final PLANNER_RESPONSE");

                File.AppendAllText(userFile,
                    GeminiRecord(13, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(60), null) +
                    GeminiRecord(14, "SYSTEM", "ERROR_MESSAGE", "DONE", now.AddSeconds(65), null));
                Assert(ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(100)), now.AddSeconds(100)).State == "working",
                    "ERROR_MESSAGE keeps task working during retry window");
                File.AppendAllText(userFile,
                    GeminiRecord(15, "MODEL", "PLANNER_RESPONSE", "DONE", now.AddSeconds(110), new object[] { new Dictionary<string, object> { { "name", "read_file" } } }));
                Assert(ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(200)), now.AddSeconds(200)).State == "working",
                    "recovery PLANNER_RESPONSE cancels error-stall timer so long working turns never time out");

                File.AppendAllText(userFile, GeminiRecord(16, "SYSTEM", "ERROR_MESSAGE", "DONE", now.AddSeconds(210), null));
                Assert(ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(295)), now.AddSeconds(295)).State == "working",
                    "error stall stays working before ninety seconds");
                PetSnapshot stalled = ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(301)), now.AddSeconds(301));
                Assert(stalled.State == "interrupted" && stalled.ActiveTasks == 0,
                    "ninety-second unrecovered error stall settles cleanly to interrupted");
                Assert(ProviderSnapshotMerger.Merge(idleCodex, gemini.PollForTest(now.AddSeconds(310)), now.AddSeconds(310)).State == "idle",
                    "settled error stall returns to idle and does not repeat");

                File.AppendAllText(userFile, GeminiRecord(17, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(320), null));
                Assert(gemini.PollForTest(now.AddSeconds(323)).ActiveTasks == 1, "new active task established before process absence test");

                proc = new ProcessReading { Running = false, Complete = true };
                gemini.PollForTest(now.AddSeconds(326));
                ProviderObservation duringDebounce = gemini.PollForTest(now.AddSeconds(339));
                Assert(duringDebounce.Running && duringDebounce.ActiveTasks == 1, "brief Antigravity absence under fifteen seconds preserves active task");

                proc = new ProcessReading { Running = false, Complete = false };
                ProviderObservation incomplete = gemini.PollForTest(now.AddSeconds(360));
                Assert(incomplete.Running && incomplete.ActiveTasks == 1 && incomplete.ConnectionStatus == "retrying",
                    "incomplete process enumeration cannot confirm Antigravity exit");

                proc = new ProcessReading { Running = false, Complete = true };
                gemini.PollForTest(now.AddSeconds(363));
                ProviderObservation exited = gemini.PollForTest(now.AddSeconds(380));
                Assert(!exited.Running && exited.ActiveTasks == 0 && ProviderSnapshotMerger.Merge(idleCodex, exited, now.AddSeconds(380)).State == "idle",
                    "confirmed Antigravity exit clears abandoned turn without faking completed");

                proc = new ProcessReading { Running = true, StartedUtc = now.AddSeconds(385), Source = "Gemini (Antigravity)" };
                ProviderObservation freshProc = gemini.PollForTest(now.AddSeconds(386));
                Assert(freshProc.Running && freshProc.ActiveTasks == 0,
                    "fresh Antigravity launch does not resurrect an abandoned pre-launch turn");

                File.AppendAllText(userFile, GeminiRecord(18, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(390), null));
                Assert(gemini.PollForTest(now.AddSeconds(393)).ActiveTasks == 1, "post-launch turn is active");
                using (FileStream locked = new FileStream(userFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    ProviderObservation retrying = gemini.PollForTest(now.AddSeconds(396));
                    Assert(retrying.ConnectionStatus == "retrying" && retrying.ActiveTasks == 1 && retrying.LastReadFailure == "gemini-read: IOException",
                        "temporary transcript lock preserves active task and reports retrying");
                }
                ProviderObservation recovered = gemini.PollForTest(now.AddSeconds(397));
                Assert(recovered.ConnectionStatus == "connected" && recovered.ActiveTasks == 1,
                    "transcript monitor recovers automatically once sharing lock clears");
            }

            string staleBrain = Path.Combine(fixtureRoot, "stale-brain");
            string staleFile = TranscriptPath(staleBrain, "stale-error-conv");
            File.WriteAllText(staleFile,
                GeminiRecord(0, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(-200), null) +
                GeminiRecord(1, "SYSTEM", "ERROR_MESSAGE", "DONE", now.AddSeconds(-150), null));
            using (GeminiMonitor staleMonitor = new GeminiMonitor(staleBrain, delegate { return new ProcessReading { Running = true, StartedUtc = now.AddMinutes(-10), Source = "Gemini (Antigravity)" }; }))
            {
                ProviderObservation obs = staleMonitor.PollForTest(now);
                Assert(obs.ActiveTasks == 0 && String.IsNullOrEmpty(obs.TransientState),
                    "startup replay of an old stalled error settles quietly to idle without flashing interrupted");
            }

            string pendingBrain = Path.Combine(fixtureRoot, "pending-brain");
            string pendingFile = TranscriptPath(pendingBrain, "pending-conv");
            File.WriteAllText(pendingFile, "{\"step_index\":0,\"source\":");
            using (GeminiMonitor pendingMonitor = new GeminiMonitor(pendingBrain, delegate { return new ProcessReading { Running = true, StartedUtc = now.AddMinutes(-1), Source = "Gemini (Antigravity)" }; }))
            {
                Assert(pendingMonitor.PollForTest(now).SessionCount == 0, "unfinished transcript header is not misclassified");
                File.WriteAllText(pendingFile, GeminiRecord(0, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(1), null));
                ProviderObservation retried = pendingMonitor.PollForTest(now.AddSeconds(3));
                Assert(retried.SessionCount == 1 && retried.ActiveTasks == 1, "unfinished transcript header retries promptly without a one-minute delay");
            }
        }
        finally
        {
            string absoluteFixture = Path.GetFullPath(fixtureRoot);
            if (!absoluteFixture.StartsWith(fixtureParent.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new Exception("fixture cleanup escaped workspace");
            Directory.Delete(absoluteFixture, true);
        }
    }

    private static void MergerAndIntegrationTests(DateTime baseNow)
    {
        DateTime now = new DateTime(baseNow.Year, baseNow.Month, baseNow.Day, baseNow.Hour, baseNow.Minute, baseNow.Second, DateTimeKind.Utc);

        PetSnapshot codexWithQuota = new PetSnapshot
        {
            State = "idle",
            CodexRunning = true,
            ActiveTasks = 0,
            SessionCount = 2,
            ConnectionStatus = "connected",
            ProcessSource = "OpenAI.Codex desktop",
            Source = "Codex 本地日志",
            Detail = "待机中，等你派任务",
            FiveHourRemaining = 83,
            WeekRemaining = 61,
            QuotaStatus = "ok",
            QuotaSource = "account/rateLimits/read"
        };
        Assert(Object.ReferenceEquals(ProviderSnapshotMerger.Merge(codexWithQuota, null, now), codexWithQuota),
            "null Gemini observation returns Codex snapshot untouched");

        ProviderObservation geminiWorking = new ProviderObservation
        {
            Running = true,
            ActiveTasks = 1,
            SessionCount = 1,
            LatestStartedUtc = now.AddSeconds(-15),
            ConnectionStatus = "connected",
            ProcessSource = "Gemini (Antigravity)",
            LastObservedUtc = now.AddSeconds(-15)
        };
        PetSnapshot codexIdleGeminiWorking = ProviderSnapshotMerger.Merge(codexWithQuota, geminiWorking, now);
        Assert(codexIdleGeminiWorking.State == "working" && codexIdleGeminiWorking.ActiveTasks == 1 && codexIdleGeminiWorking.SessionCount == 3 &&
            codexIdleGeminiWorking.Detail == "正在处理 1 个 Gemini 任务" &&
            codexIdleGeminiWorking.ProcessSource == "OpenAI.Codex desktop + Gemini (Antigravity)" &&
            codexIdleGeminiWorking.FiveHourRemaining == 83 && codexIdleGeminiWorking.WeekRemaining == 61 &&
            codexIdleGeminiWorking.QuotaStatus == "ok" && codexIdleGeminiWorking.QuotaSource == "account/rateLimits/read",
            "Codex idle + Gemini working animates working while preserving all Codex quota fields");

        PetSnapshot codexWorking = codexWithQuota.Copy();
        codexWorking.State = "working";
        codexWorking.ActiveTasks = 1;
        codexWorking.CodexLatestStartedUtc = now.AddSeconds(-30);
        codexWorking.Detail = "正在处理 1 个任务";
        PetSnapshot bothWorking = ProviderSnapshotMerger.Merge(codexWorking, geminiWorking, now);
        Assert(bothWorking.State == "working" && bothWorking.ActiveTasks == 2 && bothWorking.Detail == "正在处理 2 个任务（Codex + Gemini）",
            "Codex working + Gemini working sums active tasks and labels both providers");

        ProviderObservation geminiCompletedJustNow = new ProviderObservation
        {
            Running = true,
            ActiveTasks = 0,
            SessionCount = 1,
            TransientState = "completed",
            TransientAt = now.AddSeconds(-1),
            TransientUntil = now.AddSeconds(5),
            ConnectionStatus = "connected",
            ProcessSource = "Gemini (Antigravity)"
        };
        PetSnapshot briefOverCodex = ProviderSnapshotMerger.Merge(codexWorking, geminiCompletedJustNow, now);
        Assert(briefOverCodex.State == "completed" && briefOverCodex.ActiveTasks == 1 && briefOverCodex.Detail == "Gemini 任务完成！ · 另有 1 个任务进行中",
            "recent Gemini completion shows a brief celebration while Codex remains active");
        PetSnapshot resumedCodex = ProviderSnapshotMerger.Merge(codexWorking, geminiCompletedJustNow, now.AddSeconds(3));
        Assert(resumedCodex.State == "working" && resumedCodex.ActiveTasks == 1 && resumedCodex.Detail == "正在处理 1 个任务",
            "after three seconds the active Codex task resumes working with exact Codex wording");

        ProviderObservation inactiveGeminiError = new ProviderObservation
        {
            Running = false,
            SessionCount = 0,
            ConnectionStatus = "retrying",
            LastReadFailure = "gemini-process: Win32Exception",
            LastReadFailureUtc = now
        };
        Assert(ProviderSnapshotMerger.Merge(codexWithQuota, inactiveGeminiError, now).ConnectionStatus == "connected",
            "inactive provider check error does not turn a cleanly connected provider into retrying");

        Assert(ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = true, ConnectionStatus = "connected", ProcessSource = "OpenAI.Codex desktop" }) == "本机 ChatGPT / Codex 状态已同步",
            "ConnectionLabel formats Codex-only connected state");
        Assert(ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = true, ConnectionStatus = "connected", ProcessSource = "Gemini (Antigravity)" }) == "本机 Gemini 状态已同步",
            "ConnectionLabel formats Gemini-only connected state");
        Assert(ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = true, ConnectionStatus = "connected", ProcessSource = "OpenAI.Codex desktop + Gemini (Antigravity)" }) == "本机 ChatGPT / Codex · Gemini 状态已同步",
            "ConnectionLabel formats combined Codex and Gemini connected state");
        Assert(ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = true, ConnectionStatus = "retrying" }).Contains("自动重连"),
            "ConnectionLabel formats retrying state");
        Assert(ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = false, ConnectionStatus = "waiting" }).Contains("等待") &&
            ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = false, ConnectionStatus = "waiting" }).Contains("Gemini"),
            "ConnectionLabel formats waiting state mentioning Gemini");
        Assert(ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = true, ConnectionStatus = "waiting" }) == "正在同步本机任务状态…",
            "ConnectionLabel formats running-but-syncing state");

        string fixtureParent = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "work", "gemini-tests"));
        string fixtureRoot = Path.Combine(fixtureParent, "integrated-" + Guid.NewGuid().ToString("N"));
        string codexRoot = Path.Combine(fixtureRoot, "codex");
        string brainRoot = Path.Combine(fixtureRoot, "brain");
        Directory.CreateDirectory(codexRoot);
        Directory.CreateDirectory(brainRoot);
        try
        {
            string codexFile = Path.Combine(codexRoot, "rollout-codex.jsonl");
            string geminiFile = TranscriptPath(brainRoot, "integrated-conv");
            File.WriteAllText(codexFile, CodexMetadataLine() + CodexEventLine(now.AddSeconds(-20), "task_started", "codex-turn"));
            File.WriteAllText(geminiFile, GeminiRecord(0, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(-15), null));

            ProcessReading codexProc = new ProcessReading { Running = true, StartedUtc = now.AddMinutes(-5), Source = "OpenAI.Codex desktop" };
            ProcessReading geminiProc = new ProcessReading { Running = true, StartedUtc = now.AddMinutes(-5), Source = "Gemini (Antigravity)" };

            GeminiMonitor geminiMonitor = new GeminiMonitor(brainRoot, delegate { return geminiProc; });
            using (CodexMonitor monitor = new CodexMonitor(codexRoot, delegate { return codexProc; }, false, null, false, geminiMonitor))
            {
                monitor.PollForTest(now);
                PetSnapshot both = monitor.Read();
                Assert(both.CodexRunning && both.ActiveTasks == 2 && both.SessionCount == 2 && both.State == "working" &&
                    both.Detail == "正在处理 2 个任务（Codex + Gemini）" &&
                    both.ProcessSource == "OpenAI.Codex desktop + Gemini (Antigravity)" &&
                    both.ConnectionStatus == "connected",
                    "integrated monitor tracks simultaneous Codex and Gemini tasks");

                codexProc = new ProcessReading { Running = false, Complete = true };
                monitor.PollForTest(now.AddSeconds(3));
                monitor.PollForTest(now.AddSeconds(20));
                PetSnapshot geminiOnly = monitor.Read();
                Assert(geminiOnly.CodexRunning && geminiOnly.ActiveTasks == 1 && geminiOnly.State == "working" &&
                    geminiOnly.Detail == "正在处理 1 个 Gemini 任务" &&
                    geminiOnly.ProcessSource == "Gemini (Antigravity)" &&
                    geminiOnly.ConnectionStatus == "connected",
                    "Codex exit leaves active Gemini task running without interruption");

                File.Delete(geminiFile);
                monitor.PollForTest(now.AddSeconds(21));
                Assert(monitor.Read().ActiveTasks == 0, "deleted Gemini transcript clears active count");
                File.WriteAllText(geminiFile, GeminiRecord(0, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(22), null));
                monitor.RefreshQuota();
                monitor.PollForTest(now.AddSeconds(22));
                Assert(monitor.Read().ActiveTasks == 1 && monitor.Read().State == "received",
                    "RefreshQuota triggers immediate Gemini rediscovery");
            }
        }
        finally
        {
            string absoluteFixture = Path.GetFullPath(fixtureRoot);
            if (!absoluteFixture.StartsWith(fixtureParent.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new Exception("integrated fixture cleanup escaped workspace");
            Directory.Delete(absoluteFixture, true);
        }
    }

    private static void TaskEventAndDurationParityTests(DateTime baseNow)
    {
        DateTime now = new DateTime(baseNow.Year, baseNow.Month, baseNow.Day, baseNow.Hour, baseNow.Minute, baseNow.Second, DateTimeKind.Utc);

        ProviderTaskEvent clampedLow = new ProviderTaskEvent("codex", "completed", now, -12, 1);
        ProviderTaskEvent clampedHigh = new ProviderTaskEvent("gemini", "interrupted", now, 999999, 2);
        Assert(clampedLow.DurationSeconds == 0 && clampedHigh.DurationSeconds == 86400,
            "ProviderTaskEvent clamps duration seconds into [0, 86400]");
        Assert(ProviderTaskEvent.ClampDurationSeconds(DateTime.MinValue, now) == 0 &&
            ProviderTaskEvent.ClampDurationSeconds(now, now.AddSeconds(-5)) == 0 &&
            ProviderTaskEvent.ClampDurationSeconds(now, now.AddDays(2)) == 86400 &&
            ProviderTaskEvent.ClampDurationSeconds(now, now.AddSeconds(42)) == 42,
            "ClampDurationSeconds handles missing starts, reversed clocks, and 24h ceiling");
        Assert(clampedLow.Key == "codex:1:" + now.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) &&
            clampedHigh.Key != clampedLow.Key,
            "ProviderTaskEvent.Key uniquely encodes provider, sequence, and occurrence ticks");

        string fixtureParent = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "work", "gemini-tests"));
        string fixtureRoot = Path.Combine(fixtureParent, "parity-" + Guid.NewGuid().ToString("N"));
        string codexOnlyRoot = Path.Combine(fixtureRoot, "codex-only");
        string geminiOnlyRoot = Path.Combine(fixtureRoot, "gemini-only");
        string bothCodexRoot = Path.Combine(fixtureRoot, "both-codex");
        string bothBrainRoot = Path.Combine(fixtureRoot, "both-brain");
        Directory.CreateDirectory(codexOnlyRoot);
        Directory.CreateDirectory(geminiOnlyRoot);
        Directory.CreateDirectory(bothCodexRoot);
        Directory.CreateDirectory(bothBrainRoot);
        try
        {
            string codexFile = Path.Combine(codexOnlyRoot, "rollout-parity.jsonl");
            File.WriteAllText(codexFile,
                CodexMetadataLine() +
                CodexEventLine(now.AddSeconds(-40), "task_started", "hist-turn") +
                CodexEventLine(now.AddSeconds(-20), "task_complete", "hist-turn"));
            ProcessReading codexProc = new ProcessReading { Running = true, StartedUtc = now.AddMinutes(-5), Source = "OpenAI.Codex desktop" };

            using (CodexMonitor codexMonitor = new CodexMonitor(codexOnlyRoot, delegate { return codexProc; }, false))
            {
                codexMonitor.PollForTest(now);
                PetSnapshot baseline = codexMonitor.Read();
                Assert(baseline.CodexTerminalEvent == null && baseline.LatestTerminalEvent == null &&
                    baseline.CodexActiveTasks == 0 && baseline.GeminiActiveTasks == 0 &&
                    baseline.ActiveProvider == "" && !baseline.OldestActiveStartedUtc.HasValue,
                    "historical Codex replay emits no terminal event and leaves active metadata empty");

                File.AppendAllText(codexFile, CodexEventLine(now.AddSeconds(10), "task_started", "live-1"));
                codexMonitor.PollForTest(now.AddSeconds(15));
                PetSnapshot activeCodex = codexMonitor.Read();
                Assert(activeCodex.CodexActiveTasks == 1 && activeCodex.GeminiActiveTasks == 0 &&
                    activeCodex.ActiveProvider == "codex" && activeCodex.OldestActiveStartedUtc == now.AddSeconds(10),
                    "active Codex task populates CodexActiveTasks, ActiveProvider, and OldestActiveStartedUtc");

                File.AppendAllText(codexFile, CodexEventLine(now.AddSeconds(55), "task_complete", "live-1"));
                codexMonitor.PollForTest(now.AddSeconds(56));
                PetSnapshot doneCodex = codexMonitor.Read();
                Assert(doneCodex.CodexTerminalEvent != null && doneCodex.LatestTerminalEvent != null &&
                    doneCodex.CodexTerminalEvent.Provider == "codex" &&
                    doneCodex.CodexTerminalEvent.State == "completed" &&
                    doneCodex.CodexTerminalEvent.OccurredUtc == now.AddSeconds(55) &&
                    doneCodex.CodexTerminalEvent.DurationSeconds == 45 &&
                    doneCodex.CodexTerminalEvent.Sequence == 1 &&
                    doneCodex.LatestTerminalEvent.Key == doneCodex.CodexTerminalEvent.Key &&
                    !doneCodex.OldestActiveStartedUtc.HasValue && doneCodex.ActiveProvider == "",
                    "live Codex completion emits CodexTerminalEvent and LatestTerminalEvent with exact duration and sequence");

                string firstCodexKey = doneCodex.CodexTerminalEvent.Key;
                codexMonitor.PollForTest(now.AddSeconds(65));
                PetSnapshot afterTransient = codexMonitor.Read();
                Assert(afterTransient.State == "idle" && afterTransient.CodexTerminalEvent != null &&
                    afterTransient.CodexTerminalEvent.Key == firstCodexKey &&
                    afterTransient.LatestTerminalEvent != null && afterTransient.LatestTerminalEvent.Key == firstCodexKey,
                    "CodexTerminalEvent persists after visual transient expiry so delayed UI polls never miss a completion");

                File.AppendAllText(codexFile,
                    CodexEventLine(now.AddSeconds(70), "task_started", "live-2") +
                    CodexEventLine(now.AddSeconds(92), "turn_aborted", "live-2"));
                codexMonitor.PollForTest(now.AddSeconds(93));
                PetSnapshot abortedCodex = codexMonitor.Read();
                Assert(abortedCodex.CodexTerminalEvent != null &&
                    abortedCodex.CodexTerminalEvent.State == "interrupted" &&
                    abortedCodex.CodexTerminalEvent.DurationSeconds == 22 &&
                    abortedCodex.CodexTerminalEvent.Sequence == 2 &&
                    abortedCodex.CodexTerminalEvent.Key != firstCodexKey,
                    "subsequent live Codex interruption advances Sequence and Key with accurate duration");
            }

            string geminiFile = TranscriptPath(geminiOnlyRoot, "gemini-parity-conv");
            File.WriteAllText(geminiFile,
                GeminiRecord(0, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(-40), null) +
                GeminiRecord(1, "MODEL", "PLANNER_RESPONSE", "DONE", now.AddSeconds(-20), null));
            ProcessReading geminiProc = new ProcessReading { Running = true, StartedUtc = now.AddMinutes(-5), Source = "Gemini (Antigravity)" };
            PetSnapshot idleCodex = new PetSnapshot { State = "idle", CodexRunning = false, ConnectionStatus = "waiting", Source = "Codex 本地日志", Detail = "等待 Codex 启动" };

            using (GeminiMonitor geminiMonitor = new GeminiMonitor(geminiOnlyRoot, delegate { return geminiProc; }))
            {
                PetSnapshot baseline = ProviderSnapshotMerger.Merge(idleCodex, geminiMonitor.PollForTest(now), now);
                Assert(baseline.GeminiTerminalEvent == null && baseline.LatestTerminalEvent == null &&
                    baseline.GeminiActiveTasks == 0 && baseline.ActiveProvider == "" && !baseline.OldestActiveStartedUtc.HasValue,
                    "historical Gemini replay emits no terminal event");

                File.AppendAllText(geminiFile, GeminiRecord(2, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(10), null));
                PetSnapshot activeGemini = ProviderSnapshotMerger.Merge(idleCodex, geminiMonitor.PollForTest(now.AddSeconds(15)), now.AddSeconds(15));
                Assert(activeGemini.GeminiActiveTasks == 1 && activeGemini.CodexActiveTasks == 0 &&
                    activeGemini.ActiveProvider == "gemini" && activeGemini.OldestActiveStartedUtc == now.AddSeconds(10),
                    "active Gemini task populates GeminiActiveTasks, ActiveProvider, and OldestActiveStartedUtc");

                File.AppendAllText(geminiFile, GeminiRecord(3, "MODEL", "PLANNER_RESPONSE", "DONE", now.AddSeconds(47), null));
                PetSnapshot completedGemini = ProviderSnapshotMerger.Merge(idleCodex, geminiMonitor.PollForTest(now.AddSeconds(48)), now.AddSeconds(48));
                Assert(completedGemini.GeminiTerminalEvent != null && completedGemini.LatestTerminalEvent != null &&
                    completedGemini.GeminiTerminalEvent.Provider == "gemini" &&
                    completedGemini.GeminiTerminalEvent.State == "completed" &&
                    completedGemini.GeminiTerminalEvent.OccurredUtc == now.AddSeconds(47) &&
                    completedGemini.GeminiTerminalEvent.DurationSeconds == 37 &&
                    completedGemini.GeminiTerminalEvent.Sequence == 1 &&
                    completedGemini.LatestTerminalEvent.Key == completedGemini.GeminiTerminalEvent.Key,
                    "live Gemini completion produces GeminiTerminalEvent and LatestTerminalEvent with exact duration and sequence");

                string firstGeminiKey = completedGemini.GeminiTerminalEvent.Key;
                PetSnapshot afterGeminiTransient = ProviderSnapshotMerger.Merge(idleCodex, geminiMonitor.PollForTest(now.AddSeconds(56)), now.AddSeconds(56));
                Assert(afterGeminiTransient.State == "idle" && afterGeminiTransient.GeminiTerminalEvent != null &&
                    afterGeminiTransient.GeminiTerminalEvent.Key == firstGeminiKey,
                    "GeminiTerminalEvent persists after visual transient expiry");

                File.AppendAllText(geminiFile,
                    GeminiRecord(4, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(60), null) +
                    GeminiRecord(5, "MODEL", "PLANNER_RESPONSE", "CANCELLED", now.AddSeconds(78), null));
                PetSnapshot cancelledGemini = ProviderSnapshotMerger.Merge(idleCodex, geminiMonitor.PollForTest(now.AddSeconds(79)), now.AddSeconds(79));
                Assert(cancelledGemini.GeminiTerminalEvent != null &&
                    cancelledGemini.GeminiTerminalEvent.State == "interrupted" &&
                    cancelledGemini.GeminiTerminalEvent.OccurredUtc == now.AddSeconds(78) &&
                    cancelledGemini.GeminiTerminalEvent.DurationSeconds == 18 &&
                    cancelledGemini.GeminiTerminalEvent.Sequence == 2 &&
                    cancelledGemini.GeminiTerminalEvent.Key != firstGeminiKey,
                    "live Gemini cancellation emits interrupted event with exact duration and monotonic sequence");

                string secondGeminiKey = cancelledGemini.GeminiTerminalEvent.Key;
                File.AppendAllText(geminiFile,
                    GeminiRecord(6, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(90), null) +
                    GeminiRecord(7, "SYSTEM", "ERROR_MESSAGE", "DONE", now.AddSeconds(105), null));
                geminiMonitor.PollForTest(now.AddSeconds(120));
                PetSnapshot stalledGemini = ProviderSnapshotMerger.Merge(idleCodex, geminiMonitor.PollForTest(now.AddSeconds(196)), now.AddSeconds(196));
                Assert(stalledGemini.State == "interrupted" && stalledGemini.GeminiTerminalEvent != null &&
                    stalledGemini.GeminiTerminalEvent.Provider == "gemini" &&
                    stalledGemini.GeminiTerminalEvent.State == "interrupted" &&
                    stalledGemini.GeminiTerminalEvent.OccurredUtc == now.AddSeconds(196) &&
                    stalledGemini.GeminiTerminalEvent.DurationSeconds == 106 &&
                    stalledGemini.GeminiTerminalEvent.Sequence == 3 &&
                    stalledGemini.GeminiTerminalEvent.Key != secondGeminiKey &&
                    stalledGemini.LatestTerminalEvent != null && stalledGemini.LatestTerminalEvent.Key == stalledGemini.GeminiTerminalEvent.Key,
                    "live Gemini error-stall interruption emits interrupted event with duration from task start to settle time and monotonic sequence");
            }

            string codexFile1 = Path.Combine(bothCodexRoot, "rollout-a.jsonl");
            string codexFile2 = Path.Combine(bothCodexRoot, "rollout-b.jsonl");
            string bothGeminiFile = TranscriptPath(bothBrainRoot, "both-conv");
            File.WriteAllText(codexFile1,
                CodexMetadataLine() +
                CodexEventLine(now.AddSeconds(-60), "task_started", "hist-c1") +
                CodexEventLine(now.AddSeconds(-50), "task_complete", "hist-c1"));
            File.WriteAllText(codexFile2,
                CodexMetadataLine() +
                CodexEventLine(now.AddSeconds(-60), "task_started", "hist-c2") +
                CodexEventLine(now.AddSeconds(-50), "task_complete", "hist-c2"));
            File.WriteAllText(bothGeminiFile,
                GeminiRecord(0, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(-60), null) +
                GeminiRecord(1, "MODEL", "PLANNER_RESPONSE", "DONE", now.AddSeconds(-50), null));

            GeminiMonitor integratedGemini = new GeminiMonitor(bothBrainRoot, delegate { return geminiProc; });
            using (CodexMonitor integrated = new CodexMonitor(bothCodexRoot, delegate { return codexProc; }, false, null, false, integratedGemini))
            {
                integrated.PollForTest(now);
                Assert(integrated.Read().CodexTerminalEvent == null && integrated.Read().GeminiTerminalEvent == null &&
                    integrated.Read().LatestTerminalEvent == null,
                    "integrated baseline starts with clean null terminal events");

                File.AppendAllText(codexFile1, CodexEventLine(now.AddSeconds(10), "task_started", "c1"));
                File.AppendAllText(bothGeminiFile, GeminiRecord(2, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(15), null));
                File.AppendAllText(codexFile2, CodexEventLine(now.AddSeconds(25), "task_started", "c2"));
                integrated.PollForTest(now.AddSeconds(30));
                PetSnapshot simultaneous = integrated.Read();
                Assert(simultaneous.ActiveTasks == 3 && simultaneous.CodexActiveTasks == 2 &&
                    simultaneous.GeminiActiveTasks == 1 && simultaneous.ActiveProvider == "both" &&
                    simultaneous.OldestActiveStartedUtc == now.AddSeconds(10),
                    "simultaneous Codex and Gemini tasks report per-provider counts, ActiveProvider both, and earliest active start");

                File.AppendAllText(codexFile1, CodexEventLine(now.AddSeconds(35), "task_complete", "c1"));
                integrated.PollForTest(now.AddSeconds(36));
                PetSnapshot afterFirstCodex = integrated.Read();
                Assert(afterFirstCodex.ActiveTasks == 2 && afterFirstCodex.CodexActiveTasks == 1 &&
                    afterFirstCodex.GeminiActiveTasks == 1 && afterFirstCodex.ActiveProvider == "both" &&
                    afterFirstCodex.OldestActiveStartedUtc == now.AddSeconds(15) &&
                    afterFirstCodex.CodexTerminalEvent != null && afterFirstCodex.CodexTerminalEvent.DurationSeconds == 25 &&
                    afterFirstCodex.CodexTerminalEvent.Sequence == 1 && afterFirstCodex.GeminiTerminalEvent == null &&
                    afterFirstCodex.LatestTerminalEvent != null && afterFirstCodex.LatestTerminalEvent.Key == afterFirstCodex.CodexTerminalEvent.Key,
                    "completing oldest Codex task advances OldestActiveStartedUtc to active Gemini task and records Codex completion");

                File.AppendAllText(codexFile2, CodexEventLine(now.AddSeconds(37), "task_complete", "c2"));
                File.AppendAllText(bothGeminiFile, GeminiRecord(3, "MODEL", "PLANNER_RESPONSE", "DONE", now.AddSeconds(38), null));
                integrated.PollForTest(now.AddSeconds(40));
                PetSnapshot interleavedDone = integrated.Read();
                Assert(interleavedDone.ActiveTasks == 0 && interleavedDone.CodexActiveTasks == 0 &&
                    interleavedDone.GeminiActiveTasks == 0 && interleavedDone.ActiveProvider == "" &&
                    !interleavedDone.OldestActiveStartedUtc.HasValue,
                    "completing remaining tasks clears active counts, ActiveProvider, and OldestActiveStartedUtc");
                Assert(interleavedDone.CodexTerminalEvent != null && interleavedDone.GeminiTerminalEvent != null &&
                    interleavedDone.CodexTerminalEvent.Provider == "codex" &&
                    interleavedDone.CodexTerminalEvent.State == "completed" &&
                    interleavedDone.CodexTerminalEvent.DurationSeconds == 12 &&
                    interleavedDone.CodexTerminalEvent.Sequence == 2 &&
                    interleavedDone.GeminiTerminalEvent.Provider == "gemini" &&
                    interleavedDone.GeminiTerminalEvent.State == "completed" &&
                    interleavedDone.GeminiTerminalEvent.DurationSeconds == 23 &&
                    interleavedDone.GeminiTerminalEvent.Sequence == 1 &&
                    interleavedDone.LatestTerminalEvent != null &&
                    interleavedDone.LatestTerminalEvent.Key == interleavedDone.GeminiTerminalEvent.Key,
                    "interleaved completions preserve BOTH CodexTerminalEvent and GeminiTerminalEvent without shadowing while setting LatestTerminalEvent to the later occurrence");
            }

            ProviderTaskEvent tieCodex = new ProviderTaskEvent("codex", "completed", now, 10, 1);
            ProviderTaskEvent tieGemini = new ProviderTaskEvent("gemini", "completed", now, 12, 1);
            PetSnapshot codexTieBase = new PetSnapshot
            {
                CodexRunning = true,
                CodexTransientState = "completed",
                CodexTransientAt = now,
                CodexTransientUntil = now.AddSeconds(5),
                CodexTerminalEvent = tieCodex,
                LatestTerminalEvent = tieCodex
            };
            ProviderObservation geminiTieLaterTransient = new ProviderObservation
            {
                Running = true,
                TransientState = "completed",
                TransientAt = now,
                TransientUntil = now.AddSeconds(6),
                LastTerminalEvent = tieGemini
            };
            PetSnapshot mergedPreferGemini = ProviderSnapshotMerger.Merge(codexTieBase, geminiTieLaterTransient, now);
            Assert(mergedPreferGemini.LatestTerminalEvent != null && mergedPreferGemini.LatestTerminalEvent.Key == tieGemini.Key &&
                mergedPreferGemini.CodexTerminalEvent != null && mergedPreferGemini.CodexTerminalEvent.Key == tieCodex.Key,
                "equal OccurredUtc prefers Gemini when termIsGemini is true while preserving both events");

            ProviderObservation geminiTieEarlierTransient = new ProviderObservation
            {
                Running = true,
                TransientState = "completed",
                TransientAt = now,
                TransientUntil = now.AddSeconds(4),
                LastTerminalEvent = tieGemini
            };
            PetSnapshot mergedPreferCodex = ProviderSnapshotMerger.Merge(codexTieBase, geminiTieEarlierTransient, now);
            Assert(mergedPreferCodex.LatestTerminalEvent != null && mergedPreferCodex.LatestTerminalEvent.Key == tieCodex.Key &&
                mergedPreferCodex.GeminiTerminalEvent != null && mergedPreferCodex.GeminiTerminalEvent.Key == tieGemini.Key,
                "equal OccurredUtc prefers Codex when termIsGemini is false while preserving both events");
        }
        finally
        {
            string absoluteFixture = Path.GetFullPath(fixtureRoot);
            if (!absoluteFixture.StartsWith(fixtureParent.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new Exception("parity fixture cleanup escaped workspace");
            Directory.Delete(absoluteFixture, true);
        }
    }

    public static int Main()
    {
        try
        {
            DateTime now = DateTime.UtcNow;
            ParserAndStateMachineTests(now);
            MonitorLifecycleTests(now);
            MergerAndIntegrationTests(now);
            TaskEventAndDurationParityTests(now);
            Console.WriteLine("PASS " + tests + " gemini telemetry assertions");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }
}
