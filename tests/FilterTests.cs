using System;
using System.IO;
using System.Runtime.InteropServices;
using HandshakeStabilizer;

internal static class FilterTests
{
    private static int _failures = 0;

    private static void Assert(bool cond, string name)
    {
        if (cond)
        {
            Console.WriteLine("PASS: " + name);
        }
        else
        {
            Console.WriteLine("FAIL: " + name);
            _failures++;
        }
    }

    private static void TestTremorReductionAndSweep()
    {
        TremorStabilizer stab = new TremorStabilizer();
        StabilizerProfile p = new StabilizerProfile();
        p.MinCutoff = 1.0;
        p.MinCutoffX = 1.0;
        p.MinCutoffY = 1.0;
        p.Beta = 0.015;
        p.DeadzoneX = 1.5;
        p.DeadzoneY = 1.5;

        stab.Reset(500.0, 500.0);

        double dt = 0.008; // 125 Hz mouse
        double maxRawErr = 0.0;
        double maxOutErr = 0.0;

        // 2 seconds of 8 Hz, +/- 12 px tremor at rest
        for (int i = 0; i < 250; i++)
        {
            double t = i * dt;
            double rawX = 500.0 + 12.0 * Math.Sin(2.0 * Math.PI * 8.0 * t);
            double rawY = 500.0 + 10.0 * Math.Cos(2.0 * Math.PI * 8.0 * t);
            double outX, outY;
            stab.ProcessAbsolute(rawX, rawY, dt, t * 1000.0, false, p, out outX, out outY);

            double rawErr = Math.Sqrt((rawX - 500.0) * (rawX - 500.0) + (rawY - 500.0) * (rawY - 500.0));
            double outErr = Math.Sqrt((outX - 500.0) * (outX - 500.0) + (outY - 500.0) * (outY - 500.0));
            if (i > 20)
            {
                if (rawErr > maxRawErr) maxRawErr = rawErr;
                if (outErr > maxOutErr) maxOutErr = outErr;
            }
        }

        double reduction = 1.0 - (maxOutErr / maxRawErr);
        Assert(reduction > 0.70, string.Format("8Hz tremor reduced by >70% (actual: {0:P1})", reduction));

        // Now sweep smoothly +300px in X over 0.5s and verify cursor follows cleanly
        double finalX = 500.0;
        double finalY = 500.0;
        for (int i = 0; i < 65; i++)
        {
            double t = (250 + i) * dt;
            double rawX = 500.0 + (i / 64.0) * 300.0;
            double rawY = 500.0;
            stab.ProcessAbsolute(rawX, rawY, dt, t * 1000.0, false, p, out finalX, out finalY);
        }
        Assert(finalX > 760.0 && finalX <= 802.0, string.Format("Intentional sweep tracked accurately (finalX={0:F1})", finalX));
    }

    private static void TestClickHoldBoost()
    {
        StabilizerProfile p = new StabilizerProfile();
        p.MinCutoff = 1.4;
        p.MinCutoffX = 1.4;
        p.MinCutoffY = 1.4;
        p.Beta = 0.01;
        p.DeadzoneX = 1.0;
        p.DeadzoneY = 1.0;
        p.ClickSmoothingBoost = 3.0;
        p.ClickDeadzonePx = 5.0;
        p.ClickFreezeMs = 0;

        double dt = 0.008;
        double unclickedJitter = MeasureJitter(false, p, dt);
        double clickedJitter = MeasureJitter(true, p, dt);

        Assert(clickedJitter < unclickedJitter,
            string.Format("Click-hold boost lowers jitter (clicked={0:F2} < unclicked={1:F2})", clickedJitter, unclickedJitter));
    }

    private static double MeasureJitter(bool clickHeld, StabilizerProfile p, double dt)
    {
        TremorStabilizer stab = new TremorStabilizer();
        stab.Reset(500.0, 500.0);
        int n = 200;
        double[] xs = new double[n];
        double[] ys = new double[n];
        double sumX = 0.0, sumY = 0.0;
        int count = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i * dt;
            double rawX = 500.0 + 10.0 * Math.Sin(2.0 * Math.PI * 7.0 * t);
            double rawY = 500.0 + 10.0 * Math.Cos(2.0 * Math.PI * 7.0 * t);
            double outX, outY;
            stab.ProcessAbsolute(rawX, rawY, dt, t * 1000.0, clickHeld, p, out outX, out outY);
            xs[i] = outX;
            ys[i] = outY;
            if (i > 40)
            {
                sumX += outX;
                sumY += outY;
                count++;
            }
        }
        double mx = sumX / count;
        double my = sumY / count;
        double sumSq = 0.0;
        for (int i = 41; i < n; i++)
        {
            sumSq += (xs[i] - mx) * (xs[i] - mx) + (ys[i] - my) * (ys[i] - my);
        }
        return Math.Sqrt(sumSq / count);
    }

    private static void TestClickFreezeAndBreakout()
    {
        TremorStabilizer stab = new TremorStabilizer();
        StabilizerProfile p = new StabilizerProfile();
        p.ClickFreezeMs = 150;
        p.ClickBreakoutPx = 10.0;

        stab.Reset(300.0, 300.0);
        stab.NotifyClickTransition(300.0, 300.0, 1000.0);

        double outX, outY;
        // 5px jerk at 50ms -> should stay frozen at 300,300
        stab.ProcessAbsolute(305.0, 303.0, 0.008, 1050.0, true, p, out outX, out outY);
        Assert(Math.Abs(outX - 300.0) < 0.1 && Math.Abs(outY - 300.0) < 0.1,
            "Click-press freeze holds position during micro-jerk");

        // 20px intentional drag at 80ms -> breaks out of freeze
        stab.ProcessAbsolute(320.0, 300.0, 0.008, 1080.0, true, p, out outX, out outY);
        Assert(outX > 300.5, string.Format("Click freeze releases past breakout radius (outX={0:F2})", outX));
    }

    private static void TestRelative3DAimingSubPixel()
    {
        TremorStabilizer stab = new TremorStabilizer();
        StabilizerProfile p = new StabilizerProfile();
        p.MinCutoff = 1.2;
        p.MinCutoffX = 1.2;
        p.MinCutoffY = 1.2;
        p.Beta = 0.02;
        p.DeadzoneX = 0.0;
        p.DeadzoneY = 0.0;
        p.AimSensitivity = 1.0;

        stab.Reset(0.0, 0.0);

        int totalDx = 0;
        int totalDy = 0;
        for (int i = 0; i < 100; i++)
        {
            int dx, dy;
            double vx, vy;
            stab.ProcessRelative(1.0, 0.5, 0.008, i * 8.0, false, p, out dx, out dy, out vx, out vy);
            totalDx += dx;
            totalDy += dy;
        }

        Assert(totalDx > 50 && totalDy > 20,
            string.Format("3D Relative mode emits accumulated deltas cleanly (totalDx={0}, totalDy={1})", totalDx, totalDy));
    }

    private static void TestSettingsRoundTrip()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "hs_test_settings.json");
        try
        {
            AppSettings orig = AppSettings.CreateDefaults();
            Assert(!orig.DisclaimerAccepted, "DisclaimerAccepted defaults to false on fresh settings");
            orig.ToggleHotkeyVk = 0x78; // F9
            orig.DisclaimerAccepted = true;
            orig.Profiles[0].MinCutoffX = 0.85;
            orig.Profiles[0].MinCutoffY = 1.35;
            SettingsStore.Save(tmp, orig);

            AppSettings loaded = SettingsStore.Load(tmp);
            Assert(loaded.ToggleHotkeyVk == 0x78
                && loaded.DisclaimerAccepted
                && Math.Abs(loaded.Profiles[0].MinCutoffX - 0.85) < 0.001
                && Math.Abs(loaded.Profiles[0].MinCutoffY - 1.35) < 0.001,
                "SettingsStore JSON save/load round-trip");
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private static void TestFourPhaseCalibrationMath()
    {
        CalibrationResultEventArgs mild = CalibrationCanvas.ComputeRecommendations(
            1.1, 1.0, 2.5,
            1.8, 1.7, 4.0,
            10.0, 4.0);

        CalibrationResultEventArgs severe = CalibrationCanvas.ComputeRecommendations(
            7.2, 5.8, 16.0,
            12.0, 10.5, 28.0,
            52.0, 18.0);

        Assert(severe.RecommendedMinCutoff < mild.RecommendedMinCutoff,
            string.Format("Severe tremor gets stronger smoothing (severe={0:F2} < mild={1:F2})", severe.RecommendedMinCutoff, mild.RecommendedMinCutoff));
        Assert(severe.RecommendedDeadzoneX > mild.RecommendedDeadzoneX && severe.RecommendedDeadzoneY > mild.RecommendedDeadzoneY,
            "Severe tremor gets larger X/Y deadzones");
        Assert(severe.RecommendedBeta > mild.RecommendedBeta,
            string.Format("Higher tracking lag raises Beta (severe={0:F3} > mild={1:F3})", severe.RecommendedBeta, mild.RecommendedBeta));
        Assert(severe.RecommendedClickFreezeMs > mild.RecommendedClickFreezeMs && severe.RecommendedClickBreakout > mild.RecommendedClickBreakout,
            "High click jerk increases ClickFreezeMs and ClickBreakoutPx");
    }

    private static void TestAsymmetricXYCalibrationAndFilter()
    {
        CalibrationResultEventArgs asym = CalibrationCanvas.ComputeRecommendations(
            7.5, 1.0, 14.0,
            10.0, 1.5, 20.0,
            20.0, 8.0);

        Assert(asym.RecommendedMinCutoffX < asym.RecommendedMinCutoffY,
            string.Format("Asymmetric horizontal shake gets lower MinCutoffX ({0:F2} < {1:F2})", asym.RecommendedMinCutoffX, asym.RecommendedMinCutoffY));

        TremorStabilizer stab = new TremorStabilizer();
        StabilizerProfile p = new StabilizerProfile();
        p.MinCutoffX = 0.35;
        p.MinCutoffY = 2.0;
        p.Beta = 0.005;
        p.DeadzoneX = 0.0;
        p.DeadzoneY = 0.0;
        stab.Reset(500.0, 500.0);

        double dt = 0.008;
        double sumStepX = 0.0;
        double sumStepY = 0.0;
        double prevX = 500.0, prevY = 500.0;
        int n = 200;
        int count = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i * dt;
            double rawX = 500.0 + 10.0 * Math.Sin(2.0 * Math.PI * 7.0 * t);
            double rawY = 500.0 + 10.0 * Math.Sin(2.0 * Math.PI * 7.0 * t);
            double outX, outY;
            stab.ProcessAbsolute(rawX, rawY, dt, t * 1000.0, false, p, out outX, out outY);
            if (i > 40)
            {
                sumStepX += Math.Abs(outX - prevX);
                sumStepY += Math.Abs(outY - prevY);
                count++;
            }
            prevX = outX;
            prevY = outY;
        }
        double rmsX = sumStepX / count;
        double rmsY = sumStepY / count;
        Assert(rmsX < rmsY * 0.75,
            string.Format("Lower MinCutoffX suppresses X shake more than Y (stepX={0:F3}, stepY={1:F3})", rmsX, rmsY));
    }

    private static void TestSmoothCurveNoSquareCorners()
    {
        TremorStabilizer stab = new TremorStabilizer();
        StabilizerProfile p = new StabilizerProfile();
        p.MinCutoffX = 0.35;
        p.MinCutoffY = 0.35;
        p.Beta = 0.015;
        p.DeadzoneX = 12.0;
        p.DeadzoneY = 12.0;

        double dt = 0.008;
        double w = 2.0 * Math.PI / 2.5; // 2.5s per figure-8 loop
        stab.Reset(500.0, 350.0);

        double sumSqErr = 0.0;
        int count = 0;
        int zeroAxisSteps = 0;
        double prevOutX = 500.0;
        double prevOutY = 350.0;

        for (int i = 0; i < 312; i++)
        {
            double t = i * dt;
            double rawX = 500.0 + 180.0 * Math.Sin(w * t);
            double rawY = 350.0 + 80.0 * Math.Sin(2.0 * w * t);
            double outX, outY;
            stab.ProcessAbsolute(rawX, rawY, dt, t * 1000.0, false, p, out outX, out outY);

            if (i > 40)
            {
                double dx = outX - rawX;
                double dy = outY - rawY;
                sumSqErr += dx * dx + dy * dy;
                count++;

                if (Math.Abs(outX - prevOutX) < 0.001 || Math.Abs(outY - prevOutY) < 0.001)
                {
                    zeroAxisSteps++;
                }
            }
            prevOutX = outX;
            prevOutY = outY;
        }

        double rmsErr = Math.Sqrt(sumSqErr / count);
        Assert(rmsErr < 22.0, string.Format("Smooth figure-8 curve tracked closely without square clipping (rmsErr={0:F2}px)", rmsErr));
        Assert(zeroAxisSteps < 15, string.Format("Curve does not freeze onto flat 90-deg edges (zeroAxisSteps={0})", zeroAxisSteps));
    }

    private static void TestSlowPrecisionMicroAiming()
    {
        TremorStabilizer stab = new TremorStabilizer();
        StabilizerProfile p = new StabilizerProfile();
        p.MinCutoffX = 0.4;
        p.MinCutoffY = 0.4;
        p.Beta = 0.01;
        p.DeadzoneX = 6.0;
        p.DeadzoneY = 6.0;
        p.SlowPrecisionBoost = 3.5;

        stab.Reset(500.0, 500.0);

        double dt = 0.008;
        double outX = 500.0;
        double outY = 500.0;
        int moveSteps = 44; // ~352 ms slow creep (+12 px X, -8 px Y)
        for (int i = 0; i < moveSteps; i++)
        {
            double frac = (i + 1) / (double)moveSteps;
            double rawX = 500.0 + 12.0 * frac;
            double rawY = 500.0 - 8.0 * frac;
            stab.ProcessAbsolute(rawX, rawY, dt, i * 8.0, false, p, out outX, out outY);
        }

        // Hold steady at target for 80ms
        for (int i = 0; i < 10; i++)
        {
            stab.ProcessAbsolute(512.0, 492.0, dt, (moveSteps + i) * 8.0, false, p, out outX, out outY);
        }

        double err = Math.Sqrt((outX - 512.0) * (outX - 512.0) + (outY - 492.0) * (outY - 492.0));
        Assert(err < 2.0, string.Format("Slow precision micro-aiming lands on target without undershoot (err={0:F2}px)", err));
    }

    private static void TestLeftVsRightClickBoost()
    {
        CalibrationResultEventArgs res = CalibrationCanvas.ComputeRecommendations(
            1.5, 1.5, 3.5,
            2.5, 2.5, 6.0,
            15.0, 18.0, 42.0, 8.0);

        Assert(res.RecommendedRightClickBoost > res.RecommendedClickBoost,
            string.Format("Higher right-click tracking error yields higher RightClickBoost ({0:F1}x > {1:F1}x)",
                res.RecommendedRightClickBoost, res.RecommendedClickBoost));

        StabilizerProfile p = new StabilizerProfile();
        p.MinCutoffX = 1.6;
        p.MinCutoffY = 1.6;
        p.Beta = 0.005;
        p.DeadzoneX = 1.0;
        p.DeadzoneY = 1.0;
        p.ClickSmoothingBoost = 1.5;
        p.RightClickSmoothingBoost = 4.5;
        p.ClickDeadzonePx = 2.0;
        p.ClickFreezeMs = 0;

        double leftJit = MeasureButtonJitter(true, false, p);
        double rightJit = MeasureButtonJitter(false, true, p);
        Assert(rightJit < leftJit,
            string.Format("RightClickSmoothingBoost (4.5x) calms right-click tremor more than left-click (1.5x): right={0:F2} < left={1:F2}",
                rightJit, leftJit));
    }

    private static double MeasureButtonJitter(bool leftDown, bool rightDown, StabilizerProfile p)
    {
        TremorStabilizer stab = new TremorStabilizer();
        stab.Reset(500.0, 500.0);
        double dt = 0.008;
        int n = 200;
        double prevX = 500.0, prevY = 500.0;
        double sumStep = 0.0;
        int count = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i * dt;
            double rawX = 500.0 + 10.0 * Math.Sin(2.0 * Math.PI * 7.0 * t);
            double rawY = 500.0 + 10.0 * Math.Cos(2.0 * Math.PI * 7.0 * t);
            double outX, outY;
            stab.ProcessAbsolute(rawX, rawY, dt, t * 1000.0, leftDown, rightDown, false, p, out outX, out outY);
            if (i > 40)
            {
                double dx = outX - prevX;
                double dy = outY - prevY;
                sumStep += Math.Sqrt(dx * dx + dy * dy);
                count++;
            }
            prevX = outX;
            prevY = outY;
        }
        return sumStep / count;
    }

    private static void TestInterceptionAbiAndFallback()
    {
        int size = Marshal.SizeOf(typeof(InterceptionMouseStroke));
        Assert(size == 20, string.Format("InterceptionMouseStroke ABI size is 20 bytes (actual={0})", size));

        InterceptionStatus status = InterceptionHook.CheckAvailability();
        Assert(status == InterceptionStatus.DllMissing || status == InterceptionStatus.DriverNotInstalled || status == InterceptionStatus.Available,
            string.Format("InterceptionHook.CheckAvailability returns safely without throwing (status={0})", status));

        string tmp = Path.Combine(Path.GetTempPath(), "hs_test_interception.json");
        try
        {
            AppSettings orig = AppSettings.CreateDefaults();
            orig.Profiles[1].Mode = OutputMode.Aim3DInterception;
            SettingsStore.Save(tmp, orig);
            AppSettings loaded = SettingsStore.Load(tmp);
            Assert(loaded.Profiles[1].Mode == OutputMode.Aim3DInterception,
                "OutputMode.Aim3DInterception round-trips through SettingsStore");
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private static void TestV2AdaptiveTremorRampAndCalmFloor()
    {
        TremorStabilizer stab = new TremorStabilizer();
        StabilizerProfile p = new StabilizerProfile();
        p.RealTimeAutoAdapt = true;
        p.AdaptiveNotchWflc = true;
        p.CalmFloorStrength = 0.35;
        p.MinCutoffX = 0.8;
        p.MinCutoffY = 0.8;

        stab.Reset(500.0, 500.0);
        double dt = 0.008;
        double outX, outY;

        // Calm steady sweep: activity stays low and effective strength stays near CalmFloorStrength (still > 0.30 protective floor)
        for (int i = 0; i < 75; i++)
        {
            stab.ProcessAbsolute(500.0 + i * 2.0, 500.0, dt, i * 8.0, false, false, false, p, out outX, out outY);
        }
        double calmStrength = stab.LastTelemetry.EffectiveStrength;
        Assert(calmStrength >= 0.34 && calmStrength < 0.70,
            string.Format("V2 calm floor stays protective yet light (calmStrength={0:F2})", calmStrength));

        // Now inject 7 Hz tremor -> activity and effective strength ramp up
        for (int i = 75; i < 175; i++)
        {
            double t = i * dt;
            double rx = 650.0 + 10.0 * Math.Sin(2.0 * Math.PI * 7.0 * t);
            double ry = 500.0 + 10.0 * Math.Cos(2.0 * Math.PI * 7.0 * t);
            stab.ProcessAbsolute(rx, ry, dt, t * 1000.0, false, false, false, p, out outX, out outY);
        }
        double tremorStrength = stab.LastTelemetry.EffectiveStrength;
        Assert(tremorStrength > calmStrength && tremorStrength > 0.75,
            string.Format("V2 ramps up strength on active tremor (tremor={0:F2} > calm={1:F2})", tremorStrength, calmStrength));
    }

    private static void TestV2WflcFrequencyCancellation()
    {
        TremorBandEstimator1D band = new TremorBandEstimator1D();
        band.Reset(0.0);
        double dt = 0.008;
        double rawSumSq = 0.0;
        double cleanSumSq = 0.0;

        for (int i = 0; i < 250; i++)
        {
            double t = i * dt;
            double raw = 8.0 * Math.Sin(2.0 * Math.PI * 6.5 * t);
            double clean = band.Update(raw, dt, true);
            if (i > 125)
            {
                rawSumSq += raw * raw;
                cleanSumSq += clean * clean;
            }
        }

        double rawRms = Math.Sqrt(rawSumSq / 125.0);
        double cleanRms = Math.Sqrt(cleanSumSq / 125.0);
        Assert(cleanRms < rawRms * 0.75,
            string.Format("V2 WFLC attenuates 6.5Hz oscillation (cleanRms={0:F2} < rawRms={1:F2})", cleanRms, rawRms));
    }

    private static void TestV2UserModelPersistenceAndFixedSize()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "hs_v2_model_test.json");
        try
        {
            LearnedUserModel m = new LearnedUserModel();
            for (int i = 0; i < 10000; i++)
            {
                UserModelStore.UpdateOnline(m, 3.2, 2.4, 7.1, 6.2, (i % 5 == 0), false, 0.008);
            }
            UserModelStore.Save(tmp, m);
            FileInfo fi = new FileInfo(tmp);
            LearnedUserModel loaded = UserModelStore.Load(tmp);
            Assert(fi.Exists && fi.Length < 4096 && loaded.TotalLearningSeconds > 70.0,
                string.Format("V2 user_model.json stays tiny (<4KB) after 10k updates (size={0} bytes, sec={1:F1})",
                    fi.Length, loaded.TotalLearningSeconds));
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private static void TestV2IdleDoesNotCorruptModel()
    {
        LearnedUserModel m = new LearnedUserModel();
        double origFreqX = m.LearnedFreqHzX;
        double origFreqY = m.LearnedFreqHzY;

        for (int i = 0; i < 500; i++)
        {
            // Away from PC (dtSec = 0.25 > 0.08) and stationary (energy = 0.1 < 0.5)
            UserModelStore.UpdateOnline(m, 5.0, 5.0, 9.0, 9.0, false, false, 0.25);
            UserModelStore.UpdateOnline(m, 0.05, 0.05, 9.0, 9.0, false, false, 0.008);
        }

        Assert(m.TotalLearningSeconds == 0.0 && Math.Abs(m.LearnedFreqHzX - origFreqX) < 0.001 && Math.Abs(m.LearnedFreqHzY - origFreqY) < 0.001,
            "V2 idle/away-from-PC pauses never corrupt learned user model");
    }

    private static void TestV2LongTermStabilityNoWildSwings()
    {
        LearnedUserModel m = new LearnedUserModel();
        // Train 15,000 samples (~120s) on consistent 7.0 Hz / 4.0 px tremor
        for (int i = 0; i < 15000; i++)
        {
            UserModelStore.UpdateOnline(m, 4.0, 2.5, 7.0, 5.5, false, false, 0.008);
        }

        double cx1, cy1, l1, r1;
        UserModelStore.ComputeSafeAutoModifiers(m, out cx1, out cy1, out l1, out r1);

        // Inject a brief 2-second burst of wildly different 10 Hz / 10 px tremor
        for (int i = 0; i < 250; i++)
        {
            UserModelStore.UpdateOnline(m, 10.0, 10.0, 10.0, 10.0, false, false, 0.008);
        }

        double cx2, cy2, l2, r2;
        UserModelStore.ComputeSafeAutoModifiers(m, out cx2, out cy2, out l2, out r2);

        double diff = Math.Abs(cx2 - cx1) + Math.Abs(cy2 - cy1);
        Assert(diff < 0.05 && cx2 >= 0.75 && cx2 <= 1.25,
            string.Format("V2 lifelong model stays stable and bounded after brief burst (diff={0:F4}, cx={1:F3})", diff, cx2));
    }

    private static void TestV2ProgressiveWaveFlattening()
    {
        TremorStabilizer stab = new TremorStabilizer();
        StabilizerProfile p = new StabilizerProfile();
        p.MinCutoffX = 0.5;
        p.MinCutoffY = 0.5;
        p.Beta = 0.015;
        p.RealTimeAutoAdapt = true;
        p.AdaptiveNotchWflc = true;
        p.CalmFloorStrength = 0.35;

        stab.Reset(500.0, 400.0);
        double dt = 0.008;
        int n = 250; // 2.0 seconds

        double earlySumSqY = 0.0;
        int earlyCount = 0;
        double lateSumSqY = 0.0;
        int lateCount = 0;
        double finalX = 500.0;

        for (int i = 0; i < n; i++)
        {
            double t = i * dt;
            double rawX = 500.0 + (i / (double)(n - 1)) * 400.0;
            double rawY = 400.0 + 60.0 * Math.Sin(2.0 * Math.PI * 5.0 * t);
            double outX, outY;
            stab.ProcessAbsolute(rawX, rawY, dt, t * 1000.0, false, false, false, p, out outX, out outY);
            finalX = outX;

            double errY = outY - 400.0;
            if (i >= 12 && i < 62) // 0.1s..0.5s
            {
                earlySumSqY += errY * errY;
                earlyCount++;
            }
            else if (i >= 150) // 1.2s..2.0s
            {
                lateSumSqY += errY * errY;
                lateCount++;
            }
        }

        double earlyRmsY = Math.Sqrt(earlySumSqY / earlyCount);
        double lateRmsY = Math.Sqrt(lateSumSqY / lateCount);
        Assert(lateRmsY < 12.0 && lateRmsY <= earlyRmsY,
            string.Format("V2 progressively flattens +/-60px 5Hz wave (earlyRmsY={0:F2}px, lateRmsY={1:F2}px)", earlyRmsY, lateRmsY));
        Assert(finalX > 850.0,
            string.Format("Non-shaking X travel axis stays snappy with low lag (finalX={0:F1}/900.0)", finalX));
    }

    private static void TestUpdateVersionComparison()
    {
        Assert(UpdateChecker.IsNewerVersion("v3.1.0", "3.0.0"), "UpdateChecker detects newer version v3.1.0 > 3.0.0");
        Assert(!UpdateChecker.IsNewerVersion("v3.0.0", "3.0.0"), "UpdateChecker treats equal version v3.0.0 as up to date");
        Assert(!UpdateChecker.IsNewerVersion("v2.9.0", "3.0.0"), "UpdateChecker ignores older version v2.9.0");
    }

    private static int Main()
    {
        TestTremorReductionAndSweep();
        TestClickHoldBoost();
        TestClickFreezeAndBreakout();
        TestRelative3DAimingSubPixel();
        TestSettingsRoundTrip();
        TestFourPhaseCalibrationMath();
        TestAsymmetricXYCalibrationAndFilter();
        TestSmoothCurveNoSquareCorners();
        TestSlowPrecisionMicroAiming();
        TestLeftVsRightClickBoost();
        TestInterceptionAbiAndFallback();
        TestV2AdaptiveTremorRampAndCalmFloor();
        TestV2WflcFrequencyCancellation();
        TestV2UserModelPersistenceAndFixedSize();
        TestV2IdleDoesNotCorruptModel();
        TestV2LongTermStabilityNoWildSwings();
        TestV2ProgressiveWaveFlattening();
        TestUpdateVersionComparison();

        Console.WriteLine(_failures == 0 ? "ALL TESTS PASSED" : string.Format("{0} TEST(S) FAILED", _failures));
        return _failures == 0 ? 0 : 1;
    }
}
