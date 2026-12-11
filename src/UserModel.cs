using System;
using System.IO;
using System.Web.Script.Serialization;

namespace HandshakeStabilizer
{
    public class TimeBucketStats
    {
        public double AvgTremorEnergy { get; set; }
        public double AvgFreqHzX { get; set; }
        public double AvgFreqHzY { get; set; }
        public double SampleSeconds { get; set; }

        public TimeBucketStats()
        {
            AvgTremorEnergy = 0.25;
            AvgFreqHzX = 6.5;
            AvgFreqHzY = 6.0;
            SampleSeconds = 0.0;
        }
    }

    public class LearnedUserModel
    {
        public int Version { get; set; }
        public long TotalActiveSamples { get; set; }
        public double TotalLearningSeconds { get; set; }
        public double LearnedFreqHzX { get; set; }
        public double LearnedFreqHzY { get; set; }
        public double LearnedRestAmpX { get; set; }
        public double LearnedRestAmpY { get; set; }
        public double LearnedLeftClickRatio { get; set; }
        public double LearnedRightClickRatio { get; set; }
        public TimeBucketStats[] TimeBuckets { get; set; }

        public LearnedUserModel()
        {
            Version = 2;
            TotalActiveSamples = 0;
            TotalLearningSeconds = 0.0;
            LearnedFreqHzX = 6.5;
            LearnedFreqHzY = 6.0;
            LearnedRestAmpX = 2.0;
            LearnedRestAmpY = 2.0;
            LearnedLeftClickRatio = 1.6;
            LearnedRightClickRatio = 1.6;
            TimeBuckets = new TimeBucketStats[4];
            for (int i = 0; i < 4; i++)
            {
                TimeBuckets[i] = new TimeBucketStats();
            }
        }
    }

    public static class UserModelStore
    {
        public static string GetDefaultPath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "user_model.json");
        }

        public static LearnedUserModel Load(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    LearnedUserModel def = new LearnedUserModel();
                    Save(path, def);
                    return def;
                }
                string json = File.ReadAllText(path);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                LearnedUserModel loaded = ser.Deserialize<LearnedUserModel>(json);
                if (loaded == null)
                {
                    return new LearnedUserModel();
                }
                Validate(loaded);
                return loaded;
            }
            catch
            {
                return new LearnedUserModel();
            }
        }

        public static void Save(string path, LearnedUserModel model)
        {
            if (model == null) return;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(model);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(path, json);
            }
            catch
            {
                // Ignore read-only media errors
            }
        }

        public static void Reset(LearnedUserModel m)
        {
            if (m == null) return;
            m.Version = 2;
            m.TotalActiveSamples = 0;
            m.TotalLearningSeconds = 0.0;
            m.LearnedFreqHzX = 6.5;
            m.LearnedFreqHzY = 6.0;
            m.LearnedRestAmpX = 2.0;
            m.LearnedRestAmpY = 2.0;
            m.LearnedLeftClickRatio = 1.6;
            m.LearnedRightClickRatio = 1.6;
            if (m.TimeBuckets == null || m.TimeBuckets.Length != 4)
            {
                m.TimeBuckets = new TimeBucketStats[4];
            }
            for (int i = 0; i < 4; i++)
            {
                m.TimeBuckets[i] = new TimeBucketStats();
            }
        }

        public static void UpdateOnline(
            LearnedUserModel m,
            double bandRmsX,
            double bandRmsY,
            double freqHzX,
            double freqHzY,
            bool leftDown,
            bool rightDown,
            double dtSec)
        {
            if (m == null) return;
            // Strictly idle-proof & sweep-proof: ignore away-from-PC gaps (> 80 ms) and calm/zero-tremor motion
            if (dtSec > 0.08 || (bandRmsX + bandRmsY) < 0.35) return;
            if (dtSec < 0.001) dtSec = 0.001;

            // Cumulative decaying learning rate: adapts fast in first few minutes, then stabilizes rock-solid over days/months
            m.TotalActiveSamples++;
            double alpha = Math.Max(0.00005, 1.0 / (m.TotalActiveSamples + 250.0));
            double avgEnergy = 0.5 * (bandRmsX + bandRmsY);
            m.TotalLearningSeconds += dtSec;

            m.LearnedFreqHzX = (1.0 - alpha) * m.LearnedFreqHzX + alpha * Clamp(freqHzX, 3.5, 12.0);
            m.LearnedFreqHzY = (1.0 - alpha) * m.LearnedFreqHzY + alpha * Clamp(freqHzY, 3.5, 12.0);

            if (!leftDown && !rightDown)
            {
                m.LearnedRestAmpX = (1.0 - alpha) * m.LearnedRestAmpX + alpha * Clamp(bandRmsX, 0.2, 20.0);
                m.LearnedRestAmpY = (1.0 - alpha) * m.LearnedRestAmpY + alpha * Clamp(bandRmsY, 0.2, 20.0);
            }
            else
            {
                double restBase = Math.Max(0.4, 0.5 * (m.LearnedRestAmpX + m.LearnedRestAmpY));
                double ratio = Clamp(avgEnergy / restBase, 1.0, 4.0);
                if (leftDown)
                {
                    m.LearnedLeftClickRatio = (1.0 - alpha) * m.LearnedLeftClickRatio + alpha * ratio;
                }
                if (rightDown)
                {
                    m.LearnedRightClickRatio = (1.0 - alpha) * m.LearnedRightClickRatio + alpha * ratio;
                }
            }

            if (m.TimeBuckets != null && m.TimeBuckets.Length == 4)
            {
                int bucket = DateTime.Now.Hour / 6;
                if (bucket < 0) bucket = 0;
                if (bucket > 3) bucket = 3;
                TimeBucketStats tb = m.TimeBuckets[bucket];
                if (tb == null)
                {
                    tb = new TimeBucketStats();
                    m.TimeBuckets[bucket] = tb;
                }
                tb.SampleSeconds += dtSec;
                tb.AvgTremorEnergy = (1.0 - alpha) * tb.AvgTremorEnergy + alpha * Clamp(avgEnergy, 0.0, 20.0);
                tb.AvgFreqHzX = (1.0 - alpha) * tb.AvgFreqHzX + alpha * Clamp(freqHzX, 3.5, 12.0);
                tb.AvgFreqHzY = (1.0 - alpha) * tb.AvgFreqHzY + alpha * Clamp(freqHzY, 3.5, 12.0);
            }
        }

        public static void ComputeSafeAutoModifiers(
            LearnedUserModel m,
            out double cutoffMultX,
            out double cutoffMultY,
            out double leftBoostMult,
            out double rightBoostMult)
        {
            cutoffMultX = 1.0;
            cutoffMultY = 1.0;
            leftBoostMult = 1.0;
            rightBoostMult = 1.0;
            if (m == null || m.TotalLearningSeconds < 5.0) return;

            double conf = Clamp(m.TotalLearningSeconds / 120.0, 0.0, 1.0);
            double targetCutX = Clamp(1.0 - (m.LearnedRestAmpX - 2.0) * 0.05, 0.75, 1.25);
            double targetCutY = Clamp(1.0 - (m.LearnedRestAmpY - 2.0) * 0.05, 0.75, 1.25);
            double targetLeft = Clamp(1.0 + (m.LearnedLeftClickRatio - 1.5) * 0.12, 0.85, 1.25);
            double targetRight = Clamp(1.0 + (m.LearnedRightClickRatio - 1.5) * 0.12, 0.85, 1.25);

            cutoffMultX = 1.0 + (targetCutX - 1.0) * conf;
            cutoffMultY = 1.0 + (targetCutY - 1.0) * conf;
            leftBoostMult = 1.0 + (targetLeft - 1.0) * conf;
            rightBoostMult = 1.0 + (targetRight - 1.0) * conf;
        }

        public static bool BuildSuggestion(
            LearnedUserModel m,
            StabilizerProfile current,
            out StabilizerProfile suggested,
            out string summaryEs,
            out string summaryEn)
        {
            suggested = current != null ? current.Clone() : new StabilizerProfile();
            if (m == null || m.TotalLearningSeconds < 30.0)
            {
                summaryEs = "Todavía recopilando datos (se necesitan al menos 30s de uso activo).";
                summaryEn = "Still collecting data (at least 30s of active use is needed).";
                return false;
            }

            double targetCutX = Clamp(1.65 - m.LearnedRestAmpX * 0.22, 0.25, 2.2);
            double targetCutY = Clamp(1.65 - m.LearnedRestAmpY * 0.22, 0.25, 2.2);
            suggested.MinCutoffX = Math.Round(0.5 * suggested.MinCutoffX + 0.5 * targetCutX, 2);
            suggested.MinCutoffY = Math.Round(0.5 * suggested.MinCutoffY + 0.5 * targetCutY, 2);
            suggested.MinCutoff = (suggested.MinCutoffX + suggested.MinCutoffY) / 2.0;

            double targetLeftBoost = Clamp(1.2 + m.LearnedLeftClickRatio * 0.7, 1.3, 5.0);
            double targetRightBoost = Clamp(1.2 + m.LearnedRightClickRatio * 0.7, 1.3, 5.0);
            suggested.ClickSmoothingBoost = Math.Round(0.5 * suggested.ClickSmoothingBoost + 0.5 * targetLeftBoost, 1);
            suggested.RightClickSmoothingBoost = Math.Round(0.5 * suggested.RightClickSmoothingBoost + 0.5 * targetRightBoost, 1);

            summaryEs = string.Format(
                "Sugerencia aplicada según tu uso ({0:F0}s):\n" +
                "- Frecuencia detectada: {1:F1} Hz (Izq/Der) / {2:F1} Hz (Arr/Abj)\n" +
                "- Estabilidad X/Y: {3:F2} / {4:F2}\n" +
                "- Refuerzo Click Izq/Der: {5:F1}x / {6:F1}x",
                m.TotalLearningSeconds, m.LearnedFreqHzX, m.LearnedFreqHzY,
                suggested.MinCutoffX, suggested.MinCutoffY,
                suggested.ClickSmoothingBoost, suggested.RightClickSmoothingBoost);

            summaryEn = string.Format(
                "Suggestion applied from your usage ({0:F0}s):\n" +
                "- Detected frequency: {1:F1} Hz (X) / {2:F1} Hz (Y)\n" +
                "- Stability X/Y: {3:F2} / {4:F2}\n" +
                "- Click Boost L/R: {5:F1}x / {6:F1}x",
                m.TotalLearningSeconds, m.LearnedFreqHzX, m.LearnedFreqHzY,
                suggested.MinCutoffX, suggested.MinCutoffY,
                suggested.ClickSmoothingBoost, suggested.RightClickSmoothingBoost);
            return true;
        }

        private static void Validate(LearnedUserModel m)
        {
            if (m.LearnedFreqHzX <= 0) m.LearnedFreqHzX = 6.5;
            if (m.LearnedFreqHzY <= 0) m.LearnedFreqHzY = 6.0;
            m.LearnedFreqHzX = Clamp(m.LearnedFreqHzX, 3.5, 12.0);
            m.LearnedFreqHzY = Clamp(m.LearnedFreqHzY, 3.5, 12.0);
            if (m.LearnedRestAmpX <= 0) m.LearnedRestAmpX = 2.0;
            if (m.LearnedRestAmpY <= 0) m.LearnedRestAmpY = 2.0;
            if (m.LearnedLeftClickRatio <= 0) m.LearnedLeftClickRatio = 1.6;
            if (m.LearnedRightClickRatio <= 0) m.LearnedRightClickRatio = 1.6;
            if (m.TimeBuckets == null || m.TimeBuckets.Length != 4)
            {
                m.TimeBuckets = new TimeBucketStats[4];
                for (int i = 0; i < 4; i++) m.TimeBuckets[i] = new TimeBucketStats();
            }
            else
            {
                for (int i = 0; i < 4; i++)
                {
                    if (m.TimeBuckets[i] == null) m.TimeBuckets[i] = new TimeBucketStats();
                }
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
