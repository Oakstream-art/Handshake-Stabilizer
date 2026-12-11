using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace HandshakeStabilizer
{
    public enum OutputMode
    {
        DesktopAbsolute = 0,
        Aim3DRelative = 1,
        Aim3DInterception = 2
    }

    public class StabilizerProfile
    {
        public string Name { get; set; }
        public double MinCutoff { get; set; }
        public double MinCutoffX { get; set; }
        public double MinCutoffY { get; set; }
        public double Beta { get; set; }
        public double SlowPrecisionBoost { get; set; }
        public double DCutoff { get; set; }
        public double DeadzoneX { get; set; }
        public double DeadzoneY { get; set; }
        public double ClickSmoothingBoost { get; set; }
        public double RightClickSmoothingBoost { get; set; }
        public double ClickDeadzonePx { get; set; }
        public int ClickFreezeMs { get; set; }
        public double ClickBreakoutPx { get; set; }
        public double AimSensitivity { get; set; }
        public OutputMode Mode { get; set; }
        public bool RealTimeAutoAdapt { get; set; }
        public bool AdaptiveNotchWflc { get; set; }
        public double CalmFloorStrength { get; set; }

        public StabilizerProfile()
        {
            Name = "Custom";
            MinCutoff = 1.2;
            MinCutoffX = 1.2;
            MinCutoffY = 1.2;
            Beta = 0.01;
            SlowPrecisionBoost = 3.0;
            DCutoff = 1.0;
            DeadzoneX = 1.5;
            DeadzoneY = 1.5;
            ClickSmoothingBoost = 2.5;
            RightClickSmoothingBoost = 2.5;
            ClickDeadzonePx = 5.0;
            ClickFreezeMs = 120;
            ClickBreakoutPx = 10.0;
            AimSensitivity = 1.0;
            Mode = OutputMode.DesktopAbsolute;
            RealTimeAutoAdapt = true;
            AdaptiveNotchWflc = true;
            CalmFloorStrength = 0.35;
        }

        public StabilizerProfile Clone()
        {
            StabilizerProfile copy = new StabilizerProfile();
            copy.Name = this.Name;
            copy.MinCutoff = this.MinCutoff;
            copy.MinCutoffX = this.MinCutoffX;
            copy.MinCutoffY = this.MinCutoffY;
            copy.Beta = this.Beta;
            copy.SlowPrecisionBoost = this.SlowPrecisionBoost;
            copy.DCutoff = this.DCutoff;
            copy.DeadzoneX = this.DeadzoneX;
            copy.DeadzoneY = this.DeadzoneY;
            copy.ClickSmoothingBoost = this.ClickSmoothingBoost;
            copy.RightClickSmoothingBoost = this.RightClickSmoothingBoost;
            copy.ClickDeadzonePx = this.ClickDeadzonePx;
            copy.ClickFreezeMs = this.ClickFreezeMs;
            copy.ClickBreakoutPx = this.ClickBreakoutPx;
            copy.AimSensitivity = this.AimSensitivity;
            copy.Mode = this.Mode;
            copy.RealTimeAutoAdapt = this.RealTimeAutoAdapt;
            copy.AdaptiveNotchWflc = this.AdaptiveNotchWflc;
            copy.CalmFloorStrength = this.CalmFloorStrength;
            return copy;
        }
    }

    public class AppSettings
    {
        public string ActiveProfileName { get; set; }
        public int ToggleHotkeyVk { get; set; }
        public bool BeepOnToggle { get; set; }
        public string Language { get; set; }
        public bool DailyLearningEnabled { get; set; }
        public bool LearningFrozen { get; set; }
        public bool AdvancedMode { get; set; }
        public bool DisclaimerAccepted { get; set; }
        public List<StabilizerProfile> Profiles { get; set; }

        public AppSettings()
        {
            ActiveProfileName = "Desktop / Everyday";
            ToggleHotkeyVk = 0x77; // F8
            BeepOnToggle = true;
            Language = "es";
            DailyLearningEnabled = true;
            LearningFrozen = false;
            AdvancedMode = false;
            DisclaimerAccepted = false;
            Profiles = new List<StabilizerProfile>();
        }

        public static AppSettings CreateDefaults()
        {
            AppSettings s = new AppSettings();

            StabilizerProfile desktop = new StabilizerProfile();
            desktop.Name = "Desktop / Everyday";
            desktop.MinCutoff = 1.4;
            desktop.MinCutoffX = 1.4;
            desktop.MinCutoffY = 1.4;
            desktop.Beta = 0.01;
            desktop.SlowPrecisionBoost = 3.0;
            desktop.DCutoff = 1.0;
            desktop.DeadzoneX = 1.5;
            desktop.DeadzoneY = 1.5;
            desktop.ClickSmoothingBoost = 2.5;
            desktop.RightClickSmoothingBoost = 2.5;
            desktop.ClickDeadzonePx = 5.0;
            desktop.ClickFreezeMs = 120;
            desktop.ClickBreakoutPx = 10.0;
            desktop.AimSensitivity = 1.0;
            desktop.Mode = OutputMode.DesktopAbsolute;

            StabilizerProfile gaming3d = new StabilizerProfile();
            gaming3d.Name = "3D FPS / TPS Aiming";
            gaming3d.MinCutoff = 1.0;
            gaming3d.MinCutoffX = 1.0;
            gaming3d.MinCutoffY = 1.0;
            gaming3d.Beta = 0.015;
            gaming3d.SlowPrecisionBoost = 2.5;
            gaming3d.DCutoff = 1.0;
            gaming3d.DeadzoneX = 1.0;
            gaming3d.DeadzoneY = 1.0;
            gaming3d.ClickSmoothingBoost = 2.2;
            gaming3d.RightClickSmoothingBoost = 2.2;
            gaming3d.ClickDeadzonePx = 3.5;
            gaming3d.ClickFreezeMs = 90;
            gaming3d.ClickBreakoutPx = 8.0;
            gaming3d.AimSensitivity = 1.0;
            gaming3d.Mode = OutputMode.Aim3DRelative;

            StabilizerProfile highTremor = new StabilizerProfile();
            highTremor.Name = "High Tremor / Click-Heavy";
            highTremor.MinCutoff = 0.5;
            highTremor.MinCutoffX = 0.5;
            highTremor.MinCutoffY = 0.5;
            highTremor.Beta = 0.005;
            highTremor.SlowPrecisionBoost = 2.0;
            highTremor.DCutoff = 1.0;
            highTremor.DeadzoneX = 3.5;
            highTremor.DeadzoneY = 3.5;
            highTremor.ClickSmoothingBoost = 3.5;
            highTremor.RightClickSmoothingBoost = 3.5;
            highTremor.ClickDeadzonePx = 9.0;
            highTremor.ClickFreezeMs = 180;
            highTremor.ClickBreakoutPx = 15.0;
            highTremor.AimSensitivity = 1.0;
            highTremor.Mode = OutputMode.DesktopAbsolute;

            s.Profiles.Add(desktop);
            s.Profiles.Add(gaming3d);
            s.Profiles.Add(highTremor);
            s.ActiveProfileName = desktop.Name;
            return s;
        }

        public StabilizerProfile GetActiveProfile()
        {
            if (Profiles == null || Profiles.Count == 0)
            {
                AppSettings def = CreateDefaults();
                Profiles = def.Profiles;
                ActiveProfileName = def.ActiveProfileName;
            }
            for (int i = 0; i < Profiles.Count; i++)
            {
                if (string.Equals(Profiles[i].Name, ActiveProfileName, StringComparison.OrdinalIgnoreCase))
                {
                    return Profiles[i];
                }
            }
            ActiveProfileName = Profiles[0].Name;
            return Profiles[0];
        }
    }

    public static class SettingsStore
    {
        public static string GetDefaultPath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");
        }

        public static AppSettings Load(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    AppSettings def = AppSettings.CreateDefaults();
                    Save(path, def);
                    return def;
                }
                string json = File.ReadAllText(path);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                AppSettings loaded = ser.Deserialize<AppSettings>(json);
                if (loaded == null || loaded.Profiles == null || loaded.Profiles.Count == 0)
                {
                    return AppSettings.CreateDefaults();
                }
                ClampSettings(loaded);
                return loaded;
            }
            catch
            {
                return AppSettings.CreateDefaults();
            }
        }

        public static void Save(string path, AppSettings settings)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(settings);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(path, json);
            }
            catch
            {
                // Ignore disk write errors on read-only media
            }
        }

        private static void ClampSettings(AppSettings s)
        {
            if (s.ToggleHotkeyVk <= 0)
            {
                s.ToggleHotkeyVk = 0x77;
            }
            if (string.IsNullOrEmpty(s.Language))
            {
                s.Language = "es";
            }
            for (int i = 0; i < s.Profiles.Count; i++)
            {
                StabilizerProfile p = s.Profiles[i];
                p.MinCutoff = Clamp(p.MinCutoff <= 0 ? 1.2 : p.MinCutoff, 0.1, 10.0);
                if (p.MinCutoffX <= 0) p.MinCutoffX = p.MinCutoff;
                if (p.MinCutoffY <= 0) p.MinCutoffY = p.MinCutoff;
                p.MinCutoffX = Clamp(p.MinCutoffX, 0.1, 10.0);
                p.MinCutoffY = Clamp(p.MinCutoffY, 0.1, 10.0);
                p.MinCutoff = (p.MinCutoffX + p.MinCutoffY) / 2.0;
                p.Beta = Clamp(p.Beta, 0.0, 0.2);
                p.SlowPrecisionBoost = Clamp(p.SlowPrecisionBoost <= 0 ? 3.0 : p.SlowPrecisionBoost, 1.0, 8.0);
                p.DCutoff = Clamp(p.DCutoff <= 0 ? 1.0 : p.DCutoff, 0.1, 10.0);
                p.DeadzoneX = Clamp(p.DeadzoneX, 0.0, 25.0);
                p.DeadzoneY = Clamp(p.DeadzoneY, 0.0, 25.0);
                p.ClickSmoothingBoost = Clamp(p.ClickSmoothingBoost, 1.0, 6.0);
                if (p.RightClickSmoothingBoost <= 0) p.RightClickSmoothingBoost = p.ClickSmoothingBoost;
                p.RightClickSmoothingBoost = Clamp(p.RightClickSmoothingBoost, 1.0, 6.0);
                p.ClickDeadzonePx = Clamp(p.ClickDeadzonePx, 0.0, 30.0);
                if (p.ClickFreezeMs < 0) p.ClickFreezeMs = 0;
                if (p.ClickFreezeMs > 400) p.ClickFreezeMs = 400;
                p.ClickBreakoutPx = Clamp(p.ClickBreakoutPx, 0.0, 40.0);
                p.AimSensitivity = Clamp(p.AimSensitivity <= 0 ? 1.0 : p.AimSensitivity, 0.2, 2.5);
                p.CalmFloorStrength = Clamp(p.CalmFloorStrength <= 0 ? 0.35 : p.CalmFloorStrength, 0.15, 0.80);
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
