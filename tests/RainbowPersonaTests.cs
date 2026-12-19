using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shapes = System.Windows.Shapes;
using RainbowDashDesktop;

internal static class RainbowPersonaTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        checks++;
    }

    private static object Field(object owner, string name)
    { return owner.GetType().GetField(name, Hidden).GetValue(owner); }

    private static object Call(object owner, string name, params object[] args)
    { return owner.GetType().GetMethods(Hidden).First(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(owner, args); }

    private static Point ToNormalized(double authoredX, double authoredY, AppearanceProfile profile, bool mirror)
    {
        double x = mirror ? 512.0 - authoredX : authoredX;
        double y = authoredY;
        x = x * profile.Scale + profile.AnchorX * (1.0 - profile.Scale) + profile.OffsetX;
        y = y * profile.Scale + profile.AnchorY * (1.0 - profile.Scale) + profile.OffsetY;
        const double pixelsPerSourceUnit = SpriteAppearance.CanvasHeight / 512.0;
        const double sideMargin = (SpriteAppearance.CanvasWidth - SpriteAppearance.CanvasHeight) / 2.0;
        return new Point((x * pixelsPerSourceUnit + sideMargin) / SpriteAppearance.CanvasWidth,
            y * pixelsPerSourceUnit / SpriteAppearance.CanvasHeight);
    }

    private static void TestCatalogAndBubbles()
    {
        Check(RainbowLineCatalog.Get(RainbowCue.None) == null, "None cue has no line spec.");
        foreach (RainbowCue cue in Enum.GetValues(typeof(RainbowCue)))
        {
            if (cue == RainbowCue.None) continue;
            RainbowLineSpec spec = RainbowLineCatalog.Get(cue);
            Check(spec != null && spec.Lines.Length > 0, "Catalog defines lines for " + cue);
            Check(spec.DurationMs >= 2000 && spec.CooldownMs >= 2000 && spec.Priority >= 1,
                "Catalog sets valid timing and priority for " + cue);
            foreach (string line in spec.Lines)
                Check(!String.IsNullOrWhiteSpace(line) && line.Length <= 26, "Voice line is concise for " + cue);
        }

        RainbowBubbleController bubble = new RainbowBubbleController();
        Check(!bubble.Trigger(RainbowCue.WingBrag, 0, false), "Disabled bubble controller refuses triggers.");
        Check(!bubble.Sample(0, true, false).Visible, "Idle startup has no active bubble.");

        Check(bubble.Trigger(RainbowCue.FastSprint, 0, true), "First cue triggers immediately.");
        string firstFast = bubble.Text;
        RainbowBubbleFrame f0 = bubble.Sample(0, true, false);
        RainbowBubbleFrame fMidIn = bubble.Sample(75, true, false);
        RainbowBubbleFrame fHold = bubble.Sample(300, true, false);
        Check(f0.Visible && f0.Text == firstFast && f0.Opacity >= 0 && f0.Opacity < 0.1, "Bubble starts fade-in at zero.");
        Check(fMidIn.Visible && fMidIn.Opacity > 0.45 && fMidIn.Opacity < 0.55, "Bubble fades in linearly over 150ms.");
        Check(fHold.Visible && Math.Abs(fHold.Opacity - 1.0) < 0.001, "Bubble reaches full opacity after fade-in.");

        Check(!bubble.Trigger(RainbowCue.RestlessIdle, 400, true), "Lower-priority cue cannot preempt active bubble.");
        Check(!bubble.Trigger(RainbowCue.PatrolShowoff, 500, true), "Equal-priority cue respects global cooldown.");
        Check(bubble.Trigger(RainbowCue.SonicRainboom, 600, true), "Higher-priority cue preempts lower-priority active bubble.");
        Check(bubble.ActiveCue == RainbowCue.SonicRainboom, "Active cue switches to higher-priority cue.");
        Check(!bubble.Trigger(RainbowCue.ManeGuard, 2600, true), "Lower-priority cue still cannot preempt active high-priority bubble even after global cooldown.");

        long rainboomEnd = bubble.ExpiresAtMs;
        RainbowBubbleFrame fOut = bubble.Sample(rainboomEnd - 120, true, false);
        Check(fOut.Visible && fOut.Opacity > 0.45 && fOut.Opacity < 0.55, "Bubble fades out over 240ms.");
        Check(!bubble.Sample(rainboomEnd, true, false).Visible, "Bubble hides cleanly at expiration.");

        Check(bubble.Trigger(RainbowCue.ManeGuard, 4000, true), "New cue triggers after expiration.");
        Check(!bubble.Trigger(RainbowCue.ManeGuard, 6000, true), "Per-cue cooldown blocks repeating same cue too soon.");
        Check(bubble.Trigger(RainbowCue.WingBrag, 5800, true), "Equal-priority distinct cue replaces active bubble once global cooldown passes.");
        Check(!bubble.Sample(5850, false, false).Visible, "Ineligible state hides bubble immediately.");
        RainbowBubbleFrame reduced = bubble.Sample(5800, true, true);
        Check(reduced.Visible && Math.Abs(reduced.Opacity - 1.0) < 0.001, "Reduced motion snaps bubble opacity to 1 immediately.");

        bubble.Clear();
        Check(!bubble.Sample(5900, true, false).Visible, "Clear hides active bubble immediately.");

        Check(bubble.Trigger(RainbowCue.FastSprint, 9000, true), "Cue triggers again after cue cooldown expires.");
        Check(bubble.Text != firstFast, "Multi-line cue rotates to a fresh line instead of repeating immediately.");
    }

    private static void TestSprintDynamics()
    {
        SprintDynamicsController sprint = new SprintDynamicsController();
        Check(!sprint.Sample(0, true, false).Active, "Sprint dynamics start inactive.");

        sprint.BeginDrag(new Point(0, 0), 100);
        bool slowBoom = false;
        for (int i = 1; i <= 10; i++)
            slowBoom |= sprint.SampleDrag(new Point(i * 20, 0), 100 + i * 100, true);
        SprintFrame slowFrame = sprint.Sample(1100, true, false);
        Check(!slowBoom && slowFrame.ContrailIntensity == 0 && slowFrame.RainboomProgress < 0,
            "Slow drag produces neither contrail nor Sonic Rainboom.");
        sprint.EndDrag(1100);

        sprint.BeginDrag(new Point(0, 100), 2000);
        bool fired = false;
        long firedAt = -1;
        for (int i = 1; i <= 6; i++)
        {
            long t = 2000 + i * 80;
            bool stepFired = sprint.SampleDrag(new Point(i * 80, 100 - i * 20), t, true);
            if (stepFired && !fired) { fired = true; firedAt = t; }
        }
        SprintFrame fastFrame = sprint.Sample(2480, true, false);
        Check(fastFrame.Active && fastFrame.SpeedDipPerSec >= 500, "Fast drag registers high speed.");
        Check(fastFrame.ContrailIntensity > 0.3 && fastFrame.Trail.Length > 0, "Fast drag produces rainbow contrail trail.");
        Check(fastFrame.Trail[0].OffsetX < 0, "Rightward drag leaves trail nodes behind to the left.");
        double oldestLen = Math.Sqrt(fastFrame.Trail[0].OffsetX * fastFrame.Trail[0].OffsetX + fastFrame.Trail[0].OffsetY * fastFrame.Trail[0].OffsetY);
        Check(oldestLen <= SprintDynamicsController.MaxTrailLengthDip + 0.5 &&
            Math.Abs(fastFrame.Trail[0].OffsetY / fastFrame.Trail[0].OffsetX + 0.25) < 0.05,
            "Long diagonal drag scales contrail radially without bending into a vertical elbow.");
        Check(fastFrame.BankAngleDeg < 0 && fastFrame.BankAngleDeg >= -7.0, "Up-right drag pitches nose up within +/-7 degrees.");
        Check(fired && firedAt >= 2000 && fastFrame.RainboomProgress >= 0 && fastFrame.RainboomProgress < 1,
            "Sustained high-speed sweep fires a Sonic Rainboom.");

        bool secondFired = false;
        for (int i = 7; i <= 14; i++)
            secondFired |= sprint.SampleDrag(new Point(i * 80, 100), 2000 + i * 80, true);
        Check(!secondFired, "Drag Sonic Rainboom respects its 4-second cooldown.");

        Check(SprintDynamicsController.MaxTrailLengthDip >= 220.0 && SprintDynamicsController.DecayDurationMs == 420 &&
            SprintDynamicsController.RainboomDurationMs == 760,
            "Sprint dynamics scale up to 250 DIP contrail length, 420ms decay, and 760ms animation-scale rainboom.");

        long releaseTime = 3200;
        sprint.EndDrag(releaseTime);
        SprintFrame midDecay = sprint.Sample(releaseTime + 210, true, false);
        SprintFrame endDecay = sprint.Sample(releaseTime + 440, true, false);
        Check(midDecay.ContrailIntensity > 0 && midDecay.ContrailIntensity < fastFrame.ContrailIntensity,
            "Contrail decays smoothly over 420ms after release.");
        Check(endDecay.ContrailIntensity == 0 && Math.Abs(endDecay.BankAngleDeg) < 0.01 && endDecay.Trail.Length == 0,
            "Contrail and banking settle completely after decay window.");

        sprint.TriggerRainboom(10000);
        SprintFrame boomMid = sprint.Sample(10380, true, false);
        Check(boomMid.Active && boomMid.RainboomProgress > 0.45 && boomMid.RainboomProgress < 0.55,
            "Direct rainboom advances progress smoothly over 760ms.");
        SprintFrame disabled = sprint.Sample(10380, false, false);
        SprintFrame reduced = sprint.Sample(10380, true, true);
        Check(!disabled.Active && disabled.RainboomProgress < 0 && !reduced.Active && reduced.RainboomProgress < 0,
            "Disabled speed effects or reduced motion suppress sprint visuals cleanly.");
        Check(sprint.Sample(10760, true, false).RainboomProgress < 0, "Rainboom finishes after 760ms.");

        sprint.TriggerRainboom(12000);
        Check(sprint.Sample(12050, true, false).RainboomProgress < 0, "Direct rainboom respects 2500ms cooldown.");
        sprint.TriggerRainboom(12500);
        Check(sprint.Sample(12550, true, false).RainboomProgress >= 0, "Direct rainboom re-arms after 2500ms cooldown.");

        sprint.SamplePatrol(new Point(200, 100), 20000, false, true);
        sprint.SamplePatrol(new Point(170, 100), 20040, false, true);
        SprintFrame patrolFrame = sprint.Sample(20040, true, false);
        Check(patrolFrame.Active && patrolFrame.ContrailIntensity > 0.5 && sprint.CurrentContrailIntensity > 0.5 &&
            patrolFrame.Trail.Length >= 4 && Math.Abs(patrolFrame.Trail[0].OffsetX) >= 80.0,
            "Fast patrol swoop drives a lush pre-populated rainbow contrail.");
        sprint.EndPatrol(20040);
        Check(!sprint.Sample(20480, true, false).Active, "Patrol contrail decays cleanly after landing.");
    }

    private static void TestSideRainboomGeometry()
    {
        Check(!SideRainboomGeometry.Compute(-0.01, false, 0, 0).Visible, "Negative progress hides side rainboom.");
        Check(!SideRainboomGeometry.Compute(1.0, false, 0, 0).Visible, "Progress at 1.0 hides side rainboom.");
        Check(!SideRainboomGeometry.Compute(1.4, true, 0, 0).Visible, "Progress above 1.0 hides side rainboom.");
        Check(!SideRainboomGeometry.Compute(Double.NaN, false, 0, 0).Visible, "NaN progress hides side rainboom.");

        double[] samples = new double[] { 0.0, 0.12, 0.30, 0.55, 0.90 };
        for (int i = 0; i < samples.Length; i++)
        {
            SideRainboomFrame f = SideRainboomGeometry.Compute(samples[i], false, 0, 0);
            Check(f.Visible, "In-range progress produces visible side rainboom frame.");
            Check(f.OuterRadiusX > 0 && Math.Abs(f.OuterRadiusX / f.OuterRadiusY - SideRainboomGeometry.ForeshorteningRatio) < 0.001,
                "Side rainboom ellipse keeps 0.34 foreshortened 3/4 side profile.");
            Check(f.RingSpacingY == SideRainboomGeometry.RingSpacingDip && Math.Abs(f.RingSpacingX / f.RingSpacingY - SideRainboomGeometry.ForeshorteningRatio) < 0.001,
                "Concentric ring spacing uses animation-scale contiguous pitch with foreshortening.");
            Check(f.RingThickness >= 6.0 && f.CoreThickness > 2.5,
                "Animation-scale rainboom rings and core maintain lush contiguous ribbon thickness.");
            Check(f.FrontArcIsTrailingSide, "Front 3D wrap arc always stays on trailing side to keep face unobstructed.");
            Check(f.OuterRadiusY >= 24.0 && f.OuterRadiusY <= 225.0, "Vertical shockwave semi-axis expands cleanly up to 224 DIP.");
        }

        SideRainboomFrame startFrame = SideRainboomGeometry.Compute(0.0, false, 0, 0);
        SideRainboomFrame peakExpand = SideRainboomGeometry.Compute(0.95, false, 0, 0);
        Check(peakExpand.OuterRadiusY >= 200.0 && peakExpand.OuterRadiusY <= 225.0,
            "Animation-scale Sonic Rainboom expands past 200 DIP semi-axis (~448 DIP tall).");
        Check(peakExpand.CenterX - startFrame.CenterX > 65.0 && peakExpand.CenterX - startFrame.CenterX < 70.0,
            "Shockwave center sweeps ~68 DIP backward opposite flight direction.");
        Check(startFrame.RingThickness > peakExpand.RingThickness && startFrame.CoreThickness > peakExpand.CoreThickness,
            "Shockwave stroke thickness tapers smoothly as the ring expands.");

        SideRainboomFrame leftEarly = SideRainboomGeometry.Compute(0.05, false, 0, 0);
        SideRainboomFrame leftLate = SideRainboomGeometry.Compute(0.75, false, 0, 0);
        Check(leftLate.CenterX > leftEarly.CenterX + 45.0,
            "Left-facing rainboom ring drifts backward (+X) opposite flight direction.");

        SideRainboomFrame rightEarly = SideRainboomGeometry.Compute(0.05, true, 0, 0);
        SideRainboomFrame rightLate = SideRainboomGeometry.Compute(0.75, true, 0, 0);
        Check(rightLate.CenterX < rightEarly.CenterX - 45.0,
            "Right-facing rainboom ring drifts backward (-X) opposite flight direction.");

        SideRainboomFrame leftMirror = SideRainboomGeometry.Compute(0.28, false, -8.0, -3.2);
        SideRainboomFrame rightMirror = SideRainboomGeometry.Compute(0.28, true, -8.0, 3.2);
        Check(Math.Abs((leftMirror.CenterX + rightMirror.CenterX) * 0.5 - 140.0) < 0.001,
            "Left and right rainboom centers mirror symmetrically around stage midline 140.");
        Check(Math.Abs((leftMirror.CenterX - leftMirror.ConeApexX) - 94.0) < 0.001 &&
            Math.Abs((rightMirror.ConeApexX - rightMirror.CenterX) - 94.0) < 0.001,
            "Mach cone apex leads 94 DIP ahead of the shockwave ring in both flight directions.");
        Check(Math.Abs((leftMirror.ConeApexX + rightMirror.ConeApexX) * 0.5 - 140.0) < 0.001,
            "Mach cone apex mirrors symmetrically around stage midline 140.");
        Check(leftMirror.TiltAngleDeg > 0 && rightMirror.TiltAngleDeg < 0 &&
            Math.Abs(leftMirror.TiltAngleDeg + rightMirror.TiltAngleDeg) < 0.001,
            "Left and right flight flip rainboom tilt angle symmetrically.");
        Check(Math.Abs(leftMirror.CenterY - 106.0) < 0.001 && Math.Abs(leftMirror.CenterY - rightMirror.CenterY) < 0.001 &&
            Math.Abs(leftMirror.ConeApexY - leftMirror.CenterY) < 0.001,
            "Vertical lift applies identically to ring center and Mach cone apex.");

        Check(Math.Abs(SideRainboomGeometry.Compute(0.3, false, 0, 40.0).TiltAngleDeg - 16.0) < 0.001 &&
            Math.Abs(SideRainboomGeometry.Compute(0.3, true, 0, -40.0).TiltAngleDeg + 16.0) < 0.001,
            "Extreme banking clamps rainboom tilt within [-16, 16] degrees.");

        SideRainboomFrame onset = SideRainboomGeometry.Compute(0.12, false, 0, 0);
        SideRainboomFrame mid = SideRainboomGeometry.Compute(0.35, false, 0, 0);
        SideRainboomFrame late = SideRainboomGeometry.Compute(0.62, false, 0, 0);
        Check(onset.ConeOpacity >= 0.90 && onset.ConeOpacity > mid.ConeOpacity,
            "Mach shock cone ramps to a bright peak at progress 0.12.");
        Check(late.ConeOpacity == 0.0 && late.RingOpacity > 0.5,
            "Mach shock cone fades cleanly to zero by progress 0.62 while rainbow ring stays bright.");
        Check(onset.CoreOpacity > 0.9 && mid.RingOpacity >= 0.99,
            "Inner Mach core flash and outer rainbow ring hold strong through expansion.");
        Check(late.StreakLength > onset.StreakLength && late.StreakLength > 150.0 && mid.StreakOpacity > 0.8 &&
            mid.ConeBaseHalfHeight > 120.0 && mid.ConeBaseHalfHeight <= mid.OuterRadiusY * 0.86 + 0.001,
            "Backward shock streaks sweep past 150 DIP and Mach cone flares past 120 DIP half-height inside the expanding ring.");
    }

    private static void TestTouchComboAndRegions()
    {
        TouchComboTracker tracker = new TouchComboTracker();

        TouchDecision h1 = tracker.Register(PetTouchPart.Head, "idle", 1000);
        Check(h1.UseBlink && h1.Cue == RainbowCue.None && h1.ComboCount == 1, "First idle head tap uses gentle blink.");
        TouchDecision h2 = tracker.Register(PetTouchPart.Head, "idle", 2200);
        Check(h2.EnhancedAction == "hair" && h2.Cue == RainbowCue.ManeGuard && h2.ComboCount == 2,
            "Rapid second idle head tap triggers hair flick and ManeGuard cue.");
        TouchDecision h3 = tracker.Register(PetTouchPart.Head, "idle", 2500);
        Check(h3.UseBlink && h3.Cue == RainbowCue.None && h3.ComboCount == 1,
            "Third head tap cycles cleanly back to tap one.");

        TouchDecision slowH2 = tracker.Register(PetTouchPart.Head, "idle", 5000);
        Check(slowH2.UseBlink && slowH2.ComboCount == 1, "Tap outside 2400ms combo window starts fresh.");

        TouchDecision wing = tracker.Register(PetTouchPart.Wing, "idle", 6000);
        Check(wing.UseFeathers && wing.Cue == RainbowCue.WingBrag, "Idle wing tap triggers feathers and WingBrag.");

        TouchDecision flank = tracker.Register(PetTouchPart.Flank, "idle", 7000);
        Check(flank.EnhancedAction == "proud" && flank.Cue == RainbowCue.TailStartle, "Idle flank tap triggers proud and TailStartle.");

        TouchDecision tail = tracker.Register(PetTouchPart.Tail, "idle", 8000);
        Check(tail.EnhancedAction == "proud" && tail.Cue == RainbowCue.TailStartle, "Idle tail tap triggers proud and TailStartle.");

        TouchDecision b1 = tracker.Register(PetTouchPart.Book, "working", 9000);
        Check(b1.UseBlink && b1.Cue == RainbowCue.SecretEgghead, "First working book tap triggers SecretEgghead.");
        TouchDecision b2 = tracker.Register(PetTouchPart.Book, "working", 10200);
        Check(b2.UseReadingGaze && b2.Cue == RainbowCue.EggheadCaught, "Second working book tap catches Rainbow Dash reading.");
        TouchDecision b3 = tracker.Register(PetTouchPart.Book, "working", 10500);
        Check(b3.UseBlink && b3.Cue == RainbowCue.SecretEgghead, "Third working book tap resets cycle cleanly.");

        TouchDecision wh1 = tracker.Register(PetTouchPart.Head, "working", 12000);
        Check(wh1.UseBlink && wh1.Cue == RainbowCue.None, "First working head tap keeps quiet reading blink.");
        TouchDecision wh2 = tracker.Register(PetTouchPart.Head, "working", 13000);
        Check(wh2.UseReadingGaze && wh2.Cue == RainbowCue.EggheadCaught, "Rapid second working head tap triggers EggheadCaught.");

        TouchDecision other = tracker.Register(PetTouchPart.General, "completed", 14000);
        Check(other.Cue == RainbowCue.None && !other.UseBlink && !other.UseFeathers && !other.UseReadingGaze && other.EnhancedAction == null,
            "Unmapped touch falls back cleanly.");

        tracker.Reset();
        TouchDecision afterReset = tracker.Register(PetTouchPart.Head, "idle", 14100);
        Check(afterReset.ComboCount == 1 && afterReset.UseBlink, "Reset clears previous touch combo.");

        AppearanceProfile identity = new AppearanceProfile();
        Check(PetTouchRegions.Classify("rest:awake-idle", identity, true, ToNormalized(275, 320, identity, true)) == PetTouchPart.Wing,
            "Standing wing polygon stays prioritized over flank.");
        Check(PetTouchRegions.Classify("rest:awake-idle", identity, true, ToNormalized(236, 322, identity, true)) == PetTouchPart.Flank,
            "Standing cutie-mark flank classifies as Flank.");
        Check(PetTouchRegions.Classify("rest:awake-idle", identity, true, ToNormalized(165, 340, identity, true)) == PetTouchPart.Tail,
            "Standing rainbow tail classifies as Tail.");
        Check(PetTouchRegions.Classify("enhanced:gaze-idle", identity, false, ToNormalized(235, 330, identity, false)) == PetTouchPart.Wing,
            "Gaze idle wing remains Wing.");
        Check(PetTouchRegions.Classify("enhanced:gaze-idle", identity, false, ToNormalized(272, 336, identity, false)) == PetTouchPart.Flank,
            "Gaze idle cutie mark classifies as Flank.");
        Check(PetTouchRegions.Classify("enhanced:gaze-idle", identity, false, ToNormalized(350, 355, identity, false)) == PetTouchPart.Tail,
            "Gaze idle rainbow tail classifies as Tail.");
        Check(PetTouchRegions.Classify("state:working", identity, true, ToNormalized(272, 360, identity, true)) == PetTouchPart.Book,
            "Working book region classifies as Book.");
        Check(PetTouchRegions.Classify("state:working", identity, true, ToNormalized(190, 220, identity, true)) == PetTouchPart.Head,
            "Working head remains Head without book overlap.");
        Check(PetTouchRegions.Classify("enhanced:gaze-working", identity, false, ToNormalized(235, 360, identity, false)) == PetTouchPart.Book,
            "Pre-mirrored gaze-working book classifies as Book.");
        Check(PetTouchRegions.Classify("enhanced:gaze-working", identity, false, ToNormalized(300, 220, identity, false)) == PetTouchPart.Head,
            "Pre-mirrored gaze-working head remains Head.");
    }

    private static void TestRestlessPegasus()
    {
        RestlessPegasusController restless = new RestlessPegasusController(42);
        RainbowCue cue;

        AttitudePose p0 = restless.Sample(true, "idle", 0, false, out cue);
        Check(!p0.Active && cue == RainbowCue.None, "Startup idle is completely still.");
        AttitudePose pBefore = restless.Sample(true, "idle", 49999, false, out cue);
        Check(!pBefore.Active && cue == RainbowCue.None, "No restless hop before 50 seconds of continuous idle.");

        AttitudePose pStart = restless.Sample(true, "idle", 50000, false, out cue);
        Check(pStart.Active && cue == RainbowCue.RestlessIdle, "Restless hop starts at 50s and emits RestlessIdle once.");
        AttitudePose pPeak1 = restless.Sample(true, "idle", 50200, false, out cue);
        Check(pPeak1.Active && pPeak1.OffsetY <= -10.5 && pPeak1.OffsetY >= -11.5 && cue == RainbowCue.None,
            "First bounce reaches roughly -11 DIP without repeating cue.");
        AttitudePose pPeak2 = restless.Sample(true, "idle", 50560, false, out cue);
        Check(pPeak2.Active && pPeak2.OffsetY <= -6.5 && pPeak2.OffsetY >= -7.5 && pPeak2.AngleDeg > 0,
            "Second bounce reaches roughly -7 DIP with subtle counter-tilt.");
        AttitudePose pDone = restless.Sample(true, "idle", 50720, false, out cue);
        Check(!pDone.Active && pDone.OffsetY == 0, "Double-hop finishes cleanly at 720ms.");

        Check(!restless.Sample(true, "idle", 114999, false, out cue).Active, "Cooldown blocks second hop before 65 seconds.");
        AttitudePose pSecond = restless.Sample(true, "idle", 155001, false, out cue);
        Check(pSecond.Active && cue == RainbowCue.RestlessIdle, "Second restless hop eventually fires after cooldown.");

        restless.Sample(false, "idle", 260000, false, out cue);
        restless.Sample(true, "idle", 261000, false, out cue);
        Check(!restless.Sample(true, "idle", 310999, false, out cue).Active, "Discontinuity resets the 50s continuous idle timer.");

        restless.ObserveState("interrupted", 320000);
        AttitudePose bristle = restless.Sample(false, "interrupted", 320040, false, out cue);
        Check(bristle.Active && Math.Abs(bristle.OffsetX) > 1.0 && cue == RainbowCue.DefiantRetry,
            "Interrupted state triggers defiant horizontal bristle and DefiantRetry cue.");
        restless.ObserveState("interrupted", 320100);
        restless.Sample(false, "interrupted", 320100, false, out cue);
        Check(cue == RainbowCue.None, "Repeated polls of interrupted state do not re-emit DefiantRetry.");
        Check(!restless.Sample(false, "interrupted", 320360, false, out cue).Active, "Defiant bristle completes cleanly at 360ms.");

        restless.ObserveState("waiting", 330000);
        AttitudePose waitStart = restless.Sample(false, "waiting", 330000, false, out cue);
        Check(!waitStart.Active && cue == RainbowCue.WaitingImpatient, "Waiting emits WaitingImpatient on entry.");
        AttitudePose waitTap = restless.Sample(false, "waiting", 334910, false, out cue);
        Check(waitTap.Active && waitTap.OffsetY <= -3.0 && cue == RainbowCue.None, "Waiting pulses periodic hoof-tap every 4800ms.");
        Check(!restless.Sample(false, "waiting", 335020, false, out cue).Active, "Hoof-tap ends cleanly after 220ms.");

        restless.ObserveState("error", 340000);
        AttitudePose reduced = restless.Sample(false, "error", 340040, true, out cue);
        Check(!reduced.Active && reduced.OffsetX == 0 && reduced.OffsetY == 0 && reduced.AngleDeg == 0,
            "Reduced motion returns zeroed inactive attitude pose.");
    }

    private static void TestNapEasterEggAndPatrol()
    {
        NapEasterEggController tank = new NapEasterEggController();
        Check(!tank.Sample(false, 0, false, false).Visible, "Tank is hidden while awake.");
        Check(!tank.Sample(true, 1000, false, false).Visible, "Tank does not appear at start of sleep.");
        Check(!tank.Sample(true, 1000 + NapEasterEggController.DefaultTankDelayMs - 1, false, false).Visible,
            "Tank waits the full 15 minutes of continuous sleep.");

        long appearAt = 1000 + NapEasterEggController.DefaultTankDelayMs;
        TankFrame first = tank.Sample(true, appearAt, false, false);
        Check(first.Visible && first.EmittedCue == RainbowCue.TankNap && first.Opacity < 0.05,
            "Tank appears naturally at 15 minutes, starts fade-in, and emits TankNap once.");
        TankFrame midFade = tank.Sample(true, appearAt + 300, false, false);
        Check(midFade.Visible && midFade.EmittedCue == RainbowCue.None && midFade.Opacity > 0.45 && midFade.Opacity < 0.55,
            "Tank fades in smoothly over 600ms without repeating TankNap.");
        TankFrame steady = tank.Sample(true, appearAt + 700, false, false);
        Check(steady.Visible && Math.Abs(steady.Opacity - 1.0) < 0.001 && Math.Abs(steady.BobY) <= 2.51 && steady.PropellerAngle > 0,
            "Tank bobs gently within +/-2.5 DIP and rotates propeller.");

        TankFrame reduced = tank.Sample(true, appearAt + 800, false, true);
        Check(reduced.Visible && Math.Abs(reduced.Opacity - 1.0) < 0.001 && reduced.BobY == 0 && reduced.PropellerAngle == 0,
            "Reduced motion renders Tank static without bobbing or propeller spin.");

        TankFrame woke = tank.Sample(false, appearAt + 1000, false, false);
        Check(!woke.Visible && woke.EmittedCue == RainbowCue.None, "Tank disappears immediately on wake.");
        Check(!tank.Sample(true, appearAt + 2000, false, false).Visible, "Re-entering sleep requires a fresh 15-minute duration.");

        TankFrame preview = tank.Sample(false, appearAt + 3000, true, false);
        Check(preview.Visible && Math.Abs(preview.Opacity - 1.0) < 0.001 && preview.EmittedCue == RainbowCue.None,
            "Force preview displays Tank immediately at full opacity.");
        TankFrame previewEnd = tank.Sample(false, appearAt + 3500, false, false);
        Check(!previewEnd.Visible, "Ending force preview hides Tank immediately.");

        Rect work = new Rect(0, 0, 1920, 1040);
        Rect win = new Rect(500, 400, 304, 242);
        PetPatrolRoute normalRoute = PetPatrolRoute.Plan(win, work, 1000);
        PetPatrolRoute swoopRoute = PetPatrolRoute.Plan(win, work, 1000, true);
        Check(normalRoute != null && !normalRoute.FastSwoop && normalRoute.EffectiveDurationMs == PetPatrolRoute.DurationMs,
            "Three-argument patrol planning stays backward-compatible.");
        Check(swoopRoute != null && swoopRoute.FastSwoop && swoopRoute.EffectiveDurationMs == PetPatrolRoute.FastSwoopDurationMs,
            "Fast swoop patrol uses shorter duration.");
        Check(swoopRoute.VerticalOffset(1000 + PetPatrolRoute.TakeoffLeadMs + (PetPatrolRoute.FastSwoopDurationMs - PetPatrolRoute.TakeoffLeadMs) / 2) <
            normalRoute.VerticalOffset(1000 + PetPatrolRoute.TakeoffLeadMs + (PetPatrolRoute.DurationMs - PetPatrolRoute.TakeoffLeadMs) / 2),
            "Fast swoop reaches a higher arc than normal patrol.");

        PetPatrolRoute walkRight = PetPatrolRoute.PlanWalk(win, work, 2000, 1, 220);
        Check(walkRight != null && walkRight.IsWalk && !walkRight.FastSwoop && walkRight.FacesRight &&
            walkRight.Landing.X > walkRight.Start.X + 100 &&
            walkRight.EffectiveDurationMs >= PetPatrolRoute.MinWalkDurationMs &&
            walkRight.EffectiveDurationMs <= PetPatrolRoute.MaxWalkDurationMs,
            "PlanWalk plans a bounded horizontal stroll to the right.");
        Check(Math.Abs(walkRight.VerticalOffset(2000)) < 0.001 &&
            Math.Abs(walkRight.VerticalOffset(2000 + walkRight.EffectiveDurationMs / 2)) < 0.001 &&
            Math.Abs(walkRight.VerticalOffset(2000 + walkRight.EffectiveDurationMs)) < 0.001,
            "Walk patrol keeps hooves planted with zero vertical lift.");
        Point walkStart = walkRight.Position(2000);
        Point walkQuarter = walkRight.Position(2000 + walkRight.EffectiveDurationMs / 4);
        Point walkMid = walkRight.Position(2000 + walkRight.EffectiveDurationMs / 2);
        Point walkEnd = walkRight.Position(2000 + walkRight.EffectiveDurationMs);
        Check(walkStart.X < walkQuarter.X && walkQuarter.X < walkMid.X && walkMid.X < walkEnd.X &&
            Math.Abs(walkEnd.X - walkRight.Landing.X) < 0.01,
            "Walk patrol moves monotonically from start to landing.");

        PetPatrolRoute shortWalk = PetPatrolRoute.PlanWalk(win, work, 2000, 1, 120);
        PetPatrolRoute longWalk = PetPatrolRoute.PlanWalk(win, work, 2000, 1, 280);
        Check(shortWalk != null && longWalk != null && longWalk.EffectiveDurationMs > shortWalk.EffectiveDurationMs,
            "Longer strolls take proportionally longer at steady stride speed.");

        Rect winNearRight = new Rect(1560, 780, 304, 242);
        PetPatrolRoute bounceLeft = PetPatrolRoute.PlanWalk(winNearRight, work, 3000, 1, 200);
        Check(bounceLeft != null && bounceLeft.IsWalk && !bounceLeft.FacesRight && bounceLeft.Landing.X < bounceLeft.Start.X,
            "Walk patrol turns back left when near the right work-area edge.");
        Rect winNearLeft = new Rect(30, 780, 304, 242);
        PetPatrolRoute bounceRight = PetPatrolRoute.PlanWalk(winNearLeft, work, 3000, -1, 200);
        Check(bounceRight != null && bounceRight.IsWalk && bounceRight.FacesRight && bounceRight.Landing.X > bounceRight.Start.X,
            "Walk patrol turns back right when near the left work-area edge.");

        Rect leftEdgeWin = new Rect(40, 760, 304, 242);
        PetPatrolRoute walkShort = PetPatrolRoute.PlanWalk(leftEdgeWin, work, 4000, PatrolRangePreset.Short, 1, 9999);
        PetPatrolRoute walkMed = PetPatrolRoute.PlanWalk(leftEdgeWin, work, 4000, PatrolRangePreset.Medium, 1, 9999);
        PetPatrolRoute walkLong = PetPatrolRoute.PlanWalk(leftEdgeWin, work, 4000, PatrolRangePreset.Long, 1, 9999);
        PetPatrolRoute walkFull = PetPatrolRoute.PlanWalk(leftEdgeWin, work, 4000, PatrolRangePreset.Full, 1, 9999);
        Check(walkShort != null && walkMed != null && walkLong != null && walkFull != null &&
            (walkShort.Landing.X - walkShort.Start.X) < (walkMed.Landing.X - walkMed.Start.X) &&
            (walkMed.Landing.X - walkMed.Start.X) < (walkLong.Landing.X - walkLong.Start.X) &&
            (walkLong.Landing.X - walkLong.Start.X) < (walkFull.Landing.X - walkFull.Start.X) &&
            (walkFull.Landing.X - walkFull.Start.X) >= 1200,
            "Walk range presets scale smoothly from short strolls up to full cross-screen walks.");
        Check(walkFull.WalkFrameDurationMs < walkShort.WalkFrameDurationMs,
            "Faster full-screen walks tighten frame cadence to prevent hoof slipping.");

        PetPatrolRoute flyShort = PetPatrolRoute.PlanFlight(leftEdgeWin, work, 5000, false, PatrolRangePreset.Short, 1, 1.0, 0.1);
        PetPatrolRoute flyMed = PetPatrolRoute.PlanFlight(leftEdgeWin, work, 5000, false, PatrolRangePreset.Medium, 1, 1.0, 0.1);
        PetPatrolRoute flyLong = PetPatrolRoute.PlanFlight(leftEdgeWin, work, 5000, true, PatrolRangePreset.Long, 1, 1.0, 0.1);
        PetPatrolRoute flyFull = PetPatrolRoute.PlanFlight(leftEdgeWin, work, 5000, true, PatrolRangePreset.Full, 1, 1.0, 0.1);
        Check(flyShort != null && flyMed != null && flyLong != null && flyFull != null &&
            (flyShort.Landing.X - flyShort.Start.X) < (flyMed.Landing.X - flyMed.Start.X) &&
            (flyMed.Landing.X - flyMed.Start.X) < (flyLong.Landing.X - flyLong.Start.X) &&
            (flyLong.Landing.X - flyLong.Start.X) < (flyFull.Landing.X - flyFull.Start.X) &&
            (flyFull.Landing.X - flyFull.Start.X) >= 1200 &&
            (flyFull.Start.Y - flyFull.Landing.Y) > 400,
            "Flight range presets scale from short hops to bold diagonal cross-screen soaring.");
        long flyMidTime = 5000 + PetPatrolRoute.TakeoffLeadMs + (flyFull.EffectiveDurationMs - PetPatrolRoute.TakeoffLeadMs) / 2;
        Point flyMidPos = flyFull.Position(flyMidTime);
        double linearMidY = (flyFull.Start.Y + flyFull.Landing.Y) * 0.5;
        Check(flyMidPos.Y < linearMidY - 50.0 && flyMidPos.Y >= work.Top &&
            flyFull.VerticalOffset(flyMidTime) >= -34.5 && flyFull.VerticalOffset(flyMidTime) <= 0,
            "Bold flight arcs lift the window cleanly inside work area while keeping local sprite lift unclipped.");

        Size petSize = new Size(304, 242);
        Point middleCursor = new Point((flyFull.Start.X + flyFull.Landing.X) * 0.5, 500);
        Point landingCursor = new Point(flyFull.Landing.X + 120, flyFull.Landing.Y + 120);
        Check(!flyFull.ConflictsWithPointer(petSize, middleCursor) && flyFull.ConflictsWithPointer(petSize, landingCursor),
            "Long flights avoid landing on the pointer without getting blocked by a mid-screen cursor.");
        Check(PetPatrolRoute.ParseRange("short") == PatrolRangePreset.Short &&
            PetPatrolRoute.ParseRange("medium") == PatrolRangePreset.Medium &&
            PetPatrolRoute.ParseRange("long") == PatrolRangePreset.Long &&
            PetPatrolRoute.ParseRange("full") == PatrolRangePreset.Full &&
            PetPatrolRoute.ParseRange("invalid") == PatrolRangePreset.Long,
            "Patrol range parser normalizes all four presets and defaults unknown values to Long.");

        Check(PetPatrolRoute.ShouldFaceRightForPosition(120, 304, work, false) &&
            !PetPatrolRoute.ShouldFaceRightForPosition(1450, 304, work, true) &&
            PetPatrolRoute.ShouldFaceRightForPosition(808, 304, work, true) &&
            !PetPatrolRoute.ShouldFaceRightForPosition(808, 304, work, false),
            "Screen-half inward facing faces right on left half, left on right half, and keeps deadzone stability at midline.");

        Rect midDeskWin = new Rect(300, 500, 304, 242);
        PetPatrolRoute curvedWalk = PetPatrolRoute.PlanWalkPattern(midDeskWin, work, 6000, PatrolRangePreset.Long,
            WalkPathPattern.CurvedArc, 1, 600, -1, 0, false, 0);
        Point curvedMid = curvedWalk.Position(6000 + curvedWalk.EffectiveDurationMs / 2);
        double curvedChordY = (curvedWalk.Start.Y + curvedWalk.Landing.Y) * 0.5;
        Check(curvedWalk != null && Math.Abs(curvedMid.Y - curvedChordY) > 25.0 &&
            curvedMid.Y >= work.Top && curvedMid.Y <= work.Bottom - midDeskWin.Height,
            "CurvedArc walk bows smoothly away from a straight horizontal line inside work area.");

        PetPatrolRoute sCurveWalk = PetPatrolRoute.PlanWalkPattern(midDeskWin, work, 6000, PatrolRangePreset.Long,
            WalkPathPattern.SCurve, 1, 640, -1, 0, false, 0);
        Point sQ1 = sCurveWalk.Position(6000 + sCurveWalk.EffectiveDurationMs / 4);
        Point sQ3 = sCurveWalk.Position(6000 + (sCurveWalk.EffectiveDurationMs * 3) / 4);
        double sLin1 = sCurveWalk.Start.Y + (sCurveWalk.Landing.Y - sCurveWalk.Start.Y) * 0.25;
        double sLin3 = sCurveWalk.Start.Y + (sCurveWalk.Landing.Y - sCurveWalk.Start.Y) * 0.75;
        Check(sCurveWalk != null && (sQ1.Y - sLin1) * (sQ3.Y - sLin3) < -200.0,
            "SCurve walk bends to opposite vertical sides in first and second halves.");

        PetPatrolRoute diagWalk = PetPatrolRoute.PlanWalkPattern(midDeskWin, work, 6000, PatrolRangePreset.Long,
            WalkPathPattern.DiagonalDrift, 1, 560, -1, -220, false, 0);
        Check(diagWalk != null && Math.Abs(diagWalk.Landing.Y - diagWalk.Start.Y) > 100.0,
            "DiagonalDrift walk explores across vertical desktop coordinates rather than staying on one Y rail.");

        PetPatrolRoute pauseWalk = PetPatrolRoute.PlanWalkPattern(midDeskWin, work, 6000, PatrolRangePreset.Long,
            WalkPathPattern.MultiWaypointPause, 1, 620, -1, -120, true, 1000);
        long pauseEarly = 6000 + pauseWalk.PauseStartAgeMs + 100;
        long pauseLate = 6000 + pauseWalk.PauseEndAgeMs - 100;
        long leg1Mid = 6000 + pauseWalk.PauseStartAgeMs / 2;
        long leg2Mid = 6000 + pauseWalk.PauseEndAgeMs + (pauseWalk.EffectiveDurationMs - pauseWalk.PauseEndAgeMs) / 2;
        Check(pauseWalk != null && pauseWalk.HasMidPause &&
            pauseWalk.IsPausedAt(pauseEarly) && pauseWalk.IsPausedAt(pauseLate) &&
            !pauseWalk.IsPausedAt(leg1Mid) && !pauseWalk.IsPausedAt(leg2Mid) &&
            Math.Abs(pauseWalk.Position(pauseEarly).X - pauseWalk.MidWaypoint.X) < 0.01 &&
            Math.Abs(pauseWalk.Position(pauseLate).Y - pauseWalk.MidWaypoint.Y) < 0.01 &&
            pauseWalk.FacesRightAt(leg1Mid) && !pauseWalk.FacesRightAt(leg2Mid) &&
            pauseWalk.PauseFacesRight(pauseEarly) && !pauseWalk.PauseFacesRight(pauseLate),
            "MultiWaypointPause pauses cleanly at waypoint, looks toward upcoming reversed direction, and turns around on leg 2.");

        PetPatrolRoute waveFlight = PetPatrolRoute.PlanFlightStyle(midDeskWin, work, 7000, true, PatrolRangePreset.Long,
            FlightPathStyle.WaveSwoop, 1, 0.8, 0.5);
        long wQ1 = 7000 + PetPatrolRoute.TakeoffLeadMs + (waveFlight.EffectiveDurationMs - PetPatrolRoute.TakeoffLeadMs) / 4;
        long wQ3 = 7000 + PetPatrolRoute.TakeoffLeadMs + ((waveFlight.EffectiveDurationMs - PetPatrolRoute.TakeoffLeadMs) * 3) / 4;
        Point wp1 = waveFlight.Position(wQ1), wp3 = waveFlight.Position(wQ3);
        double wChord1 = waveFlight.Start.Y + (waveFlight.Landing.Y - waveFlight.Start.Y) * 0.25;
        double wChord3 = waveFlight.Start.Y + (waveFlight.Landing.Y - waveFlight.Start.Y) * 0.75;
        Check(waveFlight != null && (wp1.Y - wChord1) * (wp3.Y - wChord3) < -200.0,
            "WaveSwoop flight traces a dynamic dive-and-climb S-wave across the desktop.");

        PetPatrolRoute loopFlight = PetPatrolRoute.PlanFlightStyle(midDeskWin, work, 7000, true, PatrolRangePreset.Long,
            FlightPathStyle.LoopingSweep, 1, 0.85, 0.25);
        long loopEarly = 7000 + PetPatrolRoute.TakeoffLeadMs + (loopFlight.EffectiveDurationMs - PetPatrolRoute.TakeoffLeadMs) / 5;
        long loopLate = 7000 + PetPatrolRoute.TakeoffLeadMs + ((loopFlight.EffectiveDurationMs - PetPatrolRoute.TakeoffLeadMs) * 4) / 5;
        Check(loopFlight != null && loopFlight.FacesRightAt(loopEarly) && !loopFlight.FacesRightAt(loopLate),
            "LoopingSweep flight sweeps outward and banks back around with dynamic mid-air facing.");

        SittingIdleController sitCtrl = new SittingIdleController(17);
        Check(!sitCtrl.IsActive && sitCtrl.Advance(0, true, IdleStancePreference.Auto) == SittingKind.None,
            "SittingIdleController waits for its initial quiet interval before sitting in Auto stance.");
        HashSet<SittingKind> seenSits = new HashSet<SittingKind>();
        SittingKind prevSit = SittingKind.None;
        for (long t = 1000; t <= 1200000; t += 2000)
        {
            SittingKind started = sitCtrl.Advance(t, true, IdleStancePreference.Auto);
            if (started != SittingKind.None)
            {
                Check(started != prevSit, "Autonomous sitting idle alternates Sunscreen and Newspaper cleanly.");
                prevSit = started;
                seenSits.Add(started);
            }
            if (sitCtrl.IsActive)
            {
                int sf = sitCtrl.SampleFrame(t);
                Check(sf >= 0 && sf < SittingArt.FrameCount, "SittingIdleController samples valid 0..23 frame index.");
            }
        }
        Check(seenSits.Count == 2 && seenSits.Contains(SittingKind.Sunscreen) && seenSits.Contains(SittingKind.Newspaper),
            "Autonomous sitting idle visits both long-stay 24-frame Sunscreen and Newspaper states.");

        // Verify long-stay seated behavior: intro lively beat -> calm breathing loop -> periodic lively beat while staying seated!
        sitCtrl.Start(SittingKind.Sunscreen, 2000000, true, false);
        Check(sitCtrl.IsActive && sitCtrl.IsBeatActive && sitCtrl.SampleFrame(2000000) == 0 &&
            sitCtrl.SampleFrame(2002500) >= 16 && sitCtrl.SampleFrame(2002500) <= 19,
            "Sunscreen long-stay opens with full 24-frame sunglasses-glint beat.");
        sitCtrl.Advance(2000000 + SittingIdleController.SunscreenBeatMs + 400, true, IdleStancePreference.Auto);
        int calmSunFrame = sitCtrl.SampleFrame(2000000 + SittingIdleController.SunscreenBeatMs + 400);
        Check(sitCtrl.IsActive && !sitCtrl.IsBeatActive && calmSunFrame >= 21 && calmSunFrame <= 23,
            "After intro beat, Sunscreen remains seated in calm sunbathing loop (frames 21..23) instead of standing up.");
        bool sawRepeatBeat = false;
        for (long t = 2005000; t <= 2035000; t += 500)
        {
            sitCtrl.Advance(t, true, IdleStancePreference.Auto);
            if (sitCtrl.IsActive && sitCtrl.IsBeatActive) { sawRepeatBeat = true; break; }
        }
        Check(sawRepeatBeat && sitCtrl.IsActive,
            "Long-stay Sunscreen triggers a periodic touch-up beat while remaining seated.");
        sitCtrl.Advance(2000000 + SittingIdleController.ManualStayDurationMs + 100, true, IdleStancePreference.Auto);
        Check(!sitCtrl.IsActive, "Unpinned long-stay completes cleanly after its stay duration.");

        // Verify Pinned Newspaper stance stays seated indefinitely, blinks calmly, and allows patrol breaks after grace period.
        SittingIdleController pinnedCtrl = new SittingIdleController(29);
        Check(pinnedCtrl.Advance(0, true, IdleStancePreference.Newspaper) == SittingKind.Newspaper &&
            pinnedCtrl.IsActive && pinnedCtrl.IsPinned,
            "Pinned Newspaper stance enters immediately as an indefinite idle state.");
        Check(!pinnedCtrl.AllowsPatrolBreak(10000), "Pinned sit protects the initial rest grace period from immediate patrol.");
        pinnedCtrl.Advance(600000, true, IdleStancePreference.Newspaper);
        Check(pinnedCtrl.IsActive && pinnedCtrl.ActiveKind == SittingKind.Newspaper,
            "Pinned Newspaper remains active across 10 minutes of continuous idle.");
        int calmNewsFrame = pinnedCtrl.SampleFrame(SittingIdleController.NewspaperBeatMs + 500);
        Check(calmNewsFrame >= 0 && calmNewsFrame < SittingArt.FrameCount, "Pinned Newspaper samples valid calm reading/blink frames.");
        SittingIdleController standingCtrl = new SittingIdleController(5);
        Check(standingCtrl.Advance(100000, true, IdleStancePreference.Standing) == SittingKind.None && !standingCtrl.IsActive,
            "Standing-only stance never auto-starts sitting idle.");
        Check(SittingIdleController.ParseStance("auto") == IdleStancePreference.Auto &&
            SittingIdleController.ParseStance("sunscreen") == IdleStancePreference.Sunscreen &&
            SittingIdleController.ParseStance("newspaper") == IdleStancePreference.Newspaper &&
            SittingIdleController.ParseStance("standing") == IdleStancePreference.Standing &&
            SittingIdleController.ParseStance("unknown") == IdleStancePreference.Auto,
            "IdleStance parser normalizes all four presets cleanly.");

        JavaScriptSerializer serializer = new JavaScriptSerializer();
        UiSettings legacy = serializer.Deserialize<UiSettings>("{\"QuotaCollapsed\":true}");
        Check(legacy.CharacterLines && legacy.SpeedEffects && legacy.QuotaCollapsed &&
            legacy.AutonomousPatrol && !legacy.PointerWakesSleep && legacy.AutoWakeFromNap &&
            legacy.WalkRange == "long" && legacy.FlightRange == "long" && legacy.IdleStance == "auto",
            "Legacy settings JSON defaults idle-game patrol, bold walk/flight ranges, auto idle stance, auto-wake, and non-interrupting mouse sweep cleanly.");
    }

    private static int TestUiIntegration(string assetsDir)
    {
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        string settingsPath = Path.Combine(App.UserDirectory, "settings.json");
        string settingsBefore = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null;
        App app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int result = 1;
        PetWindow window = new PetWindow(new string[] { "--demo", "--smoke-test", "--preview-state", "idle", "--assets-dir", assetsDir }, null);
        window.Loaded += delegate
        {
            try
            {
                window.UpdateLayout();
                Border bubble = (Border)Field(window, "speechBubble");
                RainbowFxOverlay rainbowFx = (RainbowFxOverlay)Field(window, "rainbowFx");
                Canvas backCanvas = rainbowFx.BackCanvas;
                Canvas frontCanvas = rainbowFx.FrontCanvas;
                Canvas burst = (Canvas)Field(window, "burstCanvas");
                Canvas tank = (Canvas)Field(window, "tankGroup");
                Shapes.Polyline contrailGlow = (Shapes.Polyline)Field(window, "contrailGlow");
                Shapes.Polyline[] contrailBands = (Shapes.Polyline[])Field(window, "contrailBands");
                Canvas rainboomBackGroup = (Canvas)Field(window, "rainboomBackGroup");
                Canvas rainboomFrontGroup = (Canvas)Field(window, "rainboomFrontGroup");
                Shapes.Path rainboomCone = (Shapes.Path)Field(window, "rainboomCone");
                Shapes.Path[] rainboomBackArcs = (Shapes.Path[])Field(window, "rainboomBackArcs");
                Shapes.Path[] rainboomFrontArcs = (Shapes.Path[])Field(window, "rainboomFrontArcs");
                Shapes.Line[] rainboomStreaks = (Shapes.Line[])Field(window, "rainboomStreaks");

                Check(Math.Abs(RainbowFxOverlay.CanvasWidth - 760.0) < 0.001 &&
                    Math.Abs(RainbowFxOverlay.CanvasHeight - 540.0) < 0.001 &&
                    Math.Abs(RainbowFxOverlay.StageOriginX - 240.0) < 0.001 &&
                    Math.Abs(RainbowFxOverlay.StageOriginY - 151.0) < 0.001 &&
                    Math.Abs(backCanvas.Width - 760.0) < 0.001 && Math.Abs(backCanvas.Height - 540.0) < 0.001 &&
                    Math.Abs(frontCanvas.Width - 760.0) < 0.001 && Math.Abs(frontCanvas.Height - 540.0) < 0.001,
                    "RainbowFxOverlay defines 760x540 FX canvases anchored to petStage origin (240, 151).");

                string[] tailPalette = (string[])typeof(PetWindow).GetField("TailRainbowPalette", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                string[] expectedTail = new string[] { "#FF7A2EB8", "#FF128AE6", "#FF44C449", "#FFFFF08A", "#FFFF6E1F", "#FFFF3228" };
                Check(tailPalette != null && tailPalette.Length == 6 && tailPalette.SequenceEqual(expectedTail),
                    "TailRainbowPalette matches Rainbow Dash's top-to-bottom Purple->Blue->Green->Yellow->Orange->Red tail stripe order.");

                Check(!bubble.IsHitTestVisible && !backCanvas.IsHitTestVisible && !frontCanvas.IsHitTestVisible &&
                    !burst.IsHitTestVisible && !tank.IsHitTestVisible && !contrailGlow.IsHitTestVisible &&
                    contrailBands.All(b => !b.IsHitTestVisible) &&
                    !rainboomBackGroup.IsHitTestVisible && !rainboomFrontGroup.IsHitTestVisible && !rainboomCone.IsHitTestVisible &&
                    rainboomBackArcs.All(p => !p.IsHitTestVisible) && rainboomFrontArcs.All(p => !p.IsHitTestVisible) &&
                    rainboomStreaks.All(s => !s.IsHitTestVisible),
                    "All Rainbow Dash persona, tail contrail, and side-rainboom overlays are non-hittestable.");
                Check(bubble.Visibility == Visibility.Collapsed && !rainbowFx.BackVisible && !rainbowFx.FrontVisible &&
                    burst.Visibility == Visibility.Collapsed && tank.Visibility == Visibility.Collapsed &&
                    contrailGlow.Visibility == Visibility.Collapsed &&
                    rainboomBackGroup.Visibility == Visibility.Collapsed && rainboomFrontGroup.Visibility == Visibility.Collapsed &&
                    rainboomCone.Visibility == Visibility.Collapsed,
                    "Startup idle keeps all persona, FX overlay, and side-rainboom layers collapsed.");
                Check(!(bool)Call(window, "HasActiveRainbowEffects"), "Startup idle reports no active rainbow animation cadence.");
                Check(!(bool)Call(window, "IsInteractiveAt", new Point(1, 1)), "Transparent window corner remains click-through.");
                Check(Math.Abs(window.Width - 304) < 0.5, "Window width stays unchanged at 304.");

                SprintFrame syntheticContrail = new SprintFrame
                {
                    SpeedDipPerSec = 1200,
                    ContrailIntensity = 1.0,
                    BankAngleDeg = 0,
                    RainboomProgress = -1.0,
                    Active = true,
                    Trail = new ContrailNode[]
                    {
                        new ContrailNode { OffsetX = 220.0, OffsetY = 4.0, Intensity = 0.5 },
                        new ContrailNode { OffsetX = 110.0, OffsetY = 2.0, Intensity = 0.8 },
                        new ContrailNode { OffsetX = 0.0, OffsetY = 0.0, Intensity = 1.0 }
                    }
                };
                Check((bool)Call(window, "RenderContrail", syntheticContrail, false), "Left-facing high-speed sprint renders tail-matched contrail.");
                Check(contrailGlow.Visibility == Visibility.Visible && contrailBands.All(b => b.Visibility == Visibility.Visible),
                    "Contrail glow and all 6 tail rainbow bands render together.");
                double topBandY = contrailBands[0].Points[0].Y;
                double bottomBandY = contrailBands[5].Points[0].Y;
                double leftContrailAnchorX = contrailBands[0].Points[0].X;
                double bandThickness = contrailBands[0].StrokeThickness;
                double totalRibbonHeight = (bottomBandY - topBandY) + bandThickness;
                Check(Math.Abs(leftContrailAnchorX - (RainbowFxOverlay.StageOriginX + 204.0)) < 0.01 &&
                    Math.Abs((topBandY + bottomBandY) * 0.5 - (RainbowFxOverlay.StageOriginY + 131.0)) < 0.01 &&
                    totalRibbonHeight >= 33.0 && totalRibbonHeight <= 36.0 && bandThickness >= 6.0,
                    "Left-facing contrail anchors behind tail (204, 131) with contiguous ~34 DIP 6-band thickness.");
                LinearGradientBrush topBrush = (LinearGradientBrush)contrailBands[0].Stroke;
                LinearGradientBrush bottomBrush = (LinearGradientBrush)contrailBands[5].Stroke;
                Color purple = (Color)ColorConverter.ConvertFromString("#FF7A2EB8");
                Color red = (Color)ColorConverter.ConvertFromString("#FFFF3228");
                Check(topBrush.GradientStops[0].Color.R == purple.R && topBrush.GradientStops[0].Color.G == purple.G && topBrush.GradientStops[0].Color.B == purple.B &&
                    bottomBrush.GradientStops[0].Color.R == red.R && bottomBrush.GradientStops[0].Color.G == red.G && bottomBrush.GradientStops[0].Color.B == red.B,
                    "Rendered contrail top band is tail-purple and bottom band is tail-red.");

                Check((bool)Call(window, "RenderContrail", syntheticContrail, true), "Right-facing high-speed sprint renders mirrored contrail.");
                double rightContrailAnchorX = contrailBands[0].Points[0].X;
                Check(Math.Abs(rightContrailAnchorX - (RainbowFxOverlay.StageOriginX + 76.0)) < 0.01 &&
                    Math.Abs((leftContrailAnchorX + rightContrailAnchorX) * 0.5 - (RainbowFxOverlay.StageOriginX + 140.0)) < 0.01,
                    "Left and right tail contrail anchors mirror symmetrically around stage midline.");
                Call(window, "AdvanceRainbowEffects", ((System.Diagnostics.Stopwatch)Field(window, "interactionClock")).ElapsedMilliseconds);

                ContextMenu menu = ((FrameworkElement)Field(window, "root")).ContextMenu;
                MenuItem behaviorMenu = menu.Items.OfType<MenuItem>().Single(m => (string)m.Header == "行为与陪伴");
                string[] behaviorHeaders = behaviorMenu.Items.OfType<MenuItem>().Select(m => (string)m.Header).ToArray();
                MenuItem interactMenu = menu.Items.OfType<MenuItem>().Single(m => (string)m.Header == "和云宝互动");
                string[] interactHeaders = interactMenu.Items.OfType<MenuItem>().Select(m => (string)m.Header).ToArray();
                MenuItem restMenu = menu.Items.OfType<MenuItem>().Single(m => (string)m.Header == "休息与睡眠");
                string[] restHeaders = restMenu.Items.OfType<MenuItem>().Select(m => (string)m.Header).ToArray();
                Check(behaviorHeaders.Contains("云宝台词气泡") && behaviorHeaders.Contains("彩虹尾迹与彩虹音爆") &&
                    interactHeaders.Contains("测试彩虹音爆特效") && restHeaders.Contains("看看睡觉彩蛋（坦克）"),
                    "Grouped context menu exposes all four Rainbow Dash persona controls in their logical sections.");

                Call(window, "ApplyState", "working", true);
                Call(window, "ApplyState", "completed", false);
                Check(((RainbowBubbleController)Field(window, "rainbowBubble")).ActiveCue == RainbowCue.QuickVictory,
                    "Quick working-to-completed transition triggers QuickVictory voice line.");

                window.GetType().GetField("lastContrailFacesRight", Hidden).SetValue(window, true);
                Call(window, "TriggerManualRainboomPreview");
                Check(rainbowFx.BackVisible && rainbowFx.FrontVisible && bubble.Visibility == Visibility.Visible && burst.Visibility == Visibility.Collapsed,
                    "Manual Sonic Rainboom preview shows BackCanvas + FrontCanvas overlay layers and speech bubble without triggering Tank burstCanvas.");
                Check(rainboomBackGroup.Visibility == Visibility.Visible && rainboomCone.Visibility == Visibility.Visible &&
                    rainboomFrontGroup.Visibility == Visibility.Visible &&
                    rainboomBackArcs[0].Visibility == Visibility.Visible && rainboomFrontArcs[0].Visibility == Visibility.Visible,
                    "Side-profile rainboom activates back group, Mach cone, and front wrap arc together.");

                PathFigure backFig = ((PathGeometry)rainboomBackArcs[0].Data).Figures[0];
                PathFigure frontFig = ((PathGeometry)rainboomFrontArcs[0].Data).Figures[0];
                ArcSegment backSeg = (ArcSegment)backFig.Segments[0];
                ArcSegment frontSeg = (ArcSegment)frontFig.Segments[0];
                Check(backSeg.Size.Width > 0 && backSeg.Size.Width < backSeg.Size.Height * 0.45 &&
                    frontSeg.Size.Width == backSeg.Size.Width && frontSeg.Size.Height == backSeg.Size.Height,
                    "Rendered side-rainboom back and front arcs share a foreshortened elliptical profile.");
                double seamCx = frontFig.StartPoint.X;
                double seamCy = (frontFig.StartPoint.Y + frontSeg.Point.Y) * 0.5;
                double seamRx = backSeg.Size.Width;
                double seamRy = backSeg.Size.Height;
                double topNorm = Math.Pow((backFig.StartPoint.X - seamCx) / seamRx, 2) + Math.Pow((backFig.StartPoint.Y - seamCy) / seamRy, 2);
                double botNorm = Math.Pow((backSeg.Point.X - seamCx) / seamRx, 2) + Math.Pow((backSeg.Point.Y - seamCy) / seamRy, 2);
                Check(backSeg.IsLargeArc && !frontSeg.IsLargeArc &&
                    Math.Abs(topNorm - 1.0) < 0.01 && Math.Abs(botNorm - 1.0) < 0.01 &&
                    backFig.StartPoint.X > frontFig.StartPoint.X && backSeg.Point.X > frontSeg.Point.X,
                    "Back rainboom arc lies on the exact same ellipse and tucks cleanly behind front flat caps at top and bottom joins.");
                Check(backSeg.SweepDirection == SweepDirection.Counterclockwise && frontSeg.SweepDirection == SweepDirection.Clockwise,
                    "Idle manual rainboom uses left-facing orientation so the front arc wraps the trailing side and leaves Rainbow Dash's face unobstructed.");
                Check(!backCanvas.IsHitTestVisible && !frontCanvas.IsHitTestVisible &&
                    !rainboomBackGroup.IsHitTestVisible && !rainboomFrontGroup.IsHitTestVisible,
                    "Active rainboom FX canvases remain non-hittestable.");
                Check(((RainbowBubbleController)Field(window, "rainbowBubble")).ActiveCue == RainbowCue.SonicRainboom,
                    "Higher-priority SonicRainboom preempts active QuickVictory bubble in UI.");
                Check((bool)Call(window, "HasActiveRainbowEffects"), "Active rainboom upgrades render cadence.");
                Check(!(bool)Call(window, "IsInteractiveAt", new Point(1, 1)), "Overlays never steal transparent click-through.");
                Check(Math.Abs(window.Width - 304) < 0.5, "PetWindow width remains 304 even during animation-scale Sonic Rainboom.");

                long afterRainboomMs = ((System.Diagnostics.Stopwatch)Field(window, "interactionClock")).ElapsedMilliseconds +
                    SprintDynamicsController.RainboomDurationMs + 50L;
                Call(window, "AdvanceRainbowEffects", afterRainboomMs);
                Check(rainboomBackGroup.Visibility == Visibility.Collapsed && rainboomFrontGroup.Visibility == Visibility.Collapsed &&
                    !rainbowFx.BackVisible && !rainbowFx.FrontVisible && burst.Visibility == Visibility.Collapsed,
                    "Rainboom cleanly collapses both FX overlay canvases once finished.");

                RotateTransform backRotate = (RotateTransform)Field(window, "rainboomBackRotate");
                RotateTransform frontRotate = (RotateTransform)Field(window, "rainboomFrontRotate");
                PathFigure coneFig = (PathFigure)Field(window, "rainboomConeFigure");
                Call(window, "RenderRainboom", 0.28, false, -3.2);
                double leftBackAngle = backRotate.Angle;
                double leftFrontAngle = frontRotate.Angle;
                double leftApexX = coneFig.StartPoint.X;
                double leftStreakDx = rainboomStreaks[0].X2 - rainboomStreaks[0].X1;
                SweepDirection leftBackSweep = backSeg.SweepDirection;
                SweepDirection leftFrontSweep = frontSeg.SweepDirection;

                Call(window, "RenderRainboom", 0.28, true, 3.2);
                double rightBackAngle = backRotate.Angle;
                double rightFrontAngle = frontRotate.Angle;
                double rightApexX = coneFig.StartPoint.X;
                double rightStreakDx = rainboomStreaks[0].X2 - rainboomStreaks[0].X1;
                SweepDirection rightBackSweep = backSeg.SweepDirection;
                SweepDirection rightFrontSweep = frontSeg.SweepDirection;

                Check(Math.Abs(leftBackAngle - leftFrontAngle) < 0.001 && Math.Abs(rightBackAngle - rightFrontAngle) < 0.001 &&
                    Math.Abs(leftBackAngle + rightBackAngle) < 0.001,
                    "Back and front rainboom layers share exact tilt rotation and mirror angle sign across facing.");
                Check(Math.Abs((leftApexX + rightApexX) * 0.5 - (RainbowFxOverlay.StageOriginX + 140.0)) < 0.001,
                    "Rendered Mach cone apex mirrors symmetrically around FX overlay stage midline 380.");
                Check(leftStreakDx > 50.0 && rightStreakDx < -50.0 && Math.Abs(leftStreakDx + rightStreakDx) < 0.001,
                    "Backward rainbow shock streaks flip horizontally and preserve animation-scale mirrored length across facing.");
                Check(leftBackSweep == SweepDirection.Counterclockwise && leftFrontSweep == SweepDirection.Clockwise &&
                    rightBackSweep == SweepDirection.Clockwise && rightFrontSweep == SweepDirection.Counterclockwise,
                    "3D wrap half-arc sweep directions mirror symmetrically between left and right flight.");
                Call(window, "AdvanceRainbowEffects", afterRainboomMs + 10L);

                UiSettings uiSettings = (UiSettings)Field(window, "settings");
                RainbowBubbleController bubbleCtrl = (RainbowBubbleController)Field(window, "rainbowBubble");
                bubbleCtrl.Clear();
                uiSettings.SpeedEffects = false;
                SprintDynamicsController sprintCtrl = (SprintDynamicsController)Field(window, "sprintDynamics");
                sprintCtrl.BeginDrag(new Point(0, 100), 50000);
                for (int i = 1; i <= 6; i++)
                    Call(window, "OnSprintDragSample", new Point(i * 90, 100), 50000L + i * 70L);
                Check(bubbleCtrl.ActiveCue == RainbowCue.None,
                    "Disabled speed effects prevent fast-drag sprint and Sonic Rainboom cues.");
                sprintCtrl.EndDrag(50500);
                uiSettings.SpeedEffects = true;

                PetWindow tankWindow = new PetWindow(new string[] { "--preview-tank", "--assets-dir", assetsDir }, null);
                tankWindow.Show();
                tankWindow.UpdateLayout();
                Call(tankWindow, "AdvanceRainbowEffects", 1000L);
                Check(((Canvas)Field(tankWindow, "burstCanvas")).Visibility == Visibility.Visible &&
                    ((Canvas)Field(tankWindow, "tankGroup")).Visibility == Visibility.Visible,
                    "--preview-tank displays the hovering Tank easter egg.");
                tankWindow.Close();

                WalkArt walkArt = (WalkArt)Field(window, "walkArt");
                SpriteAppearance appearance = (SpriteAppearance)Field(window, "spriteAppearance");
                Check(walkArt != null && walkArt.Complete, "WalkArt loads all 8 walk frames cleanly.");
                AppearanceProfile walkProfile = appearance.Profile("walk:stroll");
                Check(Math.Abs(walkProfile.Scale - 1.0) < 0.001 && Math.Abs(walkProfile.AnchorY - 480.0) < 0.001,
                    "presentation.json defines walk:stroll grounded at anchorY=480.");
                byte[] px = new byte[4];
                for (int wi = 0; wi < WalkArt.FrameCount; wi++)
                {
                    BitmapSource raw = walkArt.Get(wi);
                    Check(raw != null && raw.PixelWidth == 512 && raw.PixelHeight == 512,
                        "Walk frame " + wi + " is 512x512.");
                    if (wi == 0 || wi == 4)
                    {
                        raw.CopyPixels(new Int32Rect(294, 402, 1, 1), px, 4, 0);
                        Check(px[3] == 0, "Walk frame " + wi + " has transparent enclosed leg gap.");
                    }
                    BitmapSource preparedRight = appearance.Prepare(raw, "walk:stroll", false);
                    BitmapSource preparedLeft = appearance.Prepare(raw, "walk:stroll", true);
                    Check(preparedRight != null && preparedRight.PixelWidth == SpriteAppearance.CanvasWidth &&
                        SpriteAppearance.HasOpaquePixels(preparedRight) &&
                        preparedLeft != null && SpriteAppearance.HasOpaquePixels(preparedLeft),
                        "Walk frame " + wi + " prepares cleanly for both left and right facing.");
                }
                IntPtr windowHandle = new WindowInteropHelper(window).Handle;
                DesktopInterop.BringToTopmostNoActivate(windowHandle);
                Check(windowHandle != IntPtr.Zero, "BringToTopmostNoActivate succeeds on a live PetWindow handle.");

                double savedLeft = window.Left;
                Call(window, "ApplyState", "idle", true);
                Rect primaryWork = SystemParameters.WorkArea;
                window.Left = primaryWork.Left + 40;
                Call(window, "PresentSprite", 80000L);
                bool leftHalfRight = (bool)Call(window, "PreferredInwardFacesRight");
                bool leftHalfIdleMirror = (bool)Field(window, "petTouchPoseMirror");
                string idleFamily = (string)Field(window, "petTouchPoseFamily");
                window.Left = primaryWork.Right - window.ActualWidth - 40;
                Call(window, "PresentSprite", 80200L);
                bool rightHalfRight = (bool)Call(window, "PreferredInwardFacesRight");
                bool rightHalfIdleMirror = (bool)Field(window, "petTouchPoseMirror");
                window.Left = savedLeft;
                Call(window, "PresentSprite", 80400L);
                Check(idleFamily == "rest:awake-idle" && leftHalfRight && !leftHalfIdleMirror && !rightHalfRight && rightHalfIdleMirror,
                    "Live PetWindow faces right on the left half of the screen and left on the right half (family=" + idleFamily + ").");

                SittingArt sitArt = (SittingArt)Field(window, "sittingArt");
                Check(sitArt != null && sitArt.Complete && SittingArt.FrameCount == 24, "SittingArt loads all 48 high-FPS sitting frames cleanly.");
                foreach (SittingKind kind in new SittingKind[] { SittingKind.Sunscreen, SittingKind.Newspaper })
                {
                    string fam = SittingArt.FamilyName(kind);
                    AppearanceProfile sp = appearance.Profile(fam);
                    Check(Math.Abs(sp.Scale - 1.0) < 0.001 && Math.Abs(sp.AnchorY - 480.0) < 0.001,
                        "presentation.json defines grounded profile for " + fam);
                    for (int si = 0; si < SittingArt.FrameCount; si++)
                    {
                        BitmapSource sRaw = sitArt.Get(kind, si);
                        Check(sRaw != null && sRaw.PixelWidth == 512 && sRaw.PixelHeight == 512,
                            fam + " frame " + si + " is 512x512.");
                        BitmapSource sPrepL = appearance.Prepare(sRaw, fam, false);
                        BitmapSource sPrepR = appearance.Prepare(sRaw, fam, true);
                        Check(sPrepL != null && SpriteAppearance.HasOpaquePixels(sPrepL) &&
                            sPrepR != null && SpriteAppearance.HasOpaquePixels(sPrepR),
                            fam + " frame " + si + " prepares cleanly for both facings.");
                    }
                }
                Call(window, "StartSittingAction", SittingKind.Sunscreen, true);
                TextBlock liveStatusText = (TextBlock)Field(window, "statusText");
                Check((bool)window.GetType().GetProperty("SittingIdleInProgress", Hidden).GetValue(window, null) &&
                    liveStatusText.Text == "墨镜晒太阳",
                    "Manual sunscreen sitting state activates cleanly and updates status pill.");
                Call(window, "StartSittingAction", SittingKind.Newspaper, true);
                Check(liveStatusText.Text == "坐着看报纸", "Manual newspaper sitting state updates status pill.");
                Call(window, "ApplyState", "working", false);
                Check(!(bool)window.GetType().GetProperty("SittingIdleInProgress", Hidden).GetValue(window, null),
                    "Task activity immediately preempts sitting idle.");
                Call(window, "ApplyState", "idle", true);

                Check((File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null) == settingsBefore,
                    "RainbowPersona UI tests leave user settings unchanged.");
                Console.WriteLine("PASS RainbowPersonaTests " + checks + " checks");
                result = 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL UI " + error + "\n" + (error.InnerException == null ? "" : error.InnerException.ToString()));
            }
            finally { window.Close(); app.Shutdown(result); }
        };
        app.Run(window);
        return result;
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            TestCatalogAndBubbles();
            TestSprintDynamics();
            TestSideRainboomGeometry();
            TestTouchComboAndRegions();
            TestRestlessPegasus();
            TestNapEasterEggAndPatrol();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL " + ex);
            return 1;
        }
        if (args.Length >= 1) return TestUiIntegration(args[0]);
        Console.WriteLine("PASS RainbowPersonaTests " + checks + " checks");
        return 0;
    }
}
