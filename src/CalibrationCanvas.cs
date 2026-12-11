using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HandshakeStabilizer
{
    public sealed class CalibrationResultEventArgs : EventArgs
    {
        public double RecommendedMinCutoff { get; set; }
        public double RecommendedMinCutoffX { get; set; }
        public double RecommendedMinCutoffY { get; set; }
        public double RecommendedBeta { get; set; }
        public double RecommendedDeadzoneX { get; set; }
        public double RecommendedDeadzoneY { get; set; }
        public double RecommendedClickBoost { get; set; }
        public double RecommendedRightClickBoost { get; set; }
        public double RecommendedClickDeadzone { get; set; }
        public int RecommendedClickFreezeMs { get; set; }
        public double RecommendedClickBreakout { get; set; }
        public string SummaryText { get; set; }
    }

    public sealed class CalibrationCanvas : Panel
    {
        private struct CanvasPoint
        {
            public float RawX;
            public float RawY;
            public float OutX;
            public float OutY;
            public bool ClickDown;
            public double TimestampMs;
            public float SegLen;
            public DateTime AddedUtc;
        }

        private struct TrackingSample
        {
            public float RawX;
            public float RawY;
            public float TargetX;
            public float TargetY;
        }

        private const int MAX_POINTS = 1200;
        private const double PHASE_DURATION_SEC = 6.0;
        private const double PREP_DURATION_SEC = 5.0;
        private readonly List<CanvasPoint> _points = new List<CanvasPoint>(MAX_POINTS);
        private double _totalTrailLength;

        public bool ShowRaw { get; set; }
        public bool ShowStabilized { get; set; }
        public bool AutoTrimTrail { get; set; }
        public double MaxTrailDistancePx { get; set; }
        public double MaxTrailAgeMs { get; set; }

        // Live telemetry
        private double _rawJitterX;
        private double _rawJitterY;
        private double _outJitter;
        private bool _lastClickState;
        private double _liveTremorActivity;
        private double _liveEffStrength = 0.35;
        private double _liveFreqX = 6.5;
        private double _liveFreqY = 6.0;

        // 6-Phase Auto-Calibration Wizard state
        // 0 = idle
        // 1 = rest no-click (red center)
        // 2 = chase green figure-8 (no click)
        // 3 = chase blue figure-8 (LEFT click held)
        // 4 = chase purple figure-8 (RIGHT click held)
        // 5 = static left-click hold (blue center)
        // 6 = click orange targets (anti-jerk)
        private int _calPhase;
        private bool _inPrepCountdown;
        private DateTime _calPhaseStart;
        private readonly List<PointF> _calRestPts = new List<PointF>();
        private readonly List<TrackingSample> _calFreeTrackPts = new List<TrackingSample>();
        private readonly List<TrackingSample> _calLeftTrackPts = new List<TrackingSample>();
        private readonly List<TrackingSample> _calRightTrackPts = new List<TrackingSample>();
        private readonly List<PointF> _calClickHoldPts = new List<PointF>();
        private readonly List<double> _calClickJerkList = new List<double>();
        private string _calBanner = "";

        // Moving / orange target state
        private PointF _movingTarget;
        private PointF _orangeTarget;
        private int _orangeTargetIndex;
        private DateTime _orangeTargetSpawnTime;
        private bool _prevBtnDown;
        private bool _measuringClickJerk;
        private DateTime _clickDownTime;
        private PointF _clickDownAnchor;
        private double _clickMaxJerk;

        public event EventHandler<CalibrationResultEventArgs> CalibrationCompleted;

        public CalibrationCanvas()
        {
            DoubleBuffered = true;
            BackColor = Color.White;
            ShowRaw = true;
            ShowStabilized = true;
            AutoTrimTrail = true;
            MaxTrailDistancePx = 1200.0;
            MaxTrailAgeMs = 4500.0;
            ResizeRedraw = true;
        }

        public bool IsCalibrating
        {
            get { return _calPhase != 0; }
        }

        public void Clear()
        {
            _points.Clear();
            _totalTrailLength = 0.0;
            _rawJitterX = 0.0;
            _rawJitterY = 0.0;
            _outJitter = 0.0;
            _calBanner = "";
            Invalidate();
        }

        public void StartAutoCalibration()
        {
            Clear();
            _calRestPts.Clear();
            _calFreeTrackPts.Clear();
            _calLeftTrackPts.Clear();
            _calRightTrackPts.Clear();
            _calClickHoldPts.Clear();
            _calClickJerkList.Clear();
            _prevBtnDown = false;
            _measuringClickJerk = false;

            EnterPhase(1);
            Invalidate();
        }

        public void CancelAutoCalibration()
        {
            _calPhase = 0;
            _inPrepCountdown = false;
            _calBanner = "";
            Invalidate();
        }

        public void SkipPrepCountdown()
        {
            if (_calPhase == 0 || !_inPrepCountdown) return;
            _inPrepCountdown = false;
            _calPhaseStart = DateTime.UtcNow;
            if (_calPhase == 2 || _calPhase == 3 || _calPhase == 4)
            {
                UpdateMovingTarget();
            }
            else if (_calPhase == 6)
            {
                _orangeTargetIndex = 0;
                _prevBtnDown = false;
                _measuringClickJerk = false;
                AdvanceOrangeTarget();
            }
            Invalidate();
        }

        private void EnterPhase(int phase)
        {
            _calPhase = phase;
            _inPrepCountdown = true;
            _calPhaseStart = DateTime.UtcNow;
            _calBanner = GetPhaseBanner(phase);
        }

        public void TickAnimation()
        {
            if (_calPhase == 0) return;
            UpdateCalibrationState();
            Invalidate();
        }

        public void PruneExpired()
        {
            if (!AutoTrimTrail || _points.Count == 0) return;

            DateTime now = DateTime.UtcNow;
            bool removed = false;
            while (_points.Count > 0 && (now - _points[0].AddedUtc).TotalMilliseconds > MaxTrailAgeMs)
            {
                _totalTrailLength -= _points[0].SegLen;
                if (_totalTrailLength < 0.0) _totalTrailLength = 0.0;
                _points.RemoveAt(0);
                removed = true;
            }
            if (removed)
            {
                Invalidate();
            }
        }

        public void AddScreenSamples(TraceSample[] samples, bool forceAccept)
        {
            if (samples == null || samples.Length == 0) return;

            bool added = false;
            Rectangle clientScreen = RectangleToScreen(ClientRectangle);
            DateTime nowUtc = DateTime.UtcNow;

            for (int i = 0; i < samples.Length; i++)
            {
                TraceSample s = samples[i];
                bool inside = clientScreen.Contains((int)Math.Round(s.RawScreenX), (int)Math.Round(s.RawScreenY))
                           || clientScreen.Contains((int)Math.Round(s.OutScreenX), (int)Math.Round(s.OutScreenY));

                if (!inside && !forceAccept && _calPhase == 0)
                {
                    continue;
                }

                Point rawLocal = PointToClient(new Point((int)Math.Round(s.RawScreenX), (int)Math.Round(s.RawScreenY)));
                Point outLocal = PointToClient(new Point((int)Math.Round(s.OutScreenX), (int)Math.Round(s.OutScreenY)));

                float segLen = 0f;
                if (_points.Count > 0)
                {
                    CanvasPoint prev = _points[_points.Count - 1];
                    if (s.TimestampMs - prev.TimestampMs <= 250.0)
                    {
                        float dx = outLocal.X - prev.OutX;
                        float dy = outLocal.Y - prev.OutY;
                        segLen = (float)Math.Sqrt(dx * dx + dy * dy);
                    }
                }

                CanvasPoint cp = new CanvasPoint();
                cp.RawX = rawLocal.X;
                cp.RawY = rawLocal.Y;
                cp.OutX = outLocal.X;
                cp.OutY = outLocal.Y;
                cp.ClickDown = s.AnyButtonDown;
                cp.TimestampMs = s.TimestampMs;
                cp.SegLen = segLen;
                cp.AddedUtc = nowUtc;

                _points.Add(cp);
                _totalTrailLength += segLen;

                while (_points.Count > MAX_POINTS || (AutoTrimTrail && _points.Count > 1 && _totalTrailLength > MaxTrailDistancePx))
                {
                    _totalTrailLength -= _points[0].SegLen;
                    if (_totalTrailLength < 0.0) _totalTrailLength = 0.0;
                    _points.RemoveAt(0);
                }

                _lastClickState = s.AnyButtonDown;
                _liveTremorActivity = s.TremorActivity;
                if (s.EffectiveStrength > 0.01) _liveEffStrength = s.EffectiveStrength;
                if (s.FreqHzX > 0.5) _liveFreqX = s.FreqHzX;
                if (s.FreqHzY > 0.5) _liveFreqY = s.FreqHzY;
                added = true;

                if (_calPhase != 0 && !_inPrepCountdown)
                {
                    if (_calPhase == 1)
                    {
                        _calRestPts.Add(new PointF(rawLocal.X, rawLocal.Y));
                    }
                    else if (_calPhase == 2)
                    {
                        UpdateMovingTarget();
                        _calFreeTrackPts.Add(MakeTrackingSample(rawLocal));
                    }
                    else if (_calPhase == 3 && s.LeftDown)
                    {
                        UpdateMovingTarget();
                        _calLeftTrackPts.Add(MakeTrackingSample(rawLocal));
                    }
                    else if (_calPhase == 4 && s.RightDown)
                    {
                        UpdateMovingTarget();
                        _calRightTrackPts.Add(MakeTrackingSample(rawLocal));
                    }
                    else if (_calPhase == 5 && s.LeftDown)
                    {
                        _calClickHoldPts.Add(new PointF(rawLocal.X, rawLocal.Y));
                    }
                    else if (_calPhase == 6)
                    {
                        HandlePhase6Sample(rawLocal, s.AnyButtonDown);
                    }
                }
            }

            if (_calPhase != 0)
            {
                UpdateCalibrationState();
                Invalidate();
            }
            else if (added)
            {
                ComputeLiveTelemetry();
                Invalidate();
            }
        }

        private TrackingSample MakeTrackingSample(Point rawLocal)
        {
            TrackingSample ts = new TrackingSample();
            ts.RawX = rawLocal.X;
            ts.RawY = rawLocal.Y;
            ts.TargetX = _movingTarget.X;
            ts.TargetY = _movingTarget.Y;
            return ts;
        }

        private void HandlePhase6Sample(Point rawLocal, bool btnDown)
        {
            if (btnDown && !_prevBtnDown)
            {
                _measuringClickJerk = true;
                _clickDownTime = DateTime.UtcNow;
                _clickDownAnchor = new PointF(rawLocal.X, rawLocal.Y);
                _clickMaxJerk = 0.0;
                AdvanceOrangeTarget();
            }
            else if (_measuringClickJerk)
            {
                double elapsedMs = (DateTime.UtcNow - _clickDownTime).TotalMilliseconds;
                double dx = rawLocal.X - _clickDownAnchor.X;
                double dy = rawLocal.Y - _clickDownAnchor.Y;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist > _clickMaxJerk) _clickMaxJerk = dist;

                if (elapsedMs >= 180.0)
                {
                    _calClickJerkList.Add(_clickMaxJerk);
                    _measuringClickJerk = false;
                }
            }
            _prevBtnDown = btnDown;
        }

        private void UpdateMovingTarget()
        {
            double elapsed = (DateTime.UtcNow - _calPhaseStart).TotalSeconds;
            float cx = Width / 2f;
            float cy = Height / 2f;
            float rx = Math.Max(80f, Width * 0.28f);
            float ry = Math.Max(50f, Height * 0.22f);
            double w = (2.0 * Math.PI) / PHASE_DURATION_SEC;
            _movingTarget = new PointF(
                cx + (float)(rx * Math.Sin(w * elapsed)),
                cy + (float)(ry * Math.Sin(2.0 * w * elapsed)));
        }

        private void AdvanceOrangeTarget()
        {
            _orangeTargetIndex++;
            _orangeTargetSpawnTime = DateTime.UtcNow;
            float cx = Width / 2f;
            float cy = Height / 2f;
            float rx = Math.Max(70f, Width * 0.26f);
            float ry = Math.Max(50f, Height * 0.22f);

            double angle = _orangeTargetIndex * 2.39996;
            float rScale = (_orangeTargetIndex % 2 == 0) ? 0.9f : 0.55f;
            _orangeTarget = new PointF(
                cx + (float)(rx * rScale * Math.Cos(angle)),
                cy + (float)(ry * rScale * Math.Sin(angle)));
        }

        private void UpdateCalibrationState()
        {
            double elapsed = (DateTime.UtcNow - _calPhaseStart).TotalSeconds;
            if (_inPrepCountdown)
            {
                if (elapsed >= PREP_DURATION_SEC)
                {
                    SkipPrepCountdown();
                }
                return;
            }

            if (_calPhase == 2 || _calPhase == 3 || _calPhase == 4)
            {
                UpdateMovingTarget();
            }
            else if (_calPhase == 6)
            {
                if ((DateTime.UtcNow - _orangeTargetSpawnTime).TotalSeconds >= 1.6)
                {
                    AdvanceOrangeTarget();
                }
            }

            if (elapsed >= PHASE_DURATION_SEC)
            {
                if (_calPhase < 6)
                {
                    EnterPhase(_calPhase + 1);
                }
                else
                {
                    if (_measuringClickJerk)
                    {
                        _calClickJerkList.Add(_clickMaxJerk);
                        _measuringClickJerk = false;
                    }
                    _calPhase = 0;
                    _inPrepCountdown = false;
                    FinishCalibration();
                }
            }
        }

        private void FinishCalibration()
        {
            double stdX1, stdY1, amp1;
            MeasureDispersion(_calRestPts, out stdX1, out stdY1, out amp1);

            double stdX2, stdY2, amp2;
            MeasureDispersion(_calClickHoldPts, out stdX2, out stdY2, out amp2);

            double freeErr = MeasureTrackingError(_calFreeTrackPts, 18.0);
            double leftErr = MeasureTrackingError(_calLeftTrackPts, freeErr);
            double rightErr = MeasureTrackingError(_calRightTrackPts, freeErr);

            double avgClickJerk = Math.Max(amp2 * 0.8, 6.0);
            if (_calClickJerkList.Count > 0)
            {
                double sumJ = 0.0;
                for (int i = 0; i < _calClickJerkList.Count; i++)
                {
                    sumJ += _calClickJerkList[i];
                }
                avgClickJerk = sumJ / _calClickJerkList.Count;
            }

            CalibrationResultEventArgs args = ComputeRecommendations(
                stdX1, stdY1, amp1,
                stdX2, stdY2, amp2,
                freeErr, leftErr, rightErr, avgClickJerk);

            _calBanner = args.SummaryText;

            EventHandler<CalibrationResultEventArgs> handler = CalibrationCompleted;
            if (handler != null)
            {
                handler(this, args);
            }
        }

        private static double MeasureTrackingError(List<TrackingSample> pts, double fallback)
        {
            if (pts == null || pts.Count < 5) return fallback;
            double sumErr = 0.0;
            for (int i = 0; i < pts.Count; i++)
            {
                double dx = pts[i].RawX - pts[i].TargetX;
                double dy = pts[i].RawY - pts[i].TargetY;
                sumErr += Math.Sqrt(dx * dx + dy * dy);
            }
            return sumErr / pts.Count;
        }

        public static CalibrationResultEventArgs ComputeRecommendations(
            double restStdX,
            double restStdY,
            double restPeak,
            double clickStdX,
            double clickStdY,
            double clickPeak,
            double trackingErr,
            double avgClickJerk)
        {
            return ComputeRecommendations(
                restStdX, restStdY, restPeak,
                clickStdX, clickStdY, clickPeak,
                trackingErr, trackingErr, trackingErr, avgClickJerk);
        }

        public static CalibrationResultEventArgs ComputeRecommendations(
            double restStdX,
            double restStdY,
            double restPeak,
            double clickStdX,
            double clickStdY,
            double clickPeak,
            double freeTrackErr,
            double leftTrackErr,
            double rightTrackErr,
            double avgClickJerk)
        {
            double dzX = Clamp(Math.Round(restStdX * 1.4, 1), 0.5, 15.0);
            double dzY = Clamp(Math.Round(restStdY * 1.4, 1), 0.5, 15.0);

            double minCutoffX = ComputeAxisMinCutoff(restStdX);
            double minCutoffY = ComputeAxisMinCutoff(restStdY);
            double minCutoff = (minCutoffX + minCutoffY) / 2.0;
            double baseAmp = Math.Max(restStdX, restStdY);

            double beta = 0.010;
            if (freeTrackErr > 45.0) beta = 0.025;
            else if (freeTrackErr > 25.0) beta = 0.016;
            else if (freeTrackErr > 12.0) beta = 0.011;
            else beta = 0.007;

            double clickExtraAmp = Math.Max(0.0, Math.Max(clickStdX, clickStdY) - baseAmp);
            double clickDz = Clamp(Math.Round(clickExtraAmp * 1.5 + 2.0, 1), 2.0, 22.0);

            double staticRatio = clickPeak / Math.Max(4.0, restPeak);
            double leftRatio = leftTrackErr / Math.Max(8.0, freeTrackErr);
            double rightRatio = rightTrackErr / Math.Max(8.0, freeTrackErr);

            double leftBoost = Clamp(Math.Round(1.4 + staticRatio * 0.5 + leftRatio * 0.65, 1), 1.2, 5.5);
            double rightBoost = Clamp(Math.Round(1.4 + staticRatio * 0.5 + rightRatio * 0.65, 1), 1.2, 5.5);

            int clickFreezeMs = (int)Clamp(Math.Round((80.0 + avgClickJerk * 4.5) / 10.0) * 10.0, 70.0, 260.0);
            double clickBreakout = Clamp(Math.Round(Math.Max(6.0, avgClickJerk * 0.95), 1), 6.0, 26.0);

            string summary = Lang.T(
                string.Format("¡Calibrado! Estab X/Y={0:F2}/{1:F2} | Refuerzo Izq/Der={2:F1}x/{3:F1}x | Beta={4:F3}",
                    minCutoffX, minCutoffY, leftBoost, rightBoost, beta),
                string.Format("Calibrated! Stab X/Y={0:F2}/{1:F2} | L/R Boost={2:F1}x/{3:F1}x | Beta={4:F3}",
                    minCutoffX, minCutoffY, leftBoost, rightBoost, beta));

            CalibrationResultEventArgs args = new CalibrationResultEventArgs();
            args.RecommendedMinCutoff = minCutoff;
            args.RecommendedMinCutoffX = minCutoffX;
            args.RecommendedMinCutoffY = minCutoffY;
            args.RecommendedBeta = beta;
            args.RecommendedDeadzoneX = dzX;
            args.RecommendedDeadzoneY = dzY;
            args.RecommendedClickBoost = leftBoost;
            args.RecommendedRightClickBoost = rightBoost;
            args.RecommendedClickDeadzone = clickDz;
            args.RecommendedClickFreezeMs = clickFreezeMs;
            args.RecommendedClickBreakout = clickBreakout;
            args.SummaryText = summary;
            return args;
        }

        private static double ComputeAxisMinCutoff(double axisStd)
        {
            if (axisStd > 6.5) return 0.35;
            if (axisStd > 4.0) return 0.60;
            if (axisStd > 2.2) return 0.90;
            if (axisStd > 1.2) return 1.25;
            return 1.60;
        }

        private static void MeasureDispersion(List<PointF> pts, out double stdX, out double stdY, out double peakRadius)
        {
            stdX = 1.0;
            stdY = 1.0;
            peakRadius = 2.0;
            if (pts == null || pts.Count < 4) return;

            double sumX = 0.0, sumY = 0.0;
            for (int i = 0; i < pts.Count; i++)
            {
                sumX += pts[i].X;
                sumY += pts[i].Y;
            }
            double meanX = sumX / pts.Count;
            double meanY = sumY / pts.Count;

            double varX = 0.0, varY = 0.0, maxR = 0.0;
            for (int i = 0; i < pts.Count; i++)
            {
                double dx = pts[i].X - meanX;
                double dy = pts[i].Y - meanY;
                varX += dx * dx;
                varY += dy * dy;
                double r = Math.Sqrt(dx * dx + dy * dy);
                if (r > maxR) maxR = r;
            }
            stdX = Math.Sqrt(varX / pts.Count);
            stdY = Math.Sqrt(varY / pts.Count);
            peakRadius = maxR;
        }

        private void ComputeLiveTelemetry()
        {
            int count = _points.Count;
            if (count < 6) return;

            int window = Math.Min(45, count);
            int start = count - window;

            double sumRawDx = 0.0, sumRawDy = 0.0, sumOutD = 0.0;
            for (int i = start + 1; i < count; i++)
            {
                sumRawDx += Math.Abs(_points[i].RawX - _points[i - 1].RawX);
                sumRawDy += Math.Abs(_points[i].RawY - _points[i - 1].RawY);
                double odx = _points[i].OutX - _points[i - 1].OutX;
                double ody = _points[i].OutY - _points[i - 1].OutY;
                sumOutD += Math.Sqrt(odx * odx + ody * ody);
            }
            _rawJitterX = sumRawDx / (window - 1);
            _rawJitterY = sumRawDy / (window - 1);
            _outJitter = sumOutD / (window - 1);
        }

        private static string GetPhaseTitle(int phase)
        {
            switch (phase)
            {
                case 1: return Lang.T("Paso 1 de 6: Reposo sin click", "Step 1 of 6: Still Hold (No Click)");
                case 2: return Lang.T("Paso 2 de 6: Seguir objetivo (sin click)", "Step 2 of 6: Chase Target (No Click)");
                case 3: return Lang.T("Paso 3 de 6: Seguir con CLICK IZQUIERDO", "Step 3 of 6: Chase Holding LEFT CLICK");
                case 4: return Lang.T("Paso 4 de 6: Seguir con CLICK DERECHO", "Step 4 of 6: Chase Holding RIGHT CLICK");
                case 5: return Lang.T("Paso 5 de 6: Mantener CLICK IZQUIERDO quieto", "Step 5 of 6: Still Hold (LEFT CLICK)");
                case 6: return Lang.T("Paso 6 de 6: Clicks en objetivos", "Step 6 of 6: Click Targets");
                default: return "";
            }
        }

        private static string GetPhaseInstruction(int phase)
        {
            switch (phase)
            {
                case 1: return Lang.T("Ubicá el cursor dentro del círculo ROJO y mantenelo lo más quieto posible SIN apretar botones.", "Place the cursor inside the RED circle and hold as still as possible WITHOUT clicking.");
                case 2: return Lang.T("Seguí el círculo VERDE en movimiento por la pantalla SIN apretar ningún botón.", "Follow the moving GREEN circle around the screen WITHOUT holding any click.");
                case 3: return Lang.T("Mantené APRETADO el CLICK IZQUIERDO mientras seguís el círculo AZUL en movimiento.", "Hold DOWN the LEFT CLICK while chasing the moving BLUE circle.");
                case 4: return Lang.T("Mantené APRETADO el CLICK DERECHO mientras seguís el círculo VIOLETA en movimiento.", "Hold DOWN the RIGHT CLICK while chasing the moving PURPLE circle.");
                case 5: return Lang.T("Ubicá el cursor en el círculo AZUL y mantené APRETADO el CLICK IZQUIERDO quieto.", "Place the cursor in the BLUE circle and hold LEFT CLICK still.");
                case 6: return Lang.T("Hacé varios clicks rápidos sobre los círculos NARANJAS que vayan apareciendo.", "Click on the ORANGE circles as they appear around the canvas.");
                default: return "";
            }
        }

        private static string GetPhaseBanner(int phase)
        {
            switch (phase)
            {
                case 1: return Lang.T("Paso 1/6: Quieto en el círculo ROJO (SIN click)", "Step 1/6: Hold still in RED circle (NO click)");
                case 2: return Lang.T("Paso 2/6: Seguí el círculo VERDE (SIN click)", "Step 2/6: Chase GREEN circle (NO click)");
                case 3: return Lang.T("Paso 3/6: Seguí el círculo AZUL manteniendo CLICK IZQ", "Step 3/6: Chase BLUE circle holding LEFT CLICK");
                case 4: return Lang.T("Paso 4/6: Seguí el círculo VIOLETA manteniendo CLICK DER", "Step 4/6: Chase PURPLE circle holding RIGHT CLICK");
                case 5: return Lang.T("Paso 5/6: Quieto en el círculo AZUL manteniendo CLICK IZQ", "Step 5/6: Hold still in BLUE circle holding LEFT CLICK");
                case 6: return Lang.T("Paso 6/6: Hacé clicks en los círculos NARANJAS", "Step 6/6: Click the ORANGE circles");
                default: return "";
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (Pen gridPen = new Pen(Color.FromArgb(240, 240, 245), 1f))
            {
                for (int x = 0; x < Width; x += 32)
                {
                    g.DrawLine(gridPen, x, 0, x, Height);
                }
                for (int y = 0; y < Height; y += 32)
                {
                    g.DrawLine(gridPen, 0, y, Width, y);
                }
            }

            if (_calPhase != 0 && !_inPrepCountdown)
            {
                if (_calPhase == 1 || _calPhase == 5)
                {
                    Color ringColor = _calPhase == 1 ? Color.FromArgb(210, 50, 50) : Color.FromArgb(30, 90, 230);
                    DrawTargetCircle(g, Width / 2f, Height / 2f, 42f, ringColor);
                }
                else if (_calPhase == 2 || _calPhase == 3 || _calPhase == 4)
                {
                    Color c = _calPhase == 2
                        ? Color.FromArgb(20, 175, 70)
                        : (_calPhase == 3 ? Color.FromArgb(30, 90, 230) : Color.FromArgb(145, 55, 200));
                    DrawTargetCircle(g, _movingTarget.X, _movingTarget.Y, 28f, c);
                }
                else if (_calPhase == 6)
                {
                    DrawTargetCircle(g, _orangeTarget.X, _orangeTarget.Y, 30f, Color.FromArgb(235, 125, 20));
                }
            }

            if (ShowRaw && _points.Count > 1)
            {
                Pen[] redPens = CreateFadePens(220, 40, 40, 2.0f);
                Pen[] bluePens = CreateFadePens(30, 90, 230, 2.5f);
                try
                {
                    int n = _points.Count;
                    for (int i = 1; i < n; i++)
                    {
                        CanvasPoint a = _points[i - 1];
                        CanvasPoint b = _points[i];
                        if (b.TimestampMs - a.TimestampMs > 250.0) continue;
                        int band = AutoTrimTrail ? Math.Min(3, (i * 4) / n) : 3;
                        g.DrawLine(b.ClickDown ? bluePens[band] : redPens[band], a.RawX, a.RawY, b.RawX, b.RawY);
                    }
                }
                finally
                {
                    DisposePens(redPens);
                    DisposePens(bluePens);
                }
            }

            if (ShowStabilized && _points.Count > 1)
            {
                Pen[] greenPens = CreateFadePens(20, 175, 70, 2.5f);
                try
                {
                    int n = _points.Count;
                    for (int i = 1; i < n; i++)
                    {
                        CanvasPoint a = _points[i - 1];
                        CanvasPoint b = _points[i];
                        if (b.TimestampMs - a.TimestampMs > 250.0) continue;
                        int band = AutoTrimTrail ? Math.Min(3, (i * 4) / n) : 3;
                        g.DrawLine(greenPens[band], a.OutX, a.OutY, b.OutX, b.OutY);
                    }
                }
                finally
                {
                    DisposePens(greenPens);
                }
            }

            // Top-left Legend
            DrawOverlayBox(g, 10, 10, 255, 74);
            using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
            {
                g.FillEllipse(Brushes.Crimson, 20, 19, 10, 10);
                g.DrawString(Lang.T("Rojo: Mano sin click (Crudo)", "Red: Raw Hand (No Click)"), f, Brushes.Black, 36, 16);

                g.FillEllipse(Brushes.RoyalBlue, 20, 41, 10, 10);
                g.DrawString(Lang.T("Azul: Mano con click (Crudo)", "Blue: Raw Hand (Click Held)"), f, Brushes.Black, 36, 38);

                g.FillEllipse(Brushes.ForestGreen, 20, 63, 10, 10);
                g.DrawString(Lang.T("Verde: Salida Estabilizada", "Green: Stabilized Output"), f, Brushes.Black, 36, 60);
            }

            // Top-right Live Telemetry + V2 Tremor Activity Meter
            int tx = Math.Max(275, Width - 260);
            DrawOverlayBox(g, tx, 10, 250, 108);
            using (Font f = new Font("Segoe UI", 9f, FontStyle.Regular))
            using (Font fb = new Font("Segoe UI", 9f, FontStyle.Bold))
            {
                double rawMag = Math.Sqrt(_rawJitterX * _rawJitterX + _rawJitterY * _rawJitterY);
                double pct = rawMag > 0.05 ? Math.Max(0.0, Math.Min(99.0, (1.0 - _outJitter / rawMag) * 100.0)) : 0.0;

                g.DrawString(string.Format(Lang.T("Temblor X/Y: {0:F1} / {1:F1} px", "Raw Step X/Y: {0:F1} / {1:F1} px"), _rawJitterX, _rawJitterY), f, Brushes.Black, tx + 10, 16);
                g.DrawString(string.Format(Lang.T("Salida suave: {0:F1} px ({1:F0}% menos)", "Smooth Step: {0:F1} px ({1:F0}% calmer)"), _outJitter, pct), fb, Brushes.ForestGreen, tx + 10, 36);
                g.DrawString(_lastClickState ? Lang.T("Click: APRETADO (Refuerzo)", "Click: HELD (Boost Active)") : Lang.T("Click: Suelto", "Click: Released"), f, _lastClickState ? Brushes.RoyalBlue : Brushes.DimGray, tx + 10, 56);

                int actPct = (int)Math.Round(_liveTremorActivity * 100.0);
                int strPct = (int)Math.Round(_liveEffStrength * 100.0);
                Color meterColor = actPct < 30 ? Color.FromArgb(30, 165, 75) : (actPct < 65 ? Color.FromArgb(225, 145, 20) : Color.FromArgb(215, 45, 45));
                g.DrawString(string.Format(Lang.T("Fuerza: {0}% | Act: {1}% | {2:F1}/{3:F1} Hz", "Str: {0}% | Act: {1}% | {2:F1}/{3:F1} Hz"), strPct, actPct, _liveFreqX, _liveFreqY), f, Brushes.Black, tx + 10, 77);
                using (Brush trackB = new SolidBrush(Color.FromArgb(220, 224, 232)))
                using (Brush fillB = new SolidBrush(meterColor))
                {
                    g.FillRectangle(trackB, tx + 10, 98, 230, 10);
                    int fw = (int)Math.Round(230.0 * Math.Max(0.0, Math.Min(1.0, _liveTremorActivity)));
                    if (fw > 0) g.FillRectangle(fillB, tx + 10, 98, fw, 10);
                }
            }

            // 5-second Reading/Prep Card
            if (_calPhase != 0 && _inPrepCountdown)
            {
                int prepRem = Math.Max(1, (int)Math.Ceiling(PREP_DURATION_SEC - (DateTime.UtcNow - _calPhaseStart).TotalSeconds));
                int cardW = Math.Min(540, Width - 40);
                int cardH = 165;
                int cardX = (Width - cardW) / 2;
                int cardY = (Height - cardH) / 2;

                using (Brush bg = new SolidBrush(Color.FromArgb(242, 24, 30, 42)))
                using (Pen border = new Pen(Color.FromArgb(70, 145, 245), 2f))
                using (Font fTitle = new Font("Segoe UI", 12.5f, FontStyle.Bold))
                using (Font fBody = new Font("Segoe UI", 10f, FontStyle.Regular))
                using (Font fCount = new Font("Segoe UI", 12f, FontStyle.Bold))
                using (Font fHint = new Font("Segoe UI", 8.5f, FontStyle.Italic))
                {
                    g.FillRectangle(bg, cardX, cardY, cardW, cardH);
                    g.DrawRectangle(border, cardX, cardY, cardW, cardH);
                    g.DrawString(GetPhaseTitle(_calPhase), fTitle, Brushes.LightSkyBlue, new RectangleF(cardX + 18, cardY + 14, cardW - 36, 28));
                    g.DrawString(GetPhaseInstruction(_calPhase), fBody, Brushes.White, new RectangleF(cardX + 18, cardY + 48, cardW - 36, 52));
                    g.DrawString(string.Format(Lang.T("Comienza en {0}s...", "Starting in {0}s..."), prepRem), fCount, Brushes.LightGreen, cardX + 18, cardY + 106);
                    g.DrawString(Lang.T("Presioná ESPACIO para empezar ahora", "Press SPACE to start now"), fHint, Brushes.Silver, cardX + 18, cardY + 134);
                }
            }

            // Bottom Calibration Banner + Progress Bar
            if (_calPhase != 0 || !string.IsNullOrEmpty(_calBanner))
            {
                double elapsed = _calPhase != 0 ? (DateTime.UtcNow - _calPhaseStart).TotalSeconds : 0.0;
                string text;
                if (_calPhase == 0)
                {
                    text = _calBanner;
                }
                else if (_inPrepCountdown)
                {
                    int remPrep = Math.Max(1, (int)Math.Ceiling(PREP_DURATION_SEC - elapsed));
                    text = string.Format(Lang.T("Preparando {0}/6... ({1}s)", "Preparing {0}/6... ({1}s)"), _calPhase, remPrep);
                }
                else
                {
                    int remaining = Math.Max(0, (int)Math.Ceiling(PHASE_DURATION_SEC - elapsed));
                    text = string.Format("{0}  [{1}s]", GetPhaseBanner(_calPhase), remaining);
                }

                int barH = _calPhase != 0 ? 44 : 36;
                int barY = Height - barH - 10;

                using (Brush bg = new SolidBrush(Color.FromArgb(238, 28, 34, 44)))
                using (Font fb = new Font("Segoe UI", 9.5f, FontStyle.Bold))
                {
                    g.FillRectangle(bg, 10, barY, Width - 20, barH);
                    g.DrawString(text, fb, Brushes.White, 20, barY + 8);

                    if (_calPhase != 0)
                    {
                        double phaseFrac = _inPrepCountdown ? 0.0 : Math.Min(1.0, elapsed / PHASE_DURATION_SEC);
                        double totalProgress = ((_calPhase - 1) + phaseFrac) / 6.0;
                        int trackW = Width - 40;
                        int fillW = (int)Math.Round(trackW * totalProgress);
                        using (Brush trackBrush = new SolidBrush(Color.FromArgb(65, 75, 90)))
                        using (Brush fillBrush = new SolidBrush(Color.FromArgb(40, 185, 95)))
                        {
                            g.FillRectangle(trackBrush, 20, barY + 30, trackW, 7);
                            g.FillRectangle(fillBrush, 20, barY + 30, fillW, 7);
                        }
                    }
                }
            }
        }

        private static void DrawTargetCircle(Graphics g, float cx, float cy, float r, Color ringColor)
        {
            using (Brush fill = new SolidBrush(Color.FromArgb(35, ringColor)))
            using (Pen ring = new Pen(ringColor, 3f))
            {
                g.FillEllipse(fill, cx - r, cy - r, r * 2f, r * 2f);
                g.DrawEllipse(ring, cx - r, cy - r, r * 2f, r * 2f);
                g.FillEllipse(ring.Brush, cx - 4f, cy - 4f, 8f, 8f);
            }
        }

        private static void DrawOverlayBox(Graphics g, int x, int y, int w, int h)
        {
            using (Brush b = new SolidBrush(Color.FromArgb(225, 250, 250, 252)))
            using (Pen p = new Pen(Color.FromArgb(200, 205, 215), 1f))
            {
                g.FillRectangle(b, x, y, w, h);
                g.DrawRectangle(p, x, y, w, h);
            }
        }

        private static Pen[] CreateFadePens(int r, int g, int b, float width)
        {
            int[] alphas = new int[] { 65, 130, 195, 255 };
            Pen[] pens = new Pen[4];
            for (int i = 0; i < 4; i++)
            {
                Pen p = new Pen(Color.FromArgb(alphas[i], r, g, b), width);
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                pens[i] = p;
            }
            return pens;
        }

        private static void DisposePens(Pen[] pens)
        {
            if (pens == null) return;
            for (int i = 0; i < pens.Length; i++)
            {
                if (pens[i] != null) pens[i].Dispose();
            }
        }

        private static double Clamp(double val, double min, double max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }
    }
}
