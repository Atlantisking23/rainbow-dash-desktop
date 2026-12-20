using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace RainbowDashDesktop
{
    internal enum PatrolMode { Flight, Walk }
    internal enum PatrolRangePreset { Short, Medium, Long, Full }
    internal enum WalkPathPattern { CurvedArc, SCurve, DiagonalDrift, MultiWaypointPause }
    internal enum FlightPathStyle { HighArc, WaveSwoop, LoopingSweep }

    internal struct CubicSegment
    {
        public readonly Point P0, P1, P2, P3;

        public CubicSegment(Point p0, Point p1, Point p2, Point p3)
        {
            P0 = p0;
            P1 = p1;
            P2 = p2;
            P3 = p3;
        }

        public Point Eval(double t)
        {
            double c = t < 0 ? 0 : t > 1 ? 1 : t;
            double u = 1.0 - c;
            double uu = u * u, cc = c * c;
            double uuu = uu * u, ccc = cc * c;
            return new Point(
                uuu * P0.X + 3.0 * uu * c * P1.X + 3.0 * u * cc * P2.X + ccc * P3.X,
                uuu * P0.Y + 3.0 * uu * c * P1.Y + 3.0 * u * cc * P2.Y + ccc * P3.Y);
        }

        public Vector Tangent(double t)
        {
            double c = t < 0 ? 0 : t > 1 ? 1 : t;
            double u = 1.0 - c;
            double dx = 3.0 * u * u * (P1.X - P0.X) + 6.0 * u * c * (P2.X - P1.X) + 3.0 * c * c * (P3.X - P2.X);
            double dy = 3.0 * u * u * (P1.Y - P0.Y) + 6.0 * u * c * (P2.Y - P1.Y) + 3.0 * c * c * (P3.Y - P2.Y);
            return new Vector(dx, dy);
        }

        public double ApproximateLength(int steps)
        {
            int count = Math.Max(4, steps);
            double length = 0;
            Point prev = P0;
            for (int i = 1; i <= count; i++)
            {
                Point cur = Eval((double)i / count);
                double dx = cur.X - prev.X, dy = cur.Y - prev.Y;
                length += Math.Sqrt(dx * dx + dy * dy);
                prev = cur;
            }
            return length;
        }
    }

    internal sealed class WalkArt
    {
        public const int FrameCount = 8;
        private readonly BitmapSource[] frames = new BitmapSource[FrameCount];
        public bool Complete { get; private set; }

        public WalkArt(string assets)
        {
            Complete = true;
            if (String.IsNullOrWhiteSpace(assets)) { Complete = false; return; }
            for (int i = 0; i < FrameCount; i++)
            {
                string file = Path.Combine(assets, "walk", "walk_" + i.ToString("00", CultureInfo.InvariantCulture) + ".png");
                if (!File.Exists(file)) { Complete = false; continue; }
                try
                {
                    BitmapImage bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.UriSource = new Uri(Path.GetFullPath(file), UriKind.Absolute);
                    bitmap.EndInit();
                    bitmap.Freeze();
                    if (bitmap.PixelWidth != 512 || bitmap.PixelHeight != 512) Complete = false;
                    frames[i] = bitmap;
                }
                catch (Exception ex)
                {
                    if (App.IsFatalRenderFailure(ex)) throw;
                    Complete = false;
                    App.Log("WalkArt " + i.ToString(CultureInfo.InvariantCulture), ex);
                }
            }
        }

        public BitmapSource Get(int frame)
        {
            if (frames.Length == 0) return null;
            int idx = ((frame % frames.Length) + frames.Length) % frames.Length;
            return frames[idx];
        }
    }

    internal sealed class PetPatrolRoute
    {
        public const long DurationMs = 1510;
        public const long FastSwoopDurationMs = 980;
        public const long TakeoffLeadMs = 130;
        public const long LandingMs = 170;
        public const int WalkFrameMs = 95;
        public const double WalkSpeedDipPerSec = 68.0;
        public const long MinWalkDurationMs = 1600;
        public const long MaxWalkDurationMs = 20000;
        private const double MinDistance = 72;
        private const double MaxDistance = 168;
        private const double MinWalkDistance = 110;
        private const double EdgeMargin = 24;
        private const double Lift = 26;
        private const double FastSwoopLift = 34;

        public readonly Point Start, Landing;
        public readonly long StartedAt;
        public readonly bool FastSwoop;
        public readonly PatrolMode Mode;
        public readonly PatrolRangePreset Range;
        public readonly WalkPathPattern WalkPattern;
        public readonly FlightPathStyle FlightStyle;
        private readonly CubicSegment seg1;
        private readonly CubicSegment seg2;
        private readonly bool hasTwoSegments;
        private readonly long seg1DurationMs;
        private readonly long pauseDurationMs;
        private readonly long seg2DurationMs;
        private readonly long durationMs;
        private readonly int walkFrameMs;
        private readonly double windowArcHeight;
        private readonly double minWindowY;

        public bool IsWalk { get { return Mode == PatrolMode.Walk; } }
        public bool HasMidPause { get { return hasTwoSegments && pauseDurationMs > 0; } }
        public long PauseStartAgeMs { get { return seg1DurationMs; } }
        public long PauseEndAgeMs { get { return seg1DurationMs + pauseDurationMs; } }
        public Point MidWaypoint { get { return seg1.P3; } }
        public long EffectiveDurationMs { get { return durationMs; } }
        public int WalkFrameDurationMs { get { return walkFrameMs; } }
        public double WindowArcHeight { get { return windowArcHeight; } }
        public bool FacesRight { get { return Landing.X > Start.X; } }

        private PetPatrolRoute(Point start, Point landing, long now, bool fastSwoop, PatrolMode mode,
            PatrolRangePreset range, WalkPathPattern walkPattern, FlightPathStyle flightStyle,
            CubicSegment first, bool twoSegs, CubicSegment second,
            long firstMs, long pauseMs, long secondMs, int frameMs, double arcHeight, double clampTop)
        {
            Start = start;
            Landing = landing;
            StartedAt = now;
            FastSwoop = fastSwoop;
            Mode = mode;
            Range = range;
            WalkPattern = walkPattern;
            FlightStyle = flightStyle;
            seg1 = first;
            hasTwoSegments = twoSegs;
            seg2 = second;
            seg1DurationMs = Math.Max(1, firstMs);
            pauseDurationMs = twoSegs ? Math.Max(0, pauseMs) : 0;
            seg2DurationMs = twoSegs ? Math.Max(1, secondMs) : 0;
            durationMs = twoSegs ? seg1DurationMs + pauseDurationMs + seg2DurationMs : seg1DurationMs;
            walkFrameMs = frameMs > 0 ? frameMs : WalkFrameMs;
            windowArcHeight = Math.Max(0, arcHeight);
            minWindowY = clampTop;
        }

        public static bool ShouldFaceRightForPosition(double windowLeft, double windowWidth, Rect monitorWorkArea, bool previousFacesRight)
        {
            if (monitorWorkArea.IsEmpty || monitorWorkArea.Width <= 0) return previousFacesRight;
            double centerX = windowLeft + Math.Max(0, windowWidth) * 0.5;
            double midX = monitorWorkArea.Left + monitorWorkArea.Width * 0.5;
            const double Deadzone = 8.0;
            if (centerX < midX - Deadzone) return true;
            if (centerX > midX + Deadzone) return false;
            return previousFacesRight;
        }

        public static PatrolRangePreset ParseRange(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return PatrolRangePreset.Long;
            switch (value.Trim().ToLowerInvariant())
            {
                case "short": return PatrolRangePreset.Short;
                case "medium": return PatrolRangePreset.Medium;
                case "long": return PatrolRangePreset.Long;
                case "full": return PatrolRangePreset.Full;
                default: return PatrolRangePreset.Long;
            }
        }

        public static string RangeKey(PatrolRangePreset range)
        {
            switch (range)
            {
                case PatrolRangePreset.Short: return "short";
                case PatrolRangePreset.Medium: return "medium";
                case PatrolRangePreset.Full: return "full";
                default: return "long";
            }
        }

        public static PetPatrolRoute Plan(Rect window, Rect work, long now)
        { return Plan(window, work, now, false); }

        public static PetPatrolRoute Plan(Rect window, Rect work, long now, bool fastSwoop)
        {
            if (window.IsEmpty || work.IsEmpty || !work.Contains(window)) return null;
            double left = work.Left + EdgeMargin;
            double right = work.Right - window.Width - EdgeMargin;
            double top = work.Top + EdgeMargin;
            double bottom = work.Bottom - window.Height - EdgeMargin;
            if (right < left || bottom < top) return null;

            Point start = window.TopLeft;
            // Prefer a nearby edge and turn back inward when there is no room
            // for a full hop in that direction.
            bool towardRight = start.X > (left + right) / 2;
            double aim = towardRight ? right : left;
            if (Math.Abs(aim - start.X) < MinDistance) aim = towardRight ? left : right;
            double x = Limit(start.X + Limit(aim - start.X, -MaxDistance, MaxDistance), left, right);
            if (Math.Abs(x - start.X) < MinDistance) return null;

            double y = start.Y > (top + bottom) / 2 ? bottom : top;
            y = Limit(start.Y + Limit(y - start.Y, -EdgeMargin, EdgeMargin), top, bottom);
            Point landing = new Point(x, y);
            CubicSegment linear = LinearSegment(start, landing);
            return new PetPatrolRoute(start, landing, now, fastSwoop, PatrolMode.Flight,
                PatrolRangePreset.Short, WalkPathPattern.CurvedArc, FlightPathStyle.HighArc,
                linear, false, default(CubicSegment),
                fastSwoop ? FastSwoopDurationMs : DurationMs, 0, 0, WalkFrameMs, 0, work.Top);
        }

        public static PetPatrolRoute PlanFlight(Rect window, Rect work, long now, bool fastSwoop, PatrolRangePreset range, Random rng)
        {
            int dir = rng == null ? 1 : (rng.Next(2) == 0 ? 1 : -1);
            double distFrac = rng == null ? 0.65 : rng.NextDouble();
            double yFrac;
            FlightPathStyle style;
            if (rng == null)
            {
                yFrac = 0.5;
                style = FlightPathStyle.HighArc;
            }
            else
            {
                double top = work.Top + EdgeMargin;
                double bottom = work.Bottom - window.Height - EdgeMargin;
                double relY = bottom > top ? (window.Top - top) / (bottom - top) : 0.5;
                if (relY < 0.45 && rng.Next(100) < 60) yFrac = 0.45 + rng.NextDouble() * 0.53;
                else if (relY > 0.72 && rng.Next(100) < 65) yFrac = 0.08 + rng.NextDouble() * 0.62;
                else yFrac = 0.08 + rng.NextDouble() * 0.88;

                int roll = rng.Next(100);
                style = range == PatrolRangePreset.Short
                    ? (roll < 65 ? FlightPathStyle.HighArc : FlightPathStyle.WaveSwoop)
                    : (roll < 42 ? FlightPathStyle.HighArc : roll < 78 ? FlightPathStyle.WaveSwoop : FlightPathStyle.LoopingSweep);
            }
            return PlanFlightStyle(window, work, now, fastSwoop, range, style, dir, distFrac, yFrac);
        }

        public static PetPatrolRoute PlanFlight(Rect window, Rect work, long now, bool fastSwoop, PatrolRangePreset range,
            int preferredDirX, double distanceFraction, double targetYFraction)
        {
            return PlanFlightStyle(window, work, now, fastSwoop, range, FlightPathStyle.HighArc,
                preferredDirX, distanceFraction, targetYFraction);
        }

        public static PetPatrolRoute PlanFlightStyle(Rect window, Rect work, long now, bool fastSwoop, PatrolRangePreset range,
            FlightPathStyle style, int preferredDirX, double distanceFraction, double targetYFraction)
        {
            if (window.IsEmpty || work.IsEmpty || !work.Contains(window)) return null;
            double left = work.Left + EdgeMargin;
            double right = work.Right - window.Width - EdgeMargin;
            double top = work.Top + EdgeMargin;
            double bottom = work.Bottom - window.Height - 10;
            if (right < left || bottom < top) return null;

            double spanX = right - left;
            double spanY = bottom - top;
            Point start = window.TopLeft;
            double clampedStartX = Limit(start.X, left, right);
            double roomRight = right - clampedStartX;
            double roomLeft = clampedStartX - left;
            double bestRoom = Math.Max(roomLeft, roomRight);
            if (bestRoom < MinDistance) return null;

            double minDx, maxDx, maxDy, speed, arcHeight;
            long minDur, maxDur;
            FlightProfile(range, fastSwoop, spanX, spanY, out minDx, out maxDx, out maxDy, out speed, out arcHeight, out minDur, out maxDur);

            int dir = preferredDirX >= 0 ? 1 : -1;
            double effectiveMin = Math.Min(minDx, bestRoom * 0.82);
            if (effectiveMin < MinDistance) effectiveMin = MinDistance;
            if (dir > 0 && roomRight < effectiveMin) dir = -1;
            else if (dir < 0 && roomLeft < effectiveMin) dir = 1;

            double available = dir > 0 ? roomRight : roomLeft;
            if (available < MinDistance) return null;
            double clampedMin = Math.Min(effectiveMin, available);
            double clampedMax = Math.Max(clampedMin, Math.Min(maxDx, available));
            double frac = Limit(distanceFraction, 0, 1);
            double dx = clampedMin + (clampedMax - clampedMin) * frac;
            double x = Limit(clampedStartX + dir * dx, left, right);
            if (Math.Abs(x - start.X) < MinDistance) return null;

            double desiredY = top + spanY * Limit(targetYFraction, 0, 1);
            double y = Limit(start.Y + Limit(desiredY - start.Y, -maxDy, maxDy), top, bottom);
            Point landing = new Point(x, y);
            double clampTop = work.Top + 4;

            CubicSegment curve;
            double extraWindowArc = 0;
            if (style == FlightPathStyle.WaveSwoop)
            {
                // Dive-then-climb (or climb-then-dive) aerial roller-coaster wave.
                double waveAmp = Math.Max(48.0, arcHeight * 1.15);
                bool climbFirst = start.Y > (top + bottom) * 0.55;
                double s1 = climbFirst ? -1.0 : 1.0;
                Point p1 = ClampPoint(
                    new Point(start.X + (landing.X - start.X) * 0.32, start.Y + (landing.Y - start.Y) * 0.28 + s1 * waveAmp),
                    left, right, clampTop, bottom);
                Point p2 = ClampPoint(
                    new Point(start.X + (landing.X - start.X) * 0.72, start.Y + (landing.Y - start.Y) * 0.72 - s1 * waveAmp * 0.95),
                    left, right, clampTop, bottom);
                curve = new CubicSegment(start, p1, p2, landing);
            }
            else if (style == FlightPathStyle.LoopingSweep)
            {
                // Sweeps boldly outward toward the open side, climbs high, then banks back to land.
                double overshootX = dir * Math.Min(available, Math.Max(dx * 1.28, dx + 140.0));
                double apexX = Limit(clampedStartX + overshootX, left, right);
                double liftY = Math.Max(clampTop, Math.Min(start.Y, landing.Y) - arcHeight * 1.25);
                double landX = Limit(clampedStartX + dir * Math.Max(MinDistance, dx * 0.52), left, right);
                double landY = Limit(start.Y > (top + bottom) * 0.5 ? Math.Max(top, start.Y - Math.Min(maxDy, 220)) : Math.Min(bottom, start.Y + Math.Min(maxDy, 220)), top, bottom);
                landing = new Point(landX, landY);
                Point p1 = ClampPoint(new Point(apexX, liftY), left, right, clampTop, bottom);
                Point p2 = ClampPoint(new Point(apexX, Limit((liftY + landY) * 0.55, clampTop, bottom)), left, right, clampTop, bottom);
                curve = new CubicSegment(start, p1, p2, landing);
            }
            else
            {
                // Classic sweeping high parabola with smooth window arc.
                curve = LinearSegment(start, landing);
                extraWindowArc = arcHeight;
            }

            double travel = curve.ApproximateLength(12) + extraWindowArc * 0.65;
            long duration = (long)Math.Round(travel / speed * 1000.0) + TakeoffLeadMs;
            duration = Math.Max(minDur, Math.Min(maxDur, duration));
            return new PetPatrolRoute(start, landing, now, fastSwoop, PatrolMode.Flight,
                range, WalkPathPattern.CurvedArc, style, curve, false, default(CubicSegment),
                duration, 0, 0, WalkFrameMs, extraWindowArc, clampTop);
        }

        public static PetPatrolRoute PlanWalk(Rect window, Rect work, long now, Random rng, int lastDirection)
        { return PlanWalk(window, work, now, PatrolRangePreset.Long, rng, lastDirection); }

        public static PetPatrolRoute PlanWalk(Rect window, Rect work, long now, PatrolRangePreset range, Random rng, int lastDirection)
        {
            double minDist, maxDist, speed, maxCurveY, maxDiagY;
            int frameMs;
            long minDur, maxDur;
            double spanX = Math.Max(0, work.Width - window.Width - EdgeMargin * 2);
            WalkProfile(range, spanX, out minDist, out maxDist, out speed, out frameMs, out minDur, out maxDur, out maxCurveY, out maxDiagY);
            double preferredDistance = rng != null ? minDist + rng.NextDouble() * Math.Max(0, maxDist - minDist) : (minDist + maxDist) * 0.5;
            int preferredDir;
            if (rng == null) preferredDir = lastDirection != 0 ? lastDirection : 1;
            else if (lastDirection != 0 && rng.Next(100) < 55) preferredDir = lastDirection;
            else preferredDir = rng.Next(2) == 0 ? 1 : -1;

            if (rng == null)
                return PlanWalkPattern(window, work, now, range, WalkPathPattern.CurvedArc, preferredDir, preferredDistance, -1, 0, false, 0);

            int roll = rng.Next(100);
            WalkPathPattern pattern = roll < 28 ? WalkPathPattern.CurvedArc
                : roll < 54 ? WalkPathPattern.SCurve
                : roll < 76 ? WalkPathPattern.DiagonalDrift
                : WalkPathPattern.MultiWaypointPause;
            int curveSign = rng.Next(2) == 0 ? -1 : 1;
            double verticalShift = (rng.NextDouble() * 2.0 - 1.0) * maxDiagY;
            bool reverseOnSecondLeg = rng.Next(100) < 46;
            long pauseMs = pattern == WalkPathPattern.MultiWaypointPause ? rng.Next(780, 1320) : 0;
            return PlanWalkPattern(window, work, now, range, pattern, preferredDir, preferredDistance, curveSign, verticalShift, reverseOnSecondLeg, pauseMs);
        }

        public static PetPatrolRoute PlanWalk(Rect window, Rect work, long now, int preferredDirection, double preferredDistance)
        { return PlanWalk(window, work, now, PatrolRangePreset.Short, preferredDirection, preferredDistance); }

        public static PetPatrolRoute PlanWalk(Rect window, Rect work, long now, PatrolRangePreset range, int preferredDirection, double preferredDistance)
        {
            return PlanWalkPattern(window, work, now, range, WalkPathPattern.CurvedArc, preferredDirection, preferredDistance, -1, 0, false, 0);
        }

        public static PetPatrolRoute PlanWalkPattern(Rect window, Rect work, long now, PatrolRangePreset range,
            WalkPathPattern pattern, int preferredDirection, double preferredDistance,
            int curveSign, double verticalShift, bool reverseOnSecondLeg, long pauseMs)
        {
            if (window.IsEmpty || work.IsEmpty || !work.Contains(window)) return null;
            double left = work.Left + EdgeMargin;
            double right = work.Right - window.Width - EdgeMargin;
            double top = work.Top + EdgeMargin;
            double bottom = work.Bottom - window.Height - 6;
            if (right < left || bottom < top) return null;

            Point start = window.TopLeft;
            double clampedStartX = Limit(start.X, left, right);
            double clampedStartY = Limit(start.Y, top, bottom);
            double roomRight = right - clampedStartX;
            double roomLeft = clampedStartX - left;
            double bestRoom = Math.Max(roomLeft, roomRight);
            if (bestRoom < MinWalkDistance) return null;

            double minDist, maxDist, speed, maxCurveY, maxDiagY;
            int frameMs;
            long minDur, maxDur;
            WalkProfile(range, right - left, out minDist, out maxDist, out speed, out frameMs, out minDur, out maxDur, out maxCurveY, out maxDiagY);

            double effectiveMin = Math.Min(minDist, bestRoom * 0.85);
            if (effectiveMin < MinWalkDistance) effectiveMin = MinWalkDistance;

            int dir = preferredDirection >= 0 ? 1 : -1;
            if (dir > 0 && roomRight < effectiveMin) dir = -1;
            else if (dir < 0 && roomLeft < effectiveMin) dir = 1;

            double available = dir > 0 ? roomRight : roomLeft;
            if (available < MinWalkDistance) return null;
            double clampedMin = Math.Min(effectiveMin, available);
            double clampedMax = Math.Max(clampedMin, Math.Min(maxDist, available));
            double distance = Limit(preferredDistance, clampedMin, clampedMax);
            double endX = Limit(clampedStartX + dir * distance, left, right);
            if (Math.Abs(endX - start.X) < MinWalkDistance * 0.75) return null;

            // Bias curve/vertical wander away from the vertical edge Rainbow Dash is already hugging.
            double roomUp = clampedStartY - top;
            double roomDown = bottom - clampedStartY;
            int safeSign = curveSign >= 0 ? 1 : -1;
            if (safeSign > 0 && roomDown < 55 && roomUp > roomDown) safeSign = -1;
            else if (safeSign < 0 && roomUp < 55 && roomDown > roomUp) safeSign = 1;

            double clampedShift = Limit(verticalShift, -maxDiagY, maxDiagY);
            if (pattern == WalkPathPattern.DiagonalDrift)
            {
                if (Math.Abs(clampedShift) < maxDiagY * 0.35)
                    clampedShift = safeSign * Math.Max(55.0, maxDiagY * 0.65);
            }
            else if (pattern == WalkPathPattern.CurvedArc || pattern == WalkPathPattern.SCurve)
            {
                clampedShift *= 0.45;
            }
            double endY = Limit(clampedStartY + clampedShift, top, bottom);

            if (pattern == WalkPathPattern.MultiWaypointPause && distance >= 180)
            {
                // Leg 1: curved stroll to an interesting intermediate spot.
                double midFrac = reverseOnSecondLeg ? 0.65 : 0.52;
                double midX = Limit(clampedStartX + dir * distance * midFrac, left, right);
                double leg1Dy = Math.Abs(clampedShift) >= 35 ? clampedShift * 0.65 : safeSign * Math.Min(maxCurveY * 0.75, Math.Max(45.0, (bottom - top) * 0.22));
                double midY = Limit(clampedStartY + leg1Dy, top, bottom);
                Point mid = new Point(midX, midY);
                double bend1 = safeSign * Math.Min(maxCurveY * 0.65, 95.0);
                CubicSegment firstSeg = BuildArchedSegment(start, mid, bend1, left, right, top, bottom);

                // Leg 2: either continue with a fresh diagonal curve or playfully turn back diagonally.
                int dir2 = reverseOnSecondLeg ? -dir : dir;
                double leg2Span = Math.Max(MinWalkDistance * 0.9, distance * (reverseOnSecondLeg ? 0.48 : 0.48));
                double finalX = Limit(mid.X + dir2 * leg2Span, left, right);
                if (Math.Abs(finalX - mid.X) < MinWalkDistance * 0.7)
                    finalX = Limit(mid.X - dir2 * Math.Min(leg2Span, Math.Max(mid.X - left, right - mid.X)), left, right);
                double leg2Dy = -safeSign * Math.Min(maxDiagY * 0.65, Math.Max(50.0, (bottom - top) * 0.24));
                double finalY = Limit(mid.Y + leg2Dy, top, bottom);
                Point landing2 = new Point(finalX, finalY);
                double bend2 = -safeSign * Math.Min(maxCurveY * 0.65, 95.0);
                CubicSegment secondSeg = BuildArchedSegment(mid, landing2, bend2, left, right, top, bottom);

                long d1 = Math.Max(1100, Math.Min(maxDur / 2, (long)Math.Round(firstSeg.ApproximateLength(10) / speed * 1000.0)));
                long d2 = Math.Max(1100, Math.Min(maxDur / 2, (long)Math.Round(secondSeg.ApproximateLength(10) / speed * 1000.0)));
                long pause = Math.Max(650, Math.Min(1500, pauseMs > 0 ? pauseMs : 980));
                return new PetPatrolRoute(start, landing2, now, false, PatrolMode.Walk,
                    range, WalkPathPattern.MultiWaypointPause, FlightPathStyle.HighArc,
                    firstSeg, true, secondSeg, d1, pause, d2, frameMs, 0, work.Top);
            }

            Point landing = new Point(endX, endY);
            CubicSegment walkSeg;
            if (pattern == WalkPathPattern.SCurve)
            {
                double sAmp = Math.Max(42.0, maxCurveY * 0.85);
                Point p1 = ClampPoint(
                    new Point(start.X + (landing.X - start.X) * 0.33, start.Y + (landing.Y - start.Y) * 0.33 + safeSign * sAmp),
                    left, right, top, bottom);
                Point p2 = ClampPoint(
                    new Point(start.X + (landing.X - start.X) * 0.67, start.Y + (landing.Y - start.Y) * 0.67 - safeSign * sAmp),
                    left, right, top, bottom);
                walkSeg = new CubicSegment(start, p1, p2, landing);
            }
            else if (pattern == WalkPathPattern.DiagonalDrift)
            {
                double softBend = safeSign * Math.Max(32.0, maxCurveY * 0.45);
                walkSeg = BuildArchedSegment(start, landing, softBend, left, right, top, bottom);
            }
            else
            {
                double arcAmp = Math.Max(38.0, Math.Min(maxCurveY, distance * 0.28));
                walkSeg = BuildArchedSegment(start, landing, safeSign * arcAmp, left, right, top, bottom);
            }

            long duration = (long)Math.Round(walkSeg.ApproximateLength(12) / speed * 1000.0);
            duration = Math.Max(minDur, Math.Min(maxDur, duration));
            return new PetPatrolRoute(start, landing, now, false, PatrolMode.Walk,
                range, pattern, FlightPathStyle.HighArc,
                walkSeg, false, default(CubicSegment), duration, 0, 0, frameMs, 0, work.Top);
        }

        private static CubicSegment LinearSegment(Point start, Point landing)
        {
            return new CubicSegment(
                start,
                new Point(start.X + (landing.X - start.X) / 3.0, start.Y + (landing.Y - start.Y) / 3.0),
                new Point(start.X + (landing.X - start.X) * 2.0 / 3.0, start.Y + (landing.Y - start.Y) * 2.0 / 3.0),
                landing);
        }

        private static CubicSegment BuildArchedSegment(Point start, Point landing, double bendY,
            double left, double right, double top, double bottom)
        {
            Point p1 = ClampPoint(
                new Point(start.X + (landing.X - start.X) * 0.33, start.Y + (landing.Y - start.Y) * 0.33 + bendY),
                left, right, top, bottom);
            Point p2 = ClampPoint(
                new Point(start.X + (landing.X - start.X) * 0.67, start.Y + (landing.Y - start.Y) * 0.67 + bendY),
                left, right, top, bottom);
            return new CubicSegment(start, p1, p2, landing);
        }

        private static Point ClampPoint(Point point, double left, double right, double top, double bottom)
        { return new Point(Limit(point.X, left, right), Limit(point.Y, top, bottom)); }

        private static void WalkProfile(PatrolRangePreset range, double spanX,
            out double minDist, out double maxDist, out double speed, out int frameMs,
            out long minDur, out long maxDur, out double maxCurveY, out double maxDiagY)
        {
            switch (range)
            {
                case PatrolRangePreset.Short:
                    minDist = 140; maxDist = 280; speed = 68.0; frameMs = 95; minDur = 1600; maxDur = 5200;
                    maxCurveY = 58; maxDiagY = 85;
                    return;
                case PatrolRangePreset.Medium:
                    minDist = 260; maxDist = 540; speed = 76.0; frameMs = 88; minDur = 2800; maxDur = 8600;
                    maxCurveY = 115; maxDiagY = 185;
                    return;
                case PatrolRangePreset.Full:
                    minDist = 720; maxDist = Math.Max(760, spanX * 0.94); speed = 92.0; frameMs = 74; minDur = 5200; maxDur = 20000;
                    maxCurveY = 240; maxDiagY = 440;
                    return;
                default: // Long
                    minDist = 450; maxDist = 960; speed = 84.0; frameMs = 82; minDur = 4200; maxDur = 14000;
                    maxCurveY = 185; maxDiagY = 300;
                    return;
            }
        }

        private static void FlightProfile(PatrolRangePreset range, bool fastSwoop, double spanX, double spanY,
            out double minDx, out double maxDx, out double maxDy, out double speed, out double arcHeight, out long minDur, out long maxDur)
        {
            switch (range)
            {
                case PatrolRangePreset.Short:
                    minDx = 120; maxDx = 240; maxDy = 60;
                    speed = fastSwoop ? 245.0 : 165.0;
                    arcHeight = fastSwoop ? 32.0 : 24.0;
                    minDur = 950; maxDur = 2000;
                    return;
                case PatrolRangePreset.Medium:
                    minDx = 260; maxDx = 520; maxDy = Math.Min(190, spanY * 0.55);
                    speed = fastSwoop ? 350.0 : 230.0;
                    arcHeight = fastSwoop ? 68.0 : 52.0;
                    minDur = 1200; maxDur = 2800;
                    return;
                case PatrolRangePreset.Full:
                    minDx = 760; maxDx = Math.Max(800, spanX * 0.94); maxDy = spanY;
                    speed = fastSwoop ? 560.0 : 370.0;
                    arcHeight = fastSwoop ? 148.0 : 118.0;
                    minDur = 1800; maxDur = 4600;
                    return;
                default: // Long
                    minDx = 460; maxDx = 980; maxDy = Math.Min(420, spanY * 0.85);
                    speed = fastSwoop ? 460.0 : 300.0;
                    arcHeight = fastSwoop ? 112.0 : 88.0;
                    minDur = 1500; maxDur = 3900;
                    return;
            }
        }

        public long Age(long now) { return Math.Max(0, now - StartedAt); }

        public bool IsPausedAt(long now)
        {
            if (!HasMidPause) return false;
            long age = Age(now);
            return age >= seg1DurationMs && age < seg1DurationMs + pauseDurationMs;
        }

        public bool PauseFacesRight(long now)
        {
            bool leg1Right = seg1.P3.X >= seg1.P0.X;
            if (!hasTwoSegments) return leg1Right;
            bool leg2Right = seg2.P3.X >= seg2.P0.X;
            double p = pauseDurationMs <= 0 ? 1.0 : Limit((double)(Age(now) - seg1DurationMs) / pauseDurationMs, 0, 1);
            if (leg2Right != leg1Right) return p < 0.38 ? leg1Right : leg2Right;
            // Continuing onward: briefly glance backward mid-pause like looking around!
            return p >= 0.25 && p < 0.70 ? !leg1Right : leg2Right;
        }

        public bool FacesRightAt(long now)
        {
            if (IsPausedAt(now)) return PauseFacesRight(now);
            long age = Age(now);
            CubicSegment active;
            double s;
            if (IsWalk && hasTwoSegments)
            {
                if (age < seg1DurationMs)
                {
                    active = seg1;
                    s = EaseTrapezoid((double)age / seg1DurationMs);
                }
                else
                {
                    active = seg2;
                    long leg2Age = Math.Max(0, age - seg1DurationMs - pauseDurationMs);
                    s = EaseTrapezoid((double)leg2Age / seg2DurationMs);
                }
            }
            else
            {
                active = seg1;
                s = IsWalk ? EaseTrapezoid((double)age / seg1DurationMs) : FlightProgress(now);
            }
            Vector tan = active.Tangent(s);
            if (Math.Abs(tan.X) > 2.0) return tan.X > 0;
            return active.P3.X >= active.P0.X;
        }

        public Point Position(long now)
        {
            long age = Age(now);
            if (IsWalk && hasTwoSegments)
            {
                if (age < seg1DurationMs)
                    return seg1.Eval(EaseTrapezoid((double)age / seg1DurationMs));
                if (age < seg1DurationMs + pauseDurationMs)
                    return seg1.P3;
                long leg2Age = Math.Max(0, age - seg1DurationMs - pauseDurationMs);
                return seg2.Eval(EaseTrapezoid((double)leg2Age / seg2DurationMs));
            }
            double ease = IsWalk ? EaseTrapezoid((double)age / seg1DurationMs) : FlightProgress(now);
            Point pos = seg1.Eval(ease);
            if (!IsWalk && windowArcHeight > 0 && ease > 0 && ease < 1)
                pos = new Point(pos.X, Math.Max(minWindowY, pos.Y - windowArcHeight * Math.Sin(Math.PI * ease)));
            return pos;
        }

        // The window follows the sweeping flight arc safely inside work area.
        // Local sprite lift stays bounded (<= 34 DIP) so ClipToBounds never crops the head.
        public double VerticalOffset(long now)
        {
            if (IsWalk) return 0;
            double progress = FlightProgress(now);
            double lift = FastSwoop ? FastSwoopLift : Lift;
            return progress <= 0 || progress >= 1 ? 0 : -lift * Math.Sin(Math.PI * progress);
        }

        private static double EaseTrapezoid(double rawT)
        {
            double t = Limit(rawT, 0, 1);
            const double r = 0.08;
            if (t < r) return t * t / (2.0 * r * (1.0 - r));
            if (t <= 1.0 - r) return (t - r * 0.5) / (1.0 - r);
            double u = 1.0 - t;
            return 1.0 - u * u / (2.0 * r * (1.0 - r));
        }

        private double FlightProgress(long now)
        {
            double t = Limit((double)(Age(now) - TakeoffLeadMs) / Math.Max(1, EffectiveDurationMs - TakeoffLeadMs), 0, 1);
            return t * t * (3 - 2 * t);
        }

        public Rect CursorAvoidanceArea(Size windowSize)
        {
            Rect routeBounds = Rect.Union(new Rect(Start, windowSize), new Rect(Landing, windowSize));
            if (hasTwoSegments) routeBounds = Rect.Union(routeBounds, new Rect(MidWaypoint, windowSize));
            double lift = IsWalk ? 0 : (FastSwoop ? FastSwoopLift : Lift);
            double pad = IsWalk ? 20 : 24;
            routeBounds.Inflate(pad, lift + pad);
            return routeBounds;
        }

        public bool ConflictsWithPointer(Size windowSize, Point pointer)
        {
            Rect startBox = new Rect(Start, windowSize);
            startBox.Inflate(16, 16);
            if (startBox.Contains(pointer)) return true;

            Rect landingBox = new Rect(Landing, windowSize);
            landingBox.Inflate(36, 36);
            if (landingBox.Contains(pointer)) return true;

            if (hasTwoSegments)
            {
                Rect midBox = new Rect(MidWaypoint, windowSize);
                midBox.Inflate(24, 24);
                if (midBox.Contains(pointer)) return true;
            }

            if (!hasTwoSegments && Math.Abs(Landing.X - Start.X) <= 300 && Math.Abs(Landing.Y - Start.Y) <= 120)
                return CursorAvoidanceArea(windowSize).Contains(pointer);
            return false;
        }

        private static double Limit(double value, double minimum, double maximum)
        { return Math.Max(minimum, Math.Min(maximum, value)); }
    }

    internal sealed partial class PetWindow
    {
        private const int PatrolRetryMs = 10000;
        private readonly Random patrolTiming = new Random();
        private readonly TranslateTransform patrolLift = new TranslateTransform();
        private WalkArt walkArt;
        private PetPatrolRoute patrolRoute;
        private long patrolReadyAt;
        private int lastWalkDirection;
        private PatrolMode? queuedPatrolMode;
        private bool lastInwardFacesRight;

        private bool PatrolInProgress { get { return patrolRoute != null; } }

        private bool PreferredInwardFacesRight()
        {
            if (Double.IsNaN(Left) || Double.IsNaN(Top)) return lastInwardFacesRight;
            double width = ActualWidth > 0 ? ActualWidth : (Width > 0 ? Width : BaseWidth * settings.Scale);
            double height = ActualHeight > 0 ? ActualHeight : (Height > 0 ? Height : NormalHeight * settings.Scale);
            Point center = new Point(Left + width * 0.5, Top + height * 0.5);
            IList<EdgeMonitor> monitors = GetEdgeMonitors();
            Rect work = Rect.Empty;
            foreach (EdgeMonitor screen in monitors)
            {
                if (screen.Bounds.Contains(center))
                {
                    work = screen.WorkArea.IsEmpty ? screen.Bounds : screen.WorkArea;
                    break;
                }
            }
            if (work.IsEmpty)
            {
                work = monitors.Count > 0 && !monitors[0].WorkArea.IsEmpty ? monitors[0].WorkArea : SystemParameters.WorkArea;
            }
            lastInwardFacesRight = PetPatrolRoute.ShouldFaceRightForPosition(Left, width, work, lastInwardFacesRight);
            return lastInwardFacesRight;
        }

        private MenuItem BuildPatrolMenu()
        {
            MenuItem item = new MenuItem {
                Header = "待机时自由走动与飞行", IsCheckable = true, IsChecked = settings.AutonomousPatrol,
                ToolTip = "清醒待机时在桌面自由弧线漫步、停顿张望与跨屏飞行。可在下方单独调节行走范围和飞行范围；收到任务、拖动或进入专注模式时会自动停下。"
            };
            item.Click += delegate
            {
                settings.AutonomousPatrol = item.IsChecked;
                if (!item.IsChecked) CancelPatrol(interactionClock.ElapsedMilliseconds, false);
                patrolReadyAt = 0;
                queuedPatrolMode = null;
                SaveSettings();
                PresentSprite(interactionClock.ElapsedMilliseconds);
            };
            return item;
        }

        private MenuItem BuildWalkRangeMenu()
        {
            MenuItem submenu = new MenuItem {
                Header = "行走范围",
                ToolTip = "调节云宝待机时每次地面走动的距离长短（支持弧线、S型绕行与中途停顿张望）"
            };
            string[][] options = new string[][] {
                new string[] { "short", "近距离散步", "在附近轻弧线走一小段（约 140–280 像素）" },
                new string[] { "medium", "中距离逛逛", "在周围约三分之一屏幕内弧线与斜向漫步（约 260–540 像素）" },
                new string[] { "long", "大范围巡游（推荐）", "大胆跨半屏以上曲线漫步与多段张望（约 450–960 像素）" },
                new string[] { "full", "满屏自由走", "跨屏斜向漫步、S型绕行与多段探索" }
            };
            for (int i = 0; i < options.Length; i++)
            {
                string key = options[i][0];
                MenuItem entry = new MenuItem {
                    Header = options[i][1], ToolTip = options[i][2],
                    IsCheckable = true, IsChecked = PetPatrolRoute.RangeKey(PetPatrolRoute.ParseRange(settings.WalkRange)) == key,
                    Tag = key
                };
                entry.Click += delegate
                {
                    settings.WalkRange = key;
                    SyncRangeSubmenuChecks(submenu, key);
                    SaveSettings();
                    NudgePatrolPreview(PatrolMode.Walk);
                };
                submenu.Items.Add(entry);
            }
            submenu.SubmenuOpened += delegate
            { SyncRangeSubmenuChecks(submenu, PetPatrolRoute.RangeKey(PetPatrolRoute.ParseRange(settings.WalkRange))); };
            return submenu;
        }

        private MenuItem BuildFlightRangeMenu()
        {
            MenuItem submenu = new MenuItem {
                Header = "飞行范围",
                ToolTip = "调节云宝待机时每次起飞滑翔的距离和高度跨度（含大弧线、波浪俯冲与折返飞跃）"
            };
            string[][] options = new string[][] {
                new string[] { "short", "小跳换位", "就近轻飞一小段换个落脚点（约 120–240 像素）" },
                new string[] { "medium", "中程滑翔", "在半屏内带弧线滑翔换位（约 260–520 像素）" },
                new string[] { "long", "大幅飞跃（推荐）", "大胆斜飞、波浪俯冲跨过大半个桌面（约 460–980 像素）" },
                new string[] { "full", "满屏冲刺飞行", "高空大弧线与折返绕飞跨屏，更容易拉出彩虹尾迹" }
            };
            for (int i = 0; i < options.Length; i++)
            {
                string key = options[i][0];
                MenuItem entry = new MenuItem {
                    Header = options[i][1], ToolTip = options[i][2],
                    IsCheckable = true, IsChecked = PetPatrolRoute.RangeKey(PetPatrolRoute.ParseRange(settings.FlightRange)) == key,
                    Tag = key
                };
                entry.Click += delegate
                {
                    settings.FlightRange = key;
                    SyncRangeSubmenuChecks(submenu, key);
                    SaveSettings();
                    NudgePatrolPreview(PatrolMode.Flight);
                };
                submenu.Items.Add(entry);
            }
            submenu.SubmenuOpened += delegate
            { SyncRangeSubmenuChecks(submenu, PetPatrolRoute.RangeKey(PetPatrolRoute.ParseRange(settings.FlightRange))); };
            return submenu;
        }

        private static void SyncRangeSubmenuChecks(MenuItem submenu, string activeKey)
        {
            foreach (object obj in submenu.Items)
            {
                MenuItem entry = obj as MenuItem;
                if (entry != null) entry.IsChecked = String.Equals(entry.Tag as string, activeKey, StringComparison.OrdinalIgnoreCase);
            }
        }

        private void NudgePatrolPreview(PatrolMode mode)
        {
            if (demo || smokeTest || !settings.AutonomousPatrol || ReduceMotionEnabled) return;
            long now = interactionClock.ElapsedMilliseconds;
            queuedPatrolMode = mode;
            if (!PatrolInProgress) patrolReadyAt = now + 1500;
        }

        private bool CanPatrol()
        {
            long now = interactionClock.ElapsedMilliseconds;
            return settings.AutonomousPatrol && !ReduceMotionEnabled && !demo && !smokeTest && positioned && IsVisible && !closing &&
                !IsDocked && !dockLeaving && !IsGameBottom && !focus.IsActive && !drag.IsPressed && !MenuIsOpen() && !Mane5VisitInProgress &&
                (!SittingIdleInProgress || sittingIdle.AllowsPatrolBreak(now)) &&
                rest.CanRunIdleExtras && wakeVisualHoldState == null && EffectiveRestPreview == null &&
                manualState == null && shownState == "idle" && playback.VisualState == "idle" &&
                (lastSnapshot == null || lastSnapshot.ActiveTasks == 0);
        }

        private void AdvancePatrol(long now)
        {
            if (!CanPatrol())
            {
                CancelPatrol(now);
                patrolReadyAt = 0;
                return;
            }

            if (patrolRoute == null)
            {
                if (patrolReadyAt == 0) SchedulePatrol(now);
                if (now < patrolReadyAt || enhancedAction.Active || gazeFrame >= 0 || PetTouchInProgress) return;
                patrolRoute = PlanPatrol(now);
                if (patrolRoute == null) { patrolReadyAt = now + PatrolRetryMs; return; }
                CancelSittingIdle(now);
                if (patrolRoute.IsWalk) lastWalkDirection = patrolRoute.FacesRight ? 1 : -1;
                saveTimer.Stop();
                patrolLift.BeginAnimation(TranslateTransform.YProperty, null);
                if (spriteTransformGroup != null && !Object.ReferenceEquals(spriteImage.RenderTransform, spriteTransformGroup))
                    spriteImage.RenderTransform = spriteTransformGroup;
            }

            Point next = patrolRoute.Position(now);
            Left = next.X;
            Top = next.Y;
            patrolLift.Y = patrolRoute.VerticalOffset(now);
            long age = patrolRoute.Age(now);
            if (!patrolRoute.IsWalk && patrolRoute.FastSwoop && age >= PetPatrolRoute.TakeoffLeadMs && age < patrolRoute.EffectiveDurationMs - PetPatrolRoute.LandingMs)
                sprintDynamics.SamplePatrol(next, now, patrolRoute.FacesRightAt(now), true);
            if (age >= patrolRoute.EffectiveDurationMs) CompletePatrol(now);
        }

        private PetPatrolRoute PlanPatrol(long now)
        {
            bool canWalk = walkArt != null && walkArt.Complete;
            AnimationClip dragClip;
            bool canFly = clips.TryGetValue("dragging", out dragClip) && dragClip.Frames.Count > 0;
            if ((!canWalk && !canFly) || ActualWidth <= 0 || ActualHeight <= 0 || Double.IsNaN(Left) || Double.IsNaN(Top))
                return null;
            Size size = new Size(ActualWidth, ActualHeight);
            Rect current = new Rect(new Point(Left, Top), size);
            Point center = new Point(Left + size.Width / 2, Top + size.Height / 2);
            Point physical;
            if (PresentationSource.FromVisual(this) == null || !DesktopInterop.TryGetCursor(out physical)) return null;
            Point local = PointFromScreen(physical);
            Point pointer = new Point(Left + local.X, Top + local.Y);

            PatrolRangePreset walkRange = PetPatrolRoute.ParseRange(settings.WalkRange);
            PatrolRangePreset flightRange = PetPatrolRoute.ParseRange(settings.FlightRange);
            PatrolMode? requested = queuedPatrolMode;
            queuedPatrolMode = null;

            foreach (EdgeMonitor screen in GetEdgeMonitors())
            {
                if (!screen.Bounds.Contains(center)) continue;
                Rect work = Rect.Intersect(screen.Bounds, screen.WorkArea);
                bool preferWalk;
                if (requested.HasValue)
                    preferWalk = requested.Value == PatrolMode.Walk ? canWalk : !canFly;
                else
                    preferWalk = canWalk && (!canFly || patrolTiming.Next(100) < 60);

                if (preferWalk)
                {
                    PetPatrolRoute walkRoute = TryPlanWalkAvoidingCursor(current, work, now, walkRange, size, pointer);
                    if (walkRoute != null) return walkRoute;
                }
                if (canFly)
                {
                    PetPatrolRoute flightRoute = TryPlanFlightAvoidingCursor(current, work, now, flightRange, size, pointer);
                    if (flightRoute != null) return flightRoute;
                }
                if (!preferWalk && canWalk)
                {
                    PetPatrolRoute fallbackWalk = TryPlanWalkAvoidingCursor(current, work, now, walkRange, size, pointer);
                    if (fallbackWalk != null) return fallbackWalk;
                }
                return null;
            }
            return null;
        }

        private PetPatrolRoute TryPlanWalkAvoidingCursor(Rect current, Rect work, long now, PatrolRangePreset range, Size size, Point pointer)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                PetPatrolRoute route = PetPatrolRoute.PlanWalk(current, work, now, range, patrolTiming, lastWalkDirection);
                if (route != null && !route.ConflictsWithPointer(size, pointer)) return route;
            }
            int opposite = lastWalkDirection >= 0 ? -1 : 1;
            double preferred = range == PatrolRangePreset.Full ? 9999 : patrolTiming.Next(240, 1100);
            PetPatrolRoute alt = PetPatrolRoute.PlanWalk(current, work, now, range, opposite, preferred);
            return alt != null && !alt.ConflictsWithPointer(size, pointer) ? alt : null;
        }

        private PetPatrolRoute TryPlanFlightAvoidingCursor(Rect current, Rect work, long now, PatrolRangePreset range, Size size, Point pointer)
        {
            int fastChance = range == PatrolRangePreset.Full ? 75 : range == PatrolRangePreset.Long ? 60 : range == PatrolRangePreset.Medium ? 45 : 35;
            bool fastSwoop = patrolTiming.Next(100) < fastChance;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                PetPatrolRoute route = PetPatrolRoute.PlanFlight(current, work, now, fastSwoop, range, patrolTiming);
                if (route != null && !route.ConflictsWithPointer(size, pointer)) return route;
            }
            return null;
        }

        private void SchedulePatrol(long now)
        { patrolReadyAt = now + patrolTiming.Next(18000, 36001); }

        private void SchedulePatrolAfterWake(long now)
        { patrolReadyAt = now + patrolTiming.Next(8000, 18001); }

        private void CompletePatrol(long now)
        {
            bool wasWalk = patrolRoute != null && patrolRoute.IsWalk;
            bool fastSwoop = patrolRoute != null && patrolRoute.FastSwoop;
            CancelPatrol(now, true, !wasWalk);
            if (!CanPatrol()) return;
            if (wasWalk)
            {
                if (patrolTiming.Next(100) < 18)
                    TriggerRainbowCue(RainbowCue.PatrolShowoff, now);
                if (SittingIdleController.PinnedKindFor(CurrentIdleStance()) != SittingKind.None)
                {
                    OfferPostWalkSit(now);
                    return;
                }
                if (settings.PersonalityActions && !ReducedMotionActive && !enhancedAction.Active && patrolTiming.Next(100) < 20)
                {
                    int pick = patrolTiming.Next(3);
                    string flourish = pick == 0 ? "proud" : pick == 1 ? "hair" : "ear-tail";
                    StartEnhancedAction(flourish, false);
                }
                else
                {
                    OfferPostWalkSit(now);
                }
                return;
            }
            if (SittingIdleController.PinnedKindFor(CurrentIdleStance()) != SittingKind.None)
            {
                OfferPostWalkSit(now);
                return;
            }
            if (fastSwoop || patrolTiming.Next(100) < 50)
                TriggerRainbowCue(RainbowCue.PatrolShowoff, now);
            if (settings.PersonalityActions && !ReducedMotionActive && !enhancedAction.Active && (fastSwoop || patrolTiming.Next(100) < 60))
            {
                string flourish = patrolTiming.Next(2) == 0 ? "proud" : "hair";
                StartEnhancedAction(flourish, false);
            }
        }

        private void CancelPatrol(long now, bool save = true, bool postponeIdle = true)
        {
            if (patrolRoute == null)
            {
                if (ReduceMotionEnabled && patrolLift.HasAnimatedProperties)
                    patrolLift.BeginAnimation(TranslateTransform.YProperty, null);
                return;
            }
            bool wasFastSwoop = !patrolRoute.IsWalk && patrolRoute.FastSwoop;
            patrolRoute = null;
            if (wasFastSwoop) sprintDynamics.EndPatrol(now);
            double height = patrolLift.Y;
            patrolLift.Y = 0;
            if (height < -.25 && IsVisible && !closing && !ReduceMotionEnabled)
            {
                // Task and pointer states can already draw while the shared
                // visual surface finishes this short, position-only landing.
                var settle = new DoubleAnimation(height, 0, TimeSpan.FromMilliseconds(120)) {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop
                };
                settle.Completed += delegate { patrolLift.BeginAnimation(TranslateTransform.YProperty, null); };
                patrolLift.BeginAnimation(TranslateTransform.YProperty, settle);
            }
            SchedulePatrol(now);
            restIdle.Reset(now);
            if (postponeIdle) PostponeIdleBehavior(now);
            if (save) SaveSettings();
        }

        private bool TryGetPatrolSprite(long now, out BitmapSource source, out string family, out bool mirror)
        {
            source = null;
            family = null;
            mirror = false;
            if (patrolRoute == null || !CanPatrol()) return false;
            long age = patrolRoute.Age(now);
            if (patrolRoute.IsWalk)
            {
                if (patrolRoute.IsPausedAt(now))
                {
                    source = restArt.Get("awake-idle", restIdle.Sample(now));
                    family = "rest:awake-idle";
                    mirror = !patrolRoute.PauseFacesRight(now);
                    return source != null;
                }
                if (walkArt == null || !walkArt.Complete) return false;
                long strideAge = patrolRoute.HasMidPause && age >= patrolRoute.PauseEndAgeMs
                    ? age - (patrolRoute.PauseEndAgeMs - patrolRoute.PauseStartAgeMs)
                    : age;
                int frame = (int)((Math.Max(0, strideAge) / Math.Max(1, patrolRoute.WalkFrameDurationMs)) % WalkArt.FrameCount);
                source = walkArt.Get(frame);
                family = "walk:stroll";
                mirror = !patrolRoute.FacesRightAt(now);
                return source != null;
            }
            if (age < PetPatrolRoute.TakeoffLeadMs) return false;
            if (age >= patrolRoute.EffectiveDurationMs - PetPatrolRoute.LandingMs)
            {
                source = restArt.Get("awake-idle", 0);
                family = "rest:awake-idle";
                mirror = !PreferredInwardFacesRight();
            }
            if (source == null)
            {
                AnimationClip clip;
                if (!clips.TryGetValue("dragging", out clip) || clip.Frames.Count == 0) return false;
                int frame = clip.FrameIndexAt(age - PetPatrolRoute.TakeoffLeadMs, true);
                source = clip.Frames[frame];
                family = "state:dragging";
                mirror = clip.MirrorHorizontal ^ patrolRoute.FacesRightAt(now);
            }
            return true;
        }
    }
}
