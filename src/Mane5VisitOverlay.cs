using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Shapes = System.Windows.Shapes;

namespace RainbowDashDesktop
{
    // Click-through, non-activating overlay window rendering visiting Mane 5 ponies,
    // props, lightweight vector effects, and dual speech bubbles aligned to PetWindow.
    internal sealed class Mane5VisitOverlay : IDisposable
    {
        private const int WmMouseActivate = 0x0021;
        private const int WmNcHitTest = 0x0084;
        private static readonly IntPtr MaNoActivate = new IntPtr(3);
        private static readonly IntPtr HtTransparent = new IntPtr(-1);

        private static readonly Geometry StarGeom = FreezeGeometry("M 0,-7 L 1.9,-1.9 L 7,0 L 1.9,1.9 L 0,7 L -1.9,1.9 L -7,0 L -1.9,-1.9 Z");
        private static readonly Geometry HeartGeom = FreezeGeometry("M 0,5.2 C -4.6,1.8 -6.6,-1.6 -4.6,-4.2 C -3.0,-6.0 -0.9,-5.2 0,-3.2 C 0.9,-5.2 3.0,-6.0 4.6,-4.2 C 6.6,-1.6 4.6,1.8 0,5.2 Z");
        private static readonly Geometry NoteGeom = FreezeGeometry("M -3,3 A 3,2.3 0 1 0 3,3 L 3,-7 L 8,-4.5 L 8,-2 L 3,-4.2 Z");
        private static readonly Geometry SweatGeom = FreezeGeometry("M 0,-7 C 3,-2 5,1 4.2,4.5 C 3.5,6.8 -3.5,6.8 -4.2,4.5 C -5,1 -3,-2 0,-7 Z");
        private static readonly Geometry RectParticleGeom = FreezeGeometry("M -3.5,-2 L 3.5,-2 L 3.5,2 L -3.5,2 Z");
        private static readonly Geometry ButterflyGeom = FreezeGeometry("M 0,0 C -2,-5 -7,-5.5 -6.5,-1.5 C -6,0.5 -3,1 0,0.5 C -2.5,1 -5.2,3 -3.5,4.8 C -2,6 0,3.2 0,1 C 0,3.2 2,6 3.5,4.8 C 5.2,3 2.5,1 0,0.5 C 3,1 6,0.5 6.5,-1.5 C 7,-5.5 2,-5 0,0 Z");

        private static readonly Color[] ConfettiColors = {
            Color.FromRgb(255, 92, 152), Color.FromRgb(255, 226, 76), Color.FromRgb(92, 212, 255),
            Color.FromRgb(122, 232, 128), Color.FromRgb(186, 126, 255), Color.FromRgb(255, 148, 72)
        };

        private readonly bool enableLiveWindow;
        private readonly Canvas rootCanvas;
        private readonly ScaleTransform rootScale = new ScaleTransform(1.0, 1.0);
        private readonly Shapes.Ellipse visitorShadow;
        private readonly Shapes.Ellipse cannonShadow;
        private readonly Image cannonImage;
        private readonly ScaleTransform cannonFlip = new ScaleTransform(1.0, 1.0);
        private readonly Image visitorImage;
        private readonly ScaleTransform visitorFlip = new ScaleTransform(1.0, 1.0);
        private readonly Image propImage;
        private readonly RotateTransform propRotate = new RotateTransform(0.0);
        private readonly Canvas fxCanvas;
        private readonly Shapes.Polyline magicRibbonGlow;
        private readonly Shapes.Polyline magicRibbonCore;
        private readonly Shapes.Ellipse burstRingOuter;
        private readonly Shapes.Ellipse burstRingInner;
        private readonly Shapes.Ellipse hornGlowOuter;
        private readonly Shapes.Ellipse hornGlowInner;
        private readonly Shapes.Path sweatDropPath;
        private readonly TextBlock shockBangText;
        private readonly Shapes.Line[] shockLines = new Shapes.Line[4];
        private readonly Shapes.Path[] fxPool = new Shapes.Path[26];
        private readonly TranslateTransform[] fxOffsets = new TranslateTransform[26];
        private readonly ScaleTransform[] fxScales = new ScaleTransform[26];
        private readonly RotateTransform[] fxRotates = new RotateTransform[26];
        private readonly Border visitorBubble;
        private readonly Shapes.Rectangle visitorBubbleBar;
        private readonly TextBlock visitorBubbleSpeaker;
        private readonly TextBlock visitorBubbleText;
        private readonly Border rdBubble;
        private readonly TextBlock rdBubbleText;

        private Window overlayWindow;
        private readonly Dictionary<Color, Brush> brushCache = new Dictionary<Color, Brush>();
        private Rect lastBounds = Rect.Empty;
        private double appliedScale = 1.0;
        private bool disposed;

        public Canvas RootCanvas { get { return rootCanvas; } }
        public bool IsActiveVisible { get { return rootCanvas.Visibility == Visibility.Visible; } }

        public Mane5VisitOverlay(bool enableLiveWindow)
        {
            this.enableLiveWindow = enableLiveWindow;
            rootCanvas = new Canvas
            {
                Width = Mane5VisitLayout.OverlayWidth,
                Height = Mane5VisitLayout.OverlayHeight,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Background = Brushes.Transparent,
                IsHitTestVisible = false,
                ClipToBounds = true,
                Visibility = Visibility.Collapsed,
                LayoutTransform = rootScale
            };

            cannonShadow = CreateShadowEllipse(72, 9);
            visitorShadow = CreateShadowEllipse(86, 10);
            rootCanvas.Children.Add(cannonShadow);
            rootCanvas.Children.Add(visitorShadow);

            cannonImage = new Image
            {
                Stretch = Stretch.Fill,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = cannonFlip
            };
            RenderOptions.SetBitmapScalingMode(cannonImage, BitmapScalingMode.HighQuality);
            rootCanvas.Children.Add(cannonImage);

            visitorImage = new Image
            {
                Stretch = Stretch.Fill,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = visitorFlip
            };
            RenderOptions.SetBitmapScalingMode(visitorImage, BitmapScalingMode.HighQuality);
            rootCanvas.Children.Add(visitorImage);

            fxCanvas = new Canvas
            {
                Width = Mane5VisitLayout.OverlayWidth,
                Height = Mane5VisitLayout.OverlayHeight,
                Background = Brushes.Transparent,
                IsHitTestVisible = false
            };
            rootCanvas.Children.Add(fxCanvas);

            magicRibbonGlow = new Shapes.Polyline
            {
                StrokeThickness = 7.0,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                Effect = new BlurEffect { Radius = 5.0 }
            };
            magicRibbonCore = new Shapes.Polyline
            {
                Stroke = FreezeBrush(Color.FromArgb(225, 255, 255, 255)),
                StrokeThickness = 2.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            fxCanvas.Children.Add(magicRibbonGlow);
            fxCanvas.Children.Add(magicRibbonCore);

            hornGlowOuter = new Shapes.Ellipse
            {
                Width = 28,
                Height = 28,
                Fill = FreezeBrush(Color.FromArgb(185, 92, 238, 255)),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                Effect = new BlurEffect { Radius = 7.0 }
            };
            hornGlowInner = new Shapes.Ellipse
            {
                Width = 12,
                Height = 12,
                Fill = FreezeBrush(Color.FromArgb(240, 238, 255, 255)),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                Effect = new BlurEffect { Radius = 3.0 }
            };
            fxCanvas.Children.Add(hornGlowOuter);
            fxCanvas.Children.Add(hornGlowInner);

            burstRingOuter = new Shapes.Ellipse
            {
                StrokeThickness = 2.4,
                Fill = Brushes.Transparent,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            burstRingInner = new Shapes.Ellipse
            {
                StrokeThickness = 1.8,
                Fill = Brushes.Transparent,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            fxCanvas.Children.Add(burstRingOuter);
            fxCanvas.Children.Add(burstRingInner);

            sweatDropPath = new Shapes.Path
            {
                Data = SweatGeom,
                Fill = FreezeBrush(Color.FromRgb(135, 226, 255)),
                Stroke = FreezeBrush(Color.FromRgb(28, 124, 198)),
                StrokeThickness = 1.0,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            fxCanvas.Children.Add(sweatDropPath);

            shockBangText = new TextBlock
            {
                Text = "!",
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Foreground = FreezeBrush(Color.FromRgb(255, 224, 72)),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            fxCanvas.Children.Add(shockBangText);
            for (int i = 0; i < shockLines.Length; i++)
            {
                shockLines[i] = new Shapes.Line
                {
                    Stroke = FreezeBrush(Color.FromRgb(255, 232, 118)),
                    StrokeThickness = 2.0,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    IsHitTestVisible = false,
                    Visibility = Visibility.Collapsed
                };
                fxCanvas.Children.Add(shockLines[i]);
            }

            for (int i = 0; i < fxPool.Length; i++)
            {
                ScaleTransform sc = new ScaleTransform(1.0, 1.0);
                RotateTransform rot = new RotateTransform(0.0);
                TranslateTransform tr = new TranslateTransform(0.0, 0.0);
                TransformGroup grp = new TransformGroup();
                grp.Children.Add(sc);
                grp.Children.Add(rot);
                grp.Children.Add(tr);
                Shapes.Path p = new Shapes.Path
                {
                    Data = StarGeom,
                    RenderTransform = grp,
                    IsHitTestVisible = false,
                    Visibility = Visibility.Collapsed
                };
                fxPool[i] = p;
                fxScales[i] = sc;
                fxRotates[i] = rot;
                fxOffsets[i] = tr;
                fxCanvas.Children.Add(p);
            }

            propImage = new Image
            {
                Stretch = Stretch.Fill,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = propRotate
            };
            RenderOptions.SetBitmapScalingMode(propImage, BitmapScalingMode.HighQuality);
            rootCanvas.Children.Add(propImage);

            visitorBubble = BuildBubble(out visitorBubbleBar, out visitorBubbleSpeaker, out visitorBubbleText, false);
            Shapes.Rectangle rdBar;
            TextBlock rdSp;
            rdBubble = BuildBubble(out rdBar, out rdSp, out rdBubbleText, true);
            rdSp.Text = "云宝";
            rdSp.Foreground = FreezeBrush(Color.FromRgb(96, 212, 255));
            rdBar.Fill = FreezeBrush(Color.FromRgb(96, 212, 255));
            rootCanvas.Children.Add(visitorBubble);
            rootCanvas.Children.Add(rdBubble);
        }

        public void Render(Mane5VisitFrame frame, Mane5VisitArt art, Window owner, Rect petBounds, double scale, bool showBubbles, bool reducedMotion)
        {
            if (disposed || frame == null || art == null)
            {
                Hide();
                return;
            }

            double safeScale = Double.IsNaN(scale) || Double.IsInfinity(scale) || scale <= 0.0 ? 1.0 : scale;
            if (Math.Abs(appliedScale - safeScale) > 0.0001)
            {
                appliedScale = safeScale;
                rootScale.ScaleX = safeScale;
                rootScale.ScaleY = safeScale;
            }

            rootCanvas.Opacity = Math.Max(0.0, Math.Min(1.0, frame.FadeOpacity));
            rootCanvas.Visibility = Visibility.Visible;

            bool fromRight = frame.ApproachFromRight;
            double vScale = Mane5VisitLayout.VisitorRenderScale;

            // 1. Standalone Party Cannon
            if (frame.ShowStandaloneCannon)
            {
                BitmapSource canBmp = art.GetVisitorSprite("pinkie/cannon_" + (frame.CannonWheelFrame % 8).ToString("00"));
                if (canBmp != null)
                {
                    PlaceSprite(cannonImage, cannonFlip, canBmp, frame.CannonPreviewX, 0.0, fromRight, fromRight, vScale);
                    Point shPos = Mane5VisitLayout.PreviewToOverlay(frame.CannonPreviewX - 24.0, Mane5VisitLayout.PreviewGroundY, fromRight);
                    Canvas.SetLeft(cannonShadow, shPos.X - cannonShadow.Width * 0.5);
                    Canvas.SetTop(cannonShadow, shPos.Y - cannonShadow.Height * 0.5);
                    cannonShadow.Visibility = Visibility.Visible;
                }
                else
                {
                    cannonImage.Visibility = Visibility.Collapsed;
                    cannonShadow.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                cannonImage.Visibility = Visibility.Collapsed;
                cannonShadow.Visibility = Visibility.Collapsed;
            }

            // 2. Visiting Pony Sprite + Ground Shadow
            BitmapSource visBmp = art.GetVisitorSprite(frame.VisitorSpriteKey);
            if (visBmp != null && frame.VisitorPreviewX > -125.0 && frame.VisitorPreviewX < 680.0)
            {
                bool flipVis = frame.VisitorMirror ^ fromRight;
                PlaceSprite(visitorImage, visitorFlip, visBmp, frame.VisitorPreviewX, frame.VisitorLift, flipVis, fromRight, vScale);
                Point vs = Mane5VisitLayout.PreviewToOverlay(frame.VisitorPreviewX, Mane5VisitLayout.PreviewGroundY, fromRight);
                double sw = Math.Max(46.0, (frame.Visitor == Mane5Visitor.PinkiePie && !frame.ShowStandaloneCannon ? 114.0 : 82.0) - frame.VisitorLift * 0.55);
                visitorShadow.Width = sw;
                visitorShadow.Opacity = Math.Max(0.28, 0.72 - frame.VisitorLift * 0.011);
                Canvas.SetLeft(visitorShadow, vs.X - sw * 0.5);
                Canvas.SetTop(visitorShadow, vs.Y - visitorShadow.Height * 0.5);
                visitorShadow.Visibility = Visibility.Visible;
            }
            else
            {
                visitorImage.Visibility = Visibility.Collapsed;
                visitorShadow.Visibility = Visibility.Collapsed;
            }

            // 3. Flying / Floating Prop
            BitmapSource propBmp = art.GetProp(frame.PropKey);
            if (propBmp != null)
            {
                double pw = propBmp.PixelWidth * frame.PropScale * Mane5VisitLayout.WorldScale;
                double ph = propBmp.PixelHeight * frame.PropScale * Mane5VisitLayout.WorldScale;
                Point pp = Mane5VisitLayout.PreviewToOverlay(frame.PropPreviewX, frame.PropPreviewY, fromRight);
                propImage.Source = propBmp;
                propImage.Width = pw;
                propImage.Height = ph;
                propRotate.Angle = fromRight ? -frame.PropAngleDeg : frame.PropAngleDeg;
                Canvas.SetLeft(propImage, pp.X - pw * 0.5);
                Canvas.SetTop(propImage, pp.Y - ph * 0.5);
                propImage.Visibility = Visibility.Visible;
            }
            else
            {
                propImage.Visibility = Visibility.Collapsed;
            }

            // 4. Lightweight Vector FX Layer
            RenderEffects(frame, fromRight, reducedMotion);

            // 5. Dual Speech Bubbles (always un-mirrored!)
            UpdateSpeechBubbles(frame, fromRight, showBubbles);

            // 6. Sync Live Click-Through Overlay Window Placement
            if (enableLiveWindow && owner != null && owner.IsVisible && !Double.IsNaN(petBounds.Left) && !Double.IsNaN(petBounds.Top) &&
                new WindowInteropHelper(owner).Handle != IntPtr.Zero)
            {
                Point origin = Mane5VisitLayout.ComputeOverlayOrigin(petBounds, safeScale, fromRight);
                double targetW = Mane5VisitLayout.OverlayWidth * safeScale;
                double targetH = Mane5VisitLayout.OverlayHeight * safeScale;
                if (overlayWindow == null)
                {
                    overlayWindow = CreateOverlayWindow(owner, owner.Topmost);
                    lastBounds = Rect.Empty;
                }
                if (overlayWindow.Topmost != owner.Topmost) overlayWindow.Topmost = owner.Topmost;
                if (lastBounds.IsEmpty || Math.Abs(lastBounds.X - origin.X) > 0.25) overlayWindow.Left = origin.X;
                if (lastBounds.IsEmpty || Math.Abs(lastBounds.Y - origin.Y) > 0.25) overlayWindow.Top = origin.Y;
                if (lastBounds.IsEmpty || Math.Abs(lastBounds.Width - targetW) > 0.25) overlayWindow.Width = targetW;
                if (lastBounds.IsEmpty || Math.Abs(lastBounds.Height - targetH) > 0.25) overlayWindow.Height = targetH;
                lastBounds = new Rect(origin.X, origin.Y, targetW, targetH);
                if (!overlayWindow.IsVisible) overlayWindow.Show();
            }
            else if (overlayWindow != null && overlayWindow.IsVisible)
            {
                overlayWindow.Hide();
            }
        }

        public void Hide()
        {
            rootCanvas.Visibility = Visibility.Collapsed;
            visitorImage.Visibility = Visibility.Collapsed;
            cannonImage.Visibility = Visibility.Collapsed;
            propImage.Visibility = Visibility.Collapsed;
            visitorBubble.Visibility = Visibility.Collapsed;
            rdBubble.Visibility = Visibility.Collapsed;
            if (overlayWindow != null && overlayWindow.IsVisible)
                overlayWindow.Hide();
        }

        private void PlaceSprite(Image target, ScaleTransform flip, BitmapSource bmp, double previewCenterX, double liftPreview, bool mirrorX, bool approachFromRight, double scale)
        {
            double w = bmp.PixelWidth * scale;
            double h = bmp.PixelHeight * scale;
            // All visitor sprites are 260px tall with planted hooves at raw y = 244 (16px above bottom).
            double footOffset = (260.0 - 16.0) * scale;
            Point pos = Mane5VisitLayout.PreviewToOverlay(previewCenterX, Mane5VisitLayout.PreviewGroundY - liftPreview, approachFromRight);
            target.Source = bmp;
            target.Width = w;
            target.Height = h;
            flip.ScaleX = mirrorX ? -1.0 : 1.0;
            Canvas.SetLeft(target, pos.X - w * 0.5);
            Canvas.SetTop(target, pos.Y - footOffset);
            target.Visibility = Visibility.Visible;
        }

        private void RenderEffects(Mane5VisitFrame f, bool fromRight, bool reducedMotion)
        {
            int pIdx = 0;

            // Magic ribbon (Twilight book / Rarity sunglasses)
            if (!reducedMotion && f.FxMagicRibbon && f.FxRibbonProgress > 0.02 && f.FxRibbonFade > 0.02)
            {
                PointCollection pts = new PointCollection(20);
                double uStart = Math.Max(0.0, f.FxRibbonProgress - 0.60);
                for (int k = 0; k <= 18; k++)
                {
                    double u = uStart + (f.FxRibbonProgress - uStart) * (k / 18.0);
                    double omt = 1.0 - u;
                    double px = omt * omt * f.FxRibbonP0X + 2.0 * omt * u * f.FxRibbonP1X + u * u * f.FxRibbonP2X;
                    double py = omt * omt * f.FxRibbonP0Y + 2.0 * omt * u * f.FxRibbonP1Y + u * u * f.FxRibbonP2Y;
                    pts.Add(Mane5VisitLayout.PreviewToOverlay(px, py, fromRight));
                }
                Color rc = ParseColor(f.FxRibbonHex, Color.FromRgb(92, 238, 255));
                magicRibbonGlow.Points = pts;
                magicRibbonGlow.Stroke = CachedBrush(rc);
                magicRibbonGlow.Opacity = 0.72 * f.FxRibbonFade;
                magicRibbonGlow.Visibility = Visibility.Visible;
                magicRibbonCore.Points = pts;
                magicRibbonCore.Opacity = f.FxRibbonFade * 0.85;
                magicRibbonCore.Visibility = Visibility.Visible;
            }
            else
            {
                magicRibbonGlow.Visibility = Visibility.Collapsed;
                magicRibbonCore.Visibility = Visibility.Collapsed;
            }

            // Rarity horn glow
            if (!reducedMotion && f.FxRarityHornGlow && f.FxRarityHornFade > 0.02)
            {
                Point hp = Mane5VisitLayout.PreviewToOverlay(f.FxRarityHornX, f.FxRarityHornY, fromRight);
                double pulse = 1.0 + 0.14 * Math.Sin(f.ElapsedSec * 16.0);
                hornGlowOuter.Width = 28 * pulse;
                hornGlowOuter.Height = 28 * pulse;
                hornGlowOuter.Opacity = f.FxRarityHornFade;
                Canvas.SetLeft(hornGlowOuter, hp.X - hornGlowOuter.Width * 0.5);
                Canvas.SetTop(hornGlowOuter, hp.Y - hornGlowOuter.Height * 0.5);
                hornGlowOuter.Visibility = Visibility.Visible;

                hornGlowInner.Opacity = f.FxRarityHornFade;
                Canvas.SetLeft(hornGlowInner, hp.X - 6);
                Canvas.SetTop(hornGlowInner, hp.Y - 6);
                hornGlowInner.Visibility = Visibility.Visible;
            }
            else
            {
                hornGlowOuter.Visibility = Visibility.Collapsed;
                hornGlowInner.Visibility = Visibility.Collapsed;
            }

            // Impact / Catch burst rings + radial stars
            if (!reducedMotion && f.FxBurstProgress > 0.0 && f.FxBurstProgress < 1.0)
            {
                double age = f.FxBurstProgress;
                Point bp = Mane5VisitLayout.PreviewToOverlay(f.FxBurstPreviewX, f.FxBurstPreviewY, fromRight);
                double r1 = (7.0 + 28.0 * age) * Mane5VisitLayout.WorldScale;
                double r2 = (4.0 + 18.0 * age) * Mane5VisitLayout.WorldScale;
                Color c1 = ParseColor(f.FxBurstPrimaryHex, Colors.Gold);
                Color c2 = ParseColor(f.FxBurstSecondaryHex, Colors.White);
                burstRingOuter.Width = r1 * 2.0; burstRingOuter.Height = r1 * 2.0;
                burstRingOuter.Stroke = CachedBrush(c1);
                burstRingOuter.Opacity = 0.92 * (1.0 - age);
                Canvas.SetLeft(burstRingOuter, bp.X - r1); Canvas.SetTop(burstRingOuter, bp.Y - r1);
                burstRingOuter.Visibility = Visibility.Visible;

                burstRingInner.Width = r2 * 2.0; burstRingInner.Height = r2 * 2.0;
                burstRingInner.Stroke = CachedBrush(c2);
                burstRingInner.Opacity = 0.82 * (1.0 - age);
                Canvas.SetLeft(burstRingInner, bp.X - r2); Canvas.SetTop(burstRingInner, bp.Y - r2);
                burstRingInner.Visibility = Visibility.Visible;

                for (int k = 0; k < 6 && pIdx < fxPool.Length; k++)
                {
                    double ang = k * Math.PI / 3.0 + 0.3;
                    double dist = (10.0 + 28.0 * age) * Mane5VisitLayout.WorldScale;
                    Color sc = f.Visitor == Mane5Visitor.PinkiePie ? ConfettiColors[k % ConfettiColors.Length] : c2;
                    EmitFxParticle(ref pIdx, StarGeom, bp.X + Math.Cos(ang) * dist, bp.Y + Math.Sin(ang) * dist,
                        0.85 * (1.0 - age * 0.45), age * 90.0, sc, 1.0 - age);
                }
            }
            else
            {
                burstRingOuter.Visibility = Visibility.Collapsed;
                burstRingInner.Visibility = Visibility.Collapsed;
            }

            // Twilight comic sweat drop
            if (!reducedMotion && f.FxSweatDrop)
            {
                double a = Math.Min(1.0, f.FxSweatAge * 5.0) * Math.Max(0.0, 1.0 - Math.Max(0.0, (f.FxSweatAge - 0.7) / 0.3));
                Point sp = Mane5VisitLayout.PreviewToOverlay(456.0 + f.RdDx + 22.0, 114.0 + f.FxSweatAge * 14.0 + f.RdDy, fromRight);
                Canvas.SetLeft(sweatDropPath, sp.X);
                Canvas.SetTop(sweatDropPath, sp.Y);
                sweatDropPath.Opacity = a;
                sweatDropPath.Visibility = a > 0.03 ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                sweatDropPath.Visibility = Visibility.Collapsed;
            }

            // Pinkie shock "!" & radial comic lines
            if (!reducedMotion && f.FxShockLines && f.FxShockAlpha > 0.03)
            {
                Point bang = Mane5VisitLayout.PreviewToOverlay(456.0 + f.RdDx - 38.0, 280.0 - 196.0 + f.RdDy, fromRight);
                Canvas.SetLeft(shockBangText, bang.X - 6);
                Canvas.SetTop(shockBangText, bang.Y - 10);
                shockBangText.Opacity = f.FxShockAlpha;
                shockBangText.Visibility = Visibility.Visible;
                double[] degs = { -145, -110, -70, -35 };
                for (int i = 0; i < 4; i++)
                {
                    double ang = degs[i] * Math.PI / 180.0;
                    double p0x = 456.0 + f.RdDx - 16.0 + Math.Cos(ang) * 38.0;
                    double p0y = 280.0 - 175.0 + f.RdDy + Math.Sin(ang) * 28.0;
                    Point s0 = Mane5VisitLayout.PreviewToOverlay(p0x, p0y, fromRight);
                    Point s1 = Mane5VisitLayout.PreviewToOverlay(p0x + Math.Cos(ang) * 14.0, p0y + Math.Sin(ang) * 12.0, fromRight);
                    shockLines[i].X1 = s0.X; shockLines[i].Y1 = s0.Y;
                    shockLines[i].X2 = s1.X; shockLines[i].Y2 = s1.Y;
                    shockLines[i].Opacity = f.FxShockAlpha;
                    shockLines[i].Visibility = Visibility.Visible;
                }
            }
            else
            {
                shockBangText.Visibility = Visibility.Collapsed;
                for (int i = 0; i < 4; i++) shockLines[i].Visibility = Visibility.Collapsed;
            }

            if (!reducedMotion)
            {
                // Applejack eager stars
                if (f.FxCiderStars)
                {
                    double[,] pts = { { 392, 126, 0.0 }, { 416, 108, 1.8 } };
                    for (int k = 0; k < 2; k++)
                    {
                        double pulse = 0.45 + 0.55 * Math.Abs(Math.Sin(f.ElapsedSec * 7.5 + pts[k, 2]));
                        Point pt = Mane5VisitLayout.PreviewToOverlay(pts[k, 0], pts[k, 1], fromRight);
                        EmitFxParticle(ref pIdx, StarGeom, pt.X, pt.Y, 0.8 * pulse, f.ElapsedSec * 40, Color.FromRgb(255, 232, 108), pulse);
                    }
                }
                // Applejack cider bubbles
                if (f.FxCiderBubbles)
                {
                    for (int k = 0; k < 8; k++)
                    {
                        double age = f.FxCiderBubbleAge - k * 0.14;
                        if (age < 0.0 || age > 1.25) continue;
                        double p = age / 1.25;
                        double bx = 426.0 + ((k % 3) - 1) * 18.0 + Math.Sin(p * 6.0 + k) * 5.0;
                        double by = 158.0 - 52.0 * p;
                        Point pt = Mane5VisitLayout.PreviewToOverlay(bx, by, fromRight);
                        double op = 1.0 - Math.Max(0.0, (p - 0.55) / 0.45);
                        EmitFxParticle(ref pIdx, StarGeom, pt.X, pt.Y, 0.58, 0.0, Color.FromRgb(255, 224, 118), op * 0.9);
                    }
                }
                // Pinkie Party Cannon confetti
                if (f.FxCannonBoom && f.FxCannonBoomAge < 2.1)
                {
                    double age = f.FxCannonBoomAge;
                    double op = 1.0 - Math.Max(0.0, (age - 1.25) / 0.85);
                    for (int k = 0; k < 16; k++)
                    {
                        double ang = (-0.44 + (k / 15.0) * 0.56) * Math.PI;
                        double spd = 125.0 + (k % 5) * 32.0;
                        double cx = 308.0 + Math.Cos(ang) * spd * age * 0.85;
                        double cy = 160.0 + (Math.Sin(ang) * spd - 45.0) * age + 70.0 * age * age;
                        if (cy > 282.0) continue;
                        Point pt = Mane5VisitLayout.PreviewToOverlay(cx, cy, fromRight);
                        EmitFxParticle(ref pIdx, (k % 2 == 0) ? StarGeom : RectParticleGeom, pt.X, pt.Y, 0.78, age * 280 + k * 45, ConfettiColors[k % ConfettiColors.Length], op);
                    }
                }
                // Fluttershy butterflies (kept cleanly clear of her yellow wings!) + hearts & notes
                if (f.FxButterflies)
                {
                    double sw = f.FxButterflySwirl;
                    double b1x = f.VisitorPreviewX - 84.0 + Math.Sin(f.ElapsedSec * 2.6 * sw) * 10.0;
                    double b1y = 280.0 - 182.0 - f.VisitorLift + Math.Cos(f.ElapsedSec * 3.5 * sw) * 8.0;
                    double b2x = f.VisitorPreviewX + 70.0 + Math.Cos(f.ElapsedSec * 2.4 * sw) * 10.0;
                    double b2y = 280.0 - 170.0 - f.VisitorLift + Math.Sin(f.ElapsedSec * 3.2 * sw) * 8.0;
                    Point p1 = Mane5VisitLayout.PreviewToOverlay(b1x, b1y, fromRight);
                    Point p2 = Mane5VisitLayout.PreviewToOverlay(b2x, b2y, fromRight);
                    EmitFxParticle(ref pIdx, ButterflyGeom, p1.X, p1.Y, 0.92, Math.Sin(f.ElapsedSec * 10) * 16, Color.FromRgb(255, 178, 210), 0.92);
                    EmitFxParticle(ref pIdx, ButterflyGeom, p2.X, p2.Y, 0.84, Math.Cos(f.ElapsedSec * 9) * 16, Color.FromRgb(162, 234, 245), 0.92);
                }
                if (f.FxHeartsNotes)
                {
                    double[,] hns = { { 268, 118, 0.0, 0 }, { 296, 102, 0.16, 1 }, { 322, 125, 0.32, 0 }, { 346, 108, 0.48, 1 }, { 280, 132, 0.65, 1 } };
                    for (int k = 0; k < 5; k++)
                    {
                        double age = f.FxHeartsNotesAge - hns[k, 2];
                        if (age < 0.0 || age > 1.20) continue;
                        double p = age / 1.20;
                        double px = hns[k, 0] + Math.Sin(p * 6.0) * 7.0;
                        double py = hns[k, 1] - 38.0 * p;
                        Point pt = Mane5VisitLayout.PreviewToOverlay(px, py, fromRight);
                        double op = 1.0 - Math.Max(0.0, (p - 0.55) / 0.45);
                        bool isHeart = hns[k, 3] > 0.5;
                        EmitFxParticle(ref pIdx, isHeart ? HeartGeom : NoteGeom, pt.X, pt.Y, 0.92, 0.0,
                            isHeart ? Color.FromRgb(255, 146, 192) : Color.FromRgb(255, 214, 132), op);
                    }
                }
                // Rarity lens glint + glam stars
                if (f.FxLensGlintAge > 0.0 && f.FxLensGlintAge < 1.0)
                {
                    double s = Math.Sin(f.FxLensGlintAge * Math.PI);
                    Point g1 = Mane5VisitLayout.PreviewToOverlay(f.FxLensGlintX, f.FxLensGlintY, fromRight);
                    Point g2 = Mane5VisitLayout.PreviewToOverlay(f.FxLensGlintX - 24.0, f.FxLensGlintY + 2.0, fromRight);
                    EmitFxParticle(ref pIdx, StarGeom, g1.X, g1.Y, 1.9 * s, f.FxLensGlintAge * 60, Colors.White, s);
                    EmitFxParticle(ref pIdx, StarGeom, g2.X, g2.Y, 1.1 * s, -f.FxLensGlintAge * 50, Color.FromRgb(168, 246, 255), s);
                }
                if (f.FxRarityGlamLeft)
                {
                    double[,] gl = { { 154, 134, 0.0 }, { 214, 108, 0.35 }, { 276, 138, 0.7 }, { 166, 224, 0.5 } };
                    for (int k = 0; k < 4; k++)
                    {
                        double pulse = 0.45 + 0.55 * Math.Sin(f.ElapsedSec * 8.0 + gl[k, 2] * 6.28);
                        Point pt = Mane5VisitLayout.PreviewToOverlay(gl[k, 0], gl[k, 1] + Math.Sin(f.ElapsedSec * 3.0 + k) * 3.5, fromRight);
                        Color sc = (k % 2 == 0) ? Color.FromRgb(124, 240, 255) : Color.FromRgb(234, 198, 255);
                        EmitFxParticle(ref pIdx, StarGeom, pt.X, pt.Y, 0.72 * (0.65 + 0.35 * pulse), 0.0, sc, pulse * f.FxRarityGlamLeftFade);
                    }
                }
                if (f.FxRarityGlamRight)
                {
                    double[,] gs = { { 385, 118, 0.1 }, { 445, 96, 0.4 }, { 505, 122, 0.7 }, { 522, 198, 0.5 }, { 508, 248, 0.3 }, { 418, 232, 0.15 } };
                    for (int k = 0; k < 6; k++)
                    {
                        double pulse = 0.45 + 0.55 * Math.Sin(f.ElapsedSec * 8.5 + gs[k, 2] * 6.28);
                        Point pt = Mane5VisitLayout.PreviewToOverlay(gs[k, 0], gs[k, 1] + Math.Sin(f.ElapsedSec * 3.0 + k) * 4.0, fromRight);
                        Color sc = (k % 2 == 0) ? Color.FromRgb(124, 240, 255) : Color.FromRgb(255, 238, 122);
                        EmitFxParticle(ref pIdx, StarGeom, pt.X, pt.Y, 0.78 * (0.65 + 0.4 * pulse), 0.0, sc, pulse * f.FxRarityGlamRightFade);
                    }
                }
            }

            for (int i = pIdx; i < fxPool.Length; i++)
                fxPool[i].Visibility = Visibility.Collapsed;
        }

        private void EmitFxParticle(ref int idx, Geometry geom, double x, double y, double scale, double rotDeg, Color col, double opacity)
        {
            if (idx >= fxPool.Length || opacity <= 0.03) return;
            Shapes.Path p = fxPool[idx];
            p.Data = geom;
            p.Fill = CachedBrush(col);
            p.Opacity = Math.Max(0.0, Math.Min(1.0, opacity));
            fxScales[idx].ScaleX = scale;
            fxScales[idx].ScaleY = scale;
            fxRotates[idx].Angle = rotDeg;
            fxOffsets[idx].X = x;
            fxOffsets[idx].Y = y;
            p.Visibility = Visibility.Visible;
            idx++;
        }

        private Brush CachedBrush(Color col)
        {
            Brush cached;
            if (brushCache.TryGetValue(col, out cached)) return cached;
            Brush created = FreezeBrush(col);
            if (brushCache.Count < 48) brushCache[col] = created;
            return created;
        }

        private void UpdateSpeechBubbles(Mane5VisitFrame f, bool fromRight, bool showBubbles)
        {
            if (!showBubbles)
            {
                visitorBubble.Visibility = Visibility.Collapsed;
                rdBubble.Visibility = Visibility.Collapsed;
                return;
            }

            if (f.VisitorBubbleOpacity > 0.03 && !String.IsNullOrEmpty(f.VisitorText))
            {
                Color acc = ParseColor(f.VisitorAccentHex, Color.FromRgb(156, 224, 255));
                Brush accBrush = CachedBrush(acc);
                visitorBubbleBar.Fill = accBrush;
                visitorBubbleBar.Visibility = f.VisitorWhisper ? Visibility.Collapsed : Visibility.Visible;
                visitorBubbleSpeaker.Text = f.VisitorSpeaker;
                visitorBubbleSpeaker.Foreground = accBrush;
                visitorBubbleText.Text = f.VisitorText;
                visitorBubbleText.FontSize = f.VisitorWhisper ? 10.0 : 11.5;
                visitorBubble.MaxWidth = f.VisitorWhisper ? 175.0 : 255.0;
                visitorBubble.Opacity = f.VisitorBubbleOpacity * (f.VisitorWhisper ? 0.85 : 1.0);
                visitorBubble.Visibility = Visibility.Visible;
                visitorBubble.Measure(new Size(visitorBubble.MaxWidth, 120));
                double bw = visitorBubble.DesiredSize.Width;
                Point anchor = Mane5VisitLayout.PreviewToOverlay(200.0, 20.0, fromRight);
                double bx = Math.Max(8.0, Math.Min(Mane5VisitLayout.OverlayWidth - bw - 8.0, anchor.X - bw * 0.5));
                Canvas.SetLeft(visitorBubble, bx);
                Canvas.SetTop(visitorBubble, f.VisitorWhisper ? 24.0 : 8.0);
            }
            else
            {
                visitorBubble.Visibility = Visibility.Collapsed;
            }

            if (f.RdBubbleOpacity > 0.03 && !String.IsNullOrEmpty(f.RdText))
            {
                rdBubbleText.Text = f.RdText;
                rdBubble.Opacity = f.RdBubbleOpacity;
                rdBubble.Visibility = Visibility.Visible;
                rdBubble.Measure(new Size(rdBubble.MaxWidth, 120));
                double bw = rdBubble.DesiredSize.Width;
                Point anchor = Mane5VisitLayout.PreviewToOverlay(456.0, 20.0, fromRight);
                double bx = Math.Max(8.0, Math.Min(Mane5VisitLayout.OverlayWidth - bw - 8.0, anchor.X - bw * 0.5));
                Canvas.SetLeft(rdBubble, bx);
                Canvas.SetTop(rdBubble, 8.0);
            }
            else
            {
                rdBubble.Visibility = Visibility.Collapsed;
            }
        }

        private static Border BuildBubble(out Shapes.Rectangle topBar, out TextBlock speaker, out TextBlock body, bool isRd)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = FreezeBrush(Color.FromArgb(236, 25, 34, 52)),
                BorderBrush = FreezeBrush(Color.FromArgb(160, 96, 140, 192)),
                BorderThickness = new Thickness(1),
                MaxWidth = 255,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            StackPanel sp = new StackPanel { IsHitTestVisible = false };
            topBar = new Shapes.Rectangle
            {
                Height = 2.5,
                RadiusX = 1,
                RadiusY = 1,
                Margin = new Thickness(8, 0, 8, 0),
                IsHitTestVisible = false
            };
            speaker = new TextBlock
            {
                FontSize = 10.0,
                FontWeight = FontWeights.Bold,
                Padding = new Thickness(9, 3, 9, 0),
                IsHitTestVisible = false
            };
            body = new TextBlock
            {
                FontSize = 11.5,
                Foreground = FreezeBrush(Color.FromRgb(238, 245, 255)),
                TextWrapping = TextWrapping.Wrap,
                Padding = new Thickness(9, 1, 9, 5),
                IsHitTestVisible = false
            };
            sp.Children.Add(topBar);
            sp.Children.Add(speaker);
            sp.Children.Add(body);
            b.Child = sp;
            return b;
        }

        private static Shapes.Ellipse CreateShadowEllipse(double w, double h)
        {
            return new Shapes.Ellipse
            {
                Width = w,
                Height = h,
                Fill = FreezeBrush(Color.FromArgb(95, 6, 12, 24)),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                Effect = new BlurEffect { Radius = 7.0 }
            };
        }

        private Window CreateOverlayWindow(Window owner, bool topmost)
        {
            Window win = new Window
            {
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.Manual,
                WindowStartupLocation = WindowStartupLocation.Manual,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                ShowActivated = false,
                Focusable = false,
                IsHitTestVisible = false,
                Topmost = topmost,
                UseLayoutRounding = true,
                SnapsToDevicePixels = true,
                Content = rootCanvas
            };
            if (owner != null) win.Owner = owner;
            win.SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(win).Handle;
                DesktopInterop.ApplyClickThroughOverlayStyles(hwnd);
                HwndSource source = HwndSource.FromHwnd(hwnd);
                if (source != null) source.AddHook(OverlayWindowMessage);
            };
            return win;
        }

        private static IntPtr OverlayWindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmMouseActivate) { handled = true; return MaNoActivate; }
            if (msg == WmNcHitTest) { handled = true; return HtTransparent; }
            return IntPtr.Zero;
        }

        private static Geometry FreezeGeometry(string pathData)
        {
            Geometry g = Geometry.Parse(pathData);
            if (g.CanFreeze && !g.IsFrozen) g.Freeze();
            return g;
        }

        private static Brush FreezeBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static Color ParseColor(string hex, Color fallback)
        {
            if (String.IsNullOrEmpty(hex)) return fallback;
            try { return (Color)ColorConverter.ConvertFromString(hex); }
            catch { return fallback; }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (overlayWindow != null)
            {
                Window w = overlayWindow;
                overlayWindow = null;
                try { w.Content = null; w.Close(); }
                catch { }
            }
        }
    }
}
