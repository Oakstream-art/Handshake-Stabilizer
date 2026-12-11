using System;

namespace HandshakeStabilizer
{
    public struct AdaptiveTremorTelemetry
    {
        public double TremorActivity;
        public double EffectiveStrength;
        public double BandRmsX;
        public double BandRmsY;
        public double FreqHzX;
        public double FreqHzY;
        public bool IntentionDampingActive;
    }

    public sealed class TremorBandEstimator1D
    {
        private bool _initialized;
        private double _hpPrevInput;
        private double _hpState;
        private double _hp2PrevInput;
        private double _hp2State;
        private double _lpState;
        private double _bandRmsSq;

        private double _prevBandVal;
        private double _lastZeroCrossTimeSec;
        private double _elapsedSec;
        private double _estimatedFreqHz;
        private double _priorFreqHz = 6.5;

        // Single-harmonic WFLC canceller state
        private double _phase;
        private double _w0;
        private double _w1;

        public TremorBandEstimator1D()
        {
            _estimatedFreqHz = 6.5;
        }

        public void SetPriorFrequency(double hz)
        {
            if (hz < 3.5) hz = 3.5;
            if (hz > 12.0) hz = 12.0;
            _priorFreqHz = hz;
        }

        public double BandRms
        {
            get { return Math.Sqrt(Math.Max(0.0, _bandRmsSq)); }
        }

        public double EstimatedFreqHz
        {
            get { return _estimatedFreqHz; }
        }

        public void Reset(double initialVal)
        {
            _initialized = true;
            _hpPrevInput = initialVal;
            _hpState = 0.0;
            _hp2PrevInput = 0.0;
            _hp2State = 0.0;
            _lpState = 0.0;
            _bandRmsSq = 0.0;
            _prevBandVal = 0.0;
            _lastZeroCrossTimeSec = 0.0;
            _elapsedSec = 0.0;
            _estimatedFreqHz = 6.5;
            _phase = 0.0;
            _w0 = 0.0;
            _w1 = 0.0;
        }

        public double Update(double rawVal, double dtSec, bool enableWflc)
        {
            if (!_initialized)
            {
                Reset(rawVal);
                return rawVal;
            }

            if (dtSec < 0.001) dtSec = 0.001;
            if (dtSec > 0.1) dtSec = 0.1;
            _elapsedSec += dtSec;

            // 1. 2nd-order high-pass (~3.0 Hz) + low-pass (~13.0 Hz) isolating 3.5-12 Hz tremor
            // Cascading two HP stages rejects both static position AND constant-velocity sweeps!
            double rcHp = 1.0 / (2.0 * Math.PI * 3.0);
            double alphaHp = rcHp / (rcHp + dtSec);
            _hpState = alphaHp * (_hpState + rawVal - _hpPrevInput);
            _hpPrevInput = rawVal;

            _hp2State = alphaHp * (_hp2State + _hpState - _hp2PrevInput);
            _hp2PrevInput = _hpState;

            double rcLp = 1.0 / (2.0 * Math.PI * 13.0);
            double alphaLp = dtSec / (rcLp + dtSec);
            _lpState = _lpState + alphaLp * (_hp2State - _lpState);
            double bandVal = _lpState;

            // 2. Smoothed RMS tremor amplitude
            double rmsAlpha = 1.0 - Math.Exp(-dtSec / 0.10);
            _bandRmsSq = (1.0 - rmsAlpha) * _bandRmsSq + rmsAlpha * (bandVal * bandVal);

            // 3. Zero-crossing frequency tracker (clamped to 3.5 - 12.0 Hz)
            if ((_prevBandVal < 0.0 && bandVal >= 0.0) || (_prevBandVal > 0.0 && bandVal <= 0.0))
            {
                double halfPeriod = _elapsedSec - _lastZeroCrossTimeSec;
                _lastZeroCrossTimeSec = _elapsedSec;
                if (halfPeriod > 0.035 && halfPeriod < 0.16)
                {
                    double instFreq = 0.5 / halfPeriod;
                    if (instFreq >= 3.5 && instFreq <= 12.0)
                    {
                        _estimatedFreqHz = 0.85 * _estimatedFreqHz + 0.15 * instFreq;
                    }
                }
            }
            if (BandRms < 0.35)
            {
                _estimatedFreqHz = 0.98 * _estimatedFreqHz + 0.02 * _priorFreqHz;
            }
            _prevBandVal = bandVal;

            // 4. Single-harmonic WFLC canceller (leaky LMS)
            _phase += 2.0 * Math.PI * _estimatedFreqHz * dtSec;
            if (_phase > 2.0 * Math.PI)
            {
                _phase -= 2.0 * Math.PI * Math.Floor(_phase / (2.0 * Math.PI));
            }

            double s = Math.Sin(_phase);
            double c = Math.Cos(_phase);
            double oscEstimate = _w0 * s + _w1 * c;
            double error = bandVal - oscEstimate;

            double mu = 0.09;
            double leak = 0.995;
            _w0 = leak * _w0 + mu * error * s;
            _w1 = leak * _w1 + mu * error * c;

            // Clamp weights for stability
            double maxW = 120.0;
            if (_w0 > maxW) _w0 = maxW;
            if (_w0 < -maxW) _w0 = -maxW;
            if (_w1 > maxW) _w1 = maxW;
            if (_w1 < -maxW) _w1 = -maxW;

            if (!enableWflc)
            {
                return rawVal;
            }

            return rawVal - oscEstimate;
        }
    }
}
