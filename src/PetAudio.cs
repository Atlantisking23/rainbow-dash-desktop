using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Text;

namespace RainbowDashDesktop
{
    internal sealed class PetSoundPlayer : IDisposable
    {
        public const int SampleRate = 22050;
        public const short Channels = 1;
        public const short BitsPerSample = 16;
        public const double MaxPeakRatio = 0.28;

        private const double A4Hz = 440.00;
        private const double C5Hz = 523.25;
        private const double D5Hz = 587.33;
        private const double E5Hz = 659.25;
        private const double G5Hz = 783.99;
        private const double B5Hz = 987.77;
        private const double C6Hz = 1046.50;
        private const double RainboomSweepStartHz = 440.0;
        private const double RainboomSweepEndHz = 1320.0;
        private const double PageTurnLowHz = 310.0;
        private const double PageTurnMidHz = 690.0;
        private const double PageTurnHighHz = 1180.0;

        private static readonly object CacheLock = new object();
        private static readonly Dictionary<CompanionSoundCue, byte[]> WavCache = new Dictionary<CompanionSoundCue, byte[]>();

        private readonly object playerLock = new object();
        private SoundPlayer activePlayer;
        private MemoryStream activeStream;
        private bool disposed;

        public static byte[] BuildWavBytes(CompanionSoundCue cue)
        {
            if (cue == CompanionSoundCue.None) return new byte[0];

            double[] samples;
            double peakCeiling;
            switch (cue)
            {
                case CompanionSoundCue.TaskCompleted:
                    samples = RenderTaskCompleted();
                    peakCeiling = 0.22;
                    break;
                case CompanionSoundCue.Brohoof:
                    samples = RenderBrohoof();
                    peakCeiling = 0.24;
                    break;
                case CompanionSoundCue.Rainboom:
                    samples = RenderRainboom();
                    peakCeiling = 0.25;
                    break;
                case CompanionSoundCue.FocusSprintDone:
                    samples = RenderFocusSprintDone();
                    peakCeiling = 0.24;
                    break;
                case CompanionSoundCue.Petting:
                    samples = RenderPetting();
                    peakCeiling = 0.18;
                    break;
                case CompanionSoundCue.PageTurn:
                    samples = RenderPageTurn();
                    peakCeiling = 0.14;
                    break;
                default:
                    return new byte[0];
            }

            if (samples == null || samples.Length == 0) return new byte[0];
            ApplyEdgeDeclick(samples);
            NormalizePeak(samples, Math.Min(peakCeiling, MaxPeakRatio));
            return EncodePcm16MonoWav(samples);
        }

        public bool Play(CompanionSoundCue cue, bool enabled, bool muted)
        {
            if (!enabled || muted || cue == CompanionSoundCue.None)
                return false;

            byte[] wav = GetCachedWavBytes(cue);
            if (wav == null || wav.Length == 0)
                return false;

            lock (playerLock)
            {
                if (disposed) return false;
                CleanupActiveLocked();

                MemoryStream stream = null;
                SoundPlayer player = null;
                try
                {
                    stream = new MemoryStream(wav, false);
                    player = new SoundPlayer(stream);
                    player.Play();
                    activeStream = stream;
                    activePlayer = player;
                    return true;
                }
                catch
                {
                    if (player != null)
                    {
                        try { player.Dispose(); } catch { }
                    }
                    if (stream != null)
                    {
                        try { stream.Dispose(); } catch { }
                    }
                    return false;
                }
            }
        }

        public void Dispose()
        {
            lock (playerLock)
            {
                if (disposed) return;
                disposed = true;
                CleanupActiveLocked();
            }
        }

        private void CleanupActiveLocked()
        {
            if (activePlayer != null)
            {
                try { activePlayer.Stop(); } catch { }
                try { activePlayer.Dispose(); } catch { }
                activePlayer = null;
            }
            if (activeStream != null)
            {
                try { activeStream.Dispose(); } catch { }
                activeStream = null;
            }
        }

        private static byte[] GetCachedWavBytes(CompanionSoundCue cue)
        {
            lock (CacheLock)
            {
                byte[] cached;
                if (WavCache.TryGetValue(cue, out cached))
                    return cached;
                byte[] built = BuildWavBytes(cue);
                WavCache[cue] = built;
                return built;
            }
        }

        private static double[] RenderTaskCompleted()
        {
            double[] buffer = new double[SamplesForMs(260)];
            MixTone(buffer, 0, 120, C5Hz, 0.85, 0.16, 12, 4.2);
            MixTone(buffer, 70, 120, E5Hz, 0.90, 0.16, 12, 4.2);
            MixTone(buffer, 140, 120, G5Hz, 1.00, 0.18, 12, 3.8);
            return buffer;
        }

        private static double[] RenderBrohoof()
        {
            double[] buffer = new double[SamplesForMs(220)];
            MixTone(buffer, 0, 105, E5Hz, 0.90, 0.22, 8, 5.2);
            MixTone(buffer, 85, 135, B5Hz, 1.00, 0.24, 8, 4.5);
            return buffer;
        }

        private static double[] RenderRainboom()
        {
            double[] buffer = new double[SamplesForMs(340)];
            MixSweep(buffer, 0, 260, RainboomSweepStartHz, RainboomSweepEndHz, 0.32, 30);
            MixTone(buffer, 20, 150, C5Hz, 0.72, 0.18, 14, 4.0);
            MixTone(buffer, 85, 160, E5Hz, 0.78, 0.20, 12, 4.0);
            MixTone(buffer, 145, 175, G5Hz, 0.85, 0.22, 12, 3.8);
            MixTone(buffer, 200, 140, C6Hz, 0.95, 0.25, 10, 4.2);
            return buffer;
        }

        private static double[] RenderFocusSprintDone()
        {
            double[] buffer = new double[SamplesForMs(420)];
            MixTone(buffer, 0, 125, C5Hz, 0.82, 0.16, 10, 4.4);
            MixTone(buffer, 90, 125, E5Hz, 0.88, 0.16, 10, 4.4);
            MixTone(buffer, 180, 125, G5Hz, 0.92, 0.18, 10, 4.2);
            MixTone(buffer, 270, 150, C6Hz, 1.00, 0.20, 10, 3.6);
            return buffer;
        }

        private static double[] RenderPetting()
        {
            double[] buffer = new double[SamplesForMs(180)];
            MixTone(buffer, 0, 105, A4Hz, 0.90, 0.12, 16, 4.0);
            MixTone(buffer, 65, 115, D5Hz, 0.95, 0.12, 16, 3.8);
            return buffer;
        }

        private static double[] RenderPageTurn()
        {
            double[] buffer = new double[SamplesForMs(65)];
            int total = buffer.Length;
            for (int i = 0; i < total; i++)
            {
                double t = (double)i / SampleRate;
                double u = (double)i / Math.Max(1, total - 1);
                double env = Math.Sin(Math.PI * u) * Math.Exp(-3.2 * u);
                double tone = Math.Sin(2.0 * Math.PI * PageTurnLowHz * t) * 0.65 +
                              Math.Sin(2.0 * Math.PI * PageTurnMidHz * t) * 0.25 +
                              Math.Sin(2.0 * Math.PI * PageTurnHighHz * t) * 0.10;
                buffer[i] += tone * env;
            }
            return buffer;
        }

        private static void MixTone(double[] buffer, int startMs, int durationMs, double frequencyHz, double amplitude, double harmonicWeight, int attackMs, double decayRate)
        {
            int start = SamplesForMs(startMs);
            int length = SamplesForMs(durationMs);
            int attackSamples = Math.Max(1, SamplesForMs(attackMs));
            int end = Math.Min(buffer.Length, start + length);
            double twoPi = 2.0 * Math.PI;

            for (int i = start; i < end; i++)
            {
                int local = i - start;
                double t = (double)local / SampleRate;
                double u = (double)local / Math.Max(1, length - 1);
                double attack = local < attackSamples ? 0.5 - 0.5 * Math.Cos(Math.PI * local / attackSamples) : 1.0;
                double release = u > 0.78 ? 0.5 * (1.0 + Math.Cos(Math.PI * (u - 0.78) / 0.22)) : 1.0;
                double env = attack * Math.Exp(-decayRate * u) * release;
                double wave = Math.Sin(twoPi * frequencyHz * t) +
                              harmonicWeight * Math.Sin(twoPi * frequencyHz * 2.0 * t);
                buffer[i] += wave * amplitude * env;
            }
        }

        private static void MixSweep(double[] buffer, int startMs, int durationMs, double startHz, double endHz, double amplitude, int attackMs)
        {
            int start = SamplesForMs(startMs);
            int length = SamplesForMs(durationMs);
            int attackSamples = Math.Max(1, SamplesForMs(attackMs));
            int end = Math.Min(buffer.Length, start + length);
            double phase = 0.0;
            double twoPi = 2.0 * Math.PI;

            for (int i = start; i < end; i++)
            {
                int local = i - start;
                double u = (double)local / Math.Max(1, length - 1);
                double freq = startHz + (endHz - startHz) * u * u;
                phase += twoPi * freq / SampleRate;

                double attack = local < attackSamples ? 0.5 - 0.5 * Math.Cos(Math.PI * local / attackSamples) : 1.0;
                double tail = Math.Sin(Math.PI * u);
                double env = attack * tail * Math.Exp(-1.6 * u);
                buffer[i] += Math.Sin(phase) * amplitude * env;
            }
        }

        private static void ApplyEdgeDeclick(double[] buffer)
        {
            int fade = Math.Min(buffer.Length / 4, SamplesForMs(4));
            if (fade <= 0) return;
            for (int i = 0; i < fade; i++)
            {
                double gain = (double)i / fade;
                buffer[i] *= gain;
                buffer[buffer.Length - 1 - i] *= gain;
            }
        }

        private static void NormalizePeak(double[] buffer, double targetPeakRatio)
        {
            double maxAbs = 0.0;
            for (int i = 0; i < buffer.Length; i++)
            {
                double abs = Math.Abs(buffer[i]);
                if (abs > maxAbs) maxAbs = abs;
            }
            if (maxAbs <= 1e-9) return;
            double scale = targetPeakRatio / maxAbs;
            for (int i = 0; i < buffer.Length; i++)
                buffer[i] *= scale;
        }

        private static byte[] EncodePcm16MonoWav(double[] samples)
        {
            int dataBytes = samples.Length * 2;
            int byteRate = SampleRate * Channels * (BitsPerSample / 8);
            short blockAlign = (short)(Channels * (BitsPerSample / 8));
            byte[] wav = new byte[44 + dataBytes];

            using (MemoryStream ms = new MemoryStream(wav))
            using (BinaryWriter writer = new BinaryWriter(ms, Encoding.ASCII))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + dataBytes);
                writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(Encoding.ASCII.GetBytes("fmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write(Channels);
                writer.Write(SampleRate);
                writer.Write(byteRate);
                writer.Write(blockAlign);
                writer.Write(BitsPerSample);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(dataBytes);

                for (int i = 0; i < samples.Length; i++)
                {
                    double clamped = Math.Max(-MaxPeakRatio, Math.Min(MaxPeakRatio, samples[i]));
                    short pcm = (short)Math.Round(clamped * Int16.MaxValue);
                    writer.Write(pcm);
                }
            }
            return wav;
        }

        private static int SamplesForMs(int ms)
        {
            return Math.Max(1, (int)Math.Round(SampleRate * (ms / 1000.0)));
        }
    }
}
