using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RainbowDashDesktop
{
    internal sealed partial class UiSettings
    {
        public bool CharacterLines = true;
        public bool SpeedEffects = true;
    }

    internal sealed partial class PetWindow
    {
        private static readonly string[] RainbowPalette = {
            "#FFF04D5A", "#FFFF9B3D", "#FFFFEA61", "#FF5CD679", "#FF4BB8F5", "#FF9B6EF3"
        };

        private readonly RainbowBubbleController rainbowBubble = new RainbowBubbleController();
        private readonly SprintDynamicsController sprintDynamics = new SprintDynamicsController();
        private readonly RestlessPegasusController restlessPegasus = new RestlessPegasusController();
        private readonly NapEasterEggController napEasterEgg = new NapEasterEggController();
        private readonly TranslateTransform attitudeTranslate = new TranslateTransform();
        private readonly RotateTransform sprintRotate = new RotateTransform();
        private readonly RotateTransform rainboomBackRotate = new RotateTransform();
        private readonly RotateTransform rainboomFrontRotate = new RotateTransform();

        private Canvas contrailCanvas;
        private Canvas burstCanvas;
        private Polyline[] contrailBands;
        private Brush[] contrailBrushesLeft;
        private Brush[] contrailBrushesRight;
        private Canvas rainboomBackGroup;
        private Canvas rainboomFrontGroup;
        private Path rainboomCone;
        private PathFigure rainboomConeFigure;
        private QuadraticBezierSegment rainboomConeTopCurve;
        private ArcSegment rainboomConeBaseArc;
        private QuadraticBezierSegment rainboomConeBottomCurve;
        private Brush rainboomConeBrushLeft;
        private Brush rainboomConeBrushRight;
        private Line[] rainboomStreaks;
        private Path[] rainboomBackArcs;
        private Path rainboomCoreBackArc;
        private Path[] rainboomFrontArcs;
        private Path rainboomCoreFrontArc;
        private Canvas tankGroup;
        private TranslateTransform tankBob;
        private ScaleTransform tankPropellerScale;
        private Border speechBubble;
        private TextBlock speechBubbleText;
        private TransformGroup spriteTransformGroup;

        private bool previewTank;
        private long tankPreviewUntil;
        private long workingStartedAtMs = -1;
        private bool hasActiveRainbowVisuals;
        private bool lastContrailFacesRight;

        private void InitializeRainbowEffects()
        {
            spriteImage.RenderTransformOrigin = new Point(0.5, 0.55);
            spriteTransformGroup = new TransformGroup();
            spriteTransformGroup.Children.Add(sprintRotate);
            spriteTransformGroup.Children.Add(patrolLift);
            spriteTransformGroup.Children.Add(attitudeTranslate);
            spriteImage.RenderTransform = spriteTransformGroup;

            contrailCanvas = new Canvas
            {
                Width = BaseWidth - 24,
                Height = StageHeight,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            contrailBands = new Polyline[RainbowPalette.Length];
            contrailBrushesLeft = new Brush[RainbowPalette.Length];
            contrailBrushesRight = new Brush[RainbowPalette.Length];
            for (int i = 0; i < RainbowPalette.Length; i++)
            {
                Color baseColor = (Color)ColorConverter.ConvertFromString(RainbowPalette[i]);
                contrailBrushesLeft[i] = BuildContrailFadeBrush(baseColor, false);
                contrailBrushesRight[i] = BuildContrailFadeBrush(baseColor, true);
                Polyline band = new Polyline
                {
                    Stroke = contrailBrushesLeft[i],
                    StrokeThickness = 3.2,
                    StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    IsHitTestVisible = false
                };
                contrailBands[i] = band;
                contrailCanvas.Children.Add(band);
            }

            rainboomStreaks = new Line[RainbowPalette.Length];
            for (int i = 0; i < RainbowPalette.Length; i++)
            {
                Line streak = new Line
                {
                    Stroke = contrailBrushesLeft[i],
                    StrokeThickness = 2.4,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    IsHitTestVisible = false,
                    Visibility = Visibility.Collapsed
                };
                rainboomStreaks[i] = streak;
                contrailCanvas.Children.Add(streak);
            }

            rainboomConeBrushLeft = BuildRainboomConeBrush(false);
            rainboomConeBrushRight = BuildRainboomConeBrush(true);
            rainboomConeTopCurve = new QuadraticBezierSegment(new Point(0, 0), new Point(0, -1), true);
            rainboomConeBaseArc = new ArcSegment
            {
                Point = new Point(0, 1),
                Size = new Size(1, 1),
                IsLargeArc = false,
                RotationAngle = 0,
                SweepDirection = SweepDirection.Clockwise
            };
            rainboomConeBottomCurve = new QuadraticBezierSegment(new Point(0, 0), new Point(-1, 0), true);
            rainboomConeFigure = new PathFigure
            {
                StartPoint = new Point(-1, 0),
                IsClosed = true,
                IsFilled = true
            };
            rainboomConeFigure.Segments.Add(rainboomConeTopCurve);
            rainboomConeFigure.Segments.Add(rainboomConeBaseArc);
            rainboomConeFigure.Segments.Add(rainboomConeBottomCurve);
            PathGeometry coneGeometry = new PathGeometry();
            coneGeometry.Figures.Add(rainboomConeFigure);
            rainboomCone = new Path
            {
                Data = coneGeometry,
                Fill = rainboomConeBrushLeft,
                Stroke = rainboomConeBrushLeft,
                StrokeThickness = 1.2,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };

            rainboomBackGroup = new Canvas
            {
                Width = BaseWidth - 24,
                Height = StageHeight,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                RenderTransform = rainboomBackRotate
            };
            rainboomBackGroup.Children.Add(rainboomCone);

            rainboomFrontGroup = new Canvas
            {
                Width = BaseWidth - 24,
                Height = StageHeight,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                RenderTransform = rainboomFrontRotate
            };

            rainboomBackArcs = new Path[RainbowPalette.Length];
            rainboomFrontArcs = new Path[RainbowPalette.Length];
            for (int i = 0; i < RainbowPalette.Length; i++)
            {
                Brush ringBrush = Brush(RainbowPalette[i]);
                Path backArc = CreateRainboomArcPath(ringBrush);
                Path frontArc = CreateRainboomArcPath(ringBrush);
                rainboomBackArcs[i] = backArc;
                rainboomFrontArcs[i] = frontArc;
                rainboomBackGroup.Children.Add(backArc);
                rainboomFrontGroup.Children.Add(frontArc);
            }
            Brush coreBrush = Brush("#E6F2FDFF");
            rainboomCoreBackArc = CreateRainboomArcPath(coreBrush);
            rainboomCoreFrontArc = CreateRainboomArcPath(coreBrush);
            rainboomBackGroup.Children.Add(rainboomCoreBackArc);
            rainboomFrontGroup.Children.Add(rainboomCoreFrontArc);
            contrailCanvas.Children.Add(rainboomBackGroup);

            burstCanvas = new Canvas
            {
                Width = BaseWidth - 24,
                Height = StageHeight,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            burstCanvas.Children.Add(rainboomFrontGroup);
            tankGroup = BuildTankVisual();
            burstCanvas.Children.Add(tankGroup);

            speechBubble = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = Brush("#EE1B2437"),
                BorderBrush = Brush("#66486080"),
                BorderThickness = new Thickness(1),
                MaxWidth = 248,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(12, 2, 12, 0),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                Opacity = 0
            };
            StackPanel bubbleInner = new StackPanel { IsHitTestVisible = false };
            bubbleInner.Children.Add(new Rectangle
            {
                Height = 2,
                RadiusX = 1,
                RadiusY = 1,
                Fill = RainbowBrush(),
                Margin = new Thickness(8, 0, 8, 0),
                IsHitTestVisible = false
            });
            speechBubbleText = new TextBlock
            {
                FontSize = 10.5,
                Foreground = Brush("#FFEBF4FF"),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Padding = new Thickness(9, 4, 9, 5),
                IsHitTestVisible = false
            };
            bubbleInner.Children.Add(speechBubbleText);
            speechBubble.Child = bubbleInner;

            int spriteIndex = petStage.Children.IndexOf(spriteImage);
            if (spriteIndex >= 0)
            {
                petStage.Children.Insert(spriteIndex, contrailCanvas);
                petStage.Children.Insert(spriteIndex + 2, burstCanvas);
            }
            else
            {
                petStage.Children.Add(contrailCanvas);
                petStage.Children.Add(burstCanvas);
            }
            petStage.Children.Add(speechBubble);
        }

        private Canvas BuildTankVisual()
        {
            Canvas group = new Canvas
            {
                Width = 48,
                Height = 38,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                Opacity = 0
            };
            Canvas.SetLeft(group, 194);
            Canvas.SetTop(group, 74);
            tankBob = new TranslateTransform();
            group.RenderTransform = tankBob;

            Ellipse swirl = new Ellipse
            {
                Width = 28,
                Height = 5,
                Fill = Brush("#44C8ECFF"),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(swirl, 14);
            Canvas.SetTop(swirl, 2);
            group.Children.Add(swirl);

            Rectangle blade = new Rectangle
            {
                Width = 26,
                Height = 2.6,
                RadiusX = 1.3,
                RadiusY = 1.3,
                Fill = Brush("#FFE3EEF8"),
                Stroke = Brush("#FF5A7288"),
                StrokeThickness = 0.6,
                RenderTransformOrigin = new Point(0.5, 0.5),
                IsHitTestVisible = false
            };
            tankPropellerScale = new ScaleTransform(1, 1);
            blade.RenderTransform = tankPropellerScale;
            Canvas.SetLeft(blade, 15);
            Canvas.SetTop(blade, 3.2);
            group.Children.Add(blade);

            Rectangle shaft = new Rectangle
            {
                Width = 2.2,
                Height = 6,
                Fill = Brush("#FFD7A64B"),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(shaft, 26.9);
            Canvas.SetTop(shaft, 5.2);
            group.Children.Add(shaft);

            Ellipse hub = new Ellipse
            {
                Width = 5,
                Height = 3.5,
                Fill = Brush("#FFF2C96B"),
                Stroke = Brush("#FF8F6524"),
                StrokeThickness = 0.7,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(hub, 25.5);
            Canvas.SetTop(hub, 2.8);
            group.Children.Add(hub);

            Brush skinFill = Brush("#FF87B86A");
            Brush skinStroke = Brush("#FF496B35");
            foreach (double legX in new double[] { 18, 32 })
            {
                Ellipse leg = new Ellipse
                {
                    Width = 7.5,
                    Height = 6,
                    Fill = skinFill,
                    Stroke = skinStroke,
                    StrokeThickness = 0.9,
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(leg, legX);
                Canvas.SetTop(leg, 28);
                group.Children.Add(leg);
            }

            Ellipse tail = new Ellipse
            {
                Width = 5.5,
                Height = 3.5,
                Fill = skinFill,
                Stroke = skinStroke,
                StrokeThickness = 0.8,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(tail, 40.5);
            Canvas.SetTop(tail, 24.5);
            group.Children.Add(tail);

            Ellipse shell = new Ellipse
            {
                Width = 28,
                Height = 19,
                Fill = Brush("#FF5D8A47"),
                Stroke = Brush("#FF3A5C2C"),
                StrokeThickness = 1.2,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(shell, 14);
            Canvas.SetTop(shell, 12);
            group.Children.Add(shell);

            Ellipse scute = new Ellipse
            {
                Width = 14,
                Height = 8,
                Fill = Brush("#FF79A860"),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(scute, 21);
            Canvas.SetTop(scute, 14.5);
            group.Children.Add(scute);

            Rectangle shellRim = new Rectangle
            {
                Width = 28,
                Height = 4,
                RadiusX = 2,
                RadiusY = 2,
                Fill = Brush("#FFD7C582"),
                Stroke = Brush("#FF6C6338"),
                StrokeThickness = 0.9,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(shellRim, 14);
            Canvas.SetTop(shellRim, 26.5);
            group.Children.Add(shellRim);

            Rectangle strap = new Rectangle
            {
                Width = 4.2,
                Height = 16.5,
                RadiusX = 1.5,
                RadiusY = 1.5,
                Fill = Brush("#FF8F5D3A"),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(strap, 25.9);
            Canvas.SetTop(strap, 11.2);
            group.Children.Add(strap);

            Ellipse head = new Ellipse
            {
                Width = 14,
                Height = 12,
                Fill = skinFill,
                Stroke = skinStroke,
                StrokeThickness = 1.1,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(head, 4);
            Canvas.SetTop(head, 16.5);
            group.Children.Add(head);

            Rectangle goggleStrap = new Rectangle
            {
                Width = 12,
                Height = 2.4,
                Fill = Brush("#FF6A4832"),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(goggleStrap, 5.5);
            Canvas.SetTop(goggleStrap, 19.5);
            group.Children.Add(goggleStrap);

            Ellipse goggleRim = new Ellipse
            {
                Width = 6.8,
                Height = 6.2,
                Fill = Brush("#FF9CE4FF"),
                Stroke = Brush("#FFB07B3C"),
                StrokeThickness = 1.4,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(goggleRim, 5.2);
            Canvas.SetTop(goggleRim, 17.6);
            group.Children.Add(goggleRim);

            Ellipse goggleGlint = new Ellipse
            {
                Width = 2,
                Height = 1.6,
                Fill = Brush("#EEFFFFFF"),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(goggleGlint, 6.8);
            Canvas.SetTop(goggleGlint, 18.8);
            group.Children.Add(goggleGlint);

            return group;
        }

        private MenuItem BuildRainbowPersonaMenu()
        {
            MenuItem submenu = new MenuItem { Header = "云宝的个性表现" };
            MenuItem lines = new MenuItem
            {
                Header = "云宝台词气泡",
                IsCheckable = true,
                IsChecked = settings.CharacterLines,
                ToolTip = "在冲刺、被抓包看书、互动或任务变化时偶尔冒出一句云宝风格短句"
            };
            lines.Click += delegate
            {
                settings.CharacterLines = lines.IsChecked;
                if (!settings.CharacterLines) rainbowBubble.Clear();
                SaveSettings();
                AdvanceRainbowEffects(interactionClock.ElapsedMilliseconds);
                UpdateRenderCadence();
            };

            MenuItem speed = new MenuItem
            {
                Header = "彩虹尾迹与音速彩虹",
                IsCheckable = true,
                IsChecked = settings.SpeedEffects,
                ToolTip = "高速拖动、快掠巡航或利落完工时绘制彩虹尾迹与音速彩虹光环"
            };
            speed.Click += delegate
            {
                settings.SpeedEffects = speed.IsChecked;
                SaveSettings();
                AdvanceRainbowEffects(interactionClock.ElapsedMilliseconds);
                UpdateRenderCadence();
            };

            MenuItem testRainboom = new MenuItem { Header = "测试音速彩虹特效" };
            testRainboom.Click += delegate
            {
                UserIntervened();
                if (IsDocked) ExpandDock(false);
                TriggerManualRainboomPreview();
            };

            MenuItem previewTankItem = new MenuItem { Header = "看看睡觉彩蛋（坦克）" };
            previewTankItem.Click += delegate(object sender, RoutedEventArgs e)
            {
                UserIntervened();
                if (IsDocked) ExpandDock(false);
                long now = interactionClock.ElapsedMilliseconds;
                tankPreviewUntil = now + 6000;
                if (rest.Stage == RestStage.Sleeping)
                {
                    e.Handled = true;
                }
                else
                {
                    PreviewRest("sleeping", 6);
                }
                AdvanceRainbowEffects(now);
                UpdateRenderCadence();
            };

            submenu.SubmenuOpened += delegate
            {
                lines.IsChecked = settings.CharacterLines;
                speed.IsChecked = settings.SpeedEffects;
            };
            submenu.Items.Add(lines);
            submenu.Items.Add(speed);
            submenu.Items.Add(new Separator());
            submenu.Items.Add(testRainboom);
            submenu.Items.Add(previewTankItem);
            return submenu;
        }

        private void TriggerManualRainboomPreview()
        {
            long now = interactionClock.ElapsedMilliseconds;
            sprintDynamics.TriggerRainboom(now);
            TriggerRainbowCue(RainbowCue.SonicRainboom, now);
            AdvanceRainbowEffects(now);
            UpdateRenderCadence();
        }

        private void TriggerRainbowCue(RainbowCue cue, long now)
        {
            if (cue == RainbowCue.None || !settings.CharacterLines || IsDocked || focus.IsActive) return;
            if (rainbowBubble.Trigger(cue, now, settings.CharacterLines))
            {
                AdvanceRainbowEffects(now);
                UpdateRenderCadence();
            }
        }

        private void OnSprintDragSample(Point screenPos, long now)
        {
            lastContrailFacesRight = drag.FacesRight;
            bool rainboom = sprintDynamics.SampleDrag(screenPos, now, drag.FacesRight);
            if (!settings.SpeedEffects || ReducedMotionActive) return;
            if (rainboom)
                TriggerRainbowCue(RainbowCue.SonicRainboom, now);
            else if (sprintDynamics.CurrentContrailIntensity >= 0.45)
                TriggerRainbowCue(RainbowCue.FastSprint, now);
        }

        private void OnRainbowStateTransition(string previousState, string state, bool restart, long now)
        {
            if (String.IsNullOrEmpty(previousState))
            {
                if (state == "working") workingStartedAtMs = now;
                restlessPegasus.ObserveState(state, now);
                return;
            }

            bool suppressCues = previewPath != null || previewRest != null || previewTank;
            restlessPegasus.ObserveState(state, now);

            if (state == "working")
            {
                if (previousState != "working" || restart) workingStartedAtMs = now;
                return;
            }

            if (suppressCues)
            {
                workingStartedAtMs = -1;
                return;
            }

            if (state == "completed" && previousState == "working")
            {
                long duration = workingStartedAtMs >= 0 ? Math.Max(0, now - workingStartedAtMs) : 30000;
                workingStartedAtMs = -1;
                if (duration <= 15000)
                {
                    TriggerRainbowCue(RainbowCue.QuickVictory, now);
                    if (settings.SpeedEffects && !ReducedMotionActive) sprintDynamics.TriggerRainboom(now);
                }
                else if (duration >= 90000)
                {
                    TriggerRainbowCue(RainbowCue.BigVictory, now);
                    if (settings.SpeedEffects && !ReducedMotionActive) sprintDynamics.TriggerRainboom(now);
                }
                else
                {
                    TriggerRainbowCue(RainbowCue.QuickVictory, now);
                }
            }
            else if (state == "interrupted")
            {
                bool wasWorking = previousState == "working";
                workingStartedAtMs = -1;
                TriggerRainbowCue(wasWorking ? RainbowCue.EggheadCaught : RainbowCue.DefiantRetry, now);
            }
            else if (state == "error")
            {
                workingStartedAtMs = -1;
                TriggerRainbowCue(RainbowCue.DefiantRetry, now);
            }
            else if (state == "waiting")
            {
                TriggerRainbowCue(RainbowCue.WaitingImpatient, now);
            }
            else
            {
                workingStartedAtMs = -1;
            }
        }

        private void ClearRainbowOverlaysForDock(long now)
        {
            rainbowBubble.Clear();
            sprintDynamics.EndDrag(now);
            AdvanceRainbowEffects(now);
        }

        private bool HasActiveRainbowEffects()
        {
            if (ReducedMotionActive || IsDocked || dockLeaving || !IsVisible) return false;
            if (hasActiveRainbowVisuals) return true;
            bool bubbleEligible = settings.CharacterLines && !focus.IsActive;
            return rainbowBubble.IsFading(interactionClock.ElapsedMilliseconds, bubbleEligible, false);
        }

        private void AdvanceRainbowEffects(long now)
        {
            if (contrailCanvas == null || burstCanvas == null || speechBubble == null) return;

            if (IsDocked || dockLeaving || !IsVisible)
            {
                contrailCanvas.Visibility = Visibility.Collapsed;
                burstCanvas.Visibility = Visibility.Collapsed;
                speechBubble.Visibility = Visibility.Collapsed;
                attitudeTranslate.X = 0;
                attitudeTranslate.Y = 0;
                sprintRotate.Angle = 0;
                hasActiveRainbowVisuals = false;
                if (focus.IsActive) rainbowBubble.Clear();
                return;
            }

            if (focus.IsActive) rainbowBubble.Clear();

            bool reduced = ReducedMotionActive;
            bool idleEligible = !reduced && !PatrolInProgress && !PetTouchInProgress && !enhancedAction.Active &&
                gazeFrame < 0 && rest.CanRunIdleExtras && wakeVisualHoldState == null && playback.VisualState == "idle" &&
                EffectiveRestPreview == null && settings.PersonalityActions && !drag.IsPressed &&
                manualState == null && shownState == "idle" && !demo && !smokeTest;
            RainbowCue attitudeCue;
            AttitudePose pose = restlessPegasus.Sample(idleEligible, shownState, now, reduced, out attitudeCue);
            if (attitudeCue != RainbowCue.None && !smokeTest && previewPath == null && previewRest == null && !previewTank)
                rainbowBubble.Trigger(attitudeCue, now, settings.CharacterLines && !focus.IsActive);

            attitudeTranslate.X = pose.OffsetX;
            attitudeTranslate.Y = pose.OffsetY;

            SprintFrame sprint = sprintDynamics.Sample(now, settings.SpeedEffects, reduced);
            if (drag.IsDragging) lastContrailFacesRight = drag.FacesRight;
            else if (PatrolInProgress && patrolRoute != null) lastContrailFacesRight = patrolRoute.FacesRight;

            sprintRotate.Angle = drag.IsDragging || PatrolInProgress || Math.Abs(sprint.BankAngleDeg) > 0.05
                ? sprint.BankAngleDeg
                : pose.AngleDeg;

            bool contrailVisible = RenderContrail(sprint, lastContrailFacesRight);
            bool rainboomFacesRight = drag.IsDragging
                ? drag.FacesRight
                : (PatrolInProgress && patrolRoute != null ? patrolRoute.FacesRight : false);
            bool rainboomVisible = RenderRainboom(sprint.RainboomProgress, rainboomFacesRight, sprint.BankAngleDeg);
            contrailCanvas.Visibility = contrailVisible || rainboomVisible ? Visibility.Visible : Visibility.Collapsed;

            bool sleeping = EffectiveRestPreview == "sleeping" || (EffectiveRestPreview == null && rest.Stage == RestStage.Sleeping);
            if (tankPreviewUntil > 0 && now >= tankPreviewUntil) tankPreviewUntil = 0;
            bool forceTank = previewTank || (tankPreviewUntil > 0 && now < tankPreviewUntil);
            TankFrame tank = napEasterEgg.Sample(sleeping, now, forceTank, reduced);
            if (tank.EmittedCue != RainbowCue.None)
                rainbowBubble.Trigger(tank.EmittedCue, now, settings.CharacterLines && !focus.IsActive);

            RenderTank(tank);
            burstCanvas.Visibility = tank.Visible || rainboomVisible ? Visibility.Visible : Visibility.Collapsed;

            bool bubbleEligible = settings.CharacterLines && !focus.IsActive;
            RainbowBubbleFrame bubble = rainbowBubble.Sample(now, bubbleEligible, reduced);
            if (bubble.Visible)
            {
                if (speechBubbleText.Text != bubble.Text) speechBubbleText.Text = bubble.Text;
                speechBubble.Opacity = bubble.Opacity;
                speechBubble.Visibility = Visibility.Visible;
            }
            else
            {
                speechBubble.Visibility = Visibility.Collapsed;
                speechBubble.Opacity = 0;
            }

            bool bubbleFading = rainbowBubble.IsFading(now, bubbleEligible, reduced);
            bool tankAnimating = tank.Visible && !reduced;
            hasActiveRainbowVisuals = !reduced && (sprint.Active || pose.Active || bubbleFading || tankAnimating);
        }

        private static Brush BuildContrailFadeBrush(Color baseColor, bool facesRight)
        {
            LinearGradientBrush fade = new LinearGradientBrush
            {
                StartPoint = facesRight ? new Point(1, 0.5) : new Point(0, 0.5),
                EndPoint = facesRight ? new Point(0, 0.5) : new Point(1, 0.5)
            };
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(245, baseColor.R, baseColor.G, baseColor.B), 0.0));
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(190, baseColor.R, baseColor.G, baseColor.B), 0.55));
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(0, baseColor.R, baseColor.G, baseColor.B), 1.0));
            fade.Freeze();
            return fade;
        }

        private bool RenderContrail(SprintFrame sprint, bool facesRight)
        {
            if (sprint.ContrailIntensity <= 0.01 || sprint.Trail == null || sprint.Trail.Length == 0)
            {
                for (int i = 0; i < contrailBands.Length; i++) contrailBands[i].Visibility = Visibility.Collapsed;
                return false;
            }

            double anchorX = facesRight ? 92.0 : 188.0;
            double anchorY = 120.0 + patrolLift.Y;
            double stubDir = facesRight ? -1.0 : 1.0;
            double opacity = Math.Min(0.88, 0.26 + sprint.ContrailIntensity * 0.62);
            double thickness = 2.4 + sprint.ContrailIntensity * 1.4;
            Brush[] brushes = facesRight ? contrailBrushesRight : contrailBrushesLeft;

            for (int band = 0; band < contrailBands.Length; band++)
            {
                double yOffset = (band - 2.5) * 3.0;
                PointCollection points = new PointCollection(sprint.Trail.Length + 2);
                points.Add(new Point(anchorX, anchorY + yOffset));
                bool hasSpread = false;
                for (int i = sprint.Trail.Length - 1; i >= 0; i--)
                {
                    ContrailNode node = sprint.Trail[i];
                    if (Math.Abs(node.OffsetX) + Math.Abs(node.OffsetY) > 6.0) hasSpread = true;
                    points.Add(new Point(anchorX + node.OffsetX, anchorY + yOffset + node.OffsetY));
                }
                if (!hasSpread)
                    points.Add(new Point(anchorX + stubDir * (22.0 + sprint.ContrailIntensity * 28.0), anchorY + yOffset));

                contrailBands[band].Points = points;
                if (!Object.ReferenceEquals(contrailBands[band].Stroke, brushes[band]))
                    contrailBands[band].Stroke = brushes[band];
                contrailBands[band].Opacity = opacity;
                contrailBands[band].StrokeThickness = thickness;
                contrailBands[band].Visibility = Visibility.Visible;
            }
            return true;
        }

        private static Brush BuildRainboomConeBrush(bool facesRight)
        {
            LinearGradientBrush cone = new LinearGradientBrush
            {
                StartPoint = facesRight ? new Point(1, 0.5) : new Point(0, 0.5),
                EndPoint = facesRight ? new Point(0, 0.5) : new Point(1, 0.5)
            };
            cone.GradientStops.Add(new GradientStop(Color.FromArgb(228, 255, 255, 255), 0.0));
            cone.GradientStops.Add(new GradientStop(Color.FromArgb(156, 184, 242, 255), 0.36));
            cone.GradientStops.Add(new GradientStop(Color.FromArgb(68, 128, 224, 255), 0.74));
            cone.GradientStops.Add(new GradientStop(Color.FromArgb(0, 128, 224, 255), 1.0));
            cone.Freeze();
            return cone;
        }

        private static Path CreateRainboomArcPath(Brush stroke)
        {
            ArcSegment segment = new ArcSegment
            {
                Point = new Point(0, 1),
                Size = new Size(1, 1),
                IsLargeArc = false,
                RotationAngle = 0,
                SweepDirection = SweepDirection.Clockwise
            };
            PathFigure figure = new PathFigure
            {
                StartPoint = new Point(0, -1),
                IsClosed = false,
                IsFilled = false
            };
            figure.Segments.Add(segment);
            PathGeometry geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            return new Path
            {
                Data = geometry,
                Stroke = stroke,
                StrokeThickness = 2.6,
                StrokeStartLineCap = PenLineCap.Flat,
                StrokeEndLineCap = PenLineCap.Flat,
                Fill = Brushes.Transparent,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
        }

        private static void UpdateRainboomArc(Path arcPath, double cx, double cy, double rx, double ry,
            SweepDirection sweep, double thickness, double opacity)
        {
            PathGeometry geometry = (PathGeometry)arcPath.Data;
            PathFigure figure = geometry.Figures[0];
            ArcSegment segment = (ArcSegment)figure.Segments[0];
            figure.StartPoint = new Point(cx, cy - ry);
            segment.Point = new Point(cx, cy + ry);
            segment.Size = new Size(rx, ry);
            segment.SweepDirection = sweep;
            arcPath.StrokeThickness = thickness;
            arcPath.Opacity = opacity;
            arcPath.Visibility = Visibility.Visible;
        }

        private bool RenderRainboom(double progress, bool facesRight, double bankAngleDeg)
        {
            SideRainboomFrame frame = SideRainboomGeometry.Compute(progress, facesRight, patrolLift.Y, bankAngleDeg);
            if (!frame.Visible)
            {
                rainboomBackGroup.Visibility = Visibility.Collapsed;
                rainboomFrontGroup.Visibility = Visibility.Collapsed;
                rainboomCone.Visibility = Visibility.Collapsed;
                for (int i = 0; i < rainboomStreaks.Length; i++) rainboomStreaks[i].Visibility = Visibility.Collapsed;
                for (int i = 0; i < rainboomBackArcs.Length; i++)
                {
                    rainboomBackArcs[i].Visibility = Visibility.Collapsed;
                    rainboomFrontArcs[i].Visibility = Visibility.Collapsed;
                }
                rainboomCoreBackArc.Visibility = Visibility.Collapsed;
                rainboomCoreFrontArc.Visibility = Visibility.Collapsed;
                return false;
            }

            rainboomBackGroup.Visibility = Visibility.Visible;
            rainboomFrontGroup.Visibility = Visibility.Visible;
            rainboomBackRotate.Angle = frame.TiltAngleDeg;
            rainboomBackRotate.CenterX = frame.CenterX;
            rainboomBackRotate.CenterY = frame.CenterY;
            rainboomFrontRotate.Angle = frame.TiltAngleDeg;
            rainboomFrontRotate.CenterX = frame.CenterX;
            rainboomFrontRotate.CenterY = frame.CenterY;

            SweepDirection backSweep = frame.FacesRight ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;
            SweepDirection frontSweep = frame.FacesRight ? SweepDirection.Counterclockwise : SweepDirection.Clockwise;

            if (frame.ConeOpacity > 0.01 && frame.ConeBaseHalfHeight > 2.0)
            {
                double dir = frame.FacesRight ? 1.0 : -1.0;
                double baseRx = Math.Max(1.0, frame.ConeBaseHalfHeight * SideRainboomGeometry.ForeshorteningRatio);
                rainboomConeFigure.StartPoint = new Point(frame.ConeApexX, frame.ConeApexY);
                rainboomConeTopCurve.Point1 = new Point(frame.CenterX + dir * 24.0, frame.CenterY - frame.ConeBaseHalfHeight * 0.36);
                rainboomConeTopCurve.Point2 = new Point(frame.CenterX, frame.CenterY - frame.ConeBaseHalfHeight);
                rainboomConeBaseArc.Point = new Point(frame.CenterX, frame.CenterY + frame.ConeBaseHalfHeight);
                rainboomConeBaseArc.Size = new Size(baseRx, frame.ConeBaseHalfHeight);
                rainboomConeBaseArc.SweepDirection = frontSweep;
                rainboomConeBottomCurve.Point1 = new Point(frame.CenterX + dir * 24.0, frame.CenterY + frame.ConeBaseHalfHeight * 0.36);
                rainboomConeBottomCurve.Point2 = new Point(frame.ConeApexX, frame.ConeApexY);

                Brush coneBrush = frame.FacesRight ? rainboomConeBrushRight : rainboomConeBrushLeft;
                if (!Object.ReferenceEquals(rainboomCone.Fill, coneBrush))
                {
                    rainboomCone.Fill = coneBrush;
                    rainboomCone.Stroke = coneBrush;
                }
                rainboomCone.Opacity = frame.ConeOpacity;
                rainboomCone.Visibility = Visibility.Visible;
            }
            else
            {
                rainboomCone.Visibility = Visibility.Collapsed;
            }

            double thickness = Math.Max(1.5, 3.2 - progress * 1.5);
            for (int i = 0; i < rainboomBackArcs.Length; i++)
            {
                double ry = frame.OuterRadiusY - i * frame.RingSpacingY;
                double rx = frame.OuterRadiusX - i * frame.RingSpacingX;
                if (ry <= 2.5 || rx <= 1.0)
                {
                    rainboomBackArcs[i].Visibility = Visibility.Collapsed;
                    rainboomFrontArcs[i].Visibility = Visibility.Collapsed;
                    continue;
                }
                double ringAlpha = frame.RingOpacity * (0.96 - i * 0.05);
                UpdateRainboomArc(rainboomBackArcs[i], frame.CenterX, frame.CenterY, rx, ry, backSweep, thickness, ringAlpha);
                UpdateRainboomArc(rainboomFrontArcs[i], frame.CenterX, frame.CenterY, rx, ry, frontSweep, thickness, ringAlpha);
            }

            if (frame.CoreOpacity > 0.01)
            {
                double coreRy = Math.Max(4.0, frame.OuterRadiusY - rainboomBackArcs.Length * frame.RingSpacingY);
                double coreRx = Math.Max(1.4, coreRy * SideRainboomGeometry.ForeshorteningRatio);
                double coreThickness = Math.Max(1.4, 2.5 - progress * 1.1);
                UpdateRainboomArc(rainboomCoreBackArc, frame.CenterX, frame.CenterY, coreRx, coreRy, backSweep, coreThickness, frame.CoreOpacity);
                UpdateRainboomArc(rainboomCoreFrontArc, frame.CenterX, frame.CenterY, coreRx, coreRy, frontSweep, coreThickness, frame.CoreOpacity);
            }
            else
            {
                rainboomCoreBackArc.Visibility = Visibility.Collapsed;
                rainboomCoreFrontArc.Visibility = Visibility.Collapsed;
            }

            if (frame.StreakOpacity > 0.01 && frame.StreakLength > 1.0)
            {
                double backDir = frame.FacesRight ? -1.0 : 1.0;
                double rad = frame.TiltAngleDeg * Math.PI / 180.0;
                double cos = Math.Cos(rad);
                double sin = Math.Sin(rad);
                Brush[] streakBrushes = frame.FacesRight ? contrailBrushesRight : contrailBrushesLeft;
                double streakThickness = Math.Max(1.4, 2.6 - progress * 1.0);
                for (int i = 0; i < rainboomStreaks.Length; i++)
                {
                    double vNorm = (i - 2.5) / 2.5;
                    double localY = vNorm * frame.OuterRadiusY * 0.82;
                    double yRatio = Math.Min(0.95, Math.Abs(localY) / Math.Max(1.0, frame.OuterRadiusY));
                    double localX = backDir * frame.OuterRadiusX * Math.Sqrt(Math.Max(0.0, 1.0 - yRatio * yRatio));
                    double x1 = frame.CenterX + localX * cos - localY * sin;
                    double y1 = frame.CenterY + localX * sin + localY * cos;
                    double len = frame.StreakLength * (1.0 - Math.Abs(vNorm) * 0.22);
                    Line streak = rainboomStreaks[i];
                    streak.X1 = x1;
                    streak.Y1 = y1;
                    streak.X2 = x1 + backDir * len;
                    streak.Y2 = y1 + vNorm * 2.5;
                    if (!Object.ReferenceEquals(streak.Stroke, streakBrushes[i]))
                        streak.Stroke = streakBrushes[i];
                    streak.StrokeThickness = streakThickness;
                    streak.Opacity = frame.StreakOpacity * (0.94 - Math.Abs(vNorm) * 0.14);
                    streak.Visibility = Visibility.Visible;
                }
            }
            else
            {
                for (int i = 0; i < rainboomStreaks.Length; i++) rainboomStreaks[i].Visibility = Visibility.Collapsed;
            }

            return true;
        }

        private void RenderTank(TankFrame tank)
        {
            if (!tank.Visible)
            {
                tankGroup.Visibility = Visibility.Collapsed;
                tankGroup.Opacity = 0;
                return;
            }

            tankGroup.Visibility = Visibility.Visible;
            tankGroup.Opacity = tank.Opacity;
            tankBob.Y = tank.BobY;
            double cos = Math.Cos(tank.PropellerAngle * Math.PI / 180.0);
            double bladeScale = Math.Abs(cos) < 0.16 ? (cos < 0 ? -0.16 : 0.16) : cos;
            tankPropellerScale.ScaleX = bladeScale;
        }
    }
}
