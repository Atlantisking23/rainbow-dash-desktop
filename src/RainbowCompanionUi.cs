using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Shapes = System.Windows.Shapes;

namespace RainbowDashDesktop
{
    internal sealed partial class UiSettings
    {
        public bool SoundEffectsEnabled;
        public int BreakReminderMinutes = 60;
        public bool GreetingEnabled = true;
    }

    internal sealed partial class PetWindow
    {
        private sealed class CompanionParticle
        {
            public Shapes.Path Visual;
            public TranslateTransform Offset;
            public ScaleTransform Scale;
            public RotateTransform Rotate;
            public bool Active;
            public long StartedAtMs;
            public long DurationMs;
            public double OriginX;
            public double OriginY;
            public double DriftX;
            public double DriftY;
            public double SwayAmp;
            public double SwayFreq;
            public double Phase;
            public double SpinDeg;
            public double BaseScale;
        }

        private const int CompanionParticlePoolSize = 10;

        private static readonly Geometry StarParticleGeometry = CreateFrozenGeometry("M 0,-7 L 2,-2 L 7,0 L 2,2 L 0,7 L -2,2 L -7,0 L -2,-2 Z");
        private static readonly Geometry HeartParticleGeometry = CreateFrozenGeometry("M 0,5.2 C -4.6,1.8 -6.6,-1.6 -4.6,-4.2 C -3.0,-6.0 -0.9,-5.2 0,-3.2 C 0.9,-5.2 3.0,-6.0 4.6,-4.2 C 6.6,-1.6 4.6,1.8 0,5.2 Z");
        private static readonly Geometry BubbleParticleGeometry = CreateFrozenBubbleGeometry();
        private static readonly Geometry CloudPuffParticleGeometry = CreateFrozenGeometry("M -7,3 C -10,3 -11,-1 -8,-3 C -7,-7 -2,-8 1,-5 C 4,-8 9,-6 9,-2 C 12,-1 11,3 8,3 Z");

        private static readonly Brush[] BrohoofParticleBrushes = CreateFrozenPalette(new string[] {
            "#FFFFEA61", "#FF4BB8F5", "#FFFFFFFF", "#FFFF9B3D", "#FFF04D5A", "#FF9B6EF3"
        });
        private static readonly Brush[] HeartParticleBrushes = CreateFrozenPalette(new string[] {
            "#FFFF7AA8", "#FFFFA3C2", "#FFFF8C94", "#FFFFD1DC", "#FFFF6B9D"
        });
        private static readonly Brush[] CiderParticleBrushes = CreateFrozenPalette(new string[] {
            "#FFFFD666", "#FFFFB84D", "#FFFFF0A8", "#FFFFE082", "#FFF5A623"
        });
        private static readonly Brush[] ComplimentParticleBrushes = CreateFrozenPalette(new string[] {
            "#FFFFEA61", "#FF6DD6FF", "#FFFF9B3D", "#FF5CD679", "#FFF04D5A", "#FF9B6EF3"
        });
        private static readonly Brush[] MilestoneParticleBrushes = CreateFrozenPalette(new string[] {
            "#FFF04D5A", "#FFFF9B3D", "#FFFFEA61", "#FF5CD679", "#FF4BB8F5", "#FF9B6EF3", "#FFFFFFFF"
        });
        private static readonly Brush[] CloudPuffParticleBrushes = CreateFrozenPalette(new string[] {
            "#F2FFFFFF", "#E6EEF8FF", "#EEFFFFFF", "#DCE6F4FF"
        });
        private static readonly Brush CloudPuffStrokeBrush = Brush("#99C4E4F8");
        private static readonly Brush BubbleStrokeBrush = Brush("#DDFFF8DC");
        private static readonly Brush ParticleSoftStrokeBrush = Brush("#88FFFFFF");

        private readonly GreetingScheduler greetingScheduler = new GreetingScheduler();
        private readonly TaskRitualTracker taskRituals = new TaskRitualTracker();
        private readonly HeadPetTracker headPetTracker = new HeadPetTracker();
        private readonly BreakReminderController breakReminder = new BreakReminderController();
        private readonly FocusSprintController focusSprint = new FocusSprintController();
        private readonly PetSoundPlayer soundPlayer = new PetSoundPlayer();
        private readonly Random companionParticleRng = new Random();

        private CompanionMemoryStore companionStore;
        private CompanionMemory companionMemory;
        private Window companionSummaryWindow;
        private TextBlock companionSummaryBody;
        private CompanionParticle[] companionParticles;
        private RainbowCue pendingReturnGreetingCue;

        private static Geometry CreateFrozenGeometry(string pathData)
        {
            Geometry geometry = Geometry.Parse(pathData);
            if (geometry.CanFreeze && !geometry.IsFrozen) geometry.Freeze();
            return geometry;
        }

        private static Geometry CreateFrozenBubbleGeometry()
        {
            EllipseGeometry bubble = new EllipseGeometry(new Point(0, 0), 4.6, 4.6);
            bubble.Freeze();
            return bubble;
        }

        private static Brush[] CreateFrozenPalette(string[] colors)
        {
            Brush[] brushes = new Brush[colors.Length];
            for (int i = 0; i < colors.Length; i++)
                brushes[i] = Brush(colors[i]);
            return brushes;
        }

        private void InitializeCompanionUi()
        {
            bool persistenceEnabled = !demo && !smokeTest && previewPath == null;
            string memoryPath = Path.Combine(App.UserDirectory, "companion.json");
            companionStore = new CompanionMemoryStore(memoryPath, persistenceEnabled);
            companionMemory = companionStore.Load(DateTime.Now);

            companionParticles = new CompanionParticle[CompanionParticlePoolSize];
            for (int i = 0; i < CompanionParticlePoolSize; i++)
            {
                ScaleTransform scale = new ScaleTransform(1.0, 1.0);
                RotateTransform rotate = new RotateTransform(0.0);
                TranslateTransform offset = new TranslateTransform(0.0, 0.0);
                TransformGroup group = new TransformGroup();
                group.Children.Add(scale);
                group.Children.Add(rotate);
                group.Children.Add(offset);

                Shapes.Path visual = new Shapes.Path
                {
                    Data = StarParticleGeometry,
                    Fill = BrohoofParticleBrushes[0],
                    Stroke = ParticleSoftStrokeBrush,
                    StrokeThickness = 0.7,
                    StrokeLineJoin = PenLineJoin.Round,
                    RenderTransform = group,
                    IsHitTestVisible = false,
                    Visibility = Visibility.Collapsed,
                    Opacity = 0
                };

                companionParticles[i] = new CompanionParticle
                {
                    Visual = visual,
                    Offset = offset,
                    Scale = scale,
                    Rotate = rotate,
                    BaseScale = 1.0
                };

                if (burstCanvas != null)
                    burstCanvas.Children.Add(visual);
            }
        }

        private void DisposeCompanionUi()
        {
            CloseCompanionSummary();
            SaveCompanionMemory();
            soundPlayer.Dispose();
        }

        private void SaveCompanionMemory()
        {
            if (companionStore == null || companionMemory == null || !companionStore.PersistenceEnabled)
                return;
            Exception saveError;
            if (!companionStore.TrySave(companionMemory, out saveError) && saveError != null)
                App.Log("Save companion", saveError);
        }

        private void PlayCompanionSound(CompanionSoundCue cue)
        {
            bool muted = focus.IsActive || demo || smokeTest || previewPath != null || closing;
            soundPlayer.Play(cue, settings.SoundEffectsEnabled, muted);
        }

        private void TriggerCustomRainbowCue(RainbowCue cue, string customText, long now)
        {
            if (cue == RainbowCue.None || !settings.CharacterLines || IsDocked || focus.IsActive) return;
            if (rainbowBubble.TriggerCustom(cue, customText, now, settings.CharacterLines))
            {
                AdvanceRainbowEffects(now);
                UpdateRenderCadence();
            }
        }

        private void TriggerExplicitCompanionCue(RainbowCue cue, long now)
        {
            if (cue == RainbowCue.None || !settings.CharacterLines || IsDocked || focus.IsActive) return;
            RainbowLineSpec spec = RainbowLineCatalog.Get(cue);
            if (spec != null &&
                rainbowBubble.ActiveCue != RainbowCue.None &&
                rainbowBubble.Priority > spec.Priority &&
                now >= rainbowBubble.ShownAtMs + RainbowBubbleController.GlobalCooldownMs)
            {
                rainbowBubble.Clear();
            }
            TriggerRainbowCue(cue, now);
        }

        private void ObserveCompanionSnapshot(PetSnapshot snapshot, long now)
        {
            if (snapshot == null) return;

            List<ProviderTaskEvent> terminalEvents = new List<ProviderTaskEvent>(3);
            if (snapshot.CodexTerminalEvent != null) terminalEvents.Add(snapshot.CodexTerminalEvent);
            if (snapshot.GeminiTerminalEvent != null) terminalEvents.Add(snapshot.GeminiTerminalEvent);
            if (snapshot.DeepSeekTerminalEvent != null) terminalEvents.Add(snapshot.DeepSeekTerminalEvent);
            if (terminalEvents.Count > 1)
            {
                terminalEvents.Sort(delegate(ProviderTaskEvent a, ProviderTaskEvent b)
                {
                    return a.OccurredUtc.CompareTo(b.OccurredUtc);
                });
            }
            for (int i = 0; i < terminalEvents.Count; i++)
                ObserveProviderTerminalEvent(terminalEvents[i], now);
            if (terminalEvents.Count == 0 && snapshot.LatestTerminalEvent != null)
                ObserveProviderTerminalEvent(snapshot.LatestTerminalEvent, now);

            RainbowCue midTask = taskRituals.ObserveActiveTasks(snapshot.ActiveTasks, snapshot.OldestActiveStartedUtc, DateTime.UtcNow, now);
            if (midTask != RainbowCue.None)
                TriggerRainbowCue(midTask, now);

            RainbowCue quotaCue = taskRituals.ObserveQuota(snapshot.FiveHourRemaining, now);
            if (quotaCue != RainbowCue.None)
                TriggerRainbowCue(quotaCue, now);
        }

        private void ObserveProviderTerminalEvent(ProviderTaskEvent ev, long now)
        {
            if (ev == null) return;
            CompanionProvider provider = TaskRitualTracker.ParseProvider(ev.Provider);
            TaskRitualReaction reaction = taskRituals.ObserveTerminalEvent(provider, ev.State, ev.Key, ev.DurationSeconds, now);
            if (!reaction.IsNewEvent) return;

            if (reaction.IsCompleted)
            {
                List<CompanionMilestone> unlocked = companionMemory != null
                    ? companionMemory.RecordTaskCompleted(reaction.Provider, reaction.DurationSeconds, DateTime.Now)
                    : new List<CompanionMilestone>();
                SaveCompanionMemory();
                UpdateCompanionSummary();
                ObserveMane5TaskOutcome(true, reaction.DurationSeconds >= 60, false, now);

                if (unlocked.Count > 0)
                {
                    CelebrateMilestone(unlocked[0], now);
                }
                else
                {
                    TriggerRainbowCue(reaction.Cue, now);
                    if (reaction.TriggerRainboom && settings.SpeedEffects && !ReducedMotionActive)
                    {
                        sprintDynamics.TriggerRainboom(now);
                        AdvanceRainbowEffects(now);
                        UpdateRenderCadence();
                    }
                    PlayCompanionSound(reaction.Sound);
                }
            }
            else if (reaction.IsInterrupted)
            {
                ObserveMane5TaskOutcome(false, false, true, now);
                RainbowCue cue = reaction.ConsecutiveFailures >= 2
                    ? RainbowCue.LoyaltyComfort
                    : (shownState == "working" ? RainbowCue.EggheadCaught : reaction.Cue);
                TriggerRainbowCue(cue, now);
            }
        }

        private void CelebrateMilestone(CompanionMilestone milestone, long now, bool playAction = true)
        {
            if (milestone == null) return;
            string line = String.Format(CultureInfo.InvariantCulture, "解锁新勋章「{0}」！咱俩真是绝佳搭档！", milestone.Title);
            EmitCompanionParticles(CompanionParticleKind.MilestoneRainbow, now);
            if (settings.SpeedEffects && !ReducedMotionActive)
                sprintDynamics.TriggerRainboom(now);
            if (playAction)
            {
                string celebrateAction = enhancedArt.Has("salute") ? "salute" : (enhancedArt.Has("proud") ? "proud" : null);
                if (celebrateAction != null && (shownState == "idle" || shownState == "completed") &&
                    (rest.Stage == RestStage.Awake || rest.Stage == RestStage.Waking) && !ReduceMotionEnabled &&
                    !IsDocked && !focus.IsActive)
                {
                    StartEnhancedAction(celebrateAction, false);
                    PostponeIdleBehavior(now);
                }
            }
            PlayCompanionSound(CompanionSoundCue.Rainboom);
            TriggerCustomRainbowCue(RainbowCue.MilestoneUnlocked, line, now);
            AdvanceRainbowEffects(now);
            UpdateRenderCadence();
        }

        private bool TryHandleBrohoofClick(long now)
        {
            if (!CanHandlePetTouch() || !taskRituals.TryConsumeBrohoof(now)) return false;
            PerformBrohoof(now);
            return true;
        }

        private void PerformBrohoof(long now)
        {
            taskRituals.TryConsumeBrohoof(now);
            List<CompanionMilestone> unlocked = companionMemory != null
                ? companionMemory.RecordBrohoof(DateTime.Now)
                : new List<CompanionMilestone>();
            SaveCompanionMemory();
            UpdateCompanionSummary();

            if (unlocked.Count > 0)
            {
                CelebrateMilestone(unlocked[0], now, false);
            }
            else
            {
                EmitCompanionParticles(CompanionParticleKind.BrohoofSparkles, now);
                PlayCompanionSound(CompanionSoundCue.Brohoof);
                TriggerExplicitCompanionCue(RainbowCue.Brohoof, now);
            }

            string brohoofAction = enhancedArt.Has("brohoof") ? "brohoof"
                : (enhancedArt.Has("salute") ? "salute" : (enhancedArt.Has("proud") ? "proud" : null));
            if (brohoofAction != null && (rest.Stage == RestStage.Awake || rest.Stage == RestStage.Waking) &&
                !ReduceMotionEnabled && !IsDocked && !focus.IsActive)
            {
                StartEnhancedAction(brohoofAction, false);
                PostponeIdleBehavior(now);
            }

            AdvanceRainbowEffects(now);
            UpdateRenderCadence();
        }

        private void PerformAppleCider(long now)
        {
            if (companionMemory != null)
            {
                companionMemory.RecordCider(DateTime.Now);
                SaveCompanionMemory();
                UpdateCompanionSummary();
            }

            EmitCompanionParticles(CompanionParticleKind.CiderBubbles, now);
            if ((rest.Stage == RestStage.Awake || rest.Stage == RestStage.Waking) && !ReduceMotionEnabled &&
                !IsDocked && !focus.IsActive && enhancedArt.Has("cider"))
            {
                StartEnhancedAction("cider", false);
                PostponeIdleBehavior(now);
            }
            PlayCompanionSound(CompanionSoundCue.Petting);
            TriggerExplicitCompanionCue(RainbowCue.AppleCider, now);
            AdvanceRainbowEffects(now);
            UpdateRenderCadence();
        }

        private void PerformComplimentCool(long now)
        {
            if (companionMemory != null)
            {
                companionMemory.RecordCompliment(DateTime.Now);
                SaveCompanionMemory();
                UpdateCompanionSummary();
            }

            EmitCompanionParticles(CompanionParticleKind.ComplimentStars, now);
            string coolAction = enhancedArt.Has("salute") ? "salute" : (enhancedArt.Has("proud") ? "proud" : null);
            if (coolAction != null && (rest.Stage == RestStage.Awake || rest.Stage == RestStage.Waking) &&
                !ReduceMotionEnabled && !IsDocked && !focus.IsActive)
            {
                StartEnhancedAction(coolAction, false);
                PostponeIdleBehavior(now);
            }

            PlayCompanionSound(CompanionSoundCue.TaskCompleted);
            TriggerExplicitCompanionCue(RainbowCue.ComplimentCool, now);
            AdvanceRainbowEffects(now);
            UpdateRenderCadence();
        }

        private void ObserveHeadPetting(Point windowPoint, long now)
        {
            bool eligible = !demo && !smokeTest && !drag.IsPressed && !edgePressed && !IsDocked && !focus.IsActive &&
                !MenuIsOpen() && rest.Stage == RestStage.Awake && !PatrolInProgress && !Mane5VisitInProgress && !ReducedMotionActive &&
                (shownState == "idle" || shownState == "working") && petTouchPoseFamily != null;
            if (!eligible)
            {
                headPetTracker.Reset();
                return;
            }
            if (spritePresenter.IsTransitioning)
                return;

            bool overHead = false;
            if (ImageContains(spriteImage, windowPoint) && spriteImage.ActualWidth >= 1 && spriteImage.ActualHeight >= 1)
            {
                try
                {
                    GeneralTransform inverse = spriteImage.TransformToAncestor(this).Inverse;
                    if (inverse != null)
                    {
                        Point local = inverse.Transform(windowPoint);
                        Point normalized = new Point(local.X / spriteImage.ActualWidth, local.Y / spriteImage.ActualHeight);
                        PetTouchPart part = PetTouchRegions.Classify(petTouchPoseFamily, spriteAppearance.Profile(petTouchPoseFamily), petTouchPoseMirror, normalized);
                        overHead = part == PetTouchPart.Head;
                    }
                }
                catch (InvalidOperationException)
                {
                    overHead = false;
                }
            }

            if (!headPetTracker.Sample(overHead, windowPoint.X, windowPoint.Y, now)) return;

            EmitCompanionParticles(CompanionParticleKind.PettingHearts, now);
            TriggerRainbowCue(RainbowCue.HeadPetTsundere, now);
            PlayCompanionSound(CompanionSoundCue.Petting);

            bool blockingEnhancedAction = enhancedAction.Active && !IsAmbientEnhancedAction(enhancedAction.Name);
            if (!PetTouchInProgress && !blockingEnhancedAction && CanAnimatePetTouch())
            {
                if (shownState == "idle" && restArt.Has("awake-idle"))
                    BeginPetTouch(PetTouchReaction.AwakeBlink, now);
                else if (shownState == "working" && playback.VisualState == "working" && playback.CanStartQuietOverlay(now))
                    BeginPetTouch(PetTouchReaction.ReadingBlink, now);
            }

            if (companionMemory != null)
            {
                List<CompanionMilestone> unlocked = companionMemory.RecordHeadPet(DateTime.Now);
                SaveCompanionMemory();
                UpdateCompanionSummary();
                if (unlocked.Count > 0)
                    CelebrateMilestone(unlocked[0], now);
            }

            AdvanceRainbowEffects(now);
            UpdateRenderCadence();
        }

        private void PlayDragReleaseSettle()
        {
            if (closing || !IsVisible || ReduceMotionEnabled || IsDocked || PatrolInProgress) return;
            if (spriteTransformGroup != null && !Object.ReferenceEquals(spriteImage.RenderTransform, spriteTransformGroup))
                spriteImage.RenderTransform = spriteTransformGroup;
            patrolLift.BeginAnimation(TranslateTransform.YProperty, null);
            patrolLift.Y = 0;
            DoubleAnimation settle = new DoubleAnimation(-6.0, 0.0, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
            settle.Completed += delegate { patrolLift.BeginAnimation(TranslateTransform.YProperty, null); };
            patrolLift.BeginAnimation(TranslateTransform.YProperty, settle);
        }

        private void OnCompanionInputSample(uint idleMs, uint inputGap, bool returned, long now)
        {
            DateTime localNow = DateTime.Now;

            if (returned)
            {
                RainbowCue returnCue;
                if (greetingScheduler.TryReturnGreeting(inputGap, localNow, now, settings.GreetingEnabled, out returnCue))
                {
                    if (now >= nextPetGreeting && CanGreetPetReturn())
                        pendingReturnGreetingCue = returnCue;
                    else if (IsVisible && !IsDocked && !focus.IsActive && !drag.IsPressed && !MenuIsOpen() && rest.Stage == RestStage.Awake)
                        TriggerRainbowCue(returnCue, now);
                }
            }

            bool suppressBreak = focus.IsActive || IsDocked || drag.IsPressed || rest.Stage != RestStage.Awake || MenuIsOpen();
            int elapsedMinutes = breakReminder.Sample(idleMs, now, settings.BreakReminderMinutes, suppressBreak);
            if (elapsedMinutes > 0)
            {
                TriggerCustomRainbowCue(
                    RainbowCue.BreakReminder,
                    String.Format(CultureInfo.InvariantCulture, "已经连飞 {0} 分钟啦，站起来伸展翅膀喝口水吧！", elapsedMinutes),
                    now);
            }

            bool quietIdleEligible = IsVisible && settings.GreetingEnabled && settings.CharacterLines &&
                !focus.IsActive && !IsDocked && !drag.IsPressed && !PatrolInProgress &&
                rest.Stage == RestStage.Awake && shownState == "idle" &&
                EffectiveRestPreview == null && manualState == null && !MenuIsOpen();
            if (quietIdleEligible)
            {
                RainbowCue periodCue;
                if (greetingScheduler.TryPeriodGreeting(localNow, now, settings.GreetingEnabled, true, out periodCue))
                    TriggerRainbowCue(periodCue, now);
            }
        }

        private void StartFocusSprint(int minutes)
        {
            long now = interactionClock.ElapsedMilliseconds;
            UserIntervened();
            if (IsDocked) ExpandDock(false);
            focusSprint.Start(minutes, now);
            TriggerExplicitCompanionCue(RainbowCue.FocusSprintStart, now);
            UpdateStatusText(lastSnapshot);
            AdvanceRainbowEffects(now);
            UpdateRenderCadence();
        }

        private void CancelFocusSprint()
        {
            if (!focusSprint.IsRunning) return;
            focusSprint.Cancel();
            UpdateStatusText(lastSnapshot);
            UpdateRenderCadence();
        }

        private void AdvanceFocusSprint(long now)
        {
            if (!focusSprint.Advance(now)) return;
            List<CompanionMilestone> unlocked = companionMemory != null
                ? companionMemory.RecordFocusSprint(DateTime.Now)
                : new List<CompanionMilestone>();
            SaveCompanionMemory();
            UpdateCompanionSummary();
            ObserveMane5TaskOutcome(true, true, false, now);

            if (settings.SpeedEffects && !ReducedMotionActive)
                sprintDynamics.TriggerRainboom(now);
            EmitCompanionParticles(CompanionParticleKind.MilestoneRainbow, now);
            PlayCompanionSound(CompanionSoundCue.FocusSprintDone);

            if (unlocked.Count > 0)
            {
                TriggerCustomRainbowCue(
                    RainbowCue.MilestoneUnlocked,
                    String.Format(CultureInfo.InvariantCulture, "解锁新勋章「{0}」！专注冲刺完美收官！", unlocked[0].Title),
                    now);
            }
            else
            {
                TriggerExplicitCompanionCue(RainbowCue.FocusSprintComplete, now);
            }

            UpdateStatusText(lastSnapshot);
            AdvanceRainbowEffects(now);
            UpdateRenderCadence();
        }

        private void EmitCompanionParticles(CompanionParticleKind kind, long now)
        {
            if (kind == CompanionParticleKind.None || companionParticles == null ||
                ReduceMotionEnabled || ReducedMotionActive || IsDocked || dockLeaving || focus.IsActive)
                return;

            int count = kind == CompanionParticleKind.PettingHearts ? 7
                : kind == CompanionParticleKind.CloudPuffs ? 6
                : CompanionParticlePoolSize;
            Brush[] palette;
            switch (kind)
            {
                case CompanionParticleKind.BrohoofSparkles:
                    palette = BrohoofParticleBrushes;
                    break;
                case CompanionParticleKind.PettingHearts:
                    palette = HeartParticleBrushes;
                    break;
                case CompanionParticleKind.CiderBubbles:
                    palette = CiderParticleBrushes;
                    break;
                case CompanionParticleKind.ComplimentStars:
                    palette = ComplimentParticleBrushes;
                    break;
                case CompanionParticleKind.MilestoneRainbow:
                    palette = MilestoneParticleBrushes;
                    break;
                case CompanionParticleKind.CloudPuffs:
                    palette = CloudPuffParticleBrushes;
                    break;
                default:
                    return;
            }

            for (int i = 0; i < companionParticles.Length; i++)
            {
                CompanionParticle p = companionParticles[i];
                if (i >= count)
                {
                    p.Active = false;
                    p.Visual.Visibility = Visibility.Collapsed;
                    p.Visual.Opacity = 0;
                    continue;
                }

                Geometry shape;
                Brush stroke = ParticleSoftStrokeBrush;
                double originX;
                double originY;
                double driftX;
                double driftY;
                double swayAmp;
                double spinDeg;
                double baseScale;

                if (kind == CompanionParticleKind.PettingHearts)
                {
                    shape = HeartParticleGeometry;
                    originX = 108.0 + companionParticleRng.NextDouble() * 68.0;
                    originY = 70.0 + companionParticleRng.NextDouble() * 34.0;
                    driftX = (companionParticleRng.NextDouble() - 0.5) * 24.0;
                    driftY = -(30.0 + companionParticleRng.NextDouble() * 26.0);
                    swayAmp = 4.5 + companionParticleRng.NextDouble() * 4.5;
                    spinDeg = (companionParticleRng.NextDouble() - 0.5) * 24.0;
                    baseScale = 0.85 + companionParticleRng.NextDouble() * 0.35;
                }
                else if (kind == CompanionParticleKind.CiderBubbles)
                {
                    shape = BubbleParticleGeometry;
                    stroke = BubbleStrokeBrush;
                    originX = 102.0 + companionParticleRng.NextDouble() * 76.0;
                    originY = 92.0 + companionParticleRng.NextDouble() * 46.0;
                    driftX = (companionParticleRng.NextDouble() - 0.5) * 20.0;
                    driftY = -(38.0 + companionParticleRng.NextDouble() * 32.0);
                    swayAmp = 5.0 + companionParticleRng.NextDouble() * 5.0;
                    spinDeg = 0.0;
                    baseScale = 0.70 + companionParticleRng.NextDouble() * 0.55;
                }
                else if (kind == CompanionParticleKind.MilestoneRainbow)
                {
                    shape = (i % 3 == 0) ? HeartParticleGeometry : StarParticleGeometry;
                    originX = 88.0 + companionParticleRng.NextDouble() * 104.0;
                    originY = 66.0 + companionParticleRng.NextDouble() * 64.0;
                    driftX = (companionParticleRng.NextDouble() - 0.5) * 56.0;
                    driftY = -(34.0 + companionParticleRng.NextDouble() * 34.0);
                    swayAmp = 4.0 + companionParticleRng.NextDouble() * 4.5;
                    spinDeg = (companionParticleRng.NextDouble() - 0.5) * 110.0;
                    baseScale = 0.85 + companionParticleRng.NextDouble() * 0.45;
                }
                else if (kind == CompanionParticleKind.CloudPuffs)
                {
                    shape = CloudPuffParticleGeometry;
                    stroke = CloudPuffStrokeBrush;
                    originX = 166.0 + companionParticleRng.NextDouble() * 32.0;
                    originY = 148.0 + companionParticleRng.NextDouble() * 28.0;
                    driftX = 32.0 + companionParticleRng.NextDouble() * 34.0;
                    driftY = -(10.0 + companionParticleRng.NextDouble() * 24.0);
                    swayAmp = 2.5 + companionParticleRng.NextDouble() * 3.0;
                    spinDeg = (companionParticleRng.NextDouble() - 0.5) * 20.0;
                    baseScale = 0.85 + companionParticleRng.NextDouble() * 0.55;
                }
                else if (kind == CompanionParticleKind.BrohoofSparkles)
                {
                    shape = StarParticleGeometry;
                    double angle = -Math.PI * 0.92 + companionParticleRng.NextDouble() * Math.PI * 1.45;
                    double speed = 26.0 + companionParticleRng.NextDouble() * 34.0;
                    originX = 48.0 + companionParticleRng.NextDouble() * 28.0;
                    originY = 104.0 + companionParticleRng.NextDouble() * 30.0;
                    driftX = Math.Cos(angle) * speed - 8.0;
                    driftY = Math.Sin(angle) * speed - 12.0;
                    swayAmp = 2.0 + companionParticleRng.NextDouble() * 3.0;
                    spinDeg = (companionParticleRng.NextDouble() - 0.5) * 140.0;
                    baseScale = 0.85 + companionParticleRng.NextDouble() * 0.50;
                }
                else
                {
                    shape = StarParticleGeometry;
                    originX = 94.0 + companionParticleRng.NextDouble() * 92.0;
                    originY = 74.0 + companionParticleRng.NextDouble() * 56.0;
                    driftX = (companionParticleRng.NextDouble() - 0.5) * 44.0;
                    driftY = -(32.0 + companionParticleRng.NextDouble() * 30.0);
                    swayAmp = 3.5 + companionParticleRng.NextDouble() * 4.0;
                    spinDeg = (companionParticleRng.NextDouble() - 0.5) * 90.0;
                    baseScale = 0.80 + companionParticleRng.NextDouble() * 0.45;
                }

                p.Visual.Data = shape;
                p.Visual.Fill = palette[i % palette.Length];
                p.Visual.Stroke = stroke;
                p.Active = true;
                long baseDelay = kind == CompanionParticleKind.BrohoofSparkles ? 360L : 0L;
                p.StartedAtMs = now + baseDelay + i * 24L;
                p.DurationMs = 750L + (long)companionParticleRng.Next(0, 351);
                p.OriginX = originX;
                p.OriginY = originY;
                p.DriftX = driftX;
                p.DriftY = driftY;
                p.SwayAmp = swayAmp;
                p.SwayFreq = 0.9 + companionParticleRng.NextDouble() * 0.6;
                p.Phase = companionParticleRng.NextDouble() * Math.PI * 2.0;
                p.SpinDeg = spinDeg;
                p.BaseScale = baseScale;
            }
        }

        private bool AdvanceCompanionParticles(long now, bool reduced)
        {
            if (companionParticles == null) return false;
            if (reduced)
            {
                ClearCompanionParticles();
                return false;
            }

            bool anyActive = false;
            for (int i = 0; i < companionParticles.Length; i++)
            {
                CompanionParticle p = companionParticles[i];
                if (!p.Active)
                {
                    if (p.Visual.Visibility != Visibility.Collapsed)
                        p.Visual.Visibility = Visibility.Collapsed;
                    continue;
                }

                long age = now - p.StartedAtMs;
                if (age < 0)
                {
                    p.Visual.Visibility = Visibility.Collapsed;
                    anyActive = true;
                    continue;
                }

                if (age >= p.DurationMs)
                {
                    p.Active = false;
                    p.Visual.Visibility = Visibility.Collapsed;
                    p.Visual.Opacity = 0;
                    continue;
                }

                double t = (double)age / p.DurationMs;
                double easeOut = 1.0 - (1.0 - t) * (1.0 - t);
                double x = p.OriginX + p.DriftX * easeOut + Math.Sin(t * Math.PI * 2.0 * p.SwayFreq + p.Phase) * p.SwayAmp;
                double y = p.OriginY + p.DriftY * easeOut;
                double scale = p.BaseScale * (t < 0.2 ? 0.65 + 0.35 * (t / 0.2) : 1.0 - 0.25 * ((t - 0.2) / 0.8));
                double opacity = t < 0.14
                    ? 0.45 + 0.55 * (t / 0.14)
                    : t < 0.62
                        ? 1.0
                        : Math.Max(0.0, 1.0 - (t - 0.62) / 0.38);

                p.Offset.X = x;
                p.Offset.Y = y;
                p.Scale.ScaleX = scale;
                p.Scale.ScaleY = scale;
                p.Rotate.Angle = p.SpinDeg * t;
                p.Visual.Opacity = opacity;
                p.Visual.Visibility = Visibility.Visible;
                anyActive = true;
            }
            return anyActive;
        }

        private void ClearCompanionParticles()
        {
            if (companionParticles == null) return;
            for (int i = 0; i < companionParticles.Length; i++)
            {
                CompanionParticle p = companionParticles[i];
                p.Active = false;
                p.Visual.Visibility = Visibility.Collapsed;
                p.Visual.Opacity = 0;
            }
        }

        private MenuItem BuildCompanionInteractMenu()
        {
            MenuItem submenu = new MenuItem { Header = "和云宝互动" };

            MenuItem brohoof = new MenuItem { Header = "和云宝碰蹄" };
            brohoof.Click += delegate
            {
                UserIntervened();
                if (IsDocked) ExpandDock(false);
                PerformBrohoof(interactionClock.ElapsedMilliseconds);
            };

            MenuItem cider = new MenuItem { Header = "递一杯苹果酒" };
            cider.Click += delegate
            {
                UserIntervened();
                if (IsDocked) ExpandDock(false);
                PerformAppleCider(interactionClock.ElapsedMilliseconds);
            };

            MenuItem compliment = new MenuItem { Header = "夸她“酷上 20%”" };
            compliment.Click += delegate
            {
                UserIntervened();
                if (IsDocked) ExpandDock(false);
                PerformComplimentCool(interactionClock.ElapsedMilliseconds);
            };

            submenu.Items.Add(brohoof);
            submenu.Items.Add(cider);
            submenu.Items.Add(compliment);
            return submenu;
        }

        private MenuItem BuildFocusSprintMenu()
        {
            MenuItem submenu = new MenuItem { Header = "专注冲刺（番茄钟）" };

            int[] durations = new int[] { 15, 25, 45 };
            for (int i = 0; i < durations.Length; i++)
            {
                int minutes = durations[i];
                MenuItem entry = new MenuItem
                {
                    Header = String.Format(CultureInfo.InvariantCulture, "开始 {0} 分钟冲刺", minutes),
                    Tag = minutes
                };
                entry.Click += delegate { StartFocusSprint(minutes); };
                submenu.Items.Add(entry);
            }

            submenu.Items.Add(new Separator());

            MenuItem cancel = new MenuItem { Header = "结束当前冲刺", IsEnabled = focusSprint.IsRunning };
            cancel.Click += delegate { CancelFocusSprint(); };
            submenu.Items.Add(cancel);

            submenu.SubmenuOpened += delegate { cancel.IsEnabled = focusSprint.IsRunning; };
            return submenu;
        }

        private MenuItem BuildCompanionSummaryMenuItem()
        {
            MenuItem item = new MenuItem { Header = "查看今日陪伴与战报" };
            item.Click += delegate { OpenCompanionSummary(); };
            return item;
        }

        private void AddCompanionCareMenuItems(MenuItem parent)
        {
            MenuItem breakMenu = new MenuItem { Header = "久坐与休息提醒" };
            int[] intervals = new int[] { 45, 60, 90, 0 };
            for (int i = 0; i < intervals.Length; i++)
            {
                int minutes = intervals[i];
                MenuItem entry = new MenuItem
                {
                    Header = minutes == 0 ? "关闭" : String.Format(CultureInfo.InvariantCulture, "{0} 分钟", minutes),
                    IsCheckable = true,
                    IsChecked = settings.BreakReminderMinutes == minutes,
                    Tag = minutes
                };
                entry.Click += delegate
                {
                    settings.BreakReminderMinutes = minutes;
                    breakReminder.Reset();
                    foreach (object obj in breakMenu.Items)
                    {
                        MenuItem other = obj as MenuItem;
                        if (other != null && other.Tag is int) other.IsChecked = (int)other.Tag == minutes;
                    }
                    SaveSettings();
                };
                breakMenu.Items.Add(entry);
            }

            MenuItem greetingItem = new MenuItem
            {
                Header = "时段问候与回来打招呼",
                IsCheckable = true,
                IsChecked = settings.GreetingEnabled
            };
            greetingItem.Click += delegate
            {
                settings.GreetingEnabled = greetingItem.IsChecked;
                SaveSettings();
            };

            MenuItem soundItem = new MenuItem
            {
                Header = "轻柔互动音效",
                IsCheckable = true,
                IsChecked = settings.SoundEffectsEnabled
            };
            soundItem.Click += delegate
            {
                settings.SoundEffectsEnabled = soundItem.IsChecked;
                SaveSettings();
            };

            MenuItem testSound = new MenuItem { Header = "试听轻柔提示音" };
            testSound.Click += delegate
            {
                bool muted = focus.IsActive || demo || smokeTest || previewPath != null || closing;
                soundPlayer.Play(CompanionSoundCue.Brohoof, true, muted);
            };

            parent.SubmenuOpened += delegate
            {
                foreach (object obj in breakMenu.Items)
                {
                    MenuItem other = obj as MenuItem;
                    if (other != null && other.Tag is int) other.IsChecked = (int)other.Tag == settings.BreakReminderMinutes;
                }
                greetingItem.IsChecked = settings.GreetingEnabled;
                soundItem.IsChecked = settings.SoundEffectsEnabled;
            };

            parent.Items.Add(breakMenu);
            parent.Items.Add(greetingItem);
            parent.Items.Add(soundItem);
            parent.Items.Add(testSound);
        }

        private void OpenCompanionSummary()
        {
            if (companionSummaryWindow != null)
            {
                UpdateCompanionSummary();
                companionSummaryWindow.Activate();
                return;
            }

            StackPanel outer = new StackPanel();
            outer.Children.Add(new Shapes.Rectangle
            {
                Height = 4,
                Fill = RainbowBrush(),
                HorizontalAlignment = HorizontalAlignment.Stretch
            });

            companionSummaryBody = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22
            };

            Button brohoofButton = new Button
            {
                Content = "和云宝碰蹄",
                MinWidth = 96,
                Padding = new Thickness(9, 4, 9, 4)
            };
            brohoofButton.Click += delegate
            {
                UserIntervened();
                if (IsDocked) ExpandDock(false);
                PerformBrohoof(interactionClock.ElapsedMilliseconds);
            };

            Button closeButton = new Button
            {
                Content = "关闭",
                MinWidth = 70,
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(8, 0, 0, 0)
            };
            closeButton.Click += delegate { CloseCompanionSummary(); };

            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0)
            };
            buttons.Children.Add(brohoofButton);
            buttons.Children.Add(closeButton);

            StackPanel content = new StackPanel { Margin = new Thickness(22, 18, 22, 20) };
            content.Children.Add(companionSummaryBody);
            content.Children.Add(buttons);
            outer.Children.Add(content);

            Window panel = new Window
            {
                Title = "云宝 · 今日陪伴与战报",
                Width = 560,
                FontFamily = FontFamily,
                FontSize = 14,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ShowInTaskbar = false,
                Content = outer
            };
            panel.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                panel.Close();
            };
            panel.Closed += delegate
            {
                companionSummaryWindow = null;
                companionSummaryBody = null;
            };
            companionSummaryWindow = panel;
            UpdateCompanionSummary();
            panel.Show();
            panel.Activate();
            brohoofButton.Focus();
        }

        private void UpdateCompanionSummary()
        {
            if (companionSummaryBody == null) return;
            DateTime localNow = DateTime.Now;
            if (companionMemory == null)
            {
                companionMemory = new CompanionMemory();
                companionMemory.Sanitize(localNow);
            }
            else
            {
                companionMemory.EnsureToday(localNow);
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "相伴第 {0} 天（累计活跃 {1} 天）\n\n",
                companionMemory.PartnerDays(localNow), companionMemory.ActiveDays);
            sb.AppendFormat(CultureInfo.InvariantCulture, "今日任务：{0} 个（Codex {1} · Gemini {2} · DeepSeek {3}）\n",
                companionMemory.TodayTasksCompleted, companionMemory.TodayCodexTasks, companionMemory.TodayGeminiTasks, companionMemory.TodayDeepSeekTasks);
            sb.AppendFormat(CultureInfo.InvariantCulture, "累计任务：{0} 个（Codex {1} · Gemini {2} · DeepSeek {3}）\n",
                companionMemory.TotalTasksCompleted, companionMemory.CodexTasksCompleted, companionMemory.GeminiTasksCompleted, companionMemory.DeepSeekTasksCompleted);
            sb.AppendFormat(CultureInfo.InvariantCulture, "最长单次任务：{0}（今日最长：{1}）\n",
                FormatCompanionDuration(companionMemory.LongestTaskSeconds),
                FormatCompanionDuration(companionMemory.TodayLongestTaskSeconds));
            sb.AppendFormat(CultureInfo.InvariantCulture, "碰蹄 {0} 次（今日 {1}） · 顺毛 {2} 次（今日 {3}）\n专注冲刺 {4} 轮（今日 {5}）\n\n",
                companionMemory.TotalBrohoofs, companionMemory.TodayBrohoofs,
                companionMemory.TotalHeadPets, companionMemory.TodayHeadPets,
                companionMemory.TotalFocusSprints, companionMemory.TodayFocusSprints);

            sb.Append("陪伴勋章：\n");
            IList<CompanionMilestone> allMilestones = CompanionMilestoneCatalog.All;
            for (int i = 0; i < allMilestones.Count; i++)
            {
                CompanionMilestone milestone = allMilestones[i];
                bool unlocked = companionMemory.HasMilestone(milestone.Id);
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0} {1} — {2}\n",
                    unlocked ? "[已解锁]" : "[未解锁]", milestone.Title, milestone.Description);
            }

            sb.Append("\n云宝小结：\n");
            sb.Append(companionMemory.BuildDailyWrapUp(localNow));

            string summary = sb.ToString();
            if (companionSummaryBody.Text == summary) return;
            companionSummaryBody.Text = summary;
            AutomationProperties.SetName(companionSummaryBody, summary);
        }

        private void CloseCompanionSummary()
        {
            if (companionSummaryWindow != null) companionSummaryWindow.Close();
        }

        private static string FormatCompanionDuration(int seconds)
        {
            if (seconds <= 0) return "暂无记录";
            if (seconds < 60) return String.Format(CultureInfo.InvariantCulture, "{0} 秒", seconds);
            int minutes = seconds / 60;
            int rem = seconds % 60;
            return String.Format(CultureInfo.InvariantCulture, "{0} 分 {1} 秒", minutes, rem);
        }
    }
}
