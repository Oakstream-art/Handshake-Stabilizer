using System;

namespace HandshakeStabilizer
{
    public class LowPassFilter
    {
        private bool _initialized;
        private double _y;
        private double _s;

        public LowPassFilter()
        {
            _initialized = false;
        }

        public void Reset()
        {
            _initialized = false;
            _y = 0.0;
            _s = 0.0;
        }

        public bool IsInitialized
        {
            get { return _initialized; }
        }

        public double LastValue
        {
            get { return _y; }
        }

        public double FilterWithAlpha(double value, double alpha)
        {
            if (!_initialized)
            {
                _initialized = true;
                _y = value;
                _s = value;
                return value;
            }
            _s = alpha * value + (1.0 - alpha) * _s;
            _y = value;
            return _s;
        }
    }

    public class OneEuroFilter1D
    {
        private readonly LowPassFilter _xFilter;
        private readonly LowPassFilter _dxFilter;
        private double _lastFiltered;
        private bool _hasLast;

        public OneEuroFilter1D()
        {
            _xFilter = new LowPassFilter();
            _dxFilter = new LowPassFilter();
            _hasLast = false;
        }

        public void Reset()
        {
            _xFilter.Reset();
            _dxFilter.Reset();
            _lastFiltered = 0.0;
            _hasLast = false;
        }

        public static double Alpha(double cutoff, double dt)
        {
            if (cutoff <= 0.0) cutoff = 0.01;
            double tau = 1.0 / (2.0 * Math.PI * cutoff);
            return 1.0 / (1.0 + tau / dt);
        }

        public double Filter(double value, double dtSec, double minCutoff, double beta, double dCutoff)
        {
            if (dtSec < 0.001) dtSec = 0.001;
            if (dtSec > 0.1) dtSec = 0.1;

            double dx = 0.0;
            if (_xFilter.IsInitialized)
            {
                dx = (value - _xFilter.LastValue) / dtSec;
            }

            double edx = _dxFilter.FilterWithAlpha(dx, Alpha(dCutoff, dtSec));
            double cutoff = minCutoff + beta * Math.Abs(edx);
            _lastFiltered = _xFilter.FilterWithAlpha(value, Alpha(cutoff, dtSec));
            _hasLast = true;
            return _lastFiltered;
        }

        public double LastOutput
        {
            get { return _hasLast ? _lastFiltered : 0.0; }
        }
    }

    public class TremorStabilizer
    {
        private readonly OneEuroFilter1D _filterX;
        private readonly OneEuroFilter1D _filterY;

        private bool _initialized;
        private double _lastOutX;
        private double _lastOutY;

        // Relative / 3D Aiming virtual space state
        private double _rawVirtX;
        private double _rawVirtY;
        private double _prevOutVirtX;
        private double _prevOutVirtY;
        private double _remX;
        private double _remY;

        // Click-press freeze anchor
        private double _freezeAnchorX;
        private double _freezeAnchorY;
        private double _lastClickTimestampMs;
        private bool _inClickFreeze;

        // Movement Coherence Detector (32-sample ring buffer)
        private const int HIST_CAP = 32;
        private readonly double[] _histX = new double[HIST_CAP];
        private readonly double[] _histY = new double[HIST_CAP];
        private readonly double[] _histT = new double[HIST_CAP];
        private int _histHead;
        private int _histCount;
        private double _smoothCoherence;

        // V2 Adaptive Tremor Engine
        private readonly TremorBandEstimator1D _bandX = new TremorBandEstimator1D();
        private readonly TremorBandEstimator1D _bandY = new TremorBandEstimator1D();
        private double _smoothActivity;
        private double _actX;
        private double _actY;
        private double _sustainedX;
        private double _sustainedY;
        private AdaptiveTremorTelemetry _lastTelemetry;
        private double _autoCutMultX = 1.0;
        private double _autoCutMultY = 1.0;
        private double _autoLeftMult = 1.0;
        private double _autoRightMult = 1.0;

        public AdaptiveTremorTelemetry LastTelemetry
        {
            get { return _lastTelemetry; }
        }

        public void ApplyLearnedModelPriors(LearnedUserModel m)
        {
            if (m == null) return;
            _bandX.SetPriorFrequency(m.LearnedFreqHzX);
            _bandY.SetPriorFrequency(m.LearnedFreqHzY);
            UserModelStore.ComputeSafeAutoModifiers(m, out _autoCutMultX, out _autoCutMultY, out _autoLeftMult, out _autoRightMult);
        }

        public TremorStabilizer()
        {
            _filterX = new OneEuroFilter1D();
            _filterY = new OneEuroFilter1D();
            _initialized = false;
            _lastClickTimestampMs = -10000.0;
        }

        public void Reset(double currentX, double currentY)
        {
            _filterX.Reset();
            _filterY.Reset();
            _lastOutX = currentX;
            _lastOutY = currentY;
            _rawVirtX = currentX;
            _rawVirtY = currentY;
            _prevOutVirtX = currentX;
            _prevOutVirtY = currentY;
            _remX = 0.0;
            _remY = 0.0;
            _freezeAnchorX = currentX;
            _freezeAnchorY = currentY;
            _inClickFreeze = false;
            _histHead = 0;
            _histCount = 0;
            _smoothCoherence = 0.0;
            _bandX.Reset(currentX);
            _bandY.Reset(currentY);
            _smoothActivity = 0.0;
            _actX = 0.0;
            _actY = 0.0;
            _sustainedX = 0.0;
            _sustainedY = 0.0;
            _lastTelemetry = new AdaptiveTremorTelemetry();
            _initialized = true;
        }

        public void NotifyClickTransition(double currentX, double currentY, double nowMs)
        {
            _freezeAnchorX = currentX;
            _freezeAnchorY = currentY;
            _lastClickTimestampMs = nowMs;
            _inClickFreeze = true;
        }

        public void ProcessAbsolute(
            double rawX,
            double rawY,
            double dtSec,
            double nowMs,
            bool anyButtonDown,
            StabilizerProfile p,
            out double outX,
            out double outY)
        {
            ProcessAbsolute(rawX, rawY, dtSec, nowMs, anyButtonDown, false, false, p, out outX, out outY);
        }

        public void ProcessAbsolute(
            double rawX,
            double rawY,
            double dtSec,
            double nowMs,
            bool leftDown,
            bool rightDown,
            bool middleDown,
            StabilizerProfile p,
            out double outX,
            out double outY)
        {
            if (!_initialized)
            {
                Reset(rawX, rawY);
            }

            if (dtSec < 0.001) dtSec = 0.001;
            if (dtSec > 0.1) dtSec = 0.1;

            UpdateCoherence(rawX, rawY, nowMs);

            double cleanX = _bandX.Update(rawX, dtSec, p.AdaptiveNotchWflc);
            double cleanY = _bandY.Update(rawY, dtSec, p.AdaptiveNotchWflc);

            double rawActX = (_bandX.BandRms - 0.35) / 3.5;
            if (rawActX < 0.0) rawActX = 0.0;
            if (rawActX > 1.0) rawActX = 1.0;

            double rawActY = (_bandY.BandRms - 0.35) / 3.5;
            if (rawActY < 0.0) rawActY = 0.0;
            if (rawActY > 1.0) rawActY = 1.0;

            // Smooth curves and straight sweeps have high 2D coherence (>0.70); don't mistake them for tremor
            double cohGate = 1.0 - Math.Max(0.0, (_smoothCoherence - 0.55) / 0.35);
            if (cohGate < 0.0) cohGate = 0.0;
            if (cohGate > 1.0) cohGate = 1.0;
            rawActX *= cohGate;
            rawActY *= cohGate;

            bool anyButtonDown = leftDown || rightDown || middleDown;
            bool intentionDamping = false;
            if (_smoothCoherence < 0.55 && (_bandX.BandRms > 0.6 || anyButtonDown))
            {
                rawActX = Math.Min(1.0, rawActX + 0.25);
                intentionDamping = true;
            }
            if (_smoothCoherence < 0.55 && (_bandY.BandRms > 0.6 || anyButtonDown))
            {
                rawActY = Math.Min(1.0, rawActY + 0.25);
                intentionDamping = true;
            }

            _actX = (rawActX > _actX ? 0.30 : 0.08) * rawActX + (1.0 - (rawActX > _actX ? 0.30 : 0.08)) * _actX;
            _actY = (rawActY > _actY ? 0.30 : 0.08) * rawActY + (1.0 - (rawActY > _actY ? 0.30 : 0.08)) * _actY;

            // Sustained shake ramp (~0.6s rise, ~0.15s release) per axis so waves progressively flatten
            double susAlphaRise = 1.0 - Math.Exp(-dtSec / 0.60);
            double susAlphaFall = 1.0 - Math.Exp(-dtSec / 0.15);
            if (_actX > 0.35) _sustainedX += susAlphaRise * (1.0 - _sustainedX);
            else _sustainedX += susAlphaFall * (0.0 - _sustainedX);

            if (_actY > 0.35) _sustainedY += susAlphaRise * (1.0 - _sustainedY);
            else _sustainedY += susAlphaFall * (0.0 - _sustainedY);

            _smoothActivity = Math.Max(_actX, _actY);
            double shakeBlendX = Math.Max(_actX, _sustainedX);
            double shakeBlendY = Math.Max(_actY, _sustainedY);

            double floor = p.CalmFloorStrength;
            if (floor < 0.15) floor = 0.15;
            if (floor > 0.80) floor = 0.80;
            double effStrengthX = p.RealTimeAutoAdapt ? (floor + (1.0 - floor) * shakeBlendX) : 1.0;
            double effStrengthY = p.RealTimeAutoAdapt ? (floor + (1.0 - floor) * shakeBlendY) : 1.0;
            double effStrength = Math.Max(effStrengthX, effStrengthY);

            _lastTelemetry.TremorActivity = _smoothActivity;
            _lastTelemetry.EffectiveStrength = effStrength;
            _lastTelemetry.BandRmsX = _bandX.BandRms;
            _lastTelemetry.BandRmsY = _bandY.BandRms;
            _lastTelemetry.FreqHzX = _bandX.EstimatedFreqHz;
            _lastTelemetry.FreqHzY = _bandY.EstimatedFreqHz;
            _lastTelemetry.IntentionDampingActive = intentionDamping;

            double activeRawX = p.AdaptiveNotchWflc ? (rawX + (cleanX - rawX) * shakeBlendX) : rawX;
            double activeRawY = p.AdaptiveNotchWflc ? (rawY + (cleanY - rawY) * shakeBlendY) : rawY;

            double activeClickBoost = 1.0;
            double lBoost = p.ClickSmoothingBoost * (p.RealTimeAutoAdapt ? _autoLeftMult : 1.0);
            double rBoost = p.RightClickSmoothingBoost * (p.RealTimeAutoAdapt ? _autoRightMult : 1.0);
            if (leftDown && rightDown)
            {
                activeClickBoost = Math.Max(lBoost, rBoost);
            }
            else if (leftDown)
            {
                activeClickBoost = lBoost;
            }
            else if (rightDown)
            {
                activeClickBoost = rBoost;
            }
            else if (middleDown)
            {
                activeClickBoost = Math.Max(lBoost, rBoost);
            }
            if (activeClickBoost < 1.0) activeClickBoost = 1.0;

            // Click-press freeze window to prevent jerk when pressing/releasing mouse buttons
            if (_inClickFreeze)
            {
                double elapsed = nowMs - _lastClickTimestampMs;
                if (elapsed >= 0.0 && elapsed < p.ClickFreezeMs)
                {
                    double dxFreeze = rawX - _freezeAnchorX;
                    double dyFreeze = rawY - _freezeAnchorY;
                    double distFreeze = Math.Sqrt(dxFreeze * dxFreeze + dyFreeze * dyFreeze);
                    if (distFreeze < p.ClickBreakoutPx)
                    {
                        double freezeCutoffX = Math.Max(0.05, p.MinCutoffX / activeClickBoost);
                        double freezeCutoffY = Math.Max(0.05, p.MinCutoffY / activeClickBoost);
                        outX = _filterX.Filter(_lastOutX, dtSec, freezeCutoffX, 0.0, p.DCutoff);
                        outY = _filterY.Filter(_lastOutY, dtSec, freezeCutoffY, 0.0, p.DCutoff);
                        _lastOutX = outX;
                        _lastOutY = outY;
                        return;
                    }
                    else
                    {
                        _inClickFreeze = false;
                    }
                }
                else
                {
                    _inClickFreeze = false;
                }
            }

            double dzScaleX = (1.0 - _smoothCoherence) * effStrengthX;
            double dzScaleY = (1.0 - _smoothCoherence) * effStrengthY;
            double effDzX = (p.DeadzoneX + (anyButtonDown ? p.ClickDeadzonePx : 0.0)) * dzScaleX;
            double effDzY = (p.DeadzoneY + (anyButtonDown ? p.ClickDeadzonePx : 0.0)) * dzScaleY;

            double targetX, targetY;
            ApplyEllipticalDeadzone(activeRawX, activeRawY, _lastOutX, _lastOutY, effDzX, effDzY, out targetX, out targetY);

            double precisionX = 1.0 + (Math.Max(1.0, p.SlowPrecisionBoost) - 1.0) * _smoothCoherence * (1.0 - shakeBlendX);
            double precisionY = 1.0 + (Math.Max(1.0, p.SlowPrecisionBoost) - 1.0) * _smoothCoherence * (1.0 - shakeBlendY);
            double calmMult = 1.0 / (0.50 + 0.50 * floor);
            double adaptMultX = p.RealTimeAutoAdapt ? (calmMult + (0.40 - calmMult) * shakeBlendX) : 1.0;
            double adaptMultY = p.RealTimeAutoAdapt ? (calmMult + (0.40 - calmMult) * shakeBlendY) : 1.0;

            double cutAutoX = p.RealTimeAutoAdapt ? _autoCutMultX : 1.0;
            double cutAutoY = p.RealTimeAutoAdapt ? _autoCutMultY : 1.0;

            double effMinCutoffX = (anyButtonDown
                ? Math.Max(0.05, p.MinCutoffX / activeClickBoost)
                : p.MinCutoffX) * precisionX * adaptMultX * cutAutoX;
            double effMinCutoffY = (anyButtonDown
                ? Math.Max(0.05, p.MinCutoffY / activeClickBoost)
                : p.MinCutoffY) * precisionY * adaptMultY * cutAutoY;

            if (!anyButtonDown)
            {
                if (effMinCutoffX < 0.10) effMinCutoffX = 0.10;
                if (effMinCutoffY < 0.10) effMinCutoffY = 0.10;
            }

            double effBetaX = p.RealTimeAutoAdapt ? p.Beta * (1.0 - _actX) * (1.0 - _sustainedX) : p.Beta;
            double effBetaY = p.RealTimeAutoAdapt ? p.Beta * (1.0 - _actY) * (1.0 - _sustainedY) : p.Beta;

            outX = _filterX.Filter(targetX, dtSec, effMinCutoffX, effBetaX, p.DCutoff);
            outY = _filterY.Filter(targetY, dtSec, effMinCutoffY, effBetaY, p.DCutoff);

            _lastOutX = outX;
            _lastOutY = outY;
        }

        public void ProcessRelative(
            double rawDx,
            double rawDy,
            double dtSec,
            double nowMs,
            bool anyButtonDown,
            StabilizerProfile p,
            out int emitDx,
            out int emitDy,
            out double outVirtualX,
            out double outVirtualY)
        {
            ProcessRelative(rawDx, rawDy, dtSec, nowMs, anyButtonDown, false, false, p, out emitDx, out emitDy, out outVirtualX, out outVirtualY);
        }

        public void ProcessRelative(
            double rawDx,
            double rawDy,
            double dtSec,
            double nowMs,
            bool leftDown,
            bool rightDown,
            bool middleDown,
            StabilizerProfile p,
            out int emitDx,
            out int emitDy,
            out double outVirtualX,
            out double outVirtualY)
        {
            if (!_initialized)
            {
                Reset(0.0, 0.0);
            }

            _rawVirtX += rawDx;
            _rawVirtY += rawDy;

            ProcessAbsolute(
                _rawVirtX,
                _rawVirtY,
                dtSec,
                nowMs,
                leftDown,
                rightDown,
                middleDown,
                p,
                out outVirtualX,
                out outVirtualY);

            double deltaX = (outVirtualX - _prevOutVirtX) * p.AimSensitivity;
            double deltaY = (outVirtualY - _prevOutVirtY) * p.AimSensitivity;
            _prevOutVirtX = outVirtualX;
            _prevOutVirtY = outVirtualY;

            _remX += deltaX;
            _remY += deltaY;

            emitDx = (int)Math.Truncate(_remX);
            emitDy = (int)Math.Truncate(_remY);

            _remX -= emitDx;
            _remY -= emitDy;
        }

        private void UpdateCoherence(double rawX, double rawY, double nowMs)
        {
            _histX[_histHead] = rawX;
            _histY[_histHead] = rawY;
            _histT[_histHead] = nowMs;
            _histHead = (_histHead + 1) % HIST_CAP;
            if (_histCount < HIST_CAP) _histCount++;

            if (_histCount < 4)
            {
                _smoothCoherence = 0.0;
                return;
            }

            // Walk from oldest to newest within the last 220 ms
            int oldestIdx = (_histHead - _histCount + HIST_CAP) % HIST_CAP;
            double pathLen = 0.0;
            bool hasFirst = false;
            double firstX = 0.0, firstY = 0.0;
            double prevX = 0.0, prevY = 0.0;

            for (int k = 0; k < _histCount; k++)
            {
                int idx = (oldestIdx + k) % HIST_CAP;
                double age = nowMs - _histT[idx];
                if (age < 0.0 || age > 220.0) continue;

                double x = _histX[idx];
                double y = _histY[idx];
                if (!hasFirst)
                {
                    firstX = x;
                    firstY = y;
                    prevX = x;
                    prevY = y;
                    hasFirst = true;
                }
                else
                {
                    double sx = x - prevX;
                    double sy = y - prevY;
                    pathLen += Math.Sqrt(sx * sx + sy * sy);
                    prevX = x;
                    prevY = y;
                }
            }

            double coherence = 0.0;
            if (hasFirst && pathLen >= 1.5)
            {
                double nx = prevX - firstX;
                double ny = prevY - firstY;
                double netDisp = Math.Sqrt(nx * nx + ny * ny);
                double rawRatio = netDisp / pathLen;
                coherence = (rawRatio - 0.45) / 0.40;
                if (coherence < 0.0) coherence = 0.0;
                if (coherence > 1.0) coherence = 1.0;
            }

            _smoothCoherence = 0.35 * coherence + 0.65 * _smoothCoherence;
        }

        private static void ApplyEllipticalDeadzone(
            double rawX,
            double rawY,
            double anchorX,
            double anchorY,
            double dzX,
            double dzY,
            out double outX,
            out double outY)
        {
            if (dzX <= 0.01 && dzY <= 0.01)
            {
                outX = rawX;
                outY = rawY;
                return;
            }

            double dx = rawX - anchorX;
            double dy = rawY - anchorY;
            double rx = Math.Max(0.01, dzX);
            double ry = Math.Max(0.01, dzY);
            double norm = Math.Sqrt((dx / rx) * (dx / rx) + (dy / ry) * (dy / ry));

            if (norm <= 1.0)
            {
                outX = anchorX;
                outY = anchorY;
                return;
            }

            if (norm >= 2.0)
            {
                outX = rawX;
                outY = rawY;
                return;
            }

            double t = norm - 1.0;
            double blend = t * t * (3.0 - 2.0 * t);
            outX = anchorX + dx * blend;
            outY = anchorY + dy * blend;
        }
    }
}
