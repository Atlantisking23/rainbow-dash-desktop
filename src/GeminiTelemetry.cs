using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace RainbowDashDesktop
{
    internal sealed class ProviderObservation
    {
        internal bool Running;
        internal int ActiveTasks;
        internal int SessionCount;
        internal DateTime LatestStartedUtc = DateTime.MinValue;
        internal DateTime OldestStartedUtc = DateTime.MinValue;
        internal string TransientState;
        internal DateTime TransientUntil = DateTime.MinValue;
        internal DateTime TransientAt = DateTime.MinValue;
        internal ProviderTaskEvent LastTerminalEvent;
        internal DateTime? LastObservedUtc;
        internal string ConnectionStatus = "waiting";
        internal string ProcessSource = "";
        internal string LastReadFailure = "";
        internal DateTime? LastReadFailureUtc;
    }

    internal static class GeminiTranscriptParser
    {
        internal static Dictionary<string, object> ParseLine(string line)
        {
            if (String.IsNullOrWhiteSpace(line)) return null;
            return TelemetryParser.Json(line.TrimStart('\uFEFF'));
        }

        internal static Dictionary<string, object> ParseHeaderPrefix(string prefix)
        {
            if (String.IsNullOrWhiteSpace(prefix)) return null;
            string text = prefix.TrimStart('\uFEFF');
            // Header identity fields (step_index, source, type, status, created_at) precede
            // content in Antigravity transcripts. Slice before content if a large prompt spans
            // past the 32 KB discovery prefix.
            bool inString = false, escaped = false;
            int depth = 0, stringStart = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (inString)
                {
                    if (escaped) { escaped = false; continue; }
                    if (ch == '\\') { escaped = true; continue; }
                    if (ch != '"') continue;
                    inString = false;
                    if (depth == 1 && text.Substring(stringStart + 1, i - stringStart - 1) == "content")
                    {
                        int colon = i + 1;
                        while (colon < text.Length && Char.IsWhiteSpace(text[colon])) colon++;
                        if (colon < text.Length && text[colon] == ':')
                        {
                            int comma = stringStart - 1;
                            while (comma >= 0 && Char.IsWhiteSpace(text[comma])) comma--;
                            if (comma >= 0 && text[comma] == ',') return TelemetryParser.Json(text.Substring(0, comma) + "}");
                        }
                    }
                }
                else if (ch == '"') { inString = true; stringStart = i; }
                else if (ch == '{' || ch == '[') depth++;
                else if (ch == '}' || ch == ']') depth--;
            }
            return TelemetryParser.Json(text);
        }

        internal static bool HasIdentity(Dictionary<string, object> record)
        {
            if (record == null) return false;
            return !String.IsNullOrEmpty(TelemetryParser.String(record, "type")) ||
                !String.IsNullOrEmpty(TelemetryParser.String(record, "source"));
        }

        internal static bool IsUserTranscriptRecord(Dictionary<string, object> record)
        {
            if (record == null) return false;
            string type = TelemetryParser.String(record, "type");
            string source = TelemetryParser.String(record, "source");
            return String.Equals(type, "USER_INPUT", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(source, "USER_EXPLICIT", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsUserTranscriptFirstLine(string line)
        {
            return IsUserTranscriptRecord(ParseHeaderPrefix(line));
        }

        internal static bool HasToolCalls(Dictionary<string, object> record)
        {
            object value = TelemetryParser.Get(record, "tool_calls");
            if (value == null || value is string) return false;
            ICollection collection = value as ICollection;
            if (collection != null) return collection.Count > 0;
            IEnumerable sequence = value as IEnumerable;
            if (sequence != null)
            {
                IEnumerator enumerator = sequence.GetEnumerator();
                return enumerator.MoveNext();
            }
            return false;
        }

        internal static DateTime Timestamp(Dictionary<string, object> record, DateTime fallback)
        {
            object raw = TelemetryParser.Get(record, "created_at") ?? TelemetryParser.Get(record, "timestamp");
            return TelemetryParser.Timestamp(raw, fallback);
        }
    }

    internal sealed class GeminiSessionTrack
    {
        internal string Path;
        internal bool IsUser, Active, Historical, Baseline, DiscardFirstFragment, ReplayRequested;
        internal long Position;
        internal byte[] Partial = new byte[0];
        internal DateTime StartedUtc = DateTime.MinValue;
        internal DateTime LastEventUtc = DateTime.MinValue;
        internal DateTime? ErrorStallUtc;
        internal int LastTerminalDurationSeconds;

        internal bool CanPrune(DateTime now)
        {
            return !Baseline && !Active && LastEventUtc < now.AddDays(-7);
        }

        internal string Apply(Dictionary<string, object> record, DateTime timestamp)
        {
            if (record == null) return null;
            string type = (TelemetryParser.String(record, "type") ?? "").ToUpperInvariant();
            string status = (TelemetryParser.String(record, "status") ?? "").ToUpperInvariant();
            if (timestamp > LastEventUtc) LastEventUtc = timestamp;

            if (type == "USER_INPUT")
            {
                Active = true;
                StartedUtc = timestamp;
                ErrorStallUtc = null;
                return null;
            }
            if (type == "PLANNER_RESPONSE")
            {
                if (status == "CANCELLED" || status == "CANCELED")
                {
                    LastTerminalDurationSeconds = ProviderTaskEvent.ClampDurationSeconds(StartedUtc, timestamp);
                    Active = false;
                    StartedUtc = DateTime.MinValue;
                    ErrorStallUtc = null;
                    return "interrupted";
                }
                if (status == "ERROR")
                {
                    if (!Active) StartedUtc = timestamp.AddSeconds(-3);
                    Active = true;
                    ErrorStallUtc = timestamp;
                    return null;
                }
                if (status == "DONE")
                {
                    ErrorStallUtc = null;
                    if (GeminiTranscriptParser.HasToolCalls(record))
                    {
                        if (!Active) StartedUtc = timestamp.AddSeconds(-3);
                        Active = true;
                        return null;
                    }
                    LastTerminalDurationSeconds = ProviderTaskEvent.ClampDurationSeconds(StartedUtc, timestamp);
                    Active = false;
                    StartedUtc = DateTime.MinValue;
                    return "completed";
                }
                if (!Active) StartedUtc = timestamp.AddSeconds(-3);
                Active = true;
                ErrorStallUtc = null;
                return null;
            }
            if (type == "GENERIC" || type == "CHECKPOINT")
            {
                if (status == "CANCELLED" || status == "CANCELED")
                {
                    LastTerminalDurationSeconds = ProviderTaskEvent.ClampDurationSeconds(StartedUtc, timestamp);
                    Active = false;
                    StartedUtc = DateTime.MinValue;
                    ErrorStallUtc = null;
                    return "interrupted";
                }
                if (!Active) StartedUtc = timestamp.AddSeconds(-3);
                Active = true;
                ErrorStallUtc = null;
                return null;
            }
            if (type == "SYSTEM_MESSAGE")
            {
                if (IsUser)
                {
                    if (!Active)
                    {
                        Active = true;
                        StartedUtc = timestamp;
                    }
                    ErrorStallUtc = null;
                }
                return null;
            }
            if (type == "ERROR_MESSAGE")
            {
                if (Active && !ErrorStallUtc.HasValue)
                {
                    ErrorStallUtc = timestamp;
                }
                return null;
            }
            return null;
        }
    }

    internal sealed class GeminiMonitor : IDisposable
    {
        internal const int ErrorStallTimeoutSeconds = 90;
        private const int TailBytes = 2 * 1024 * 1024;
        private readonly Dictionary<string, GeminiSessionTrack> sessions = new Dictionary<string, GeminiSessionTrack>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> ignoredPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly object discoveryGate = new object();
        private readonly HashSet<string> changedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> unreadablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly string brainRoot;
        private readonly Func<ProcessReading> processReader;
        private FileSystemWatcher watcher;
        private volatile bool disposed;
        private int refreshRequested;
        private DateTime nextDiscovery = DateTime.MinValue, nextProcessCheck = DateTime.MinValue;
        private DateTime nextFullDiscovery = DateTime.MinValue;
        private bool running;
        private DateTime? processStartedUtc;
        private DateTime? processMissingSinceUtc, lastObservedUtc, lastReadFailureUtc;
        private string processSource = "", lastReadFailure = "";
        private bool watcherNeedsRebuild, fullScanRequested, watcherNotified, discoveryFailed, processCheckFailed;
        private bool firstPoll = true;
        private string transientState;
        private DateTime transientUntil = DateTime.MinValue, transientAt = DateTime.MinValue;
        private long terminalSequence;
        private ProviderTaskEvent lastTerminalEvent;

        internal Action OnWake;

        internal static string DefaultBrainRoot()
        {
            string overrideDir = Environment.GetEnvironmentVariable("ANTIGRAVITY_BRAIN_DIR");
            if (!String.IsNullOrWhiteSpace(overrideDir)) return overrideDir;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gemini", "antigravity", "brain");
        }

        internal GeminiMonitor() : this(DefaultBrainRoot(), ReadProcesses) { }

        internal GeminiMonitor(string root, Func<ProcessReading> reader)
        {
            brainRoot = root;
            processReader = reader;
        }

        internal void RequestRefresh()
        {
            if (disposed) return;
            lock (discoveryGate) { fullScanRequested = true; watcherNeedsRebuild = true; }
            Interlocked.Exchange(ref refreshRequested, 1);
        }

        internal ProviderObservation PollForTest(DateTime now) { return Poll(now); }

        internal ProviderObservation Poll(DateTime now)
        {
            bool refresh = Interlocked.Exchange(ref refreshRequested, 0) != 0;
            if (now >= nextProcessCheck || refresh)
            {
                ReadProcessStatus(now);
                nextProcessCheck = now.AddSeconds(3);
            }
            bool pendingWatcher;
            lock (discoveryGate)
            {
                pendingWatcher = watcherNotified;
                watcherNotified = false;
            }
            bool scheduledDiscovery = now >= nextDiscovery || refresh;
            if (scheduledDiscovery || pendingWatcher)
            {
                Discover(now, scheduledDiscovery);
                if (scheduledDiscovery) nextDiscovery = now.AddSeconds(2);
            }
            bool rootAvailable = !String.IsNullOrEmpty(brainRoot) && Directory.Exists(brainRoot);
            if (!rootAvailable && sessions.Count > 0) discoveryFailed = true;
            bool wasFirstPoll = firstPoll;
            HashSet<string> historicalSessions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (GeminiSessionTrack session in sessions.Values.ToArray())
            {
                if (!rootAvailable) { session.ReplayRequested = true; continue; }
                if (wasFirstPoll || session.Historical || session.ReplayRequested) historicalSessions.Add(session.Path);
                try
                {
                    ReadChanges(session, wasFirstPoll, now);
                    unreadablePaths.Remove(session.Path);
                }
                catch (FileNotFoundException) { sessions.Remove(session.Path); unreadablePaths.Remove(session.Path); }
                catch (DirectoryNotFoundException)
                {
                    if (Directory.Exists(brainRoot)) { sessions.Remove(session.Path); unreadablePaths.Remove(session.Path); }
                    else { session.ReplayRequested = true; discoveryFailed = true; }
                }
                catch (IOException error) { unreadablePaths.Add(session.Path); RecordFailure("gemini-read", error, now); }
                catch (UnauthorizedAccessException error) { unreadablePaths.Add(session.Path); RecordFailure("gemini-read", error, now); }
            }
            firstPoll = false;
            if (!running && sessions.Values.Any(s => s.IsUser && s.Active)) ReadProcessStatus(now);
            if (!running)
            {
                foreach (GeminiSessionTrack session in sessions.Values)
                {
                    session.Active = false;
                    session.ErrorStallUtc = null;
                }
            }
            else
            {
                foreach (GeminiSessionTrack session in sessions.Values)
                {
                    SettleErrorStall(session, historicalSessions.Contains(session.Path), now);
                }
            }
            List<GeminiSessionTrack> active = sessions.Values.Where(s => s.IsUser && s.Active).ToList();
            return new ProviderObservation
            {
                Running = running,
                ActiveTasks = active.Count,
                SessionCount = sessions.Count,
                LatestStartedUtc = active.Count > 0 ? active.Max(s => s.StartedUtc) : DateTime.MinValue,
                OldestStartedUtc = active.Count > 0 ? active.Min(s => s.StartedUtc) : DateTime.MinValue,
                TransientState = transientState,
                TransientUntil = transientUntil,
                TransientAt = transientAt,
                LastTerminalEvent = lastTerminalEvent,
                LastObservedUtc = lastObservedUtc,
                ProcessSource = processSource,
                LastReadFailure = lastReadFailure,
                LastReadFailureUtc = lastReadFailureUtc,
                ConnectionStatus = discoveryFailed || processCheckFailed || unreadablePaths.Count > 0 ? "retrying" : running && sessions.Count > 0 ? "connected" : "waiting"
            };
        }

        private void SettleErrorStall(GeminiSessionTrack session, bool historical, DateTime now)
        {
            if (!session.Active || !session.ErrorStallUtc.HasValue) return;
            DateTime stallAt = session.ErrorStallUtc.Value.AddSeconds(ErrorStallTimeoutSeconds);
            if (now < stallAt) return;
            int duration = ProviderTaskEvent.ClampDurationSeconds(session.StartedUtc, now);
            session.LastTerminalDurationSeconds = duration;
            session.Active = false;
            session.StartedUtc = DateTime.MinValue;
            session.ErrorStallUtc = null;
            if (!historical && stallAt >= now.AddSeconds(-15) && stallAt >= transientAt)
            {
                transientAt = stallAt;
                transientState = "interrupted";
                transientUntil = now.AddSeconds(8);
                terminalSequence++;
                lastTerminalEvent = new ProviderTaskEvent("gemini", "interrupted", now, duration, terminalSequence);
            }
        }

        private void RecordFailure(string stage, Exception error, DateTime now)
        {
            lastReadFailure = stage + ": " + error.GetType().Name;
            lastReadFailureUtc = now;
        }

        private void ReadProcessStatus(DateTime now)
        {
            ProcessReading observed = processReader();
            processCheckFailed = observed == null || (!observed.Complete && !observed.Running);
            if (processCheckFailed) { processMissingSinceUtc = null; return; }
            if (observed.Running)
            {
                bool reconnecting = !running;
                running = true;
                processMissingSinceUtc = null;
                processStartedUtc = observed.StartedUtc;
                processSource = String.IsNullOrEmpty(observed.Source) ? "Gemini (Antigravity)" : observed.Source;
                if (reconnecting)
                {
                    foreach (GeminiSessionTrack session in sessions.Values) session.ReplayRequested = true;
                    lock (discoveryGate) fullScanRequested = true;
                    nextDiscovery = DateTime.MinValue;
                }
                return;
            }
            if (!processMissingSinceUtc.HasValue) processMissingSinceUtc = now;
            if (running && now - processMissingSinceUtc.Value < TimeSpan.FromSeconds(15)) return;
            running = false;
            processSource = "";
            processStartedUtc = null;
        }

        internal static bool IsAntigravityLanguageServerExecutable(string executable)
        {
            if (String.IsNullOrWhiteSpace(executable)) return false;
            try
            {
                string path = Path.GetFullPath(executable).Replace('/', '\\');
                return path.IndexOf("\\antigravity\\", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch (ArgumentException) { return false; }
            catch (NotSupportedException) { return false; }
            catch (PathTooLongException) { return false; }
        }

        private static ProcessReading ReadProcesses()
        {
            ProcessReading result = new ProcessReading { Complete = true };
            foreach (string name in new[] { "Antigravity", "language_server" })
            {
                Process[] processes;
                try { processes = Process.GetProcessesByName(name); }
                catch (System.ComponentModel.Win32Exception) { result.Complete = false; continue; }
                foreach (Process process in processes)
                {
                    using (process)
                    {
                        bool accepted = name == "Antigravity";
                        try
                        {
                            if (process.HasExited) continue;
                            if (!accepted) accepted = IsAntigravityLanguageServerExecutable(process.MainModule.FileName);
                            if (!accepted) continue;
                            result.Running = true;
                            result.Source = "Gemini (Antigravity)";
                            DateTime started = process.StartTime.ToUniversalTime();
                            if (!result.StartedUtc.HasValue || started < result.StartedUtc.Value) result.StartedUtc = started;
                        }
                        catch (System.ComponentModel.Win32Exception)
                        {
                            if (accepted)
                            {
                                result.Running = true;
                                if (String.IsNullOrEmpty(result.Source)) result.Source = "Gemini (Antigravity)";
                            }
                            else result.Complete = false;
                        }
                        catch (InvalidOperationException) { }
                    }
                }
            }
            return result;
        }

        private void Discover(DateTime now, bool allowFullScan)
        {
            bool rebuild;
            lock (discoveryGate)
            {
                rebuild = watcherNeedsRebuild;
                watcherNeedsRebuild = false;
            }
            bool rootExists = !String.IsNullOrEmpty(brainRoot) && Directory.Exists(brainRoot);
            if ((rebuild || !rootExists) && watcher != null)
            {
                watcher.Dispose();
                watcher = null;
            }
            discoveryFailed = false;
            if (!disposed && rootExists && watcher == null)
            {
                FileSystemWatcher candidate = null;
                try
                {
                    candidate = new FileSystemWatcher(brainRoot, "transcript.jsonl")
                    {
                        IncludeSubdirectories = true,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
                    };
                    candidate.Changed += OnTranscriptChanged;
                    candidate.Created += OnTranscriptChanged;
                    candidate.Renamed += delegate(object sender, RenamedEventArgs change) { NotifyPath(change.FullPath); };
                    candidate.Error += delegate
                    {
                        lock (discoveryGate) { watcherNeedsRebuild = true; fullScanRequested = true; watcherNotified = true; }
                        SignalWake();
                    };
                    candidate.EnableRaisingEvents = true;
                    watcher = candidate;
                    lock (discoveryGate) fullScanRequested = true;
                }
                catch (IOException error) { if (candidate != null) candidate.Dispose(); discoveryFailed = true; RecordFailure("gemini-watcher", error, now); }
                catch (UnauthorizedAccessException error) { if (candidate != null) candidate.Dispose(); discoveryFailed = true; RecordFailure("gemini-watcher", error, now); }
            }
            List<FileInfo> files = new List<FileInfo>();
            bool fullScan;
            lock (discoveryGate)
            {
                fullScan = fullScanRequested || (allowFullScan && now >= nextFullDiscovery);
                fullScanRequested = false;
                foreach (string path in changedPaths) files.Add(new FileInfo(path));
                changedPaths.Clear();
            }
            if (fullScan && rootExists)
            {
                try { files.AddRange(new DirectoryInfo(brainRoot).EnumerateFiles("transcript.jsonl", SearchOption.AllDirectories)); }
                catch (DirectoryNotFoundException) { }
                catch (IOException error) { discoveryFailed = true; RecordFailure("gemini-discovery", error, now); }
                catch (UnauthorizedAccessException error) { discoveryFailed = true; RecordFailure("gemini-discovery", error, now); }
            }
            if (fullScan) nextFullDiscovery = now.AddSeconds(discoveryFailed ? 2 : 60);
            foreach (FileInfo file in files.OrderByDescending(f => f.LastWriteTimeUtc))
            {
                if (sessions.ContainsKey(file.FullName) || ignoredPaths.Contains(file.FullName)) continue;
                GeminiSessionTrack session = new GeminiSessionTrack { Path = file.FullName, Historical = firstPoll, Baseline = true };
                try
                {
                    using (FileStream stream = Open(file.FullName))
                    {
                        if (stream.Length == 0)
                        {
                            QueuePath(file.FullName);
                            continue;
                        }
                        byte[] prefix = new byte[(int)Math.Min(stream.Length, 32768)];
                        int count = ReadBytes(stream, prefix);
                        int newline = Array.IndexOf(prefix, (byte)10, 0, count);
                        string headerText = Encoding.UTF8.GetString(prefix, 0, newline < 0 ? count : newline).TrimStart('\uFEFF');
                        Dictionary<string, object> record = newline >= 0 || stream.Length > count
                            ? GeminiTranscriptParser.ParseHeaderPrefix(headerText)
                            : TelemetryParser.Json(headerText);
                        if (!GeminiTranscriptParser.HasIdentity(record))
                        {
                            QueuePath(file.FullName);
                            continue;
                        }
                        session.IsUser = GeminiTranscriptParser.IsUserTranscriptRecord(record);
                        if (!session.IsUser) { ignoredPaths.Add(file.FullName); continue; }
                        session.Position = Math.Max(0, stream.Length - TailBytes);
                        session.DiscardFirstFragment = session.Position > 0;
                        sessions.Add(file.FullName, session);
                        unreadablePaths.Remove(file.FullName);
                    }
                }
                catch (FileNotFoundException) { unreadablePaths.Remove(file.FullName); }
                catch (DirectoryNotFoundException) { unreadablePaths.Remove(file.FullName); }
                catch (IOException error) { QueuePath(file.FullName); unreadablePaths.Add(file.FullName); RecordFailure("gemini-discovery", error, now); }
                catch (UnauthorizedAccessException error) { QueuePath(file.FullName); unreadablePaths.Add(file.FullName); RecordFailure("gemini-discovery", error, now); }
                catch (ArgumentException) { }
            }
            foreach (GeminiSessionTrack old in sessions.Values.Where(s => s.CanPrune(now)).ToArray())
            {
                sessions.Remove(old.Path);
                unreadablePaths.Remove(old.Path);
            }
            if (ignoredPaths.Count > 4096) ignoredPaths.Clear();
        }

        private void OnTranscriptChanged(object sender, FileSystemEventArgs change) { NotifyPath(change.FullPath); }
        private void QueuePath(string path) { lock (discoveryGate) changedPaths.Add(path); }
        private void NotifyPath(string path)
        {
            lock (discoveryGate) { changedPaths.Add(path); watcherNotified = true; }
            SignalWake();
        }
        private void SignalWake()
        {
            Action callback = OnWake;
            if (callback != null) callback();
        }

        private static FileStream Open(string path)
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }

        private static int ReadBytes(FileStream stream, byte[] bytes)
        {
            int count = 0, got;
            while (count < bytes.Length && (got = stream.Read(bytes, count, bytes.Length - count)) > 0) count += got;
            return count;
        }

        private void ReadChanges(GeminiSessionTrack session, bool suppressAnimations, DateTime now)
        {
            using (FileStream stream = Open(session.Path))
            {
                if (session.ReplayRequested || stream.Length < session.Position)
                {
                    session.Position = Math.Max(0, stream.Length - TailBytes);
                    session.Partial = new byte[0];
                    session.DiscardFirstFragment = session.Position > 0;
                    session.Active = false;
                    session.ErrorStallUtc = null;
                    session.StartedUtc = session.LastEventUtc = DateTime.MinValue;
                    session.LastTerminalDurationSeconds = 0;
                    session.Historical = true;
                    session.Baseline = true;
                    session.ReplayRequested = false;
                }
                if (stream.Length == session.Position) return;
                stream.Position = session.Position;
                byte[] bytes = new byte[(int)Math.Min(TailBytes, stream.Length - session.Position)];
                int count = ReadBytes(stream, bytes);
                session.Position += count;
                byte[] joined = new byte[session.Partial.Length + count];
                Buffer.BlockCopy(session.Partial, 0, joined, 0, session.Partial.Length);
                Buffer.BlockCopy(bytes, 0, joined, session.Partial.Length, count);
                int start = 0;
                for (int i = 0; i < joined.Length; i++)
                {
                    if (joined[i] != 10) continue;
                    if (!session.DiscardFirstFragment)
                    {
                        string line = Encoding.UTF8.GetString(joined, start, i - start).TrimStart('\uFEFF');
                        ApplyLine(session, line, suppressAnimations || session.Historical, now);
                    }
                    session.DiscardFirstFragment = false;
                    start = i + 1;
                }
                int remainder = joined.Length - start;
                if (remainder > TailBytes)
                {
                    session.Partial = new byte[0];
                    session.DiscardFirstFragment = true;
                }
                else
                {
                    session.Partial = new byte[remainder];
                    Buffer.BlockCopy(joined, start, session.Partial, 0, remainder);
                }
                if (session.Position >= stream.Length) { session.Historical = false; session.Baseline = false; }
            }
        }

        private void ApplyLine(GeminiSessionTrack session, string line, bool historical, DateTime now)
        {
            Dictionary<string, object> record = GeminiTranscriptParser.ParseLine(line);
            if (record == null) return;
            DateTime timestamp = GeminiTranscriptParser.Timestamp(record, now);
            if (!lastObservedUtc.HasValue || timestamp > lastObservedUtc.Value) lastObservedUtc = timestamp;
            string type = (TelemetryParser.String(record, "type") ?? "").ToUpperInvariant();
            string terminal = session.Apply(record, timestamp);
            if (!historical && type == "USER_INPUT" && !String.IsNullOrEmpty(transientState) && timestamp >= transientAt)
            {
                // Antigravity created_at has 1-second granularity; a fresh live prompt in
                // the same second as a prior completion immediately starts the new receipt.
                transientState = null;
                transientUntil = DateTime.MinValue;
            }
            if ((historical || session.Baseline) && session.Active && processStartedUtc.HasValue && session.LastEventUtc < processStartedUtc.Value.AddSeconds(-2))
            {
                session.Active = false;
                session.ErrorStallUtc = null;
            }
            if (!historical && terminal != null && timestamp >= now.AddSeconds(-15) && timestamp >= transientAt)
            {
                transientAt = timestamp;
                transientState = terminal;
                transientUntil = now.AddSeconds(terminal == "interrupted" ? 8 : 6);
                terminalSequence++;
                lastTerminalEvent = new ProviderTaskEvent("gemini", terminal, timestamp, session.LastTerminalDurationSeconds, terminalSequence);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            OnWake = null;
            if (watcher != null)
            {
                watcher.Dispose();
                watcher = null;
            }
        }
    }

    internal static class ProviderSnapshotMerger
    {
        internal static PetSnapshot Merge(PetSnapshot codex, ProviderObservation gemini, DateTime now)
        {
            if (gemini == null) return codex;
            PetSnapshot result = codex.Copy();
            bool codexRunning = codex.CodexRunning;
            bool geminiRunning = gemini.Running;
            result.CodexRunning = codexRunning || geminiRunning;
            result.ActiveTasks = codex.ActiveTasks + gemini.ActiveTasks;
            result.CodexActiveTasks = codex.ActiveTasks;
            result.GeminiActiveTasks = gemini.ActiveTasks;
            result.ActiveProvider = codex.ActiveTasks > 0 && gemini.ActiveTasks > 0
                ? "both"
                : codex.ActiveTasks > 0 ? "codex" : gemini.ActiveTasks > 0 ? "gemini" : "";
            result.SessionCount = codex.SessionCount + gemini.SessionCount;

            if (codexRunning && geminiRunning) result.Source = "Codex + Gemini 本地日志";
            else if (geminiRunning) result.Source = "Gemini 本地日志";
            else result.Source = codex.Source;

            string codexSource = codex.ProcessSource ?? "";
            string geminiSource = gemini.ProcessSource ?? "";
            if (!String.IsNullOrEmpty(codexSource) && !String.IsNullOrEmpty(geminiSource))
                result.ProcessSource = codexSource + " + " + geminiSource;
            else if (!String.IsNullOrEmpty(geminiSource))
                result.ProcessSource = geminiSource;
            else
                result.ProcessSource = codexSource;

            if (gemini.LastObservedUtc.HasValue && (!result.LastObservedUtc.HasValue || gemini.LastObservedUtc.Value > result.LastObservedUtc.Value))
                result.LastObservedUtc = gemini.LastObservedUtc;

            bool codexConnected = codex.ConnectionStatus == "connected";
            bool geminiConnected = gemini.ConnectionStatus == "connected";
            bool codexRetrying = codex.ConnectionStatus == "retrying";
            bool geminiRetrying = gemini.ConnectionStatus == "retrying";
            bool codexActiveError = codexRetrying && (codexRunning || codex.SessionCount > 0 || !geminiConnected);
            bool geminiActiveError = geminiRetrying && (geminiRunning || gemini.SessionCount > 0 || !codexConnected);
            result.ConnectionStatus = codexActiveError || geminiActiveError ? "retrying" :
                (codexConnected || geminiConnected ? "connected" : "waiting");

            if (geminiActiveError && !codexActiveError)
            {
                result.LastReadFailure = gemini.LastReadFailure ?? "";
                result.LastReadFailureUtc = gemini.LastReadFailureUtc;
            }
            else if (!codexActiveError && gemini.LastReadFailureUtc.HasValue &&
                (!codex.LastReadFailureUtc.HasValue || gemini.LastReadFailureUtc.Value > codex.LastReadFailureUtc.Value))
            {
                result.LastReadFailure = gemini.LastReadFailure ?? "";
                result.LastReadFailureUtc = gemini.LastReadFailureUtc;
            }

            string codexTermState = !String.IsNullOrEmpty(codex.CodexTransientState)
                ? codex.CodexTransientState
                : (codex.State == "completed" || codex.State == "interrupted" ? codex.State : null);
            DateTime codexTermUntil = !String.IsNullOrEmpty(codex.CodexTransientState)
                ? codex.CodexTransientUntil
                : (codexTermState != null ? now.AddSeconds(1) : DateTime.MinValue);
            DateTime codexTermStarted = !String.IsNullOrEmpty(codex.CodexTransientState)
                ? codexTermUntil.AddSeconds(codexTermState == "interrupted" ? -8 : -6)
                : (codexTermState != null ? (codex.LastObservedUtc ?? now) : DateTime.MinValue);
            DateTime codexTermAt = !String.IsNullOrEmpty(codex.CodexTransientState) ? codex.CodexTransientAt : codexTermStarted;
            bool codexTermValid = !String.IsNullOrEmpty(codexTermState) && now < codexTermUntil;

            string geminiTermState = gemini.TransientState;
            DateTime geminiTermUntil = gemini.TransientUntil;
            DateTime geminiTermStarted = !String.IsNullOrEmpty(geminiTermState)
                ? geminiTermUntil.AddSeconds(geminiTermState == "interrupted" ? -8 : -6)
                : DateTime.MinValue;
            DateTime geminiTermAt = gemini.TransientAt;
            bool geminiTermValid = !String.IsNullOrEmpty(geminiTermState) && now < geminiTermUntil;

            string termState = null;
            DateTime termStarted = DateTime.MinValue;
            DateTime termUntil = DateTime.MinValue;
            bool termIsGemini = false;
            if (codexTermValid && geminiTermValid)
            {
                if (geminiTermAt > codexTermAt || (geminiTermAt == codexTermAt && geminiTermStarted > codexTermStarted))
                {
                    termState = geminiTermState;
                    termStarted = geminiTermStarted;
                    termUntil = geminiTermUntil;
                    termIsGemini = true;
                }
                else
                {
                    termState = codexTermState;
                    termStarted = codexTermStarted;
                    termUntil = codexTermUntil;
                }
            }
            else if (geminiTermValid)
            {
                termState = geminiTermState;
                termStarted = geminiTermStarted;
                termUntil = geminiTermUntil;
                termIsGemini = true;
            }
            else if (codexTermValid)
            {
                termState = codexTermState;
                termStarted = codexTermStarted;
                termUntil = codexTermUntil;
            }

            DateTime codexLatestStart = DateTime.MinValue;
            if (codex.ActiveTasks > 0)
            {
                if (codex.CodexLatestStartedUtc > DateTime.MinValue) codexLatestStart = codex.CodexLatestStartedUtc;
                else if (codex.State == "received") codexLatestStart = now;
                else codexLatestStart = now.AddSeconds(-3);
            }
            DateTime geminiLatestStart = gemini.ActiveTasks > 0 ? gemini.LatestStartedUtc : DateTime.MinValue;
            DateTime latestStart = codexLatestStart >= geminiLatestStart ? codexLatestStart : geminiLatestStart;

            DateTime codexOldestStart = DateTime.MinValue;
            if (codex.ActiveTasks > 0)
            {
                if (codex.CodexOldestStartedUtc > DateTime.MinValue) codexOldestStart = codex.CodexOldestStartedUtc;
                else if (codex.OldestActiveStartedUtc.HasValue && codex.OldestActiveStartedUtc.Value > DateTime.MinValue) codexOldestStart = codex.OldestActiveStartedUtc.Value;
                else codexOldestStart = codexLatestStart;
            }
            DateTime geminiOldestStart = DateTime.MinValue;
            if (gemini.ActiveTasks > 0)
            {
                if (gemini.OldestStartedUtc > DateTime.MinValue) geminiOldestStart = gemini.OldestStartedUtc;
                else if (gemini.LatestStartedUtc > DateTime.MinValue) geminiOldestStart = gemini.LatestStartedUtc;
            }
            DateTime? oldestStart = null;
            if (codexOldestStart > DateTime.MinValue) oldestStart = codexOldestStart;
            if (geminiOldestStart > DateTime.MinValue && (!oldestStart.HasValue || geminiOldestStart < oldestStart.Value))
                oldestStart = geminiOldestStart;
            result.OldestActiveStartedUtc = result.ActiveTasks > 0 ? oldestStart : null;

            ProviderTaskEvent codexEvent = codex.CodexTerminalEvent;
            ProviderTaskEvent geminiEvent = gemini.LastTerminalEvent;
            result.CodexTerminalEvent = codexEvent;
            result.GeminiTerminalEvent = geminiEvent;
            if (codexEvent != null && geminiEvent != null)
            {
                if (geminiEvent.OccurredUtc > codexEvent.OccurredUtc) result.LatestTerminalEvent = geminiEvent;
                else if (codexEvent.OccurredUtc > geminiEvent.OccurredUtc) result.LatestTerminalEvent = codexEvent;
                else result.LatestTerminalEvent = termIsGemini ? geminiEvent : codexEvent;
            }
            else
            {
                result.LatestTerminalEvent = geminiEvent ?? codexEvent;
            }

            bool briefTerminal = !String.IsNullOrEmpty(termState) && now < termUntil &&
                (result.ActiveTasks == 0 || (now < termStarted.AddSeconds(3) && latestStart < termStarted));

            if (briefTerminal)
            {
                result.State = termState;
                if (termIsGemini)
                    result.Detail = termState == "completed" ? "Gemini 任务完成！" : "Gemini 任务已中断，随时再出发";
                else
                    result.Detail = termState == "completed" ? "任务完成！" : "任务已中断，随时再出发";
                if (result.ActiveTasks > 0)
                    result.Detail += " · 另有 " + result.ActiveTasks.ToString(CultureInfo.InvariantCulture) + " 个任务进行中";
            }
            else if (result.ActiveTasks > 0)
            {
                result.State = latestStart > now.AddSeconds(-2) ? "received" : "working";
                bool hasCodex = codex.ActiveTasks > 0;
                bool hasGemini = gemini.ActiveTasks > 0;
                if (hasCodex && hasGemini)
                {
                    result.Detail = result.State == "received"
                        ? "收到任务，准备起飞！（Codex + Gemini）"
                        : "正在处理 " + result.ActiveTasks.ToString(CultureInfo.InvariantCulture) + " 个任务（Codex + Gemini）";
                }
                else if (hasGemini)
                {
                    result.Detail = result.State == "received"
                        ? "收到 Gemini 任务，准备起飞！"
                        : "正在处理 " + result.ActiveTasks.ToString(CultureInfo.InvariantCulture) + " 个 Gemini 任务";
                }
                else
                {
                    result.Detail = result.State == "received"
                        ? "收到任务，准备起飞！"
                        : "正在处理 " + result.ActiveTasks.ToString(CultureInfo.InvariantCulture) + " 个任务";
                }
            }
            else
            {
                result.State = "idle";
                result.Detail = result.CodexRunning ? "待机中，等你派任务" : "等待 Codex / Gemini 启动";
            }
            return result;
        }

        internal static string ConnectionLabel(PetSnapshot snapshot)
        {
            if (snapshot.ConnectionStatus == "retrying") return "本机状态读取暂不可用 · 自动重连中";
            if (snapshot.ConnectionStatus == "connected")
            {
                string source = snapshot.ProcessSource ?? "";
                bool hasGemini = source.IndexOf("Gemini", StringComparison.OrdinalIgnoreCase) >= 0;
                bool hasCodex = source.IndexOf("Codex", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    source.IndexOf("ChatGPT", StringComparison.OrdinalIgnoreCase) >= 0;
                if (hasGemini && hasCodex) return "本机 ChatGPT / Codex · Gemini 状态已同步";
                if (hasGemini) return "本机 Gemini 状态已同步";
                return "本机 ChatGPT / Codex 状态已同步";
            }
            return snapshot.CodexRunning ? "正在同步本机任务状态…" : "等待本机 ChatGPT / Codex / Gemini 启动";
        }
    }
}
