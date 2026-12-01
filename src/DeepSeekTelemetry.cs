using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace RainbowDashDesktop
{
    internal static class DeepSeekSessionParser
    {
        private static readonly DateTime UnixEpochUtc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        internal static Dictionary<string, object> ParseLine(string line)
        {
            if (String.IsNullOrWhiteSpace(line)) return null;
            return TelemetryParser.Json(line.TrimStart('\uFEFF'));
        }

        internal static bool IsSessionHeader(Dictionary<string, object> record)
        {
            if (record == null) return false;
            return String.Equals(TelemetryParser.String(record, "type"), "session", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsUserSessionHeader(Dictionary<string, object> record)
        {
            if (!IsSessionHeader(record)) return false;
            string origin = TelemetryParser.String(record, "origin");
            if (String.Equals(origin, "subagent", StringComparison.OrdinalIgnoreCase)) return false;
            int depth;
            if (!TryInt(TelemetryParser.Get(record, "delegationDepth"), out depth)) return false;
            return depth == 0;
        }

        internal static DateTime Timestamp(Dictionary<string, object> record, DateTime fallback)
        {
            if (record == null) return fallback;
            object raw = TelemetryParser.Get(record, "time") ?? TelemetryParser.Get(record, "createdAt");
            if (raw == null || raw is bool) return fallback;

            if (raw is string)
            {
                string text = ((string)raw).Trim();
                if (text.Length == 0) return fallback;
                DateTime iso = TelemetryParser.Timestamp(text, DateTime.MinValue);
                if (iso != DateTime.MinValue) return iso;
                double parsedMs;
                if (Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsedMs))
                {
                    DateTime fromStringMs;
                    if (TryUnixMilliseconds(parsedMs, out fromStringMs)) return fromStringMs;
                }
                return fallback;
            }

            double ms;
            if (TryDouble(raw, out ms))
            {
                DateTime utc;
                if (TryUnixMilliseconds(ms, out utc)) return utc;
            }
            return fallback;
        }

        internal static string TurnId(Dictionary<string, object> data)
        {
            if (data == null) return null;
            object raw = TelemetryParser.Get(data, "turn");
            if (raw == null || raw is bool) return null;
            string text = raw as string;
            if (text != null)
            {
                text = text.Trim();
                return text.Length > 0 ? text : null;
            }
            string formatted = Convert.ToString(raw, CultureInfo.InvariantCulture);
            return String.IsNullOrWhiteSpace(formatted) ? null : formatted.Trim();
        }

        internal static string TurnEndState(Dictionary<string, object> data)
        {
            if (data == null) return "interrupted";
            object reasonObj = TelemetryParser.Get(data, "reason");
            string kind = reasonObj as string;
            if (kind == null)
            {
                Dictionary<string, object> reasonMap = TelemetryParser.Map(reasonObj);
                if (reasonMap != null) kind = TelemetryParser.String(reasonMap, "kind");
            }
            return String.Equals(kind, "completed", StringComparison.OrdinalIgnoreCase) ? "completed" : "interrupted";
        }

        private static bool TryInt(object value, out int result)
        {
            result = 0;
            if (value == null || value is bool) return false;
            if (value is int) { result = (int)value; return true; }
            if (value is long)
            {
                long l = (long)value;
                if (l < Int32.MinValue || l > Int32.MaxValue) return false;
                result = (int)l;
                return true;
            }
            if (value is decimal)
            {
                decimal d = (decimal)value;
                if (d != Math.Truncate(d) || d < Int32.MinValue || d > Int32.MaxValue) return false;
                result = (int)d;
                return true;
            }
            if (value is double)
            {
                double dbl = (double)value;
                if (Double.IsNaN(dbl) || Double.IsInfinity(dbl) || dbl != Math.Truncate(dbl) || dbl < Int32.MinValue || dbl > Int32.MaxValue) return false;
                result = (int)dbl;
                return true;
            }
            return Int32.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
        }

        private static bool TryDouble(object value, out double result)
        {
            result = 0;
            if (value == null || value is bool) return false;
            if (value is double) { result = (double)value; return !Double.IsNaN(result) && !Double.IsInfinity(result); }
            if (value is long) { result = (long)value; return true; }
            if (value is int) { result = (int)value; return true; }
            if (value is decimal) { result = (double)(decimal)value; return true; }
            return Double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out result)
                && !Double.IsNaN(result) && !Double.IsInfinity(result);
        }

        private static bool TryUnixMilliseconds(double ms, out DateTime utc)
        {
            utc = DateTime.MinValue;
            if (Double.IsNaN(ms) || Double.IsInfinity(ms) || ms < 0 || ms > 253402300799999.0) return false;
            try
            {
                utc = UnixEpochUtc.AddMilliseconds(ms);
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }
    }

    internal sealed class DeepSeekSessionTrack
    {
        internal string Path, ActiveTurn, LastTerminalTurn;
        internal bool IsZstd, IsUser, Active, WaitingApproval, Historical, Baseline, DiscardFirstFragment, ReplayRequested;
        internal long Position;
        internal byte[] Partial = new byte[0];
        internal byte[] PendingCompressed = new byte[0];
        internal DateTime StartedUtc = DateTime.MinValue;
        internal DateTime LastEventUtc = DateTime.MinValue;
        internal int LastTerminalDurationSeconds;

        internal bool CanPrune(DateTime now)
        {
            return !Baseline && !Active && LastEventUtc < now.AddDays(-7);
        }

        internal string Apply(Dictionary<string, object> record, DateTime timestamp)
        {
            if (record == null) return null;
            if (timestamp > LastEventUtc) LastEventUtc = timestamp;

            string kind = TelemetryParser.String(record, "type") ?? "";
            Dictionary<string, object> data = TelemetryParser.Map(TelemetryParser.Get(record, "data"));
            string turn = DeepSeekSessionParser.TurnId(data);

            if (kind == "turn/start")
            {
                Active = true;
                WaitingApproval = false;
                StartedUtc = timestamp;
                ActiveTurn = turn;
                return null;
            }
            if (kind == "approval/asked")
            {
                if (Active) WaitingApproval = true;
                return null;
            }
            if (kind == "approval/decided")
            {
                WaitingApproval = false;
                return null;
            }
            if (kind == "turn/end")
            {
                if (!String.IsNullOrEmpty(ActiveTurn) && !String.IsNullOrEmpty(turn) && ActiveTurn != turn)
                    return null;
                LastTerminalDurationSeconds = ProviderTaskEvent.ClampDurationSeconds(StartedUtc, timestamp);
                Active = false;
                WaitingApproval = false;
                ActiveTurn = null;
                StartedUtc = DateTime.MinValue;
                if (!String.IsNullOrEmpty(turn)) LastTerminalTurn = turn;
                return DeepSeekSessionParser.TurnEndState(data);
            }
            if (IsProgressEvent(kind))
            {
                if (!Active && !String.IsNullOrEmpty(turn) && turn != LastTerminalTurn)
                {
                    Active = true;
                    WaitingApproval = false;
                    ActiveTurn = turn;
                    StartedUtc = timestamp.AddSeconds(-3);
                }
                return null;
            }
            return null;
        }

        private static bool IsProgressEvent(string kind)
        {
            return kind == "step/start"
                || kind == "step/end"
                || kind == "tool/call"
                || kind == "tool/result"
                || kind == "assistant/message"
                || kind == "assistant/attempt"
                || kind == "job/registered"
                || kind == "job/settled";
        }
    }

    internal sealed class DeepSeekMonitor : IDisposable
    {
        private const int PlainTailBytes = 2 * 1024 * 1024;
        private const int ZstdTailBytes = 8 * 1024 * 1024;
        private const int ReadChunkBytes = 2 * 1024 * 1024;
        private const int MaxPendingCompressed = 512 * 1024;
        private const int DiscoveryPrefixBytes = 65536;
        private const int DiscoveryMaxPrefixBytes = 262144;

        private readonly Dictionary<string, DeepSeekSessionTrack> sessions = new Dictionary<string, DeepSeekSessionTrack>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> ignoredPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly object discoveryGate = new object();
        private readonly HashSet<string> changedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> unreadablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly string sessionsRoot;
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

        internal static string DefaultSessionsRoot()
        {
            string dshHome = Environment.GetEnvironmentVariable("DSH_HOME");
            if (!String.IsNullOrWhiteSpace(dshHome)) return Path.Combine(dshHome, "sessions");
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh", "sessions");
        }

        internal static bool IsCandidateSessionFile(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return false;
            string name = Path.GetFileName(path);
            if (String.IsNullOrEmpty(name)) return false;
            if (!name.StartsWith("session", StringComparison.OrdinalIgnoreCase)) return false;
            return name.EndsWith(".zstd", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase);
        }

        internal DeepSeekMonitor() : this(DefaultSessionsRoot(), ReadProcesses) { }

        internal DeepSeekMonitor(string root, Func<ProcessReading> reader)
        {
            sessionsRoot = root;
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
            bool rootAvailable = !String.IsNullOrEmpty(sessionsRoot) && Directory.Exists(sessionsRoot);
            if (!rootAvailable && sessions.Count > 0) discoveryFailed = true;
            bool wasFirstPoll = firstPoll;
            foreach (DeepSeekSessionTrack session in sessions.Values.ToArray())
            {
                if (!rootAvailable) { session.ReplayRequested = true; continue; }
                try
                {
                    ReadChanges(session, wasFirstPoll, now);
                    unreadablePaths.Remove(session.Path);
                }
                catch (FileNotFoundException) { sessions.Remove(session.Path); unreadablePaths.Remove(session.Path); }
                catch (DirectoryNotFoundException)
                {
                    if (Directory.Exists(sessionsRoot)) { sessions.Remove(session.Path); unreadablePaths.Remove(session.Path); }
                    else { session.ReplayRequested = true; discoveryFailed = true; }
                }
                catch (IOException error) { unreadablePaths.Add(session.Path); RecordFailure("deepseek-read", error, now); }
                catch (UnauthorizedAccessException error) { unreadablePaths.Add(session.Path); RecordFailure("deepseek-read", error, now); }
            }
            firstPoll = false;
            if (!running && sessions.Values.Any(s => s.IsUser && s.Active)) ReadProcessStatus(now);
            if (!running)
            {
                foreach (DeepSeekSessionTrack session in sessions.Values)
                {
                    session.Active = false;
                    session.WaitingApproval = false;
                }
            }
            List<DeepSeekSessionTrack> active = sessions.Values.Where(s => s.IsUser && s.Active).ToList();
            bool waitingApproval = active.Count > 0 && active.All(s => s.WaitingApproval);
            return new ProviderObservation
            {
                Running = running,
                ActiveTasks = active.Count,
                WaitingApproval = waitingApproval,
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
                processSource = String.IsNullOrEmpty(observed.Source) ? "DeepSeek Harness" : observed.Source;
                if (reconnecting)
                {
                    foreach (DeepSeekSessionTrack session in sessions.Values) session.ReplayRequested = true;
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

        private static ProcessReading ReadProcesses()
        {
            ProcessReading result = new ProcessReading { Complete = true };
            foreach (string name in new[] { "DeepSeek Harness", "dsh" })
            {
                Process[] processes;
                try { processes = Process.GetProcessesByName(name); }
                catch (System.ComponentModel.Win32Exception) { result.Complete = false; continue; }
                foreach (Process process in processes)
                {
                    using (process)
                    {
                        try
                        {
                            if (process.HasExited) continue;
                            result.Running = true;
                            result.Source = "DeepSeek Harness";
                            DateTime started = process.StartTime.ToUniversalTime();
                            if (!result.StartedUtc.HasValue || started < result.StartedUtc.Value) result.StartedUtc = started;
                        }
                        catch (System.ComponentModel.Win32Exception)
                        {
                            result.Running = true;
                            if (String.IsNullOrEmpty(result.Source)) result.Source = "DeepSeek Harness";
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
            bool rootExists = !String.IsNullOrEmpty(sessionsRoot) && Directory.Exists(sessionsRoot);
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
                    candidate = new FileSystemWatcher(sessionsRoot, "*")
                    {
                        IncludeSubdirectories = true,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
                    };
                    candidate.Changed += OnSessionChanged;
                    candidate.Created += OnSessionChanged;
                    candidate.Renamed += delegate(object sender, RenamedEventArgs change)
                    {
                        if (IsCandidateSessionFile(change.FullPath)) NotifyPath(change.FullPath);
                    };
                    candidate.Error += delegate
                    {
                        lock (discoveryGate) { watcherNeedsRebuild = true; fullScanRequested = true; watcherNotified = true; }
                        SignalWake();
                    };
                    candidate.EnableRaisingEvents = true;
                    watcher = candidate;
                    lock (discoveryGate) fullScanRequested = true;
                }
                catch (IOException error) { if (candidate != null) candidate.Dispose(); discoveryFailed = true; RecordFailure("deepseek-watcher", error, now); }
                catch (UnauthorizedAccessException error) { if (candidate != null) candidate.Dispose(); discoveryFailed = true; RecordFailure("deepseek-watcher", error, now); }
            }
            List<FileInfo> files = new List<FileInfo>();
            bool fullScan;
            lock (discoveryGate)
            {
                fullScan = fullScanRequested || (allowFullScan && now >= nextFullDiscovery);
                fullScanRequested = false;
                foreach (string path in changedPaths)
                {
                    if (IsCandidateSessionFile(path)) files.Add(new FileInfo(path));
                }
                changedPaths.Clear();
            }
            if (fullScan && rootExists)
            {
                try
                {
                    DirectoryInfo dir = new DirectoryInfo(sessionsRoot);
                    files.AddRange(dir.EnumerateFiles("session*.zstd", SearchOption.AllDirectories));
                    files.AddRange(dir.EnumerateFiles("session*.jsonl", SearchOption.AllDirectories));
                }
                catch (DirectoryNotFoundException) { }
                catch (IOException error) { discoveryFailed = true; RecordFailure("deepseek-discovery", error, now); }
                catch (UnauthorizedAccessException error) { discoveryFailed = true; RecordFailure("deepseek-discovery", error, now); }
            }
            if (fullScan) nextFullDiscovery = now.AddSeconds(discoveryFailed ? 2 : 60);

            foreach (FileInfo file in files.OrderByDescending(f => f.LastWriteTimeUtc))
            {
                if (sessions.ContainsKey(file.FullName) || ignoredPaths.Contains(file.FullName)) continue;
                bool isZstd = file.Name.EndsWith(".zstd", StringComparison.OrdinalIgnoreCase);
                try
                {
                    using (FileStream stream = Open(file.FullName))
                    {
                        if (stream.Length == 0)
                        {
                            QueuePath(file.FullName);
                            continue;
                        }
                        bool retryLater;
                        Dictionary<string, object> header = isZstd
                            ? ReadZstdHeaderRecord(stream, out retryLater)
                            : ReadPlainHeaderRecord(stream, out retryLater);
                        if (retryLater)
                        {
                            QueuePath(file.FullName);
                            continue;
                        }
                        if (!DeepSeekSessionParser.IsSessionHeader(header))
                        {
                            ignoredPaths.Add(file.FullName);
                            continue;
                        }
                        if (!DeepSeekSessionParser.IsUserSessionHeader(header))
                        {
                            ignoredPaths.Add(file.FullName);
                            continue;
                        }

                        DeepSeekSessionTrack session = new DeepSeekSessionTrack
                        {
                            Path = file.FullName,
                            IsZstd = isZstd,
                            IsUser = true,
                            Historical = firstPoll,
                            Baseline = true
                        };
                        if (isZstd)
                        {
                            session.Position = FindZstdStartPosition(stream);
                            session.DiscardFirstFragment = false;
                        }
                        else
                        {
                            session.Position = Math.Max(0, stream.Length - PlainTailBytes);
                            session.DiscardFirstFragment = session.Position > 0;
                        }
                        sessions.Add(file.FullName, session);
                        unreadablePaths.Remove(file.FullName);
                    }
                }
                catch (FileNotFoundException) { unreadablePaths.Remove(file.FullName); }
                catch (DirectoryNotFoundException) { unreadablePaths.Remove(file.FullName); }
                catch (IOException error) { QueuePath(file.FullName); unreadablePaths.Add(file.FullName); RecordFailure("deepseek-discovery", error, now); }
                catch (UnauthorizedAccessException error) { QueuePath(file.FullName); unreadablePaths.Add(file.FullName); RecordFailure("deepseek-discovery", error, now); }
                catch (ArgumentException) { }
            }
            foreach (DeepSeekSessionTrack old in sessions.Values.Where(s => s.CanPrune(now)).ToArray())
            {
                sessions.Remove(old.Path);
                unreadablePaths.Remove(old.Path);
            }
            if (ignoredPaths.Count > 4096) ignoredPaths.Clear();
        }

        private static Dictionary<string, object> ReadZstdHeaderRecord(FileStream stream, out bool retryLater)
        {
            retryLater = false;
            int prefixLen = (int)Math.Min(stream.Length, DiscoveryPrefixBytes);
            while (true)
            {
                stream.Position = 0;
                byte[] prefix = new byte[prefixLen];
                int count = ReadBytes(stream, prefix);
                int pos = 0;
                while (pos < count)
                {
                    byte[] frame;
                    int consumed;
                    ZstdDecodeStatus status = ZstdDecoder.TryDecompressFrame(prefix, pos, count - pos, out frame, out consumed);
                    if (status == ZstdDecodeStatus.NeedMoreInput)
                    {
                        if (prefixLen < DiscoveryMaxPrefixBytes && stream.Length > prefixLen)
                        {
                            prefixLen = (int)Math.Min(stream.Length, DiscoveryMaxPrefixBytes);
                            pos = -1;
                            break;
                        }
                        retryLater = true;
                        return null;
                    }
                    if (status != ZstdDecodeStatus.Ok || consumed <= 0) return null;
                    pos += consumed;
                    if (frame != null && frame.Length > 0)
                    {
                        int newline = Array.IndexOf(frame, (byte)10, 0, frame.Length);
                        string line = Encoding.UTF8.GetString(frame, 0, newline < 0 ? frame.Length : newline);
                        Dictionary<string, object> record = DeepSeekSessionParser.ParseLine(line);
                        if (record == null && newline < 0)
                        {
                            retryLater = true;
                            return null;
                        }
                        return record;
                    }
                }
                if (pos != -1)
                {
                    retryLater = true;
                    return null;
                }
            }
        }

        private static Dictionary<string, object> ReadPlainHeaderRecord(FileStream stream, out bool retryLater)
        {
            retryLater = false;
            stream.Position = 0;
            byte[] prefix = new byte[(int)Math.Min(stream.Length, 32768)];
            int count = ReadBytes(stream, prefix);
            int newline = Array.IndexOf(prefix, (byte)10, 0, count);
            string line = Encoding.UTF8.GetString(prefix, 0, newline < 0 ? count : newline);
            Dictionary<string, object> record = DeepSeekSessionParser.ParseLine(line);
            if (record == null && newline < 0)
            {
                retryLater = true;
                return null;
            }
            return record;
        }

        private static long FindZstdStartPosition(FileStream stream)
        {
            if (stream.Length <= ZstdTailBytes) return 0;
            long start = stream.Length - ZstdTailBytes;
            stream.Position = start;
            byte[] probe = new byte[(int)Math.Min(262144, stream.Length - start)];
            int count = ReadBytes(stream, probe);
            int scan = 0;
            while (scan <= count - 4)
            {
                int magicPos = ZstdDecoder.FindNextFrameMagic(probe, scan);
                if (magicPos < 0) break;
                byte[] unused;
                int unusedConsumed;
                ZstdDecodeStatus status = ZstdDecoder.TryDecompressFrame(probe, magicPos, count - magicPos, out unused, out unusedConsumed);
                if (status == ZstdDecodeStatus.Ok || status == ZstdDecodeStatus.NeedMoreInput)
                    return start + magicPos;
                scan = magicPos + 1;
            }
            return start;
        }

        private void OnSessionChanged(object sender, FileSystemEventArgs change)
        {
            if (IsCandidateSessionFile(change.FullPath)) NotifyPath(change.FullPath);
        }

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

        private void ReadChanges(DeepSeekSessionTrack session, bool suppressAnimations, DateTime now)
        {
            using (FileStream stream = Open(session.Path))
            {
                if (session.ReplayRequested || stream.Length < session.Position)
                {
                    if (session.IsZstd)
                    {
                        session.Position = FindZstdStartPosition(stream);
                        session.DiscardFirstFragment = false;
                    }
                    else
                    {
                        session.Position = Math.Max(0, stream.Length - PlainTailBytes);
                        session.DiscardFirstFragment = session.Position > 0;
                    }
                    session.Partial = new byte[0];
                    session.PendingCompressed = new byte[0];
                    session.Active = false;
                    session.WaitingApproval = false;
                    session.ActiveTurn = session.LastTerminalTurn = null;
                    session.StartedUtc = session.LastEventUtc = DateTime.MinValue;
                    session.LastTerminalDurationSeconds = 0;
                    session.Historical = true;
                    session.Baseline = true;
                    session.ReplayRequested = false;
                }
                if (stream.Length == session.Position) return;

                if (session.IsZstd)
                {
                    ReadZstdChanges(stream, session, suppressAnimations, now);
                }
                else
                {
                    ReadPlainChanges(stream, session, suppressAnimations, now);
                }

                if (session.Position >= stream.Length)
                {
                    session.Historical = false;
                    session.Baseline = false;
                }
            }
        }

        private void ReadZstdChanges(FileStream stream, DeepSeekSessionTrack session, bool suppressAnimations, DateTime now)
        {
            int totalRead = 0;
            while (session.Position < stream.Length && totalRead < ZstdTailBytes)
            {
                int toRead = (int)Math.Min(ReadChunkBytes, Math.Min(ZstdTailBytes - totalRead, stream.Length - session.Position));
                if (toRead <= 0) break;
                stream.Position = session.Position;
                byte[] chunk = new byte[toRead];
                int count = ReadBytes(stream, chunk);
                if (count <= 0) break;
                session.Position += count;
                totalRead += count;

                byte[] buffer;
                if (session.PendingCompressed.Length > 0)
                {
                    buffer = new byte[session.PendingCompressed.Length + count];
                    Buffer.BlockCopy(session.PendingCompressed, 0, buffer, 0, session.PendingCompressed.Length);
                    Buffer.BlockCopy(chunk, 0, buffer, session.PendingCompressed.Length, count);
                }
                else if (count == chunk.Length)
                {
                    buffer = chunk;
                }
                else
                {
                    buffer = new byte[count];
                    Buffer.BlockCopy(chunk, 0, buffer, 0, count);
                }

                bool isHistorical = suppressAnimations || session.Historical;
                int cursor = 0;
                while (cursor < buffer.Length)
                {
                    int consumed = ZstdDecoder.DecompressCompleteFrames(buffer, cursor, buffer.Length - cursor, delegate(byte[] frameBytes)
                    {
                        ConsumeDecodedBytes(session, frameBytes, isHistorical, now);
                    });
                    cursor += consumed;
                    if (cursor >= buffer.Length) break;

                    byte[] unused;
                    int unusedConsumed;
                    ZstdDecodeStatus status = ZstdDecoder.TryDecompressFrame(buffer, cursor, buffer.Length - cursor, out unused, out unusedConsumed);
                    if (status == ZstdDecodeStatus.NeedMoreInput) break;

                    int nextMagic = ZstdDecoder.FindNextFrameMagic(buffer, cursor + 1);
                    if (nextMagic < 0)
                    {
                        cursor = Math.Max(cursor, buffer.Length - 3);
                        break;
                    }
                    cursor = nextMagic;
                }

                int remainder = buffer.Length - cursor;
                if (remainder > MaxPendingCompressed)
                {
                    int scanStart = Math.Max(0, buffer.Length - MaxPendingCompressed);
                    int resync = ZstdDecoder.FindNextFrameMagic(buffer, scanStart);
                    if (resync >= 0)
                    {
                        remainder = buffer.Length - resync;
                        session.PendingCompressed = new byte[remainder];
                        Buffer.BlockCopy(buffer, resync, session.PendingCompressed, 0, remainder);
                    }
                    else
                    {
                        int keep = Math.Min(3, buffer.Length);
                        session.PendingCompressed = new byte[keep];
                        Buffer.BlockCopy(buffer, buffer.Length - keep, session.PendingCompressed, 0, keep);
                    }
                }
                else if (remainder > 0)
                {
                    session.PendingCompressed = new byte[remainder];
                    Buffer.BlockCopy(buffer, cursor, session.PendingCompressed, 0, remainder);
                }
                else
                {
                    session.PendingCompressed = new byte[0];
                }
            }
        }

        private void ReadPlainChanges(FileStream stream, DeepSeekSessionTrack session, bool suppressAnimations, DateTime now)
        {
            stream.Position = session.Position;
            byte[] bytes = new byte[(int)Math.Min(PlainTailBytes, stream.Length - session.Position)];
            int count = ReadBytes(stream, bytes);
            session.Position += count;
            if (count <= 0) return;
            byte[] slice;
            if (count == bytes.Length) slice = bytes;
            else
            {
                slice = new byte[count];
                Buffer.BlockCopy(bytes, 0, slice, 0, count);
            }
            ConsumeDecodedBytes(session, slice, suppressAnimations || session.Historical, now);
        }

        private void ConsumeDecodedBytes(DeepSeekSessionTrack session, byte[] bytes, bool historical, DateTime now)
        {
            byte[] joined;
            if (session.Partial.Length > 0)
            {
                joined = new byte[session.Partial.Length + bytes.Length];
                Buffer.BlockCopy(session.Partial, 0, joined, 0, session.Partial.Length);
                Buffer.BlockCopy(bytes, 0, joined, session.Partial.Length, bytes.Length);
            }
            else
            {
                joined = bytes;
            }

            int start = 0;
            for (int i = 0; i < joined.Length; i++)
            {
                if (joined[i] != 10) continue;
                if (!session.DiscardFirstFragment)
                {
                    string line = Encoding.UTF8.GetString(joined, start, i - start).TrimStart('\uFEFF');
                    ApplyLine(session, line, historical, now);
                }
                session.DiscardFirstFragment = false;
                start = i + 1;
            }
            int remainder = joined.Length - start;
            if (remainder > PlainTailBytes)
            {
                session.Partial = new byte[0];
                session.DiscardFirstFragment = true;
            }
            else if (remainder > 0)
            {
                session.Partial = new byte[remainder];
                Buffer.BlockCopy(joined, start, session.Partial, 0, remainder);
            }
            else
            {
                session.Partial = new byte[0];
            }
        }

        private void ApplyLine(DeepSeekSessionTrack session, string line, bool historical, DateTime now)
        {
            Dictionary<string, object> record = DeepSeekSessionParser.ParseLine(line);
            if (record == null) return;
            DateTime timestamp = DeepSeekSessionParser.Timestamp(record, now);
            if (!lastObservedUtc.HasValue || timestamp > lastObservedUtc.Value) lastObservedUtc = timestamp;
            string kind = TelemetryParser.String(record, "type") ?? "";
            string terminal = session.Apply(record, timestamp);
            if (!historical && kind == "turn/start" && !String.IsNullOrEmpty(transientState) && timestamp >= transientAt)
            {
                transientState = null;
                transientUntil = DateTime.MinValue;
            }
            if ((historical || session.Baseline) && session.Active && processStartedUtc.HasValue && session.LastEventUtc < processStartedUtc.Value.AddSeconds(-2))
            {
                session.Active = false;
                session.WaitingApproval = false;
            }
            if (!historical && terminal != null && timestamp >= now.AddSeconds(-15) && timestamp >= transientAt)
            {
                transientAt = timestamp;
                transientState = terminal;
                transientUntil = now.AddSeconds(terminal == "interrupted" ? 8 : 6);
                terminalSequence++;
                lastTerminalEvent = new ProviderTaskEvent("deepseek", terminal, timestamp, session.LastTerminalDurationSeconds, terminalSequence);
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
}
