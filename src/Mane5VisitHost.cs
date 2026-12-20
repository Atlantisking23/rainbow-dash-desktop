using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainbowDashDesktop
{
    internal sealed partial class UiSettings
    {
        public bool VisitorVisitsEnabled = true;
        public string VisitorFrequency = "balanced";
    }

    internal sealed partial class PetWindow
    {
        private const long Mane5FadeOutDurationMs = 280;

        private readonly Mane5VisitScheduler mane5Scheduler = new Mane5VisitScheduler();
        private readonly TranslateTransform mane5RdTranslate = new TranslateTransform();

        private Mane5VisitArt mane5Art;
        private Mane5VisitOverlay mane5Overlay;
        private Mane5VisitPhase mane5Phase = Mane5VisitPhase.Inactive;
        private Mane5Visitor mane5ActiveVisitor;
        private Mane5Visitor? pendingMane5Visitor;
        private long mane5StartedAtMs;
        private long mane5FadeStartedAtMs;
        private double mane5FrozenElapsedSec;
        private bool mane5ApproachFromRight;
        private Mane5VisitFrame mane5CurrentFrame;

        internal bool Mane5VisitInProgress { get { return mane5Phase == Mane5VisitPhase.Active; } }
        internal bool Mane5VisitVisualActive { get { return mane5Phase != Mane5VisitPhase.Inactive; } }

        private string Mane5VisitStatusOverride()
        {
            if (mane5Phase != Mane5VisitPhase.Active || mane5CurrentFrame == null) return null;
            return String.IsNullOrEmpty(mane5CurrentFrame.StatusOverride) ? null : mane5CurrentFrame.StatusOverride;
        }

        private void InitializeMane5Visit(string assetsDir)
        {
            mane5Art = new Mane5VisitArt(assetsDir);
            mane5Overlay = new Mane5VisitOverlay(!smokeTest && previewPath == null);
            if (spriteTransformGroup != null && !spriteTransformGroup.Children.Contains(mane5RdTranslate))
                spriteTransformGroup.Children.Add(mane5RdTranslate);
        }

        private void DisposeMane5Visit()
        {
            mane5Phase = Mane5VisitPhase.Inactive;
            mane5CurrentFrame = null;
            mane5RdTranslate.X = 0;
            mane5RdTranslate.Y = 0;
            if (mane5Overlay != null) mane5Overlay.Dispose();
            if (mane5Art != null) mane5Art.ReleaseCachedFrames();
        }

        private void ObserveMane5TaskOutcome(bool completed, bool majorOrSprint, bool setback, long now)
        {
            if (demo || smokeTest) return;
            if (completed) mane5Scheduler.ObserveTaskCompleted(now, majorOrSprint);
            else if (setback) mane5Scheduler.ObserveTaskSetback(now);
        }

        private void OnMane5WokeFromSleep(long now)
        {
            mane5Scheduler.OnWokeFromSleep(now, Mane5VisitScheduler.ParseFrequency(settings.VisitorFrequency));
        }

        private bool CanAutoStartMane5Visit()
        {
            return settings.VisitorVisitsEnabled && mane5Art != null && mane5Art.Complete &&
                !ReduceMotionEnabled && !ReducedMotionActive && !demo && !smokeTest && positioned && IsVisible && !closing &&
                !IsDocked && !dockLeaving && !IsGameBottom && !focus.IsActive && !drag.IsPressed && !MenuIsOpen() &&
                !PatrolInProgress && !SittingIdleInProgress && !PetTouchInProgress && !enhancedAction.Active && gazeFrame < 0 &&
                mane5Phase == Mane5VisitPhase.Inactive && rest.CanRunIdleExtras && wakeVisualHoldState == null &&
                EffectiveRestPreview == null && manualState == null && shownState == "idle" &&
                playback.VisualState == "idle" && (lastSnapshot == null || lastSnapshot.ActiveTasks == 0);
        }

        internal bool StartMane5Visit(Mane5Visitor visitor, long now, bool manual)
        {
            if (mane5Art == null || !mane5Art.HasVisitor(visitor)) return false;
            if (closing || !IsVisible || IsGameBottom || IsDocked || focus.IsActive || drag.IsPressed || ReducedMotionActive) return false;

            if (manual)
            {
                if (lastSnapshot != null && lastSnapshot.ActiveTasks > 0 && shownState != "idle")
                    return false;
                CancelPatrol(now, false);
                CancelSittingIdle(now);
                CancelPetTouch();
                CancelEnhancedAction(true);
                gaze.Reset(now);
                gazeFrame = -1;
                rainbowBubble.Clear();
                if (manualState != null || manualRestPreview != null)
                {
                    manualState = null;
                    manualInteraction = false;
                    manualRestPreview = null;
                    if (shownState != "idle") ApplyState("idle", false);
                }
                if (rest.Stage != RestStage.Awake)
                {
                    pendingMane5Visitor = visitor;
                    rest.NotifyInteraction(RestAttentionKind.Menu, now);
                    AdvanceRestState(now);
                    return true;
                }
            }

            if (shownState != "idle" || rest.Stage != RestStage.Awake) return false;

            pendingMane5Visitor = null;
            mane5Art.PrepareForVisitor(visitor);
            mane5ActiveVisitor = visitor;
            mane5StartedAtMs = now;
            mane5FadeStartedAtMs = 0;
            mane5FrozenElapsedSec = 0.0;
            mane5ApproachFromRight = ChooseMane5ApproachSide();
            mane5Phase = Mane5VisitPhase.Active;
            mane5CurrentFrame = Mane5VisitTimeline.Evaluate(visitor, 0.0, mane5ApproachFromRight);
            PostponeIdleBehavior(now);
            AdvanceMane5Visit(now);
            PresentSprite(now);
            UpdateStatusText(lastSnapshot);
            UpdateRenderCadence();
            return true;
        }

        private void TryStartPendingMane5Visit(long now)
        {
            if (!pendingMane5Visitor.HasValue) return;
            Mane5Visitor pending = pendingMane5Visitor.Value;
            pendingMane5Visitor = null;
            if (rest.RequestedTaskState == "idle" && shownState == "idle")
                StartMane5Visit(pending, now, true);
        }

        internal void CancelMane5Visit(long now, bool gracefulFade)
        {
            pendingMane5Visitor = null;
            if (mane5Phase == Mane5VisitPhase.Inactive) return;
            mane5RdTranslate.X = 0;
            mane5RdTranslate.Y = 0;
            if (!gracefulFade || mane5Phase == Mane5VisitPhase.FadingOut || ReducedMotionActive || IsDocked || !IsVisible || closing)
            {
                FinishMane5Visit(now, false);
                return;
            }
            // Immediately hand Rainbow Dash back to the real task/drag/touch state; only visitor overlay fades smoothly!
            mane5FrozenElapsedSec = Math.Max(0.0, (now - mane5StartedAtMs) / 1000.0);
            mane5FadeStartedAtMs = now;
            mane5Phase = Mane5VisitPhase.FadingOut;
            mane5Scheduler.RecordVisitEnded(mane5ActiveVisitor, now, Mane5VisitScheduler.ParseFrequency(settings.VisitorFrequency));
            UpdateRenderCadence();
        }

        private void FinishMane5Visit(long now, bool recordEnded)
        {
            Mane5Visitor endedVisitor = mane5ActiveVisitor;
            bool wasActive = mane5Phase == Mane5VisitPhase.Active;
            mane5Phase = Mane5VisitPhase.Inactive;
            mane5CurrentFrame = null;
            mane5RdTranslate.X = 0;
            mane5RdTranslate.Y = 0;
            if (mane5Overlay != null) mane5Overlay.Hide();
            if (mane5Art != null) mane5Art.ReleaseCachedFrames();
            if (recordEnded && wasActive)
                mane5Scheduler.RecordVisitEnded(endedVisitor, now, Mane5VisitScheduler.ParseFrequency(settings.VisitorFrequency));
            restIdle.Reset(now);
            PostponeIdleBehavior(now);
            if (!closing)
            {
                UpdateStatusText(lastSnapshot);
                PresentSprite(now);
                UpdateRenderCadence();
            }
        }

        private void SampleAutoMane5Visit(long now)
        {
            if (mane5Phase != Mane5VisitPhase.Inactive) return;
            bool eligible = CanAutoStartMane5Visit();
            Mane5VisitFrequency freq = Mane5VisitScheduler.ParseFrequency(settings.VisitorFrequency);
            Mane5VisitDecision decision = mane5Scheduler.Sample(now, eligible, settings.VisitorVisitsEnabled, freq, DateTime.Now.Hour, rest.SleepDelayMs);
            if (decision != null)
                StartMane5Visit(decision.Visitor, now, false);
        }

        private void AdvanceMane5Visit(long now)
        {
            if (mane5Phase == Mane5VisitPhase.Inactive || mane5Overlay == null) return;

            if (closing || !IsVisible || IsDocked || dockLeaving || focus.IsActive || ReducedMotionActive)
            {
                FinishMane5Visit(now, true);
                return;
            }

            if (mane5Phase == Mane5VisitPhase.FadingOut)
            {
                double u = Math.Max(0.0, Math.Min(1.0, (now - mane5FadeStartedAtMs) / (double)Mane5FadeOutDurationMs));
                if (u >= 1.0)
                {
                    FinishMane5Visit(now, false);
                    return;
                }
                Mane5VisitFrame fading = Mane5VisitTimeline.Evaluate(mane5ActiveVisitor, mane5FrozenElapsedSec, mane5ApproachFromRight);
                fading.FadeOpacity = 1.0 - u;
                fading.RdBubbleOpacity = 0.0;
                fading.VisitorBubbleOpacity *= (1.0 - u);
                mane5CurrentFrame = fading;
                mane5RdTranslate.X = 0;
                mane5RdTranslate.Y = 0;
                mane5Overlay.Render(fading, mane5Art, this, CurrentPetBounds(), settings.Scale, settings.CharacterLines && !focus.IsActive, ReducedMotionActive);
                return;
            }

            // Active visit: verify no real task or drag has taken over Rainbow Dash
            if (drag.IsPressed || shownState != "idle" || rest.Stage != RestStage.Awake || enhancedAction.Active || PatrolInProgress || PetTouchInProgress)
            {
                CancelMane5Visit(now, true);
                return;
            }

            double elapsed = Math.Max(0.0, (now - mane5StartedAtMs) / 1000.0);
            Mane5VisitFrame frame = Mane5VisitTimeline.Evaluate(mane5ActiveVisitor, elapsed, mane5ApproachFromRight);
            if (frame.Finished)
            {
                FinishMane5Visit(now, true);
                return;
            }

            mane5CurrentFrame = frame;
            double dxSign = mane5ApproachFromRight ? -1.0 : 1.0;
            mane5RdTranslate.X = dxSign * frame.RdDx * Mane5VisitLayout.WorldScale;
            mane5RdTranslate.Y = frame.RdDy * Mane5VisitLayout.WorldScale;

            mane5Overlay.Render(frame, mane5Art, this, CurrentPetBounds(), settings.Scale, settings.CharacterLines && !focus.IsActive, ReducedMotionActive);
        }

        private void SyncMane5VisitPlacement()
        {
            if (mane5Phase != Mane5VisitPhase.Inactive && mane5CurrentFrame != null && mane5Overlay != null)
                mane5Overlay.Render(mane5CurrentFrame, mane5Art, this, CurrentPetBounds(), settings.Scale, settings.CharacterLines && !focus.IsActive, ReducedMotionActive);
        }

        private bool TryGetMane5VisitRdFrame(long now, out BitmapSource source, out string family, out bool mirror)
        {
            source = null;
            family = null;
            mirror = false;
            if (mane5Phase != Mane5VisitPhase.Active || mane5CurrentFrame == null || mane5Art == null)
                return false;

            if (!String.IsNullOrEmpty(mane5CurrentFrame.RdPoseKey))
            {
                BitmapSource custom = mane5Art.GetRdPose(mane5CurrentFrame.RdPoseKey);
                if (custom != null)
                {
                    source = custom;
                    family = "visit:rd";
                    // Custom RD poses are authored facing LEFT; mirror=true flips to face RIGHT when visitor approaches from right!
                    mirror = mane5ApproachFromRight;
                    return true;
                }
            }

            // While visitor walks in or exits, keep RD cleanly in awake-idle facing the visitor!
            BitmapSource idle = restArt.Get("awake-idle", restIdle.Sample(now));
            if (idle == null) return false;
            source = idle;
            family = "rest:awake-idle";
            // rest/awake-idle raw faces RIGHT -> mirror=true faces LEFT (visitor from left), mirror=false faces RIGHT (visitor from right)!
            mirror = !mane5ApproachFromRight;
            return true;
        }

        private bool ChooseMane5ApproachSide()
        {
            Rect pet = CurrentPetBounds();
            IList<EdgeMonitor> monitors = GetEdgeMonitors();
            Rect work = monitors.Count > 0 && !monitors[0].WorkArea.IsEmpty ? monitors[0].WorkArea : SystemParameters.WorkArea;
            Point center = new Point(pet.Left + pet.Width * 0.5, pet.Top + pet.Height * 0.5);
            foreach (EdgeMonitor mon in monitors)
            {
                if (mon.Bounds.Contains(center))
                {
                    work = Rect.Intersect(mon.Bounds, mon.WorkArea);
                    break;
                }
            }
            return Mane5VisitLayout.ChooseApproachFromRight(pet, work, settings.Scale);
        }

        private Rect CurrentPetBounds()
        {
            double w = ActualWidth > 1 ? ActualWidth : BaseWidth * settings.Scale;
            double h = ActualHeight > 1 ? ActualHeight : NormalHeight * settings.Scale;
            double left = Double.IsNaN(Left) ? 0 : Left;
            double top = Double.IsNaN(Top) ? 0 : Top;
            return new Rect(left, top, w, h);
        }

        private MenuItem BuildMane5InviteMenu()
        {
            MenuItem submenu = new MenuItem { Header = "邀请小伙伴来串门" };

            MenuItem randomItem = new MenuItem { Header = "随机一位小伙伴" };
            randomItem.Click += delegate
            {
                UserIntervened();
                if (IsDocked) ExpandDock(false);
                StartMane5Visit(mane5Scheduler.PickManualRandom(), interactionClock.ElapsedMilliseconds, true);
            };
            submenu.Items.Add(randomItem);
            submenu.Items.Add(new Separator());

            Mane5Visitor[] list = {
                Mane5Visitor.Applejack, Mane5Visitor.PinkiePie, Mane5Visitor.Fluttershy,
                Mane5Visitor.TwilightSparkle, Mane5Visitor.Rarity
            };
            string[] labels = {
                "苹果嘉儿 · 抛递苹果酒",
                "碧琪 · 派对大炮与高蹄",
                "柔柔 · 两段式 Yay 加油",
                "紫悦 · 递送《无畏天马》",
                "珍奇 · 星光墨镜酷上 20%"
            };
            for (int i = 0; i < list.Length; i++)
            {
                Mane5Visitor v = list[i];
                MenuItem entry = new MenuItem { Header = labels[i] };
                entry.Click += delegate
                {
                    UserIntervened();
                    if (IsDocked) ExpandDock(false);
                    StartMane5Visit(v, interactionClock.ElapsedMilliseconds, true);
                };
                submenu.Items.Add(entry);
            }
            return submenu;
        }

        private void AddMane5BehaviorMenuItems(MenuItem parent)
        {
            MenuItem visitToggle = new MenuItem
            {
                Header = "待机时小伙伴偶尔串门",
                IsCheckable = true,
                IsChecked = settings.VisitorVisitsEnabled,
                ToolTip = "清醒待机或任务刚结束时，五位小伙伴偶尔从空余一侧来串门互动；来任务或拖动时立即让位。"
            };
            visitToggle.Click += delegate
            {
                settings.VisitorVisitsEnabled = visitToggle.IsChecked;
                if (!settings.VisitorVisitsEnabled) CancelMane5Visit(interactionClock.ElapsedMilliseconds, true);
                SaveSettings();
            };

            MenuItem freqMenu = new MenuItem { Header = "小伙伴串门频率" };
            string[][] freqs = {
                new string[] { "balanced", "适中（8～15 分钟，含任务彩蛋）" },
                new string[] { "rare", "稀缺惊喜（15～25 分钟）" },
                new string[] { "manual", "仅手动邀请" }
            };
            for (int i = 0; i < freqs.Length; i++)
            {
                string key = freqs[i][0];
                MenuItem entry = new MenuItem
                {
                    Header = freqs[i][1],
                    IsCheckable = true,
                    IsChecked = String.Equals(settings.VisitorFrequency ?? "balanced", key, StringComparison.OrdinalIgnoreCase),
                    Tag = key
                };
                entry.Click += delegate
                {
                    settings.VisitorFrequency = key;
                    foreach (object obj in freqMenu.Items)
                    {
                        MenuItem other = obj as MenuItem;
                        if (other != null) other.IsChecked = String.Equals(other.Tag as string, key, StringComparison.OrdinalIgnoreCase);
                    }
                    SaveSettings();
                };
                freqMenu.Items.Add(entry);
            }

            parent.SubmenuOpened += delegate
            {
                visitToggle.IsChecked = settings.VisitorVisitsEnabled;
                string cur = settings.VisitorFrequency ?? "balanced";
                foreach (object obj in freqMenu.Items)
                {
                    MenuItem other = obj as MenuItem;
                    if (other != null) other.IsChecked = String.Equals(other.Tag as string, cur, StringComparison.OrdinalIgnoreCase);
                }
            };

            parent.Items.Add(visitToggle);
            parent.Items.Add(freqMenu);
        }
    }
}
