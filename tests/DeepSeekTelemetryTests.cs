using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using RainbowDashDesktop;

public static class DeepSeekTelemetryTests
{
    private static int tests;

    private const string RleFrameB64 = "KLUv/WAAA00AABBSUgEA+yuABQ==";
    private const string RawFrameB64 = "KLUv/SAgAQEAAQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA=";
    private const string CompressedSessionFrame1B64 = "KLUv/SSS3QMAEsgaHWCLc7MaKnudMSIsit/eGIrBjMRaBO6BAgSA0MkBgIfVLW1r9+/usO3PMiJpxUo3tIjteg5djX/QSqT1+iMeM3rhoqlpsjA5RgYRqIGyBBbFKEl6Cfpdd47RiTKjSneG0S1i7/05famxdgQEAGuGgEAqns8oepUmVZS2wQ==";
    private const string CompressedSessionFrame2B64 = "KLUv/WRiAeUHAFJPLiBQZ50DaIojZFd3+/9nIrSLvnluVqoZ1hq6ieXjzsQm9IQ55xk3Nxi9dT1zD/RJ755cjgejOOblHgBj6bW2b3XiMQl7FjNHSnBAHdnr2bMYGENyjbYGL0K4n2+KZljA15BkVjhyWSG9g3s2vtE3iDfT9bIdR4mCuFd3VlyWBAeWrudo3dWhFFrbZbT3WiUBkFsS5kT0k3572dVxHImyMAXGILAgeo6evkL0CJZX77gtDRcTfT3Dg/4UGyDgJJJJO3AU7IhdRRPoLMolUKtr1hShsP6sKOa58Nd9HJOt7VUwyxHBQINpTAH1XlQNvvYmjCeWBGEtWlsIBcZzSIw=";
    private const string Huff1CompB64 = "KLUv/SDc1QIA0kwTCODpW8rUAOoI+UV8EwTYTSRmcZ6TxSODW9ieKtJKdegGPwaeZjW47OCg9KlSjpFAB1kcnN2Ix3J4M3VrA22PZTsuC0WtK82w+gBrZAwDBALWuEYwDDgB";
    private const string Huff1OrigB64 = "YWJhZGJhYWNmZmNjYWFhY2ZjYmFhZGFjYWFjZGFhYWFhYWJkZ2ViZWFiY2VlYmVnY2FjZWRmZWVkY2VhYWFlYmFjY2ZjYWRjZ2NhYmdhY2FjYmNmZWFiZWJmZWFhZmRjZGFhYWRiYWJjYmRkYWFhZWNhYWRhZmNhZmNhY2JlYWZjZGNhYWRhYWNiYWFlY2ZiYWJjY2FmY2VhYWdjZGFhZGFjZGRiZGFhZWNlZWZhY2VhZmNiZ2NhYmViYmNiY2FlYWJlYmFiYmdiYWNhY2ZmYWZhZWVjYWJnZWNjYg==";
    private const string Huff4CompB64 = "KLUv/WQIAQ0HAPbeMwrQ50SEJJEJAOArLwAvADAA3PGzAP5tY6fJ1dv/VJjsY8al2boPGEwgUU55nKQaNgc0HjJbIRRTvt/QL+9MBIDDYyVMVeDVnPw5nU+lNoXeRx+ul028dr0vYU/yo9Zl4bV98Ijsj1yheDHdg4UMN3xWAu8KpGg75+D1P3k07hnPMGG2kCsXSfAOYfUBDnJQuhrrLzFyoRVePp41zI4jBBLAV9PgZEcrm8uwlJ0HwZ4CmREXbi/u3jWYm6thryrEeUTs52V+O/OclXH5UZvwAQUUCAKcCbPQ2zQ47hOBKaa1ztc=";
    private const string Huff4OrigB64 = "ZGRkY2lhaGVhY2VhYWVkYWJhYWJhY2VoZmlnZmplY2FnZmFjYmlkYmNhYmRhamljY2FjYmFnY2FjZWZnZGlhZGJkZmFhYmViYmhpZWFmY2FmYWFiZ2JkZWlhYWFhYWJiYWpiY2NhaWFlY2JiYmJhYWFkZGpjYWFhZmFiY2VhZGFnZmJkYmFiZWhmYmFmaWdlYWdoYWFlY2NpYmFkYmFlZWViYWRlY2VhamVpYmFhZ2lhYWJkY2VhYWJhamFiamFjaWFiZ2FhamFkYWFlZmFhYmFpZ2NhYmpnZWhhY2FlaGNhYWFjY2FjYWpiYWRnZWpoZGNlYmZhY2hkY2JjYmVjYWRhamNhYWZhYWdhYWRlYmlnYWNjYmZnYWFhZWJmZWphaWVkYmNjZmNhYmRhYWRkYWFlamNnZmFiYWRpY2NqYWdiY2FiZGVhZ2ZiYmhkY2FkYWhhZmNhYWJjYmliYWdiYWFhYWphY2ZhaGNhZWVlZmljZGViZWFjZGNlYmhhY2FhZGNhYmpmYWFjZWFmY2ViaGNhYWhoZWVhYWNhZ2FhaGFhYmZhYWVkYWZmYWNhY2lnZWphYWJiYWJhYmRhamJjYWJjYWRiamFiYWJlYWZiYWJiY2dhY2liaGdkamhhYmRpZmFjYWVjZWdhZGFnYWNhYmdlZWFiYmFqZmFiZ2JjZmVoamJhY2RmZw==";

    private static void Assert(bool condition, string message)
    {
        tests++;
        if (!condition) throw new Exception("FAIL: " + message);
    }

    private static bool BytesEqual(byte[] a, byte[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    private static byte[] WrapZstdRawFrame(string utf8Text, bool withChecksum)
    {
        byte[] payload = Encoding.UTF8.GetBytes(utf8Text);
        using (MemoryStream ms = new MemoryStream())
        {
            // Standard Zstd magic 0xFD2FB528
            ms.WriteByte(0x28);
            ms.WriteByte(0xB5);
            ms.WriteByte(0x2F);
            ms.WriteByte(0xFD);

            // Single_Segment_Flag (0x20) + FCS_Flag=2 (0x80 => 4-byte FCS) + optional checksum (0x04)
            byte fhd = (byte)(0xA0 | (withChecksum ? 0x04 : 0x00));
            ms.WriteByte(fhd);

            uint fcs = (uint)payload.Length;
            ms.WriteByte((byte)(fcs & 0xFF));
            ms.WriteByte((byte)((fcs >> 8) & 0xFF));
            ms.WriteByte((byte)((fcs >> 16) & 0xFF));
            ms.WriteByte((byte)((fcs >> 24) & 0xFF));

            if (payload.Length == 0)
            {
                // Empty last raw block
                ms.WriteByte(0x01);
                ms.WriteByte(0x00);
                ms.WriteByte(0x00);
            }
            else
            {
                int pos = 0;
                while (pos < payload.Length)
                {
                    int chunk = Math.Min(65536, payload.Length - pos);
                    bool last = pos + chunk >= payload.Length;
                    int bh = (chunk << 3) | (last ? 1 : 0);
                    ms.WriteByte((byte)(bh & 0xFF));
                    ms.WriteByte((byte)((bh >> 8) & 0xFF));
                    ms.WriteByte((byte)((bh >> 16) & 0xFF));
                    ms.Write(payload, pos, chunk);
                    pos += chunk;
                }
            }

            if (withChecksum)
            {
                ms.WriteByte(0x11);
                ms.WriteByte(0x22);
                ms.WriteByte(0x33);
                ms.WriteByte(0x44);
            }
            return ms.ToArray();
        }
    }

    private static void AppendBytes(string path, byte[] data)
    {
        using (FileStream fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
        {
            fs.Write(data, 0, data.Length);
            fs.Flush();
        }
    }

    private static long ToUnixMs(DateTime utc)
    {
        DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        return (long)(utc.ToUniversalTime() - epoch).TotalMilliseconds;
    }

    private static string Serialize(Dictionary<string, object> map)
    {
        return new JavaScriptSerializer().Serialize(map) + "\n";
    }

    private static string DeepSeekHeader(string id, DateTime createdUtc, int delegationDepth)
    {
        Dictionary<string, object> map = new Dictionary<string, object>
        {
            { "type", "session" },
            { "version", 4 },
            { "id", id },
            { "createdAt", ToUnixMs(createdUtc) },
            { "cwd", @"C:\work" },
            { "isSeeded", false },
            { "delegationDepth", delegationDepth },
            { "agentPreset", "standard" }
        };
        if (delegationDepth > 0) map["origin"] = "subagent";
        return Serialize(map);
    }

    private static string DeepSeekEvent(string type, DateTime timestampUtc, Dictionary<string, object> data)
    {
        Dictionary<string, object> map = new Dictionary<string, object>
        {
            { "type", type },
            { "seq", 1 },
            { "time", ToUnixMs(timestampUtc) },
            { "data", data ?? new Dictionary<string, object>() }
        };
        return Serialize(map);
    }

    private static string DeepSeekTurnStart(DateTime ts, int turn)
    {
        return DeepSeekEvent("turn/start", ts, new Dictionary<string, object> { { "turn", turn } });
    }

    private static string DeepSeekTurnEnd(DateTime ts, int turn, string reasonKind)
    {
        return DeepSeekEvent("turn/end", ts, new Dictionary<string, object>
        {
            { "turn", turn },
            { "reason", new Dictionary<string, object> { { "kind", reasonKind } } }
        });
    }

    private static string DeepSeekApprovalAsked(DateTime ts)
    {
        return DeepSeekEvent("approval/asked", ts, new Dictionary<string, object> { { "id", "appr-1" }, { "toolName", "pwsh" } });
    }

    private static string DeepSeekApprovalDecided(DateTime ts)
    {
        return DeepSeekEvent("approval/decided", ts, new Dictionary<string, object> { { "id", "appr-1" }, { "outcome", "allowed-once" } });
    }

    private static string DeepSeekSessionPath(string root, string sessionId, string fileName)
    {
        string dir = Path.Combine(root, "--workspace--", sessionId);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, fileName);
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

    private static string GeminiRecord(int step, string source, string type, string status, DateTime createdUtc)
    {
        return Serialize(new Dictionary<string, object>
        {
            { "step_index", step },
            { "source", source },
            { "type", type },
            { "status", status },
            { "created_at", createdUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ") },
            { "content", "sample" }
        });
    }

    private static string GeminiTranscriptPath(string brainRoot, string conversationId)
    {
        string dir = Path.Combine(brainRoot, conversationId, ".system_generated", "logs");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "transcript.jsonl");
    }

    private static void ZstdDecoderTests()
    {
        byte[] rawComp = Convert.FromBase64String(RawFrameB64);
        byte[] rawDecoded = ZstdDecoder.DecompressAll(rawComp);
        byte[] rawExpected = new byte[32];
        for (int i = 0; i < 32; i++) rawExpected[i] = (byte)(i + 1);
        Assert(BytesEqual(rawDecoded, rawExpected), "ZstdDecoder decodes RFC 8878 Raw block frame");

        // Pure RFC 8878 RLE block (blockType == 1) repeating 'Z' 200 times
        int rleBh = (200 << 3) | (1 << 1) | 1;
        byte[] pureRleFrame = new byte[]
        {
            0x28, 0xB5, 0x2F, 0xFD, 0x20, 200,
            (byte)(rleBh & 0xFF), (byte)((rleBh >> 8) & 0xFF), (byte)((rleBh >> 16) & 0xFF),
            (byte)'Z'
        };
        byte[] pureRleDecoded = ZstdDecoder.DecompressAll(pureRleFrame);
        Assert(pureRleDecoded.Length == 200 && pureRleDecoded[0] == (byte)'Z' && pureRleDecoded[199] == (byte)'Z',
            "ZstdDecoder decodes pure RFC 8878 RLE block (blockType 1)");

        byte[] rleMatchDecoded = ZstdDecoder.DecompressAll(Convert.FromBase64String(RleFrameB64));
        Assert(rleMatchDecoded.Length == 1024 && rleMatchDecoded[0] == (byte)'R' && rleMatchDecoded[1023] == (byte)'R',
            "ZstdDecoder decodes overlapping RLE match in Compressed block");

        byte[] huff1Comp = Convert.FromBase64String(Huff1CompB64);
        byte[] huff1Orig = Convert.FromBase64String(Huff1OrigB64);
        Assert(BytesEqual(ZstdDecoder.DecompressAll(huff1Comp), huff1Orig),
            "ZstdDecoder decodes 1-stream Huffman literals + FSE sequences");

        byte[] huff4Comp = Convert.FromBase64String(Huff4CompB64);
        byte[] huff4Orig = Convert.FromBase64String(Huff4OrigB64);
        Assert(BytesEqual(ZstdDecoder.DecompressAll(huff4Comp), huff4Orig),
            "ZstdDecoder decodes 4-stream Huffman literals + FSE sequences + trailing checksum");

        // Every byte-boundary truncation must report NeedMoreInput cleanly
        for (int cut = 0; cut < huff1Comp.Length; cut++)
        {
            byte[] part;
            int consumed;
            ZstdDecodeStatus st = ZstdDecoder.TryDecompressFrame(huff1Comp, 0, cut, out part, out consumed);
            Assert(st == ZstdDecodeStatus.NeedMoreInput && consumed == 0,
                "1-stream Huffman frame truncated at byte " + cut + " reports NeedMoreInput");
        }
        for (int cut = 0; cut < huff4Comp.Length; cut++)
        {
            byte[] part;
            int consumed;
            ZstdDecodeStatus st = ZstdDecoder.TryDecompressFrame(huff4Comp, 0, cut, out part, out consumed);
            Assert(st == ZstdDecodeStatus.NeedMoreInput && consumed == 0,
                "4-stream Huffman + checksum frame truncated at byte " + cut + " reports NeedMoreInput");
        }

        // Skippable frame + two compressed DeepSeek JSONL frames + partial third frame
        byte[] skipFrame = new byte[] { 0x55, 0x2A, 0x4D, 0x18, 4, 0, 0, 0, 0xDE, 0xAD, 0xBE, 0xEF };
        byte[] f1 = Convert.FromBase64String(CompressedSessionFrame1B64);
        byte[] f2 = Convert.FromBase64String(CompressedSessionFrame2B64);
        int partialLen = f2.Length / 2;
        byte[] combined = new byte[skipFrame.Length + f1.Length + partialLen];
        Buffer.BlockCopy(skipFrame, 0, combined, 0, skipFrame.Length);
        Buffer.BlockCopy(f1, 0, combined, skipFrame.Length, f1.Length);
        Buffer.BlockCopy(f2, 0, combined, skipFrame.Length + f1.Length, partialLen);

        List<string> decodedFrames = new List<string>();
        int totalConsumed = ZstdDecoder.DecompressCompleteFrames(combined, 0, combined.Length, delegate(byte[] frame)
        {
            decodedFrames.Add(Encoding.UTF8.GetString(frame));
        });
        Assert(totalConsumed == skipFrame.Length + f1.Length && decodedFrames.Count == 1 && decodedFrames[0].Contains("\"delegationDepth\":0"),
            "DecompressCompleteFrames skips skippable frames, emits complete frames, and stops before partial trailing frame");

        // Feed remaining bytes of f2 combined with pending slice
        byte[] rest = new byte[f2.Length];
        Buffer.BlockCopy(combined, totalConsumed, rest, 0, partialLen);
        Buffer.BlockCopy(f2, partialLen, rest, partialLen, f2.Length - partialLen);
        int secondConsumed = ZstdDecoder.DecompressCompleteFrames(rest, 0, rest.Length, delegate(byte[] frame)
        {
            decodedFrames.Add(Encoding.UTF8.GetString(frame));
        });
        Assert(secondConsumed == f2.Length && decodedFrames.Count == 2 &&
            decodedFrames[1].Contains("\"turn/start\"") && decodedFrames[1].Contains("\"turn/end\""),
            "completing a split Zstd frame decodes all JSONL lines cleanly");

        // FindNextFrameMagic
        byte[] noisy = new byte[] { 0x00, 0x11, 0x22, 0x28, 0xB5, 0x2F, 0xFD, 0x99, 0x52, 0x2A, 0x4D, 0x18 };
        Assert(ZstdDecoder.FindNextFrameMagic(noisy, 0) == 3, "FindNextFrameMagic locates standard magic after garbage");
        Assert(ZstdDecoder.FindNextFrameMagic(noisy, 4) == 8, "FindNextFrameMagic locates skippable magic after standard magic");
        Assert(ZstdDecoder.FindNextFrameMagic(noisy, 9) == -1, "FindNextFrameMagic returns -1 when no magic remains");

        // InvalidData checks: bad magic, reserved bit set, dictionary ID != 0, reserved block type 3
        byte[] unusedOut;
        int unusedConsumed;
        Assert(ZstdDecoder.TryDecompressFrame(new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05 }, 0, 5, out unusedOut, out unusedConsumed) == ZstdDecodeStatus.InvalidData,
            "bad magic returns InvalidData");
        Assert(ZstdDecoder.TryDecompressFrame(new byte[] { 0x28, 0xB5, 0x2F, 0xFD, 0x28, 0x00, 0x01, 0x00, 0x00 }, 0, 9, out unusedOut, out unusedConsumed) == ZstdDecodeStatus.InvalidData,
            "reserved FHD bit set returns InvalidData");
        Assert(ZstdDecoder.TryDecompressFrame(new byte[] { 0x28, 0xB5, 0x2F, 0xFD, 0x21, 0x07, 0x00, 0x01, 0x00, 0x00 }, 0, 10, out unusedOut, out unusedConsumed) == ZstdDecodeStatus.InvalidData,
            "non-zero Dictionary_ID returns InvalidData");
        Assert(ZstdDecoder.TryDecompressFrame(new byte[] { 0x28, 0xB5, 0x2F, 0xFD, 0x20, 0x00, 0x07, 0x00, 0x00 }, 0, 9, out unusedOut, out unusedConsumed) == ZstdDecodeStatus.InvalidData,
            "reserved block type 3 returns InvalidData");
    }

    private static void ParserAndStateMachineTests(DateTime now)
    {
        Dictionary<string, object> userHeader = DeepSeekSessionParser.ParseLine(DeepSeekHeader("user-1", now, 0));
        Dictionary<string, object> subHeader = DeepSeekSessionParser.ParseLine(DeepSeekHeader("sub-1", now, 1));
        Dictionary<string, object> missingDepth = DeepSeekSessionParser.ParseLine("{\"type\":\"session\",\"version\":4,\"id\":\"x\"}");

        Assert(DeepSeekSessionParser.IsSessionHeader(userHeader) && DeepSeekSessionParser.IsUserSessionHeader(userHeader),
            "delegationDepth 0 session header identifies user session");
        Assert(DeepSeekSessionParser.IsSessionHeader(subHeader) && !DeepSeekSessionParser.IsUserSessionHeader(subHeader),
            "delegationDepth 1 session header is excluded as subagent");
        Assert(DeepSeekSessionParser.IsSessionHeader(missingDepth) && !DeepSeekSessionParser.IsUserSessionHeader(missingDepth),
            "missing delegationDepth fails closed");
        Assert(!DeepSeekSessionParser.IsUserSessionHeader(DeepSeekSessionParser.ParseLine("{corrupt")),
            "corrupt JSON line fails closed");

        DateTime parsedMs = DeepSeekSessionParser.Timestamp(userHeader, DateTime.MinValue);
        Assert(parsedMs.Kind == DateTimeKind.Utc && Math.Abs((parsedMs - now).TotalMilliseconds) < 5,
            "createdAt Unix milliseconds parses to UTC DateTime");
        DateTime parsedIso = DeepSeekSessionParser.Timestamp(DeepSeekSessionParser.ParseLine("{\"time\":\"2026-11-28T04:11:50Z\"}"), DateTime.MinValue);
        Assert(parsedIso.Kind == DateTimeKind.Utc && parsedIso.Year == 2026 && parsedIso.Month == 11 && parsedIso.Day == 28,
            "ISO-8601 string timestamp fallback parses cleanly");

        Assert(DeepSeekSessionParser.TurnId(new Dictionary<string, object> { { "turn", 7 } }) == "7", "TurnId formats integer turns");
        Assert(DeepSeekSessionParser.TurnId(new Dictionary<string, object> { { "turn", "t-9" } }) == "t-9", "TurnId trims string turns");
        Assert(DeepSeekSessionParser.TurnEndState(new Dictionary<string, object> { { "reason", new Dictionary<string, object> { { "kind", "completed" } } } }) == "completed",
            "reason.kind completed maps to completed");
        foreach (string kind in new[] { "aborted", "cancelled", "canceled", "error", "failed", "interrupted", "unknown" })
        {
            Assert(DeepSeekSessionParser.TurnEndState(new Dictionary<string, object> { { "reason", new Dictionary<string, object> { { "kind", kind } } } }) == "interrupted",
                "reason.kind " + kind + " maps to interrupted");
        }

        Assert(!new DeepSeekSessionTrack { Baseline = true }.CanPrune(now), "baseline track is not pruned");
        Assert(!new DeepSeekSessionTrack { Active = true, LastEventUtc = now.AddDays(-20) }.CanPrune(now), "active track is never pruned");
        Assert(new DeepSeekSessionTrack { Active = false, Baseline = false, LastEventUtc = now.AddDays(-8) }.CanPrune(now), "old idle track is pruned");

        DeepSeekSessionTrack track = new DeepSeekSessionTrack { IsUser = true };
        Assert(track.Apply(DeepSeekSessionParser.ParseLine(DeepSeekApprovalAsked(now)), now) == null && !track.WaitingApproval,
            "approval/asked while idle does not set WaitingApproval");
        Assert(track.Apply(DeepSeekSessionParser.ParseLine(DeepSeekTurnStart(now, 1)), now) == null && track.Active && !track.WaitingApproval && track.ActiveTurn == "1" && track.StartedUtc == now,
            "turn/start activates session");
        Assert(track.Apply(DeepSeekSessionParser.ParseLine(DeepSeekApprovalAsked(now.AddSeconds(3))), now.AddSeconds(3)) == null && track.Active && track.WaitingApproval,
            "approval/asked while active sets WaitingApproval");
        Assert(track.Apply(DeepSeekSessionParser.ParseLine(DeepSeekApprovalDecided(now.AddSeconds(6))), now.AddSeconds(6)) == null && track.Active && !track.WaitingApproval,
            "approval/decided clears WaitingApproval");
        Assert(track.Apply(DeepSeekSessionParser.ParseLine(DeepSeekTurnEnd(now.AddSeconds(7), 99, "completed")), now.AddSeconds(7)) == null && track.Active,
            "mismatched turn/end is ignored while active turn differs");
        Assert(track.Apply(DeepSeekSessionParser.ParseLine(DeepSeekTurnEnd(now.AddSeconds(25), 1, "completed")), now.AddSeconds(25)) == "completed" &&
            !track.Active && !track.WaitingApproval && track.LastTerminalDurationSeconds == 25 && track.LastTerminalTurn == "1",
            "matching turn/end completed clears Active and records exact duration");

        // Late progress event for already-completed turn must not resurrect it
        Assert(track.Apply(DeepSeekSessionParser.ParseLine(DeepSeekEvent("step/end", now.AddSeconds(26), new Dictionary<string, object> { { "turn", 1 } })), now.AddSeconds(26)) == null && !track.Active,
            "mid-turn progress for LastTerminalTurn does not resurrect completed turn");
        // Progress event for a new turn reconstructs active state with -3s start
        Assert(track.Apply(DeepSeekSessionParser.ParseLine(DeepSeekEvent("tool/call", now.AddSeconds(40), new Dictionary<string, object> { { "turn", 2 } })), now.AddSeconds(40)) == null &&
            track.Active && track.ActiveTurn == "2" && track.StartedUtc == now.AddSeconds(37),
            "mid-turn progress event for unseen turn reconstructs working state");
        Assert(track.Apply(DeepSeekSessionParser.ParseLine(DeepSeekTurnEnd(now.AddSeconds(50), 2, "aborted")), now.AddSeconds(50)) == "interrupted" &&
            !track.Active && track.LastTerminalDurationSeconds == 13,
            "turn/end aborted returns interrupted with accurate duration");
    }

    private static void MonitorLifecycleTests(DateTime baseNow)
    {
        DateTime now = new DateTime(baseNow.Year, baseNow.Month, baseNow.Day, baseNow.Hour, baseNow.Minute, baseNow.Second, DateTimeKind.Utc);
        string fixtureParent = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "work", "deepseek-tests"));
        string fixtureRoot = Path.Combine(fixtureParent, "dsh-fixtures-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixtureRoot);
        try
        {
            string sessionsRoot = Path.Combine(fixtureRoot, "sessions");
            Directory.CreateDirectory(sessionsRoot);

            string userZstd = DeepSeekSessionPath(sessionsRoot, "session-user-1", "session.v4.jsonl.zstd");
            string subZstd = DeepSeekSessionPath(sessionsRoot, "session-sub-1", "session.v4.jsonl.zstd");
            string plainJsonl = DeepSeekSessionPath(sessionsRoot, "session-plain-1", "session.v4.jsonl");

            // Historical completed user session in concatenated Zstd frames
            AppendBytes(userZstd, WrapZstdRawFrame(DeepSeekHeader("user-1", now.AddMinutes(-5), 0), true));
            AppendBytes(userZstd, WrapZstdRawFrame(
                DeepSeekTurnStart(now.AddSeconds(-40), 1) +
                DeepSeekTurnEnd(now.AddSeconds(-20), 1, "completed"), true));

            // Active subagent session (delegationDepth = 1) must be ignored
            AppendBytes(subZstd, WrapZstdRawFrame(DeepSeekHeader("sub-1", now.AddMinutes(-1), 1), false));
            AppendBytes(subZstd, WrapZstdRawFrame(DeepSeekTurnStart(now.AddSeconds(-5), 1), false));

            // Plain JSONL session also supported
            File.WriteAllText(plainJsonl, DeepSeekHeader("plain-1", now.AddMinutes(-4), 0));

            ProcessReading proc = new ProcessReading { Running = true, StartedUtc = now.AddMinutes(-10), Source = "DeepSeek Harness" };
            PetSnapshot idleCodex = new PetSnapshot { State = "idle", CodexRunning = false, ConnectionStatus = "waiting", Source = "Codex 本地日志", Detail = "等待 Codex 启动" };

            using (DeepSeekMonitor monitor = new DeepSeekMonitor(sessionsRoot, delegate { return proc; }))
            {
                ProviderObservation baseline = monitor.PollForTest(now);
                Assert(baseline.Running && baseline.SessionCount == 2 && baseline.ActiveTasks == 0 &&
                    baseline.LastTerminalEvent == null && baseline.ConnectionStatus == "connected" && baseline.ProcessSource == "DeepSeek Harness",
                    "baseline discovers zstd + plain user sessions, ignores active subagent, and suppresses historical completion");

                // Live turn/start -> received -> working -> waiting -> working -> completed
                AppendBytes(userZstd, WrapZstdRawFrame(DeepSeekTurnStart(now.AddSeconds(1), 2), true));
                PetSnapshot received = ProviderSnapshotMerger.Merge(idleCodex, null, monitor.PollForTest(now.AddSeconds(2)), now.AddSeconds(2));
                Assert(received.State == "received" && received.ActiveTasks == 1 && received.DeepSeekActiveTasks == 1 &&
                    received.ActiveProvider == "deepseek" && received.Detail == "收到 DeepSeek 任务，准备起飞！",
                    "live turn/start triggers received state with DeepSeek detail");

                PetSnapshot working = ProviderSnapshotMerger.Merge(idleCodex, null, monitor.PollForTest(now.AddSeconds(5)), now.AddSeconds(5));
                Assert(working.State == "working" && working.ActiveTasks == 1 && working.Detail == "正在处理 1 个 DeepSeek 任务",
                    "active DeepSeek turn transitions smoothly to working");

                AppendBytes(userZstd, WrapZstdRawFrame(DeepSeekApprovalAsked(now.AddSeconds(6)), true));
                ProviderObservation waitingObs = monitor.PollForTest(now.AddSeconds(7));
                PetSnapshot waiting = ProviderSnapshotMerger.Merge(idleCodex, null, waitingObs, now.AddSeconds(7));
                Assert(waitingObs.WaitingApproval && waiting.State == "waiting" && waiting.Detail == "DeepSeek 正在等你确认操作",
                    "approval/asked transitions DeepSeek-only active task into waiting state");

                // Second active session (plain jsonl) NOT waiting clears aggregate WaitingApproval
                File.AppendAllText(plainJsonl, DeepSeekTurnStart(now.AddSeconds(7), 1));
                ProviderObservation mixedObs = monitor.PollForTest(now.AddSeconds(10));
                PetSnapshot mixed = ProviderSnapshotMerger.Merge(idleCodex, null, mixedObs, now.AddSeconds(10));
                Assert(mixedObs.ActiveTasks == 2 && !mixedObs.WaitingApproval && mixed.State == "working" && mixed.Detail == "正在处理 2 个 DeepSeek 任务",
                    "WaitingApproval is true only when ALL active DeepSeek sessions are awaiting approval");

                // Second session also asks approval -> aggregate WaitingApproval becomes true
                File.AppendAllText(plainJsonl, DeepSeekApprovalAsked(now.AddSeconds(11)));
                ProviderObservation bothWaitingObs = monitor.PollForTest(now.AddSeconds(12));
                Assert(bothWaitingObs.ActiveTasks == 2 && bothWaitingObs.WaitingApproval &&
                    ProviderSnapshotMerger.Merge(idleCodex, null, bothWaitingObs, now.AddSeconds(12)).State == "waiting",
                    "two active DeepSeek sessions both waiting approval report WaitingApproval true");

                // Finish plain session and decide approval on zstd session
                File.AppendAllText(plainJsonl, DeepSeekTurnEnd(now.AddSeconds(13), 1, "completed"));
                AppendBytes(userZstd, WrapZstdRawFrame(DeepSeekApprovalDecided(now.AddSeconds(14)), true));
                ProviderObservation resumedObs = monitor.PollForTest(now.AddSeconds(15));
                Assert(resumedObs.ActiveTasks == 1 && !resumedObs.WaitingApproval &&
                    resumedObs.LastTerminalEvent != null && resumedObs.LastTerminalEvent.Provider == "deepseek" &&
                    resumedObs.LastTerminalEvent.State == "completed" && resumedObs.LastTerminalEvent.DurationSeconds == 6 &&
                    resumedObs.LastTerminalEvent.Sequence == 1,
                    "approval/decided clears WaitingApproval and plain jsonl turn/end emits ProviderTaskEvent");

                // Complete zstd turn 2
                AppendBytes(userZstd, WrapZstdRawFrame(DeepSeekTurnEnd(now.AddSeconds(31), 2, "completed"), true));
                PetSnapshot completed = ProviderSnapshotMerger.Merge(idleCodex, null, monitor.PollForTest(now.AddSeconds(32)), now.AddSeconds(32));
                Assert(completed.State == "completed" && completed.ActiveTasks == 0 && completed.Detail == "DeepSeek 任务完成！" &&
                    completed.DeepSeekTerminalEvent != null && completed.DeepSeekTerminalEvent.DurationSeconds == 30 &&
                    completed.DeepSeekTerminalEvent.Sequence == 2,
                    "zstd turn/end completed emits completed state, duration, and monotonic sequence");

                // Incremental partial-frame write: split a Zstd frame in half across two polls!
                byte[] splitFrame = WrapZstdRawFrame(DeepSeekTurnStart(now.AddSeconds(40), 3), true);
                int half = splitFrame.Length / 2;
                byte[] firstHalf = new byte[half];
                byte[] secondHalf = new byte[splitFrame.Length - half];
                Buffer.BlockCopy(splitFrame, 0, firstHalf, 0, half);
                Buffer.BlockCopy(splitFrame, half, secondHalf, 0, secondHalf.Length);

                AppendBytes(userZstd, firstHalf);
                ProviderObservation halfObs = monitor.PollForTest(now.AddSeconds(41));
                Assert(halfObs.ActiveTasks == 0 && halfObs.ConnectionStatus == "connected" && String.IsNullOrEmpty(halfObs.LastReadFailure),
                    "half-written trailing Zstd frame does not crash, fail, or misread");

                AppendBytes(userZstd, secondHalf);
                ProviderObservation fullObs = monitor.PollForTest(now.AddSeconds(42));
                Assert(fullObs.ActiveTasks == 1 && fullObs.ConnectionStatus == "connected" &&
                    ProviderSnapshotMerger.Merge(idleCodex, null, fullObs, now.AddSeconds(42)).State == "working",
                    "appending remaining bytes of split Zstd frame decodes the full frame cleanly");

                // Abort turn 3 -> interrupted
                AppendBytes(userZstd, WrapZstdRawFrame(DeepSeekTurnEnd(now.AddSeconds(52), 3, "aborted"), true));
                PetSnapshot interrupted = ProviderSnapshotMerger.Merge(idleCodex, null, monitor.PollForTest(now.AddSeconds(53)), now.AddSeconds(53));
                Assert(interrupted.State == "interrupted" && interrupted.Detail == "DeepSeek 任务已中断，随时再出发" &&
                    interrupted.DeepSeekTerminalEvent != null && interrupted.DeepSeekTerminalEvent.State == "interrupted" &&
                    interrupted.DeepSeekTerminalEvent.DurationSeconds == 12 && interrupted.DeepSeekTerminalEvent.Sequence == 3,
                    "turn/end aborted emits interrupted state and duration");

                // Process exit clears active + WaitingApproval without faking completion
                AppendBytes(userZstd, WrapZstdRawFrame(DeepSeekTurnStart(now.AddSeconds(70), 4) + DeepSeekApprovalAsked(now.AddSeconds(71)), true));
                ProviderObservation beforeExit = monitor.PollForTest(now.AddSeconds(74));
                Assert(beforeExit.ActiveTasks == 1 && beforeExit.WaitingApproval, "active waiting task established before process exit test");

                proc = new ProcessReading { Running = false, Complete = true };
                monitor.PollForTest(now.AddSeconds(77));
                ProviderObservation duringGrace = monitor.PollForTest(now.AddSeconds(88));
                Assert(duringGrace.Running && duringGrace.ActiveTasks == 1, "brief absence under 15s preserves active task");

                proc = new ProcessReading { Running = false, Complete = false };
                ProviderObservation incomplete = monitor.PollForTest(now.AddSeconds(110));
                Assert(incomplete.Running && incomplete.ActiveTasks == 1 && incomplete.ConnectionStatus == "retrying",
                    "incomplete process enumeration cannot confirm exit");

                proc = new ProcessReading { Running = false, Complete = true };
                monitor.PollForTest(now.AddSeconds(113));
                ProviderObservation exited = monitor.PollForTest(now.AddSeconds(130));
                Assert(!exited.Running && exited.ActiveTasks == 0 && !exited.WaitingApproval &&
                    exited.LastTerminalEvent.Sequence == 3,
                    "confirmed DeepSeek exit clears active and WaitingApproval without faking completion");

                // Fresh process does not resurrect abandoned pre-launch turn
                proc = new ProcessReading { Running = true, StartedUtc = now.AddSeconds(135), Source = "DeepSeek Harness" };
                ProviderObservation fresh = monitor.PollForTest(now.AddSeconds(136));
                Assert(fresh.Running && fresh.ActiveTasks == 0, "fresh process launch does not resurrect abandoned pre-launch turn");
            }

            // Unfinished first Zstd frame retries promptly
            string pendingRoot = Path.Combine(fixtureRoot, "pending-sessions");
            string pendingFile = DeepSeekSessionPath(pendingRoot, "pending-1", "session.v4.jsonl.zstd");
            byte[] headerFrame = WrapZstdRawFrame(DeepSeekHeader("pending-1", now, 0) + DeepSeekTurnStart(now.AddSeconds(1), 1), true);
            byte[] headerPart1 = new byte[headerFrame.Length / 2];
            byte[] headerPart2 = new byte[headerFrame.Length - headerPart1.Length];
            Buffer.BlockCopy(headerFrame, 0, headerPart1, 0, headerPart1.Length);
            Buffer.BlockCopy(headerFrame, headerPart1.Length, headerPart2, 0, headerPart2.Length);
            File.WriteAllBytes(pendingFile, headerPart1);

            using (DeepSeekMonitor pendingMonitor = new DeepSeekMonitor(pendingRoot, delegate { return new ProcessReading { Running = true, StartedUtc = now.AddMinutes(-1), Source = "DeepSeek Harness" }; }))
            {
                Assert(pendingMonitor.PollForTest(now).SessionCount == 0, "incomplete first Zstd frame is not misclassified");
                AppendBytes(pendingFile, headerPart2);
                ProviderObservation retried = pendingMonitor.PollForTest(now.AddSeconds(3));
                Assert(retried.SessionCount == 1 && retried.ActiveTasks == 1, "incomplete first Zstd frame retries promptly and activates");
            }
        }
        finally
        {
            string absoluteFixture = Path.GetFullPath(fixtureRoot);
            if (!absoluteFixture.StartsWith(fixtureParent.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new Exception("deepseek fixture cleanup escaped workspace");
            Directory.Delete(absoluteFixture, true);
        }
    }

    private static void ThreeProviderMergerAndIntegrationTests(DateTime baseNow)
    {
        DateTime now = new DateTime(baseNow.Year, baseNow.Month, baseNow.Day, baseNow.Hour, baseNow.Minute, baseNow.Second, DateTimeKind.Utc);

        PetSnapshot codexBase = new PetSnapshot
        {
            State = "idle",
            CodexRunning = true,
            ActiveTasks = 0,
            SessionCount = 1,
            ConnectionStatus = "connected",
            ProcessSource = "OpenAI.Codex desktop",
            Source = "Codex 本地日志",
            Detail = "待机中，等你派任务",
            FiveHourRemaining = 77,
            WeekRemaining = 54,
            QuotaStatus = "ok",
            QuotaSource = "account/rateLimits/read"
        };
        Assert(Object.ReferenceEquals(ProviderSnapshotMerger.Merge(codexBase, null, null, now), codexBase),
            "4-arg Merge with null Gemini and DeepSeek returns exact Codex reference");

        ProviderObservation geminiWorking = new ProviderObservation
        {
            Running = true,
            ActiveTasks = 1,
            SessionCount = 1,
            LatestStartedUtc = now.AddSeconds(-20),
            OldestStartedUtc = now.AddSeconds(-20),
            ConnectionStatus = "connected",
            ProcessSource = "Gemini (Antigravity)",
            LastObservedUtc = now.AddSeconds(-20)
        };
        ProviderObservation deepSeekWorking = new ProviderObservation
        {
            Running = true,
            ActiveTasks = 1,
            WaitingApproval = false,
            SessionCount = 2,
            LatestStartedUtc = now.AddSeconds(-10),
            OldestStartedUtc = now.AddSeconds(-45),
            ConnectionStatus = "connected",
            ProcessSource = "DeepSeek Harness",
            LastObservedUtc = now.AddSeconds(-5)
        };

        PetSnapshot codexWorking = codexBase.Copy();
        codexWorking.State = "working";
        codexWorking.ActiveTasks = 1;
        codexWorking.CodexLatestStartedUtc = now.AddSeconds(-30);
        codexWorking.CodexOldestStartedUtc = now.AddSeconds(-30);

        PetSnapshot allThree = ProviderSnapshotMerger.Merge(codexWorking, geminiWorking, deepSeekWorking, now);
        Assert(allThree.State == "working" && allThree.ActiveTasks == 3 &&
            allThree.CodexActiveTasks == 1 && allThree.GeminiActiveTasks == 1 && allThree.DeepSeekActiveTasks == 1 &&
            allThree.ActiveProvider == "both" && allThree.SessionCount == 4 &&
            allThree.OldestActiveStartedUtc == now.AddSeconds(-45) &&
            allThree.Source == "Codex + Gemini + DeepSeek 本地日志" &&
            allThree.ProcessSource == "OpenAI.Codex desktop + Gemini (Antigravity) + DeepSeek Harness" &&
            allThree.Detail == "正在处理 3 个任务（Codex + Gemini + DeepSeek）" &&
            allThree.FiveHourRemaining == 77 && allThree.WeekRemaining == 54,
            "3-provider merge sums tasks, picks earliest start, preserves quota, and formats 3-provider labels");

        // DeepSeek waiting approval while Codex is working stays working (not waiting)
        ProviderObservation deepSeekWaiting = new ProviderObservation
        {
            Running = true,
            ActiveTasks = 1,
            WaitingApproval = true,
            SessionCount = 1,
            LatestStartedUtc = now.AddSeconds(-10),
            OldestStartedUtc = now.AddSeconds(-10),
            ConnectionStatus = "connected",
            ProcessSource = "DeepSeek Harness"
        };
        PetSnapshot codexPlusDsWaiting = ProviderSnapshotMerger.Merge(codexWorking, null, deepSeekWaiting, now);
        Assert(codexPlusDsWaiting.State == "working" && codexPlusDsWaiting.Detail == "正在处理 2 个任务（Codex + DeepSeek）" &&
            codexPlusDsWaiting.Source == "Codex + DeepSeek 本地日志",
            "DeepSeek waiting approval does not override active Codex working state");

        // Brief DeepSeek completion celebration over active Codex + Gemini
        ProviderObservation dsCompletedJustNow = new ProviderObservation
        {
            Running = true,
            ActiveTasks = 0,
            SessionCount = 1,
            TransientState = "completed",
            TransientAt = now.AddSeconds(-1),
            TransientUntil = now.AddSeconds(5),
            LastTerminalEvent = new ProviderTaskEvent("deepseek", "completed", now.AddSeconds(-1), 28, 1),
            ConnectionStatus = "connected",
            ProcessSource = "DeepSeek Harness"
        };
        PetSnapshot briefDsOverBoth = ProviderSnapshotMerger.Merge(codexWorking, geminiWorking, dsCompletedJustNow, now);
        Assert(briefDsOverBoth.State == "completed" && briefDsOverBoth.ActiveTasks == 2 &&
            briefDsOverBoth.Detail == "DeepSeek 任务完成！ · 另有 2 个任务进行中" &&
            briefDsOverBoth.DeepSeekTerminalEvent != null && briefDsOverBoth.LatestTerminalEvent != null &&
            briefDsOverBoth.LatestTerminalEvent.Key == briefDsOverBoth.DeepSeekTerminalEvent.Key,
            "recent DeepSeek completion celebrates briefly while Codex and Gemini continue working");

        // Inactive DeepSeek error never degrades connected Codex/Gemini
        ProviderObservation inactiveDsErr = new ProviderObservation
        {
            Running = false,
            SessionCount = 0,
            ConnectionStatus = "retrying",
            LastReadFailure = "deepseek-discovery: IOException",
            LastReadFailureUtc = now
        };
        Assert(ProviderSnapshotMerger.Merge(codexBase, geminiWorking, inactiveDsErr, now).ConnectionStatus == "connected",
            "inactive DeepSeek error does not override connected Codex + Gemini");

        // ConnectionLabel all combinations
        Assert(ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = true, ConnectionStatus = "connected", ProcessSource = "OpenAI.Codex desktop" }) == "本机 ChatGPT / Codex 状态已同步",
            "ConnectionLabel Codex only");
        Assert(ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = true, ConnectionStatus = "connected", ProcessSource = "Gemini (Antigravity)" }) == "本机 Gemini 状态已同步",
            "ConnectionLabel Gemini only");
        Assert(ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = true, ConnectionStatus = "connected", ProcessSource = "DeepSeek Harness" }) == "本机 DeepSeek 状态已同步",
            "ConnectionLabel DeepSeek only");
        Assert(ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = true, ConnectionStatus = "connected", ProcessSource = "OpenAI.Codex desktop + Gemini (Antigravity)" }) == "本机 ChatGPT / Codex · Gemini 状态已同步",
            "ConnectionLabel Codex + Gemini");
        Assert(ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = true, ConnectionStatus = "connected", ProcessSource = "OpenAI.Codex desktop + DeepSeek Harness" }) == "本机 ChatGPT / Codex · DeepSeek 状态已同步",
            "ConnectionLabel Codex + DeepSeek");
        Assert(ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = true, ConnectionStatus = "connected", ProcessSource = "Gemini (Antigravity) + DeepSeek Harness" }) == "本机 Gemini · DeepSeek 状态已同步",
            "ConnectionLabel Gemini + DeepSeek");
        Assert(ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = true, ConnectionStatus = "connected", ProcessSource = "OpenAI.Codex desktop + Gemini (Antigravity) + DeepSeek Harness" }) == "本机 ChatGPT / Codex · Gemini · DeepSeek 状态已同步",
            "ConnectionLabel Codex + Gemini + DeepSeek");
        Assert(ProviderSnapshotMerger.ConnectionLabel(new PetSnapshot { CodexRunning = false, ConnectionStatus = "waiting" }) == "等待本机 ChatGPT / Codex / Gemini / DeepSeek 启动",
            "ConnectionLabel waiting lists all three providers");

        // Integrated 3-provider CodexMonitor test
        string fixtureParent = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "work", "deepseek-tests"));
        string fixtureRoot = Path.Combine(fixtureParent, "integrated-3p-" + Guid.NewGuid().ToString("N"));
        string codexRoot = Path.Combine(fixtureRoot, "codex");
        string brainRoot = Path.Combine(fixtureRoot, "brain");
        string dshRoot = Path.Combine(fixtureRoot, "dsh");
        Directory.CreateDirectory(codexRoot);
        Directory.CreateDirectory(brainRoot);
        Directory.CreateDirectory(dshRoot);
        try
        {
            string codexFile = Path.Combine(codexRoot, "rollout-3p.jsonl");
            string geminiFile = GeminiTranscriptPath(brainRoot, "conv-3p");
            string dshFile = DeepSeekSessionPath(dshRoot, "session-3p", "session.v4.jsonl.zstd");

            File.WriteAllText(codexFile, CodexMetadataLine() + CodexEventLine(now.AddSeconds(-30), "task_started", "c-turn"));
            File.WriteAllText(geminiFile, GeminiRecord(0, "USER_EXPLICIT", "USER_INPUT", "DONE", now.AddSeconds(-20)));
            AppendBytes(dshFile, WrapZstdRawFrame(DeepSeekHeader("session-3p", now.AddMinutes(-2), 0) + DeepSeekTurnStart(now.AddSeconds(-10), 1), true));

            ProcessReading codexProc = new ProcessReading { Running = true, StartedUtc = now.AddMinutes(-5), Source = "OpenAI.Codex desktop" };
            ProcessReading geminiProc = new ProcessReading { Running = true, StartedUtc = now.AddMinutes(-5), Source = "Gemini (Antigravity)" };
            ProcessReading dshProc = new ProcessReading { Running = true, StartedUtc = now.AddMinutes(-5), Source = "DeepSeek Harness" };

            GeminiMonitor geminiMonitor = new GeminiMonitor(brainRoot, delegate { return geminiProc; });
            DeepSeekMonitor deepSeekMonitor = new DeepSeekMonitor(dshRoot, delegate { return dshProc; });
            using (CodexMonitor monitor = new CodexMonitor(codexRoot, delegate { return codexProc; }, false, null, false, geminiMonitor, deepSeekMonitor))
            {
                monitor.PollForTest(now);
                PetSnapshot snap = monitor.Read();
                Assert(snap.CodexRunning && snap.ActiveTasks == 3 &&
                    snap.CodexActiveTasks == 1 && snap.GeminiActiveTasks == 1 && snap.DeepSeekActiveTasks == 1 &&
                    snap.ActiveProvider == "both" && snap.OldestActiveStartedUtc == now.AddSeconds(-30) &&
                    snap.Detail == "正在处理 3 个任务（Codex + Gemini + DeepSeek）" &&
                    snap.ConnectionStatus == "connected",
                    "integrated 3-provider CodexMonitor tracks Codex, Gemini, and DeepSeek simultaneously");

                // Complete Codex, Gemini, and DeepSeek at staggered times -> preserve all 3 terminal events
                File.AppendAllText(codexFile, CodexEventLine(now.AddSeconds(5), "task_complete", "c-turn"));
                File.AppendAllText(geminiFile, GeminiRecord(1, "MODEL", "PLANNER_RESPONSE", "DONE", now.AddSeconds(7)));
                AppendBytes(dshFile, WrapZstdRawFrame(DeepSeekTurnEnd(now.AddSeconds(9), 1, "completed"), true));
                monitor.PollForTest(now.AddSeconds(10));
                PetSnapshot doneAll = monitor.Read();
                Assert(doneAll.ActiveTasks == 0 && doneAll.State == "completed" && doneAll.Detail == "DeepSeek 任务完成！" &&
                    doneAll.CodexTerminalEvent != null && doneAll.GeminiTerminalEvent != null && doneAll.DeepSeekTerminalEvent != null &&
                    doneAll.LatestTerminalEvent != null && doneAll.LatestTerminalEvent.Key == doneAll.DeepSeekTerminalEvent.Key,
                    "interleaved 3-provider completions preserve Codex, Gemini, and DeepSeek terminal events independently");

                // Delete DeepSeek session file, recreate, RefreshQuota triggers immediate rediscovery
                File.Delete(dshFile);
                monitor.PollForTest(now.AddSeconds(12));
                AppendBytes(dshFile, WrapZstdRawFrame(DeepSeekHeader("session-3p-new", now.AddSeconds(13), 0) + DeepSeekTurnStart(now.AddSeconds(13), 1), true));
                monitor.RefreshQuota();
                monitor.PollForTest(now.AddSeconds(14));
                PetSnapshot rediscovered = monitor.Read();
                Assert(rediscovered.DeepSeekActiveTasks == 1 && rediscovered.State == "received" && rediscovered.Detail == "收到 DeepSeek 任务，准备起飞！",
                    "RefreshQuota triggers immediate DeepSeek rediscovery in integrated CodexMonitor");
            }
        }
        finally
        {
            string absoluteFixture = Path.GetFullPath(fixtureRoot);
            if (!absoluteFixture.StartsWith(fixtureParent.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new Exception("integrated 3p fixture cleanup escaped workspace");
            Directory.Delete(absoluteFixture, true);
        }
    }

    public static int Main()
    {
        try
        {
            DateTime now = DateTime.UtcNow;
            ZstdDecoderTests();
            ParserAndStateMachineTests(now);
            MonitorLifecycleTests(now);
            ThreeProviderMergerAndIntegrationTests(now);
            Console.WriteLine("PASS " + tests + " deepseek telemetry assertions");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }
}
