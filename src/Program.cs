using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace HandshakeStabilizer
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "HandshakeStabilizer_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show(
                        "Handshake Stabilizer is already running (check your System Tray).",
                        "Already Running",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                string settingsPath = SettingsStore.GetDefaultPath();
                AppSettings settings = SettingsStore.Load(settingsPath);
                Lang.IsSpanish = !string.Equals(settings.Language, "en", StringComparison.OrdinalIgnoreCase);

                if (!settings.DisclaimerAccepted)
                {
                    using (DisclaimerDialog dlg = new DisclaimerDialog())
                    {
                        if (dlg.ShowDialog() != DialogResult.OK)
                        {
                            return;
                        }
                    }
                    settings.DisclaimerAccepted = true;
                    settings.Language = Lang.IsSpanish ? "es" : "en";
                    SettingsStore.Save(settingsPath, settings);
                }

                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs args)
                {
                    MessageBox.Show(
                        string.Format("Unexpected error: {0}", args.Exception.Message),
                        "Handshake Stabilizer",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                };

                using (MainForm form = new MainForm())
                {
                    Application.Run(form);
                }
            }
        }
    }
}
