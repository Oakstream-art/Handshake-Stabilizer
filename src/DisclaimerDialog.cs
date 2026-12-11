using System;
using System.Drawing;
using System.Windows.Forms;

namespace HandshakeStabilizer
{
    public sealed class DisclaimerDialog : Form
    {
        private Label _lblTitle;
        private TextBox _txtBody;
        private CheckBox _chkAccept;
        private Button _btnAccept;
        private Button _btnExit;
        private Button _btnSwitchLang;

        public DisclaimerDialog()
        {
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Size = new Size(560, 420);
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            TopMost = true;

            _lblTitle = new Label();
            _lblTitle.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            _lblTitle.ForeColor = Color.FromArgb(165, 35, 35);
            _lblTitle.Location = new Point(16, 14);
            _lblTitle.Size = new Size(410, 28);

            _btnSwitchLang = new Button();
            _btnSwitchLang.Location = new Point(440, 12);
            _btnSwitchLang.Size = new Size(92, 28);
            _btnSwitchLang.Click += delegate
            {
                Lang.IsSpanish = !Lang.IsSpanish;
                RefreshText();
            };

            _txtBody = new TextBox();
            _txtBody.Multiline = true;
            _txtBody.ReadOnly = true;
            _txtBody.ScrollBars = ScrollBars.Vertical;
            _txtBody.BackColor = Color.FromArgb(248, 249, 252);
            _txtBody.Location = new Point(16, 50);
            _txtBody.Size = new Size(516, 225);
            _txtBody.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

            _chkAccept = new CheckBox();
            _chkAccept.Location = new Point(16, 286);
            _chkAccept.Size = new Size(516, 42);
            _chkAccept.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            _chkAccept.CheckedChanged += delegate
            {
                _btnAccept.Enabled = _chkAccept.Checked;
            };

            _btnAccept = new Button();
            _btnAccept.Location = new Point(256, 338);
            _btnAccept.Size = new Size(165, 34);
            _btnAccept.Enabled = false;
            _btnAccept.BackColor = Color.FromArgb(25, 145, 65);
            _btnAccept.ForeColor = Color.White;
            _btnAccept.FlatStyle = FlatStyle.Flat;
            _btnAccept.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _btnAccept.Click += delegate
            {
                DialogResult = DialogResult.OK;
                Close();
            };

            _btnExit = new Button();
            _btnExit.Location = new Point(430, 338);
            _btnExit.Size = new Size(102, 34);
            _btnExit.Click += delegate
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };

            Controls.AddRange(new Control[]
            {
                _lblTitle, _btnSwitchLang, _txtBody, _chkAccept, _btnAccept, _btnExit
            });

            RefreshText();
        }

        private void RefreshText()
        {
            Text = Lang.T("Aviso Importante y Responsabilidad", "Important Notice & Disclaimer");
            _lblTitle.Text = Lang.T("Aviso sobre Anti-Cheat y Uso Responsable", "Anti-Cheat & Responsibility Notice");
            _btnSwitchLang.Text = Lang.T("English", "Español");

            _txtBody.Text = Lang.T(
                "Handshake Stabilizer es una herramienta gratuita de accesibilidad creada para ayudar a personas con temblores neurológicos o físicos en las manos a usar Windows y jugar juegos de un jugador (offline).\r\n\r\n" +
                "ADVERTENCIA IMPORTANTE SOBRE JUEGOS ONLINE:\r\n" +
                "- Este programa intercepta y suaviza el movimiento del mouse (especialmente en el modo Gaming con el driver Interception).\r\n" +
                "- Muchos sistemas anti-cheat de juegos multijugador online pueden detectar la intercepción de entrada como un software no autorizado o trampa (cheat), lo que puede provocar la suspensión o baneo permanente de tu cuenta.\r\n\r\n" +
                "RESPONSABILIDAD DEL USUARIO:\r\n" +
                "- Usá esta aplicación únicamente en el escritorio, aplicaciones de trabajo/diseño y juegos offline de un jugador.\r\n" +
                "- Si decidís usar este programa en juegos online, lo hacés bajo tu propia cuenta y riesgo.",
                "Handshake Stabilizer is a free accessibility tool designed to assist people with neurological or physical hand tremors in using Windows and playing offline / single-player games.\r\n\r\n" +
                "IMPORTANT WARNING FOR ONLINE GAMING:\r\n" +
                "- This software intercepts and smooths mouse input (especially in Gaming mode using the optional Interception driver).\r\n" +
                "- Many online multiplayer anti-cheat systems may flag mouse interception as unauthorized software or a cheat, which can lead to a temporary or permanent account ban.\r\n\r\n" +
                "USER RESPONSIBILITY:\r\n" +
                "- Use this tool only for Desktop apps, creative work, and offline single-player games.\r\n" +
                "- If you choose to run this tool in online games, you do so strictly at your own risk and responsibility.");

            _chkAccept.Text = Lang.T(
                "Entiendo el riesgo de anti-cheat y acepto que cualquier uso en juegos online es bajo mi propia responsabilidad.",
                "I understand the anti-cheat risk and accept that any use in online games is at my own risk.");

            _btnAccept.Text = Lang.T("Aceptar y Continuar", "Accept & Continue");
            _btnExit.Text = Lang.T("Salir", "Exit");
        }
    }
}
