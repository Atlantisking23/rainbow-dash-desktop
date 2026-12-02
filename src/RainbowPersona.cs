using System;
using System.Collections.Generic;
using System.Windows;

namespace RainbowDashDesktop
{
    internal enum RainbowCue
    {
        None,
        FastSprint,
        SonicRainboom,
        PatrolShowoff,
        SecretEgghead,
        EggheadCaught,
        RestlessIdle,
        WakeDefensive,
        ManeGuard,
        WingBrag,
        TailStartle,
        WaitingImpatient,
        DefiantRetry,
        QuickVictory,
        BigVictory,
        TankNap,
        GreetingMorning,
        GreetingAfternoon,
        GreetingEvening,
        GreetingLateNight,
        ReturnBrief,
        ReturnLong,
        Brohoof,
        LoyaltyComfort,
        MidTaskCheckIn,
        QuotaLow,
        QuotaFull,
        HeadPetTsundere,
        BreakReminder,
        FocusSprintStart,
        FocusSprintComplete,
        AppleCider,
        ComplimentCool,
        MilestoneUnlocked,
        WingStretch,
        ImpatientWait,
        HoverKick,
        SleepyYawn
    }

    internal sealed class RainbowLineSpec
    {
        public readonly string[] Lines;
        public readonly int Priority;
        public readonly int DurationMs;
        public readonly int CooldownMs;

        public RainbowLineSpec(int priority, int durationMs, int cooldownMs, params string[] lines)
        {
            Priority = priority;
            DurationMs = durationMs;
            CooldownMs = cooldownMs;
            Lines = lines ?? new string[0];
        }
    }

    internal static class RainbowLineCatalog
    {
        private static readonly Dictionary<RainbowCue, RainbowLineSpec> Specs = new Dictionary<RainbowCue, RainbowLineSpec>
        {
            { RainbowCue.FastSprint, new RainbowLineSpec(2, 2600, 6500,
                "全速冲刺，抓稳了！",
                "这点风速才刚热身！",
                "跟得上我的尾迹吗？") },
            { RainbowCue.SonicRainboom, new RainbowLineSpec(5, 3200, 4500,
                "彩虹音爆！帅呆了吧！",
                "看好了，这就是小马谷最快！") },
            { RainbowCue.PatrolShowoff, new RainbowLineSpec(2, 2800, 12000,
                "刚才那圈酷上 20% 吧？",
                "稍微活动下翅膀，状态满格！") },
            { RainbowCue.SecretEgghead, new RainbowLineSpec(3, 3000, 5000,
                "我才不是书呆子，我是在查资料！",
                "嘘，正看到《无畏天马》精彩地方呢！") },
            { RainbowCue.EggheadCaught, new RainbowLineSpec(4, 3200, 4500,
                "喂！别抓包啊，我一直在帮你盯任务！",
                "都说了不是书呆子，随时能起飞！") },
            { RainbowCue.RestlessIdle, new RainbowLineSpec(1, 3000, 25000,
                "还没新任务吗？翅膀都要生锈啦！",
                "随时待命，快派点硬活来吧！") },
            { RainbowCue.WakeDefensive, new RainbowLineSpec(3, 3200, 15000,
                "我没睡！我只是在闭目养神！",
                "才没偷懒，我一直在高空警戒呢！") },
            { RainbowCue.ManeGuard, new RainbowLineSpec(3, 2800, 4500,
                "嘿！别把我的酷炫发型弄乱了！",
                "发型可是闪电飞马的门面！") },
            { RainbowCue.WingBrag, new RainbowLineSpec(3, 2800, 4500,
                "这双翅膀可是飞出过彩虹音爆的！",
                "羽毛亮得能反光，帅吧？") },
            { RainbowCue.TailStartle, new RainbowLineSpec(3, 2800, 4500,
                "喂！背后偷袭可不算本事！",
                "想抓我尾巴？你还差得远呢！") },
            { RainbowCue.WaitingImpatient, new RainbowLineSpec(3, 3200, 14000,
                "喂，等你拍板呢，快点快点！",
                "就差你点头啦，我准备起飞了！") },
            { RainbowCue.DefiantRetry, new RainbowLineSpec(4, 3200, 8000,
                "哼，这点小插曲不算什么，再来！",
                "差一点而已，下一轮肯定拿下！") },
            { RainbowCue.QuickVictory, new RainbowLineSpec(4, 3000, 6000,
                "10 秒搞定，小菜一碟！",
                "这速度，连闪电飞马队都得鼓掌！") },
            { RainbowCue.BigVictory, new RainbowLineSpec(5, 3400, 6000,
                "硬仗拿下！我就说交给我准没错！",
                "搞定收工，今天也是最酷的！") },
            { RainbowCue.TankNap, new RainbowLineSpec(2, 3400, 60000,
                "呼……坦克，别飞太远……") },
            { RainbowCue.GreetingMorning, new RainbowLineSpec(2, 3200, 15000,
                "早安！今天的云我一早全清干净啦！",
                "早上好，今天也飞出最酷的节奏！",
                "起得够早嘛，全速开工正合适！") },
            { RainbowCue.GreetingAfternoon, new RainbowLineSpec(2, 3000, 15000,
                "下午好！阳光正好，继续稳稳冲刺！",
                "午后别犯困，我在云头帮你盯梢呢！",
                "下午场开飞，状态照样酷上 20%！") },
            { RainbowCue.GreetingEvening, new RainbowLineSpec(2, 3200, 15000,
                "傍晚好，今天也并肩飞了不少好活！",
                "晚霞配尾迹最帅了，收尾交给我吧！",
                "天快黑了，再拿下一程就去歇歇！") },
            { RainbowCue.GreetingLateNight, new RainbowLineSpec(2, 3400, 15000,
                "这么晚还在冲？行吧，我陪你飞到底！",
                "夜航模式开启，但记得早点休息哦！",
                "哼，熬夜可别垮掉，有我守着你呢！") },
            { RainbowCue.ReturnBrief, new RainbowLineSpec(2, 3000, 10000,
                "回来啦？我一直在云上帮你盯梢呢！",
                "嘿，刚歇了会儿？准备好再起飞没！",
                "哟，你回来得刚好，我翅膀正热着！") },
            { RainbowCue.ReturnLong, new RainbowLineSpec(3, 3400, 12000,
                "喂，可算回来了！我巡航好几圈啦！",
                "才不是等你呢……只是刚好路过云端！",
                "欢迎回来，搭档！今天准备怎么冲？") },
            { RainbowCue.Brohoof, new RainbowLineSpec(4, 3000, 3000,
                "碰蹄！咱俩配合就是小马谷最强！",
                "啪！这记碰蹄酷上 20%！",
                "漂亮！击个蹄，下一单照样拿下！") },
            { RainbowCue.LoyaltyComfort, new RainbowLineSpec(4, 3600, 8000,
                "连着卡壳又怎样？我永远站你这边！",
                "别垂头丧气，喘口气咱俩重新起飞！",
                "我可是忠诚代表，绝不丢下你不管！") },
            { RainbowCue.MidTaskCheckIn, new RainbowLineSpec(2, 3200, 15000,
                "还在全速跑着呢，我一直在旁边盯梢！",
                "这单够硬核，稳住节奏我在给你护航！",
                "别急，高空巡航中，一有动静我叫你！") },
            { RainbowCue.QuotaLow, new RainbowLineSpec(3, 3400, 20000,
                "嘿，额度快见底了，留点体力给硬活！",
                "能量条亮黄灯啦，稳着飞别一口气烧空！") },
            { RainbowCue.QuotaFull, new RainbowLineSpec(3, 3200, 20000,
                "满血复活！额度满格，随时全速起飞！",
                "能量条满啦，这波肯定飞出彩虹音爆！") },
            { RainbowCue.HeadPetTsundere, new RainbowLineSpec(3, 3200, 4500,
                "哼……就准你摸一下，别弄乱发型啊！",
                "喂，闪电飞马哪能随便顺毛……还行吧。",
                "才不是喜欢被摸呢！……算了，看在搭档份上。") },
            { RainbowCue.BreakReminder, new RainbowLineSpec(3, 3600, 20000,
                "连续冲好久啦！起来伸个懒腰喝口水！",
                "王牌飞马也懂进站休整，歇两分钟再飞！",
                "护眼休息时间到！走动一下状态更稳！") },
            { RainbowCue.FocusSprintStart, new RainbowLineSpec(3, 3200, 5000,
                "专注冲刺开始！这波咱俩全速锁死目标！",
                "计时启动，看咱俩一鼓作气飞完这程！") },
            { RainbowCue.FocusSprintComplete, new RainbowLineSpec(5, 3800, 4500,
                "专注冲刺完美收官！这波简直酷毙了！",
                "时间到！全程在线，来记碰蹄庆祝吧！") },
            { RainbowCue.AppleCider, new RainbowLineSpec(4, 3200, 4500,
                "苹果酒！你简直太懂我了，咕咚咕咚！",
                "啊哈！香甜苹果园的苹果酒最棒了！",
                "这杯苹果酒让我立刻酷上 20%！") },
            { RainbowCue.ComplimentCool, new RainbowLineSpec(4, 3200, 4500,
                "那当然！我可是小马谷最酷的飞马！",
                "哼哼，算你有眼光，再来夸两句也行！",
                "被你这么一说……嘿嘿，翅膀都轻快啦！") },
            { RainbowCue.MilestoneUnlocked, new RainbowLineSpec(5, 4000, 3500,
                "新勋章到手！咱俩真是绝佳搭档！",
                "解锁新成就！闪电飞马队都得佩服！") },
            { RainbowCue.WingStretch, new RainbowLineSpec(1, 2600, 30000,
                "热个身，随时准备冲刺！",
                "活动下翅膀，状态拉满！") },
            { RainbowCue.ImpatientWait, new RainbowLineSpec(2, 3000, 45000,
                "喂，怎么还没新任务呀……",
                "干等可不是飞马的风格！") },
            { RainbowCue.HoverKick, new RainbowLineSpec(1, 2600, 30000,
                "十秒清云，小菜一碟！",
                "踢散小云，轻松拿捏！") },
            { RainbowCue.SleepyYawn, new RainbowLineSpec(2, 3000, 45000,
                "哈啊……我才没困呢！",
                "只是眯一秒，才不是打盹！") }
        };

        public static RainbowLineSpec Get(RainbowCue cue)
        {
            RainbowLineSpec spec;
            return Specs.TryGetValue(cue, out spec) ? spec : null;
        }
    }

    internal sealed class RainbowBubbleFrame
    {
        public bool Visible;
        public string Text;
        public double Opacity;
    }

    internal sealed class RainbowBubbleController
    {
        public const long GlobalCooldownMs = 1800;
        public const long FadeInMs = 150;
        public const long FadeOutMs = 240;

        private readonly Dictionary<RainbowCue, long> cueCooldownUntil = new Dictionary<RainbowCue, long>();
        private readonly Dictionary<RainbowCue, int> cueRotation = new Dictionary<RainbowCue, int>();
        private long globalCooldownUntil;
        private long lastNow;

        public RainbowCue ActiveCue { get; private set; }
        public string Text { get; private set; }
        public long ShownAtMs { get; private set; }
        public long ExpiresAtMs { get; private set; }
        public int Priority { get; private set; }

        public bool Trigger(RainbowCue cue, long nowMs, bool enabled)
        {
            return TriggerInternal(cue, null, nowMs, enabled);
        }

        public bool TriggerCustom(RainbowCue cue, string customText, long nowMs, bool enabled)
        {
            return TriggerInternal(cue, customText, nowMs, enabled);
        }

        private bool TriggerInternal(RainbowCue cue, string customText, long nowMs, bool enabled)
        {
            long now = Clock(nowMs);
            if (!enabled || cue == RainbowCue.None) return false;
            RainbowLineSpec spec = RainbowLineCatalog.Get(cue);
            if (spec == null || spec.Lines.Length == 0) return false;

            if (ActiveCue != RainbowCue.None && now >= ExpiresAtMs)
                ResetActive();

            long cueReadyAt;
            if (cueCooldownUntil.TryGetValue(cue, out cueReadyAt) && now < cueReadyAt)
                return false;

            if (ActiveCue != RainbowCue.None)
            {
                if (spec.Priority < Priority) return false;
                if (spec.Priority == Priority && now < globalCooldownUntil) return false;
            }
            else if (now < globalCooldownUntil)
            {
                return false;
            }

            string line;
            if (!String.IsNullOrWhiteSpace(customText))
            {
                line = customText.Trim();
            }
            else
            {
                int index;
                cueRotation.TryGetValue(cue, out index);
                line = spec.Lines[index % spec.Lines.Length];
                cueRotation[cue] = (index + 1) % spec.Lines.Length;
            }

            ActiveCue = cue;
            Text = line;
            ShownAtMs = now;
            ExpiresAtMs = now + Math.Max(FadeInMs + FadeOutMs + 1, spec.DurationMs);
            Priority = spec.Priority;
            globalCooldownUntil = now + GlobalCooldownMs;
            cueCooldownUntil[cue] = now + spec.CooldownMs;
            return true;
        }

        public RainbowBubbleFrame Sample(long nowMs, bool eligible, bool reduceMotion)
        {
            long now = Clock(nowMs);
            if (ActiveCue != RainbowCue.None && now >= ExpiresAtMs)
                ResetActive();
            if (!eligible || ActiveCue == RainbowCue.None || String.IsNullOrEmpty(Text))
                return new RainbowBubbleFrame { Visible = false, Text = "", Opacity = 0 };

            double opacity = 1.0;
            if (!reduceMotion)
            {
                long age = Math.Max(0, now - ShownAtMs);
                long remaining = Math.Max(0, ExpiresAtMs - now);
                double fadeIn = age < FadeInMs ? (double)age / FadeInMs : 1.0;
                double fadeOut = remaining < FadeOutMs ? (double)remaining / FadeOutMs : 1.0;
                opacity = Math.Max(0.0, Math.Min(1.0, Math.Min(fadeIn, fadeOut)));
            }
            return new RainbowBubbleFrame { Visible = true, Text = Text, Opacity = opacity };
        }

        public bool IsFading(long nowMs, bool eligible, bool reduceMotion)
        {
            long now = Clock(nowMs);
            if (reduceMotion || !eligible || ActiveCue == RainbowCue.None || now >= ExpiresAtMs) return false;
            return now - ShownAtMs < FadeInMs || ExpiresAtMs - now < FadeOutMs;
        }

        public void Clear()
        {
            ResetActive();
        }

        private void ResetActive()
        {
            ActiveCue = RainbowCue.None;
            Text = null;
            ShownAtMs = 0;
            ExpiresAtMs = 0;
            Priority = 0;
        }

        private long Clock(long nowMs)
        {
            lastNow = Math.Max(lastNow, Math.Max(0, nowMs));
            return lastNow;
        }
    }

    internal struct ContrailNode
    {
        public double OffsetX;
        public double OffsetY;
        public double Intensity;
    }

    internal sealed class SprintFrame
    {
        public double SpeedDipPerSec;
        public double ContrailIntensity;
        public double BankAngleDeg;
        public double RainboomProgress;
        public ContrailNode[] Trail;
        public bool Active;
    }

    internal sealed class SprintDynamicsController
    {
        public const double HighSpeedThresholdDipPerSec = 500.0;
        public const double FullContrailSpeedDipPerSec = 1200.0;
        public const double RainboomSweepDistanceDip = 360.0;
        public const double MaxBankAngleDeg = 7.0;
        public const long RainboomDurationMs = 760;
        public const long DragRainboomCooldownMs = 4000;
        public const long DirectRainboomCooldownMs = 2500;
        public const long DecayDurationMs = 420;
        public const double MaxTrailLengthDip = 250.0;
        private const int MaxTrailSamples = 22;
        private static readonly ContrailNode[] EmptyTrail = new ContrailNode[0];

        private struct TrailSample
        {
            public double X;
            public double Y;
            public long TimeMs;
            public double Intensity;
        }

        private readonly List<TrailSample> samples = new List<TrailSample>();
        private bool dragging;
        private bool hasPosition;
        private Point currentPosition;
        private long lastSampleAt;
        private long releaseAt = -1;
        private long lastNow;
        private double smoothedVx;
        private double smoothedVy;
        private double smoothedSpeed;
        private double contrailIntensity;
        private double bankAngleDeg;
        private double releaseContrailIntensity;
        private double releaseBankAngleDeg;
        private double highSpeedSweepDip;
        private long rainboomStartedAt = -1;
        private long lastRainboomAt = -100000;

        public double CurrentContrailIntensity { get { return contrailIntensity; } }

        public void BeginDrag(Point screenPos, long nowMs)
        {
            long now = Clock(nowMs);
            dragging = true;
            hasPosition = true;
            currentPosition = screenPos;
            lastSampleAt = now;
            releaseAt = -1;
            smoothedVx = 0;
            smoothedVy = 0;
            smoothedSpeed = 0;
            contrailIntensity = 0;
            bankAngleDeg = 0;
            highSpeedSweepDip = 0;
            samples.Clear();
            samples.Add(new TrailSample { X = screenPos.X, Y = screenPos.Y, TimeMs = now, Intensity = 0 });
        }

        public bool SampleDrag(Point screenPos, long nowMs, bool facesRight)
        {
            long now = Clock(nowMs);
            if (!dragging) BeginDrag(screenPos, now);
            long dt = now - lastSampleAt;
            double dx = screenPos.X - currentPosition.X;
            double dy = screenPos.Y - currentPosition.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            currentPosition = screenPos;

            bool firedRainboom = false;
            if (dt > 0)
            {
                if (dt > 260)
                {
                    smoothedVx = 0;
                    smoothedVy = 0;
                    smoothedSpeed = 0;
                    highSpeedSweepDip = 0;
                }
                else
                {
                    double seconds = dt / 1000.0;
                    double vx = Clamp(dx / seconds, -4000.0, 4000.0);
                    double vy = Clamp(dy / seconds, -4000.0, 4000.0);
                    double alpha = Math.Min(1.0, Math.Max(0.25, dt / 70.0));
                    smoothedVx += (vx - smoothedVx) * alpha;
                    smoothedVy += (vy - smoothedVy) * alpha;
                    smoothedSpeed = Math.Sqrt(smoothedVx * smoothedVx + smoothedVy * smoothedVy);
                    if (smoothedSpeed >= HighSpeedThresholdDipPerSec)
                        highSpeedSweepDip += dist;
                    else if (smoothedSpeed < 340.0)
                        highSpeedSweepDip = Math.Max(0, highSpeedSweepDip - dt * 0.6);
                }

                double targetIntensity = smoothedSpeed < HighSpeedThresholdDipPerSec ? 0.0 :
                    Clamp((smoothedSpeed - HighSpeedThresholdDipPerSec) / (FullContrailSpeedDipPerSec - HighSpeedThresholdDipPerSec), 0.18, 1.0);
                double intensityBlend = targetIntensity >= contrailIntensity ? 0.65 : 0.35;
                contrailIntensity += (targetIntensity - contrailIntensity) * intensityBlend;
                if (contrailIntensity < 0.01) contrailIntensity = 0;

                double facingSign = facesRight ? 1.0 : -1.0;
                double verticalTilt = Clamp(smoothedVy / 220.0, -1.0, 1.0) * 5.5 * facingSign;
                double horizontalTilt = Clamp(smoothedVx / 900.0, -1.0, 1.0) * 2.0;
                double targetBank = Clamp(verticalTilt + horizontalTilt, -MaxBankAngleDeg, MaxBankAngleDeg);
                bankAngleDeg += (targetBank - bankAngleDeg) * 0.55;

                if (contrailIntensity > 0.01 || dist >= 2.0)
                    AppendSample(screenPos, now, contrailIntensity);

                if (highSpeedSweepDip >= RainboomSweepDistanceDip && now - lastRainboomAt >= DragRainboomCooldownMs)
                {
                    rainboomStartedAt = now;
                    lastRainboomAt = now;
                    highSpeedSweepDip = 0;
                    firedRainboom = true;
                }

                lastSampleAt = now;
            }
            return firedRainboom;
        }

        public void EndDrag(long nowMs)
        {
            BeginDecay(Clock(nowMs));
        }

        public void EndPatrol(long nowMs)
        {
            BeginDecay(Clock(nowMs));
        }

        private void BeginDecay(long now)
        {
            if (!dragging && releaseAt >= 0) return;
            dragging = false;
            releaseAt = now;
            releaseContrailIntensity = contrailIntensity;
            releaseBankAngleDeg = bankAngleDeg;
            highSpeedSweepDip = 0;
            smoothedVx = 0;
            smoothedVy = 0;
            smoothedSpeed = 0;
        }

        public void TriggerRainboom(long nowMs)
        {
            long now = Clock(nowMs);
            if (now - lastRainboomAt < DirectRainboomCooldownMs) return;
            rainboomStartedAt = now;
            lastRainboomAt = now;
        }

        public void SamplePatrol(Point position, long nowMs, bool facesRight, bool fastSwoop)
        {
            long now = Clock(nowMs);
            if (!fastSwoop)
            {
                if (dragging || (contrailIntensity > 0 && releaseAt < 0)) BeginDecay(now);
                return;
            }

            if (!hasPosition || releaseAt >= 0 || samples.Count == 0)
            {
                hasPosition = true;
                currentPosition = position;
                lastSampleAt = now;
                releaseAt = -1;
                samples.Clear();
                double dir = facesRight ? -1.0 : 1.0;
                for (int i = 5; i >= 1; i--)
                    samples.Add(new TrailSample { X = position.X + dir * i * 22.0, Y = position.Y + i * 1.6, TimeMs = now - i * 40, Intensity = 0.82 });
                samples.Add(new TrailSample { X = position.X, Y = position.Y, TimeMs = now, Intensity = 0.82 });
            }

            long dt = now - lastSampleAt;
            double dx = position.X - currentPosition.X;
            double dy = position.Y - currentPosition.Y;
            currentPosition = position;
            releaseAt = -1;

            double speed = dt > 0 ? Math.Sqrt(dx * dx + dy * dy) / (dt / 1000.0) : HighSpeedThresholdDipPerSec;
            smoothedSpeed = Math.Max(HighSpeedThresholdDipPerSec * 1.35, speed);
            contrailIntensity = Math.Max(contrailIntensity, 0.78);
            bankAngleDeg = facesRight ? 3.2 : -3.2;

            if (dt >= 16 || samples.Count == 0)
            {
                AppendSample(position, now, contrailIntensity);
                lastSampleAt = now;
            }
        }

        public SprintFrame Sample(long nowMs, bool enabled, bool reduceMotion)
        {
            long now = Clock(nowMs);
            double rainboomProgress = -1.0;
            if (rainboomStartedAt >= 0)
            {
                long age = now - rainboomStartedAt;
                if (age >= 0 && age < RainboomDurationMs)
                    rainboomProgress = (double)age / RainboomDurationMs;
                else
                    rainboomStartedAt = -1;
            }

            if (!enabled || reduceMotion)
            {
                return new SprintFrame
                {
                    SpeedDipPerSec = 0,
                    ContrailIntensity = 0,
                    BankAngleDeg = 0,
                    RainboomProgress = -1.0,
                    Trail = EmptyTrail,
                    Active = false
                };
            }

            double currentIntensity = contrailIntensity;
            double currentBank = bankAngleDeg;
            if (!dragging && releaseAt < 0 && (contrailIntensity > 0 || Math.Abs(bankAngleDeg) > 0.05) && now - lastSampleAt > 120)
            {
                releaseAt = lastSampleAt + 120;
                releaseContrailIntensity = contrailIntensity;
                releaseBankAngleDeg = bankAngleDeg;
            }
            if (!dragging && releaseAt >= 0)
            {
                long elapsed = Math.Max(0, now - releaseAt);
                double decay = Math.Max(0.0, 1.0 - (double)elapsed / DecayDurationMs);
                currentIntensity = releaseContrailIntensity * decay;
                currentBank = releaseBankAngleDeg * decay;
                if (decay <= 0)
                {
                    contrailIntensity = 0;
                    bankAngleDeg = 0;
                    releaseContrailIntensity = 0;
                    releaseBankAngleDeg = 0;
                    releaseAt = -1;
                    samples.Clear();
                }
            }
            else if (dragging && now - lastSampleAt > 120)
            {
                long idleAge = now - lastSampleAt - 120;
                double decay = Math.Max(0.0, 1.0 - (double)idleAge / DecayDurationMs);
                currentIntensity = contrailIntensity * decay;
                currentBank = bankAngleDeg * decay;
                if (decay <= 0)
                {
                    contrailIntensity = 0;
                    bankAngleDeg = 0;
                    smoothedSpeed = 0;
                    smoothedVx = 0;
                    smoothedVy = 0;
                    samples.Clear();
                }
            }

            PruneSamples(now);
            ContrailNode[] trail = EmptyTrail;
            if (samples.Count > 0 && currentIntensity > 0.01)
            {
                List<ContrailNode> nodes = new List<ContrailNode>(samples.Count);
                for (int i = 0; i < samples.Count; i++)
                {
                    TrailSample s = samples[i];
                    double ageFactor = Math.Max(0.0, 1.0 - (double)Math.Max(0, now - s.TimeMs) / DecayDurationMs);
                    double nodeIntensity = Math.Min(1.0, Math.Max(s.Intensity, currentIntensity) * ageFactor);
                    if (nodeIntensity <= 0.01) continue;
                    double ox = s.X - currentPosition.X;
                    double oy = s.Y - currentPosition.Y;
                    double len = Math.Sqrt(ox * ox + oy * oy);
                    if (len > MaxTrailLengthDip)
                    {
                        double scale = MaxTrailLengthDip / len;
                        ox *= scale;
                        oy *= scale;
                    }
                    if (nodes.Count > 0)
                    {
                        ContrailNode prev = nodes[nodes.Count - 1];
                        double ddx = ox - prev.OffsetX;
                        double ddy = oy - prev.OffsetY;
                        if (ddx * ddx + ddy * ddy < 6.25) continue;
                    }
                    nodes.Add(new ContrailNode
                    {
                        OffsetX = ox,
                        OffsetY = oy,
                        Intensity = nodeIntensity
                    });
                }
                if (nodes.Count > 0) trail = nodes.ToArray();
            }

            bool active = currentIntensity > 0.01 || Math.Abs(currentBank) > 0.05 || rainboomProgress >= 0.0 || trail.Length > 0;
            return new SprintFrame
            {
                SpeedDipPerSec = dragging ? smoothedSpeed : 0,
                ContrailIntensity = currentIntensity,
                BankAngleDeg = currentBank,
                RainboomProgress = rainboomProgress,
                Trail = trail,
                Active = active
            };
        }

        private void AppendSample(Point position, long now, double intensity)
        {
            samples.Add(new TrailSample { X = position.X, Y = position.Y, TimeMs = now, Intensity = intensity });
            while (samples.Count > MaxTrailSamples) samples.RemoveAt(0);
            PruneSamples(now);
        }

        private void PruneSamples(long now)
        {
            int removeCount = 0;
            while (removeCount < samples.Count && now - samples[removeCount].TimeMs > DecayDurationMs)
                removeCount++;
            if (removeCount > 0) samples.RemoveRange(0, removeCount);
        }

        private long Clock(long nowMs)
        {
            lastNow = Math.Max(lastNow, Math.Max(0, nowMs));
            return lastNow;
        }

        private static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(max, value));
        }
    }

    internal sealed class SideRainboomFrame
    {
        public bool Visible;
        public bool FacesRight;
        public double CenterX;
        public double CenterY;
        public double OuterRadiusY;
        public double OuterRadiusX;
        public double RingSpacingY;
        public double RingSpacingX;
        public double RingThickness;
        public double CoreThickness;
        public double TiltAngleDeg;
        public double RingOpacity;
        public double CoreOpacity;
        public double ConeOpacity;
        public double ConeApexX;
        public double ConeApexY;
        public double ConeBaseHalfHeight;
        public double StreakLength;
        public double StreakOpacity;
        public bool FrontArcIsTrailingSide;
    }

    internal static class SideRainboomGeometry
    {
        public const double ForeshorteningRatio = 0.34;
        public const double RingSpacingDip = 8.0;
        public const double MaxTiltAngleDeg = 16.0;

        public static SideRainboomFrame Compute(double progress, bool facesRight, double liftY, double bankAngleDeg)
        {
            if (Double.IsNaN(progress) || Double.IsInfinity(progress) || progress < 0.0 || progress >= 1.0)
            {
                return new SideRainboomFrame
                {
                    Visible = false,
                    FacesRight = facesRight,
                    FrontArcIsTrailingSide = true
                };
            }

            double inv = 1.0 - progress;
            double ease = 1.0 - inv * inv * inv;
            double startX = facesRight ? 156.0 : 124.0;
            double backwardDir = facesRight ? -1.0 : 1.0;
            double centerX = startX + backwardDir * 68.0 * ease;
            double centerY = 114.0 + liftY;

            double outerRadiusY = 24.0 + ease * 200.0;
            double outerRadiusX = outerRadiusY * ForeshorteningRatio;
            double ringSpacingY = RingSpacingDip;
            double ringSpacingX = ringSpacingY * ForeshorteningRatio;
            double ringThickness = 8.4 - progress * 2.4;
            double coreThickness = 6.0 - progress * 2.4;

            double safeBank = Double.IsNaN(bankAngleDeg) || Double.IsInfinity(bankAngleDeg) ? 0.0 : bankAngleDeg;
            double tiltAngleDeg = Clamp((facesRight ? -9.0 : 9.0) + safeBank * 0.55, -MaxTiltAngleDeg, MaxTiltAngleDeg);

            double ringOpacity = progress < 0.12
                ? 0.25 + 0.75 * (progress / 0.12)
                : progress < 0.54
                    ? 1.0
                    : Math.Max(0.0, (1.0 - progress) / 0.46);

            double coreOpacity = progress < 0.08
                ? 0.40 + 0.58 * (progress / 0.08)
                : progress < 0.40
                    ? 0.98
                    : Math.Max(0.0, 0.98 * (1.0 - (progress - 0.40) / 0.44));

            double coneOpacity = progress < 0.12
                ? 0.30 + 0.65 * (progress / 0.12)
                : progress < 0.24
                    ? 0.95
                    : progress < 0.62
                        ? 0.95 * (1.0 - (progress - 0.24) / 0.38)
                        : 0.0;

            double coneApexX = facesRight ? centerX + 94.0 : centerX - 94.0;
            double coneApexY = centerY;
            double coneBaseHalfHeight = Math.Min(outerRadiusY * 0.86, 28.0 + ease * 148.0);

            double streakLength = 34.0 + ease * 145.0;
            double streakOpacity = progress < 0.14
                ? 0.20 + 0.75 * (progress / 0.14)
                : progress < 0.52
                    ? 0.95
                    : Math.Max(0.0, 0.95 * (1.0 - (progress - 0.52) / 0.44));

            return new SideRainboomFrame
            {
                Visible = true,
                FacesRight = facesRight,
                CenterX = centerX,
                CenterY = centerY,
                OuterRadiusY = outerRadiusY,
                OuterRadiusX = outerRadiusX,
                RingSpacingY = ringSpacingY,
                RingSpacingX = ringSpacingX,
                RingThickness = ringThickness,
                CoreThickness = coreThickness,
                TiltAngleDeg = tiltAngleDeg,
                RingOpacity = ringOpacity,
                CoreOpacity = coreOpacity,
                ConeOpacity = coneOpacity,
                ConeApexX = coneApexX,
                ConeApexY = coneApexY,
                ConeBaseHalfHeight = coneBaseHalfHeight,
                StreakLength = streakLength,
                StreakOpacity = streakOpacity,
                FrontArcIsTrailingSide = true
            };
        }

        private static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(max, value));
        }
    }

    internal sealed class TouchDecision
    {
        public PetTouchPart Part;
        public int ComboCount;
        public string EnhancedAction;
        public RainbowCue Cue;
        public bool UseBlink;
        public bool UseFeathers;
        public bool UseReadingGaze;
    }

    internal sealed class TouchComboTracker
    {
        public const long ComboWindowMs = 2400;

        private PetTouchPart lastPart;
        private string lastState;
        private long lastTapAt = -1;
        private long lastNow;
        private int comboCount;

        public TouchDecision Register(PetTouchPart part, string state, long nowMs)
        {
            long now = lastNow = Math.Max(lastNow, Math.Max(0, nowMs));
            string normalizedState = String.IsNullOrEmpty(state) ? "" : state.Trim().ToLowerInvariant();
            if (part == lastPart && normalizedState == lastState && lastTapAt >= 0 && now - lastTapAt <= ComboWindowMs)
                comboCount++;
            else
                comboCount = 1;

            lastPart = part;
            lastState = normalizedState;
            lastTapAt = now;

            if (normalizedState == "idle")
            {
                if (part == PetTouchPart.Head)
                {
                    if (comboCount >= 2)
                    {
                        int triggered = comboCount;
                        ResetCombo();
                        return new TouchDecision { Part = part, ComboCount = triggered, EnhancedAction = "hair", Cue = RainbowCue.ManeGuard };
                    }
                    return new TouchDecision { Part = part, ComboCount = 1, UseBlink = true, Cue = RainbowCue.None };
                }
                if (part == PetTouchPart.Wing)
                    return new TouchDecision { Part = part, ComboCount = comboCount, UseFeathers = true, Cue = RainbowCue.WingBrag };
                if (part == PetTouchPart.Flank || part == PetTouchPart.Tail)
                    return new TouchDecision { Part = part, ComboCount = comboCount, EnhancedAction = "proud", Cue = RainbowCue.TailStartle };
            }
            else if (normalizedState == "working")
            {
                if (part == PetTouchPart.Book)
                {
                    if (comboCount >= 2)
                    {
                        int triggered = comboCount;
                        ResetCombo();
                        return new TouchDecision { Part = part, ComboCount = triggered, UseReadingGaze = true, Cue = RainbowCue.EggheadCaught };
                    }
                    return new TouchDecision { Part = part, ComboCount = 1, UseBlink = true, Cue = RainbowCue.SecretEgghead };
                }
                if (part == PetTouchPart.Head)
                {
                    if (comboCount >= 2)
                    {
                        int triggered = comboCount;
                        ResetCombo();
                        return new TouchDecision { Part = part, ComboCount = triggered, UseReadingGaze = true, Cue = RainbowCue.EggheadCaught };
                    }
                    return new TouchDecision { Part = part, ComboCount = 1, UseBlink = true, Cue = RainbowCue.None };
                }
            }

            return new TouchDecision { Part = part, ComboCount = 0, Cue = RainbowCue.None };
        }

        public void Reset()
        {
            ResetCombo();
        }

        private void ResetCombo()
        {
            lastPart = PetTouchPart.General;
            lastState = null;
            lastTapAt = -1;
            comboCount = 0;
        }
    }

    internal sealed class AttitudePose
    {
        public double OffsetX;
        public double OffsetY;
        public double AngleDeg;
        public bool Active;
    }

    internal sealed class RestlessPegasusController
    {
        public const long IdleRestlessDelayMs = 50000;
        public const long IdleHopDurationMs = 720;
        public const long DefiantDurationMs = 360;
        public const long HoofTapIntervalMs = 4800;
        public const long HoofTapDurationMs = 220;
        public const int CooldownMinMs = 65000;
        public const int CooldownMaxMs = 105000;

        private readonly Random random;
        private string observedState = "idle";
        private long lastNow;
        private long idleEligibleSince = -1;
        private long nextHopCooldownUntil;
        private bool hopActive;
        private long hopStartedAt;
        private bool defiantActive;
        private long defiantStartedAt;
        private long waitingEnteredAt = -1;
        private RainbowCue pendingStateCue;

        public RestlessPegasusController() : this(Environment.TickCount) { }
        internal RestlessPegasusController(int seed) { random = new Random(seed); }

        public void ObserveState(string state, long nowMs)
        {
            long now = Clock(nowMs);
            string normalized = String.IsNullOrEmpty(state) ? "idle" : state.Trim().ToLowerInvariant();
            if (normalized == observedState) return;
            observedState = normalized;

            if (normalized == "interrupted" || normalized == "error")
            {
                defiantActive = true;
                defiantStartedAt = now;
                waitingEnteredAt = -1;
                hopActive = false;
                idleEligibleSince = -1;
                pendingStateCue = RainbowCue.DefiantRetry;
            }
            else if (normalized == "waiting")
            {
                waitingEnteredAt = now;
                defiantActive = false;
                hopActive = false;
                idleEligibleSince = -1;
                pendingStateCue = RainbowCue.WaitingImpatient;
            }
            else
            {
                defiantActive = false;
                waitingEnteredAt = -1;
                if (normalized != "idle")
                {
                    hopActive = false;
                    idleEligibleSince = -1;
                }
            }
        }

        public void Postpone(long nowMs)
        {
            long now = Clock(nowMs);
            hopActive = false;
            idleEligibleSince = -1;
            nextHopCooldownUntil = Math.Max(nextHopCooldownUntil, now + CooldownMinMs);
        }

        public AttitudePose Sample(bool idleEligible, string state, long nowMs, bool reduceMotion, out RainbowCue emittedCue)
        {
            long now = Clock(nowMs);
            string normalized = String.IsNullOrEmpty(state) ? "idle" : state.Trim().ToLowerInvariant();
            if (normalized != observedState) ObserveState(normalized, now);

            emittedCue = pendingStateCue;
            pendingStateCue = RainbowCue.None;

            if (reduceMotion)
            {
                hopActive = false;
                defiantActive = false;
                if (!idleEligible) idleEligibleSince = -1;
                return new AttitudePose();
            }

            if (defiantActive && (observedState == "interrupted" || observedState == "error"))
            {
                long age = now - defiantStartedAt;
                if (age >= 0 && age < DefiantDurationMs)
                {
                    double t = (double)age / DefiantDurationMs;
                    double damp = 1.0 - t;
                    double wave = Math.Sin(t * Math.PI * 5.0);
                    return new AttitudePose
                    {
                        OffsetX = wave * 4.5 * damp,
                        OffsetY = 0,
                        AngleDeg = wave * 1.8 * damp,
                        Active = true
                    };
                }
                defiantActive = false;
            }

            if (observedState == "waiting" && waitingEnteredAt >= 0)
            {
                long waitAge = now - waitingEnteredAt;
                if (waitAge >= HoofTapIntervalMs)
                {
                    long phase = (waitAge - HoofTapIntervalMs) % HoofTapIntervalMs;
                    if (phase < HoofTapDurationMs)
                    {
                        double u = Math.Sin(Math.PI * phase / HoofTapDurationMs);
                        return new AttitudePose
                        {
                            OffsetX = 0,
                            OffsetY = -3.5 * u,
                            AngleDeg = -1.2 * u,
                            Active = true
                        };
                    }
                }
                return new AttitudePose();
            }

            if (observedState == "idle")
            {
                if (!idleEligible)
                {
                    idleEligibleSince = -1;
                    hopActive = false;
                    return new AttitudePose();
                }

                if (idleEligibleSince < 0) idleEligibleSince = now;

                if (!hopActive && now - idleEligibleSince >= IdleRestlessDelayMs && now >= nextHopCooldownUntil)
                {
                    hopActive = true;
                    hopStartedAt = now;
                    nextHopCooldownUntil = now + random.Next(CooldownMinMs, CooldownMaxMs + 1);
                    if (emittedCue == RainbowCue.None) emittedCue = RainbowCue.RestlessIdle;
                }

                if (hopActive)
                {
                    long age = now - hopStartedAt;
                    if (age >= 0 && age < IdleHopDurationMs)
                    {
                        double offsetY, angleDeg;
                        if (age < 400)
                        {
                            double u = Math.Sin(Math.PI * age / 400.0);
                            offsetY = -11.0 * u;
                            angleDeg = -3.0 * u;
                        }
                        else
                        {
                            double u = Math.Sin(Math.PI * (age - 400) / 320.0);
                            offsetY = -7.0 * u;
                            angleDeg = 2.0 * u;
                        }
                        return new AttitudePose { OffsetX = 0, OffsetY = offsetY, AngleDeg = angleDeg, Active = true };
                    }
                    hopActive = false;
                }
            }

            return new AttitudePose();
        }

        private long Clock(long nowMs)
        {
            lastNow = Math.Max(lastNow, Math.Max(0, nowMs));
            return lastNow;
        }
    }

    internal sealed class TankFrame
    {
        public bool Visible;
        public double Opacity;
        public double BobY;
        public double PropellerAngle;
        public RainbowCue EmittedCue;
    }

    internal sealed class NapEasterEggController
    {
        public const long DefaultTankDelayMs = 15 * 60 * 1000;
        public const long FadeInMs = 600;

        private readonly long delayMs;
        private long sleepStartedAt = -1;
        private long shownAt = -1;
        private long lastNow;
        private bool naturalCueEmitted;

        public NapEasterEggController() : this(DefaultTankDelayMs) { }
        internal NapEasterEggController(long tankDelayMs) { delayMs = Math.Max(0, tankDelayMs); }

        public TankFrame Sample(bool sleeping, long nowMs, bool forcePreview, bool reduceMotion)
        {
            long now = lastNow = Math.Max(lastNow, Math.Max(0, nowMs));
            if (!sleeping)
            {
                sleepStartedAt = -1;
                naturalCueEmitted = false;
            }
            else if (sleepStartedAt < 0)
            {
                sleepStartedAt = now;
            }

            bool naturalReady = sleeping && sleepStartedAt >= 0 && now - sleepStartedAt >= delayMs;
            bool active = forcePreview || naturalReady;
            if (!active)
            {
                shownAt = -1;
                return new TankFrame { Visible = false, Opacity = 0, BobY = 0, PropellerAngle = 0, EmittedCue = RainbowCue.None };
            }

            if (shownAt < 0) shownAt = now;
            RainbowCue cue = RainbowCue.None;
            if (naturalReady && !forcePreview && !naturalCueEmitted)
            {
                naturalCueEmitted = true;
                cue = RainbowCue.TankNap;
            }

            long visibleAge = Math.Max(0, now - shownAt);
            double opacity = reduceMotion || forcePreview ? 1.0 : Math.Min(1.0, (double)visibleAge / FadeInMs);
            double bobY = reduceMotion ? 0.0 : Math.Sin(visibleAge / 1000.0 * Math.PI * 0.9) * 2.5;
            double propeller = reduceMotion ? 0.0 : (visibleAge * 0.42) % 360.0;

            return new TankFrame
            {
                Visible = true,
                Opacity = opacity,
                BobY = bobY,
                PropellerAngle = propeller,
                EmittedCue = cue
            };
        }
    }

    internal sealed class IdleExpressionDecision
    {
        public string ActionName;
        public RainbowCue Cue;
        public bool Silent;
    }

    internal sealed class IdleExpressionScheduler
    {
        public const long MicroMinMs = 15000;
        public const long MicroMaxMs = 30000;
        public const long MidMinMs = 45000;
        public const long MidMaxMs = 85000;
        public const long ImpatientMinMs = 120000;
        public const long ImpatientMaxMs = 240000;
        public const long ImpatientCooldownMs = 300000;
        public const long PreSleepYawnMinRemainingMs = 30000;
        public const long PreSleepYawnMaxRemainingMs = 60000;
        public const long LateNightYawnMinMs = 180000;
        public const long LateNightYawnMaxMs = 300000;
        public const long SneakReadMinMs = 480000;
        public const long SneakReadMaxMs = 720000;
        public const long AfternoonCiderMinMs = 600000;
        public const long AfternoonCiderMaxMs = 900000;
        public const long SleepRollMinMs = 120000;
        public const long SleepRollMaxMs = 180000;
        public const long PostWakeStretchMinMs = 2000;
        public const long PostWakeStretchMaxMs = 4500;

        private static readonly string[] MidPool = { "hair", "preen", "proud", "wing-stretch", "hover-kick", "salute" };

        private readonly Random random;
        private long quietStartedAt = -1;
        private long nextMicroAt = -1;
        private long nextMidAt = -1;
        private long impatientThresholdMs;
        private long nextImpatientAt = -1;
        private bool preSleepYawnFired;
        private long nextLateNightYawnAt = -1;
        private long nextSneakReadAt = -1;
        private long nextAfternoonCiderAt = -1;
        private long postWakeStretchAt = -1;
        private long sleepRollStartedAt = -1;
        private long nextSleepRollAt = -1;
        private string lastMidAction;

        public IdleExpressionScheduler() : this(new Random()) { }
        public IdleExpressionScheduler(int seed) : this(new Random(seed)) { }
        private IdleExpressionScheduler(Random rng)
        {
            random = rng ?? new Random();
            impatientThresholdMs = NextRange(ImpatientMinMs, ImpatientMaxMs);
        }

        public void OnWokeFromSleep(long nowMs, bool forceStretch = false)
        {
            long now = Math.Max(0, nowMs);
            quietStartedAt = now;
            preSleepYawnFired = false;
            sleepRollStartedAt = -1;
            nextSleepRollAt = -1;
            impatientThresholdMs = NextRange(ImpatientMinMs, ImpatientMaxMs);
            nextImpatientAt = -1;
            nextSneakReadAt = now + NextRange(SneakReadMinMs, SneakReadMaxMs);
            nextLateNightYawnAt = now + NextRange(LateNightYawnMinMs, LateNightYawnMaxMs);
            nextAfternoonCiderAt = now + NextRange(AfternoonCiderMinMs, AfternoonCiderMaxMs);
            if (forceStretch || random.Next(100) < 45)
                postWakeStretchAt = now + NextRange(PostWakeStretchMinMs, PostWakeStretchMaxMs);
            else
                postWakeStretchAt = -1;
            Postpone(now, 12000);
        }

        public void Postpone(long nowMs, long delayMs = 20000)
        {
            long now = Math.Max(0, nowMs);
            long minDelay = Math.Max(4000, delayMs);
            nextMicroAt = Math.Max(nextMicroAt, now + Math.Max(MicroMinMs, minDelay));
            nextMidAt = Math.Max(nextMidAt, now + Math.Max(MidMinMs / 2, minDelay));
            nextImpatientAt = Math.Max(nextImpatientAt, now + minDelay);
            if (nextSneakReadAt >= 0) nextSneakReadAt = Math.Max(nextSneakReadAt, now + minDelay);
            if (nextLateNightYawnAt >= 0) nextLateNightYawnAt = Math.Max(nextLateNightYawnAt, now + minDelay);
            if (nextAfternoonCiderAt >= 0) nextAfternoonCiderAt = Math.Max(nextAfternoonCiderAt, now + minDelay);
        }

        public void ResetIdleClock(long nowMs)
        {
            long now = Math.Max(0, nowMs);
            quietStartedAt = -1;
            preSleepYawnFired = false;
            postWakeStretchAt = -1;
            impatientThresholdMs = NextRange(ImpatientMinMs, ImpatientMaxMs);
            nextImpatientAt = -1;
            nextSneakReadAt = -1;
            nextMicroAt = now + NextRange(MicroMinMs, MicroMaxMs);
            nextMidAt = now + NextRange(MidMinMs, MidMaxMs);
        }

        public IdleExpressionDecision SampleAwake(long nowMs, bool quietEligible, int localHour, int activeTaskCount, long msUntilAutoSleep)
        {
            long now = Math.Max(0, nowMs);
            if (!quietEligible)
            {
                if (activeTaskCount > 0) ResetIdleClock(now);
                return null;
            }

            if (quietStartedAt < 0)
            {
                quietStartedAt = now;
                impatientThresholdMs = NextRange(ImpatientMinMs, ImpatientMaxMs);
                if (nextMicroAt < 0) nextMicroAt = now + NextRange(MicroMinMs, MicroMaxMs);
                if (nextMidAt < 0) nextMidAt = now + NextRange(MidMinMs, MidMaxMs);
                if (nextSneakReadAt < 0) nextSneakReadAt = now + NextRange(SneakReadMinMs, SneakReadMaxMs);
                if (nextLateNightYawnAt < 0) nextLateNightYawnAt = now + NextRange(LateNightYawnMinMs, LateNightYawnMaxMs);
                if (nextAfternoonCiderAt < 0) nextAfternoonCiderAt = now + NextRange(AfternoonCiderMinMs, AfternoonCiderMaxMs);
            }

            if (postWakeStretchAt >= 0 && now >= postWakeStretchAt)
            {
                postWakeStretchAt = -1;
                nextMicroAt = now + NextRange(MicroMinMs, MicroMaxMs);
                nextMidAt = now + NextRange(MidMinMs, MidMaxMs);
                return new IdleExpressionDecision { ActionName = "wing-stretch", Cue = RainbowCue.WingStretch, Silent = false };
            }

            if (preSleepYawnFired && msUntilAutoSleep > PreSleepYawnMaxRemainingMs)
                preSleepYawnFired = false;

            if (!preSleepYawnFired && msUntilAutoSleep >= PreSleepYawnMinRemainingMs && msUntilAutoSleep <= PreSleepYawnMaxRemainingMs)
            {
                preSleepYawnFired = true;
                nextMicroAt = now + NextRange(MicroMinMs, MicroMaxMs);
                return new IdleExpressionDecision { ActionName = "yawn", Cue = RainbowCue.SleepyYawn, Silent = false };
            }

            if (nextSneakReadAt >= 0 && now >= nextSneakReadAt)
            {
                nextSneakReadAt = now + NextRange(SneakReadMinMs, SneakReadMaxMs);
                nextMicroAt = now + NextRange(MicroMinMs, MicroMaxMs);
                nextMidAt = Math.Max(nextMidAt, now + 35000);
                return new IdleExpressionDecision { ActionName = "sneak-read", Cue = RainbowCue.None, Silent = true };
            }

            bool isLateNight = localHour >= 23 || localHour < 5;
            if (isLateNight && nextLateNightYawnAt >= 0 && now >= nextLateNightYawnAt)
            {
                nextLateNightYawnAt = now + NextRange(LateNightYawnMinMs, LateNightYawnMaxMs);
                nextMicroAt = now + NextRange(MicroMinMs, MicroMaxMs);
                return new IdleExpressionDecision { ActionName = "yawn", Cue = RainbowCue.SleepyYawn, Silent = false };
            }

            bool isAfternoonTea = localHour >= 14 && localHour < 17;
            if (isAfternoonTea && nextAfternoonCiderAt >= 0 && now >= nextAfternoonCiderAt)
            {
                nextAfternoonCiderAt = now + NextRange(AfternoonCiderMinMs, AfternoonCiderMaxMs);
                nextMicroAt = now + NextRange(MicroMinMs, MicroMaxMs);
                return new IdleExpressionDecision { ActionName = "cider", Cue = RainbowCue.AppleCider, Silent = false };
            }

            if (activeTaskCount == 0 && now - quietStartedAt >= impatientThresholdMs && now >= nextImpatientAt)
            {
                nextImpatientAt = now + ImpatientCooldownMs;
                impatientThresholdMs = NextRange(ImpatientMinMs, ImpatientMaxMs);
                nextMicroAt = now + NextRange(MicroMinMs, MicroMaxMs);
                return new IdleExpressionDecision { ActionName = "impatient", Cue = RainbowCue.ImpatientWait, Silent = false };
            }

            if (nextMidAt >= 0 && now >= nextMidAt)
            {
                string chosen = PickMidAction();
                nextMidAt = now + NextRange(MidMinMs, MidMaxMs);
                nextMicroAt = now + NextRange(MicroMinMs, MicroMaxMs);
                RainbowCue cue = chosen == "wing-stretch" ? RainbowCue.WingStretch
                    : chosen == "hover-kick" ? RainbowCue.HoverKick
                    : RainbowCue.None;
                return new IdleExpressionDecision { ActionName = chosen, Cue = cue, Silent = cue == RainbowCue.None };
            }

            if (nextMicroAt >= 0 && now >= nextMicroAt)
            {
                nextMicroAt = now + NextRange(MicroMinMs, MicroMaxMs);
                return new IdleExpressionDecision { ActionName = "ear-tail", Cue = RainbowCue.None, Silent = true };
            }

            return null;
        }

        public IdleExpressionDecision SampleSleeping(long nowMs, bool sleepingAllowed)
        {
            long now = Math.Max(0, nowMs);
            if (!sleepingAllowed)
            {
                sleepRollStartedAt = -1;
                nextSleepRollAt = -1;
                return null;
            }
            if (sleepRollStartedAt < 0)
            {
                sleepRollStartedAt = now;
                nextSleepRollAt = now + NextRange(SleepRollMinMs, SleepRollMaxMs);
                return null;
            }
            if (now >= nextSleepRollAt)
            {
                nextSleepRollAt = now + NextRange(SleepRollMinMs, SleepRollMaxMs);
                return new IdleExpressionDecision { ActionName = "sleep-roll", Cue = RainbowCue.None, Silent = true };
            }
            return null;
        }

        private string PickMidAction()
        {
            string candidate = MidPool[random.Next(MidPool.Length)];
            if (candidate == lastMidAction)
            {
                int idx = Array.IndexOf(MidPool, candidate);
                candidate = MidPool[(idx + 1 + random.Next(MidPool.Length - 1)) % MidPool.Length];
            }
            lastMidAction = candidate;
            return candidate;
        }

        private long NextRange(long minMs, long maxMs)
        {
            if (maxMs <= minMs) return minMs;
            return minMs + random.Next((int)(maxMs - minMs + 1));
        }
    }
}
