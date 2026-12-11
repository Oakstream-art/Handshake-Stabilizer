using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace HandshakeStabilizer
{
    public sealed class MainForm : Form
    {
        private const int WM_HOTKEY = 0x0312;
        private const int HOTKEY_ID = 1;

        private sealed class LocalizedText
        {
            public Control Target;
            public string Es;
            public string En;
            public bool IsTooltipSource;
            public Control[] TooltipTargets;
        }

        private readonly AppSettings _settings;
        private readonly string _settingsPath;
        private readonly LearnedUserModel _userModel;
        private readonly string _userModelPath;
        private readonly MouseHook _hook;
        private readonly InterceptionHook _interceptionHook = new InterceptionHook();
        private StabilizerProfile _activeProfile;
        private readonly List<LocalizedText> _localizedItems = new List<LocalizedText>();

        private bool _isSuppressingUiEvents;
        private bool _isListeningForHotkey;
        private bool _allowExit;
        private volatile bool _modelDirty;

        // Top toolbar controls
        private Button _btnToggle;
        private Button _btnHotkey;
        private Label _lblMode;
        private ComboBox _cmbMode;
        private Label _lblProf;
        private ComboBox _cmbProfile;
        private Button _btnSave;
        private CheckBox _chkBeep;
        private ComboBox _cmbLang;
        private Button _btnTray;
        private Button _btnHelp3D;
        private Button _btnUpdates;

        // Canvas & bottom bar
        private CalibrationCanvas _canvas;
        private Button _btnClear;
        private Button _btnAutoCal;
        private CheckBox _chkShowRaw;
        private CheckBox _chkShowStabilized;
        private CheckBox _chkAutoTrim;
        private CheckBox _chkSimTremor;
        private ToolTip _toolTip;

        // V2 Smart Controls & Basic/Advanced Mode
        private CheckBox _chkAutoAdapt;
        private CheckBox _chkWflc;
        private CheckBox _chkDailyLearn;
        private Button _btnFreezeModel;
        private Button _btnResetModel;
        private Label _lblModelStats;
        private Button _btnToggleAdv;
        private Panel _basicPanel;
        private Panel _advancedPanel;

        // Basic sliders
        private TrackBar _tbBasicStrength; private NumericUpDown _numBasicStrength;
        private TrackBar _tbBasicResp; private NumericUpDown _numBasicResp;
        private TrackBar _tbBasicClick; private NumericUpDown _numBasicClick;

        // Advanced sliders
        private TrackBar _tbMinCutoffX; private NumericUpDown _numMinCutoffX;
        private TrackBar _tbMinCutoffY; private NumericUpDown _numMinCutoffY;
        private TrackBar _tbBeta; private NumericUpDown _numBeta;
        private TrackBar _tbSlowPrecision; private NumericUpDown _numSlowPrecision;
        private TrackBar _tbCalmFloor; private NumericUpDown _numCalmFloor;
        private TrackBar _tbDzX; private NumericUpDown _numDzX;
        private TrackBar _tbDzY; private NumericUpDown _numDzY;
        private TrackBar _tbLeftClickBoost; private NumericUpDown _numLeftClickBoost;
        private TrackBar _tbRightClickBoost; private NumericUpDown _numRightClickBoost;
        private TrackBar _tbClickDz; private NumericUpDown _numClickDz;
        private TrackBar _tbClickFreeze; private NumericUpDown _numClickFreeze;
        private TrackBar _tbClickBreakout; private NumericUpDown _numClickBreakout;
        private TrackBar _tbAimSens; private NumericUpDown _numAimSens;

        // Tray & Timers
        private NotifyIcon _trayIcon;
        private ToolStripMenuItem _trayToggleItem;
        private ToolStripMenuItem _trayOpenItem;
        private ToolStripMenuItem _trayUpdateItem;
        private ToolStripMenuItem _trayExitItem;
        private Icon _iconOn;
        private Icon _iconOff;
        private System.Windows.Forms.Timer _uiTimer;
        private System.Windows.Forms.Timer _modelSaveTimer;

        public MainForm()
        {
            _settingsPath = SettingsStore.GetDefaultPath();
            _settings = SettingsStore.Load(_settingsPath);
            _userModelPath = UserModelStore.GetDefaultPath();
            _userModel = UserModelStore.Load(_userModelPath);

            Lang.IsSpanish = !string.Equals(_settings.Language, "en", StringComparison.OrdinalIgnoreCase);
            _activeProfile = _settings.GetActiveProfile();

            _hook = new MouseHook(_activeProfile);
            Func<bool> canLearn = delegate { return _settings.DailyLearningEnabled && !_settings.LearningFrozen && _hook.Enabled; };
            Action onDirty = delegate { _modelDirty = true; };
            _hook.AttachUserModel(_userModel, canLearn, onDirty);
            _interceptionHook.AttachUserModel(_userModel, canLearn, onDirty);

            InitializeLayout();
            InitializeTray();
            LoadProfileToControls();
            ApplyModeVisibility();
            ApplyLanguage();

            _hook.Install();
            RegisterGlobalHotkey();

            _uiTimer = new System.Windows.Forms.Timer();
            _uiTimer.Interval = 16;
            _uiTimer.Tick += OnUiTimerTick;
            _uiTimer.Start();

            _modelSaveTimer = new System.Windows.Forms.Timer();
            _modelSaveTimer.Interval = 300000; // 5 minutes
            _modelSaveTimer.Tick += delegate
            {
                if (_modelDirty)
                {
                    _modelDirty = false;
                    UserModelStore.Save(_userModelPath, _userModel);
                }
            };
            _modelSaveTimer.Start();
        }

        private void RegisterLoc(Control c, string es, string en)
        {
            LocalizedText item = new LocalizedText();
            item.Target = c;
            item.Es = es;
            item.En = en;
            _localizedItems.Add(item);
        }

        private void RegisterLocWithTooltip(Control lblHint, string es, string en, params Control[] tipTargets)
        {
            LocalizedText item = new LocalizedText();
            item.Target = lblHint;
            item.Es = es;
            item.En = en;
            item.IsTooltipSource = true;
            item.TooltipTargets = tipTargets;
            _localizedItems.Add(item);
        }

        private void InitializeLayout()
        {
            Text = "Handshake Stabilizer V3";
            MinimumSize = new Size(1250, 740);
            Size = new Size(1310, 770);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            KeyPreview = true;
            _toolTip = new ToolTip();
            _toolTip.AutoPopDelay = 12000;
            _toolTip.InitialDelay = 300;

            // Top Toolbar
            Panel topBar = new Panel();
            topBar.Dock = DockStyle.Top;
            topBar.Height = 58;
            topBar.BackColor = Color.FromArgb(242, 244, 248);
            topBar.Padding = new Padding(10, 8, 10, 8);

            _btnToggle = new Button();
            _btnToggle.Size = new Size(185, 40);
            _btnToggle.Location = new Point(10, 9);
            _btnToggle.FlatStyle = FlatStyle.Flat;
            _btnToggle.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            _btnToggle.ForeColor = Color.White;
            _btnToggle.Click += delegate { ToggleStabilizer(); };

            _btnHotkey = new Button();
            _btnHotkey.Size = new Size(105, 36);
            _btnHotkey.Location = new Point(202, 11);
            _btnHotkey.FlatStyle = FlatStyle.Standard;
            _btnHotkey.Click += OnHotkeyButtonClick;

            _lblMode = new Label();
            _lblMode.AutoSize = true;
            _lblMode.Location = new Point(314, 19);
            RegisterLoc(_lblMode, "Modo:", "Mode:");

            _cmbMode = new ComboBox();
            _cmbMode.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbMode.Location = new Point(362, 15);
            _cmbMode.Size = new Size(168, 26);
            _cmbMode.Items.Add("Desktop");
            _cmbMode.Items.Add("3D");
            _cmbMode.Items.Add("Interception");
            _cmbMode.SelectedIndexChanged += OnModeChanged;

            _lblProf = new Label();
            _lblProf.AutoSize = true;
            _lblProf.Location = new Point(536, 19);
            RegisterLoc(_lblProf, "Perfil:", "Profile:");

            _cmbProfile = new ComboBox();
            _cmbProfile.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbProfile.Location = new Point(582, 15);
            _cmbProfile.Size = new Size(165, 26);
            for (int i = 0; i < _settings.Profiles.Count; i++)
            {
                _cmbProfile.Items.Add(_settings.Profiles[i].Name);
            }
            _cmbProfile.SelectedIndexChanged += OnProfileChanged;

            _btnSave = new Button();
            _btnSave.Size = new Size(72, 30);
            _btnSave.Location = new Point(754, 14);
            RegisterLoc(_btnSave, "Guardar", "Save");
            _btnSave.Click += delegate
            {
                SettingsStore.Save(_settingsPath, _settings);
                UserModelStore.Save(_userModelPath, _userModel);
                _modelDirty = false;
                MessageBox.Show(
                    this,
                    Lang.T("Configuración y modelo guardados (portables junto al .exe).", "Settings and model saved (portable with the .exe)."),
                    Lang.T("Guardado", "Saved"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            };

            _chkBeep = new CheckBox();
            _chkBeep.AutoSize = true;
            _chkBeep.Checked = _settings.BeepOnToggle;
            _chkBeep.Location = new Point(833, 19);
            RegisterLoc(_chkBeep, "Sonido", "Audio Cue");
            _chkBeep.CheckedChanged += delegate
            {
                _settings.BeepOnToggle = _chkBeep.Checked;
                SettingsStore.Save(_settingsPath, _settings);
            };

            _cmbLang = new ComboBox();
            _cmbLang.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbLang.Location = new Point(915, 15);
            _cmbLang.Size = new Size(88, 26);
            _cmbLang.Items.Add("Español");
            _cmbLang.Items.Add("English");
            _cmbLang.SelectedIndex = Lang.IsSpanish ? 0 : 1;
            _cmbLang.SelectedIndexChanged += delegate
            {
                Lang.IsSpanish = (_cmbLang.SelectedIndex == 0);
                _settings.Language = Lang.IsSpanish ? "es" : "en";
                SettingsStore.Save(_settingsPath, _settings);
                ApplyLanguage();
            };

            _btnTray = new Button();
            _btnTray.Size = new Size(88, 30);
            _btnTray.Location = new Point(1008, 14);
            RegisterLoc(_btnTray, "Minimizar", "Hide to Tray");
            _btnTray.Click += delegate { HideToTray(); };

            _btnHelp3D = new Button();
            _btnHelp3D.Size = new Size(96, 30);
            _btnHelp3D.Location = new Point(1102, 14);
            RegisterLoc(_btnHelp3D, "Ayuda Gaming", "Gaming Help");
            _btnHelp3D.Click += delegate { Show3DGameHelp(); };

            _btnUpdates = new Button();
            _btnUpdates.Size = new Size(88, 30);
            _btnUpdates.Location = new Point(1204, 14);
            RegisterLoc(_btnUpdates, "Actualizar", "Updates");
            _btnUpdates.Click += OnCheckUpdatesClick;

            topBar.Controls.AddRange(new Control[]
            {
                _btnToggle, _btnHotkey, _lblMode, _cmbMode, _lblProf, _cmbProfile,
                _btnSave, _chkBeep, _cmbLang, _btnTray, _btnHelp3D, _btnUpdates
            });

            // Right Tuning Panel (scrollable)
            Panel rightPanel = new Panel();
            rightPanel.Dock = DockStyle.Right;
            rightPanel.Width = 425;
            rightPanel.AutoScroll = true;
            rightPanel.BackColor = Color.FromArgb(249, 250, 252);
            rightPanel.Padding = new Padding(10);

            // V2 Smart Adaptive Header Card
            Panel smartCard = new Panel();
            smartCard.Location = new Point(10, 8);
            smartCard.Size = new Size(388, 192);
            smartCard.BackColor = Color.FromArgb(236, 242, 252);
            smartCard.BorderStyle = BorderStyle.FixedSingle;

            _chkAutoAdapt = new CheckBox();
            _chkAutoAdapt.AutoSize = true;
            _chkAutoAdapt.Location = new Point(10, 10);
            _chkAutoAdapt.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            RegisterLoc(_chkAutoAdapt, "Auto-Adaptación en tiempo real (V3)", "Real-Time Auto-Adapt (V3)");
            _chkAutoAdapt.CheckedChanged += delegate
            {
                if (_isSuppressingUiEvents || _activeProfile == null) return;
                _activeProfile.RealTimeAutoAdapt = _chkAutoAdapt.Checked;
                _hook.SetProfile(_activeProfile);
                _interceptionHook.SetProfile(_activeProfile);
            };

            _chkWflc = new CheckBox();
            _chkWflc.AutoSize = true;
            _chkWflc.Location = new Point(10, 36);
            RegisterLoc(_chkWflc, "Cancelación de frecuencia (WFLC)", "Frequency Cancellation (WFLC)");
            _chkWflc.CheckedChanged += delegate
            {
                if (_isSuppressingUiEvents || _activeProfile == null) return;
                _activeProfile.AdaptiveNotchWflc = _chkWflc.Checked;
                _hook.SetProfile(_activeProfile);
                _interceptionHook.SetProfile(_activeProfile);
            };

            _chkDailyLearn = new CheckBox();
            _chkDailyLearn.AutoSize = true;
            _chkDailyLearn.Checked = _settings.DailyLearningEnabled;
            _chkDailyLearn.Location = new Point(10, 62);
            RegisterLoc(_chkDailyLearn, "Aprendizaje continuo automático (user_model.json)", "Continuous Auto-Learning (user_model.json)");
            _chkDailyLearn.CheckedChanged += delegate
            {
                _settings.DailyLearningEnabled = _chkDailyLearn.Checked;
                SettingsStore.Save(_settingsPath, _settings);
            };

            _btnFreezeModel = new Button();
            _btnFreezeModel.Size = new Size(180, 26);
            _btnFreezeModel.Location = new Point(10, 90);
            _btnFreezeModel.Click += delegate
            {
                _settings.LearningFrozen = !_settings.LearningFrozen;
                SettingsStore.Save(_settingsPath, _settings);
                UpdateModelUiLabels();
            };

            _btnResetModel = new Button();
            _btnResetModel.Size = new Size(180, 26);
            _btnResetModel.Location = new Point(196, 90);
            RegisterLoc(_btnResetModel, "Reiniciar modelo", "Reset model");
            _btnResetModel.Click += delegate
            {
                UserModelStore.Reset(_userModel);
                UserModelStore.Save(_userModelPath, _userModel);
                _modelDirty = false;
                UpdateModelUiLabels();
            };

            _lblModelStats = new Label();
            _lblModelStats.AutoSize = true;
            _lblModelStats.Location = new Point(10, 124);
            _lblModelStats.Font = new Font("Segoe UI", 8.2f, FontStyle.Regular);
            _lblModelStats.ForeColor = Color.FromArgb(45, 65, 100);

            _btnToggleAdv = new Button();
            _btnToggleAdv.Size = new Size(366, 28);
            _btnToggleAdv.Location = new Point(10, 152);
            _btnToggleAdv.BackColor = Color.FromArgb(220, 228, 242);
            _btnToggleAdv.FlatStyle = FlatStyle.Flat;
            _btnToggleAdv.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            _btnToggleAdv.Click += delegate
            {
                _settings.AdvancedMode = !_settings.AdvancedMode;
                SettingsStore.Save(_settingsPath, _settings);
                ApplyModeVisibility();
                ApplyLanguage();
            };

            smartCard.Controls.AddRange(new Control[]
            {
                _chkAutoAdapt, _chkWflc, _chkDailyLearn,
                _btnFreezeModel, _btnResetModel,
                _lblModelStats, _btnToggleAdv
            });
            rightPanel.Controls.Add(smartCard);

            // Basic Panel (3 simple sliders for father)
            _basicPanel = new Panel();
            _basicPanel.Location = new Point(0, 208);
            _basicPanel.Width = 405;
            _basicPanel.AutoSize = true;

            int by = 4;
            by = AddSectionHeader(_basicPanel, "Controles Simples (V3)", "Simple Controls (V3)", by);
            by = AddBasicSliderRow(_basicPanel,
                "Fuerza general", "Overall Stabilization Strength",
                "Más alto = quita más temblor general.", "Higher = stronger overall tremor suppression.",
                10, 100, 5, 0, out _tbBasicStrength, out _numBasicStrength, by, OnBasicSliderChanged);
            by = AddBasicSliderRow(_basicPanel,
                "Respuesta y fluidez", "Responsiveness & Smoothness",
                "Más alto = cursor más rápido al mover fuerte.", "Higher = faster response on quick moves.",
                0, 100, 5, 0, out _tbBasicResp, out _numBasicResp, by, OnBasicSliderChanged);
            by = AddBasicSliderRow(_basicPanel,
                "Estabilidad al clickear", "Click-Hold Stability",
                "Más alto = más firme al mantener apretado un click.", "Higher = steadier while holding a mouse click.",
                10, 100, 5, 0, out _tbBasicClick, out _numBasicClick, by, OnBasicSliderChanged);
            rightPanel.Controls.Add(_basicPanel);

            // Advanced Panel (all fine-grained sliders)
            _advancedPanel = new Panel();
            _advancedPanel.Location = new Point(0, 208);
            _advancedPanel.Width = 405;
            _advancedPanel.AutoSize = true;

            int y = 4;
            y = AddSectionHeader(_advancedPanel, "Suavizado Dinámico (Filtro 1-Euro)", "Dynamic Smoothing (1-Euro Filter)", y);
            y = AddSliderRow(_advancedPanel,
                "Estabilidad Izq/Der (MinCutoff X)", "Left/Right Stability (MinCutoff X)",
                "Más bajo = quita más temblor horizontal (izq/der). Más alto = más suelto.",
                "Lower = stronger horizontal tremor suppression. Higher = looser cursor.",
                0.1, 10.0, 0.05, 2, out _tbMinCutoffX, out _numMinCutoffX, y);
            y = AddSliderRow(_advancedPanel,
                "Estabilidad Arriba/Abajo (MinCutoff Y)", "Up/Down Stability (MinCutoff Y)",
                "Más bajo = quita más temblor vertical (arriba/abajo). Más alto = más suelto.",
                "Lower = stronger vertical tremor suppression. Higher = looser cursor.",
                0.1, 10.0, 0.05, 2, out _tbMinCutoffY, out _numMinCutoffY, y);
            y = AddSliderRow(_advancedPanel,
                "Velocidad de respuesta (Beta)", "Speed Responsiveness (Beta)",
                "Más alto = responde más rápido al mover fuerte. Más bajo = movimiento más suave.",
                "Higher = faster response on quick moves. Lower = smoother motion.",
                0.0, 0.2, 0.002, 3, out _tbBeta, out _numBeta, y);
            y = AddSliderRow(_advancedPanel,
                "Precisión en mov. lento (x)", "Slow Movement Precision (x)",
                "Baja la fuerza del estabilizador al mover despacio sin temblar (para botones chicos o menús).",
                "Reduces stabilization during slow steady creeps (for tiny buttons or menus).",
                1.0, 8.0, 0.2, 1, out _tbSlowPrecision, out _numSlowPrecision, y);
            y = AddSliderRow(_advancedPanel,
                "Suavizado mínimo en calma (V3)", "Calm-Moment Minimum Smoothing (V3)",
                "Mantiene un piso de suavizado incluso en calma para evitar temblores por tensión al clickear.",
                "Keeps a gentle smoothing floor even when calm to guard against finger-tension micro-shakes.",
                0.15, 0.80, 0.05, 2, out _tbCalmFloor, out _numCalmFloor, y);

            y += 8;
            y = AddSectionHeader(_advancedPanel, "Zonas Muertas Independientes (Deadzones)", "Independent Deadzones", y);
            y = AddSliderRow(_advancedPanel,
                "Zona muerta Izq/Der (X px)", "Left/Right Deadzone (X px)",
                "Ignora temblores chicos de costado. Subilo si la mano tiembla en horizontal.",
                "Ignores small side-to-side shakes. Raise if hand shakes horizontally.",
                0.0, 25.0, 0.5, 1, out _tbDzX, out _numDzX, y);
            y = AddSliderRow(_advancedPanel,
                "Zona muerta Arriba/Abajo (Y px)", "Up/Down Deadzone (Y px)",
                "Ignora temblores chicos arriba/abajo. Subilo si la mano tiembla en vertical.",
                "Ignores small up-down shakes. Raise if hand shakes vertically.",
                0.0, 25.0, 0.5, 1, out _tbDzY, out _numDzY, y);

            y += 8;
            y = AddSectionHeader(_advancedPanel, "Estabilización al Apretar Click", "Click-Hold Stabilization", y);
            y = AddSliderRow(_advancedPanel,
                "Refuerzo Click Izquierdo (x)", "Left-Click Hold Boost (x)",
                "Multiplica el suavizado mientras mantenés apretado el click izquierdo.",
                "Multiplies smoothing while holding Left Click.",
                1.0, 6.0, 0.1, 1, out _tbLeftClickBoost, out _numLeftClickBoost, y);
            y = AddSliderRow(_advancedPanel,
                "Refuerzo Click Derecho (x)", "Right-Click Hold Boost (x)",
                "Multiplica el suavizado mientras mantenés apretado el click derecho (ej: apuntar en juegos).",
                "Multiplies smoothing while holding Right Click (e.g. ADS aiming in games).",
                1.0, 6.0, 0.1, 1, out _tbRightClickBoost, out _numRightClickBoost, y);
            y = AddSliderRow(_advancedPanel,
                "Zona muerta al mantener click (px)", "Click-Hold Deadzone (px)",
                "Ignora sacudidas extra mientras mantenés apretado un click.",
                "Extra deadzone applied while holding any mouse button.",
                0.0, 30.0, 0.5, 1, out _tbClickDz, out _numClickDz, y);
            y = AddSliderRow(_advancedPanel,
                "Pausa anti-sacudida al clickear (ms)", "Click-Press Freeze (ms)",
                "Congela un instante el cursor al apretar/soltar click para no errar el tiro.",
                "Briefly holds cursor steady on click press/release to prevent click-jerk.",
                0.0, 400.0, 10.0, 0, out _tbClickFreeze, out _numClickFreeze, y);
            y = AddSliderRow(_advancedPanel,
                "Margen para salir de la pausa (px)", "Click Breakout Radius (px)",
                "Píxeles que hay que mover para arrastrar sin esperar la pausa del click.",
                "Pixels of movement needed to break out of click-freeze for dragging.",
                0.0, 40.0, 0.5, 1, out _tbClickBreakout, out _numClickBreakout, y);

            y += 8;
            y = AddSectionHeader(_advancedPanel, "Modo Juegos 3D (FPS / TPS)", "3D Aiming Mode (FPS / TPS)", y);
            y = AddSliderRow(_advancedPanel,
                "Sensibilidad de apuntado 3D", "Relative 3D Aim Sensitivity",
                "Velocidad de giro de cámara en juegos 3D (1.0 = normal).",
                "Camera turn speed multiplier in 3D FPS/TPS mode (1.0 = normal).",
                0.2, 2.5, 0.05, 2, out _tbAimSens, out _numAimSens, y);

            rightPanel.Controls.Add(_advancedPanel);

            // Center Canvas + Bottom Bar
            Panel centerContainer = new Panel();
            centerContainer.Dock = DockStyle.Fill;
            centerContainer.Padding = new Padding(10, 10, 0, 10);

            FlowLayoutPanel canvasBottomBar = new FlowLayoutPanel();
            canvasBottomBar.Dock = DockStyle.Bottom;
            canvasBottomBar.AutoSize = true;
            canvasBottomBar.MinimumSize = new Size(0, 44);
            canvasBottomBar.WrapContents = true;
            canvasBottomBar.Padding = new Padding(0, 6, 0, 0);

            _btnClear = new Button();
            _btnClear.Size = new Size(80, 30);
            _btnClear.Margin = new Padding(0, 2, 8, 2);
            RegisterLoc(_btnClear, "Limpiar", "Clear");
            _btnClear.Click += delegate { _canvas.Clear(); };

            _btnAutoCal = new Button();
            _btnAutoCal.Size = new Size(165, 30);
            _btnAutoCal.Margin = new Padding(0, 2, 10, 2);
            _btnAutoCal.BackColor = Color.FromArgb(30, 110, 210);
            _btnAutoCal.ForeColor = Color.White;
            _btnAutoCal.FlatStyle = FlatStyle.Flat;
            _btnAutoCal.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _btnAutoCal.Click += OnAutoCalibrateClick;

            _chkShowRaw = new CheckBox();
            _chkShowRaw.Checked = true;
            _chkShowRaw.AutoSize = true;
            _chkShowRaw.Margin = new Padding(0, 7, 10, 2);
            RegisterLoc(_chkShowRaw, "Ver Crudo", "Show Raw");
            _chkShowRaw.CheckedChanged += delegate
            {
                _canvas.ShowRaw = _chkShowRaw.Checked;
                _canvas.Invalidate();
            };

            _chkShowStabilized = new CheckBox();
            _chkShowStabilized.Checked = true;
            _chkShowStabilized.AutoSize = true;
            _chkShowStabilized.Margin = new Padding(0, 7, 10, 2);
            RegisterLoc(_chkShowStabilized, "Ver Salida", "Show Stabilized");
            _chkShowStabilized.CheckedChanged += delegate
            {
                _canvas.ShowStabilized = _chkShowStabilized.Checked;
                _canvas.Invalidate();
            };

            _chkAutoTrim = new CheckBox();
            _chkAutoTrim.Checked = true;
            _chkAutoTrim.AutoSize = true;
            _chkAutoTrim.Margin = new Padding(0, 7, 10, 2);
            RegisterLoc(_chkAutoTrim, "Auto-borrar trazo", "Auto-trim trail");
            _chkAutoTrim.CheckedChanged += delegate
            {
                _canvas.AutoTrimTrail = _chkAutoTrim.Checked;
                _canvas.Invalidate();
            };

            _chkSimTremor = new CheckBox();
            _chkSimTremor.Checked = false;
            _chkSimTremor.AutoSize = true;
            _chkSimTremor.ForeColor = Color.FromArgb(165, 45, 45);
            _chkSimTremor.Margin = new Padding(0, 7, 0, 2);
            RegisterLoc(_chkSimTremor, "Simular temblor", "Simulate tremor");
            _chkSimTremor.CheckedChanged += delegate
            {
                _hook.SimulateTremor = _chkSimTremor.Checked;
            };

            canvasBottomBar.Controls.AddRange(new Control[]
            {
                _btnClear, _btnAutoCal, _chkShowRaw, _chkShowStabilized, _chkAutoTrim, _chkSimTremor
            });

            _canvas = new CalibrationCanvas();
            _canvas.Dock = DockStyle.Fill;
            _canvas.BorderStyle = BorderStyle.FixedSingle;
            _canvas.CalibrationCompleted += OnCalibrationCompleted;

            centerContainer.Controls.Add(_canvas);
            centerContainer.Controls.Add(canvasBottomBar);

            Controls.Add(centerContainer);
            Controls.Add(rightPanel);
            Controls.Add(topBar);
        }

        private int AddSectionHeader(Panel parent, string titleEs, string titleEn, int y)
        {
            Label lbl = new Label();
            lbl.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            lbl.ForeColor = Color.FromArgb(35, 55, 90);
            lbl.AutoSize = true;
            lbl.Location = new Point(10, y);
            RegisterLoc(lbl, titleEs, titleEn);
            parent.Controls.Add(lbl);
            return y + 26;
        }

        private int AddBasicSliderRow(
            Panel parent,
            string titleEs,
            string titleEn,
            string hintEs,
            string hintEn,
            double min,
            double max,
            double step,
            int decimals,
            out TrackBar tb,
            out NumericUpDown num,
            int y,
            EventHandler onChanged)
        {
            Label lblTitle = new Label();
            lblTitle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(10, y);
            RegisterLoc(lblTitle, titleEs, titleEn);

            Label lblHint = new Label();
            lblHint.Font = new Font("Segoe UI", 8.5f, FontStyle.Regular);
            lblHint.ForeColor = Color.FromArgb(75, 82, 95);
            lblHint.AutoSize = true;
            lblHint.MaximumSize = new Size(380, 0);
            lblHint.Location = new Point(10, y + 20);

            int steps = (int)Math.Round((max - min) / step);
            TrackBar track = new TrackBar();
            track.AutoSize = false;
            track.Minimum = 0;
            track.Maximum = steps;
            track.TickStyle = TickStyle.None;
            track.Size = new Size(280, 24);
            track.Location = new Point(8, y + 48);

            NumericUpDown nud = new NumericUpDown();
            nud.DecimalPlaces = decimals;
            nud.Minimum = (decimal)min;
            nud.Maximum = (decimal)max;
            nud.Increment = (decimal)step;
            nud.Size = new Size(84, 24);
            nud.Location = new Point(296, y + 46);

            RegisterLocWithTooltip(lblHint, hintEs, hintEn, lblTitle, track, nud);

            track.Scroll += delegate
            {
                if (_isSuppressingUiEvents) return;
                _isSuppressingUiEvents = true;
                decimal val = (decimal)(min + track.Value * step);
                if (val < nud.Minimum) val = nud.Minimum;
                if (val > nud.Maximum) val = nud.Maximum;
                nud.Value = val;
                _isSuppressingUiEvents = false;
                onChanged(track, EventArgs.Empty);
            };

            nud.ValueChanged += delegate
            {
                if (_isSuppressingUiEvents) return;
                _isSuppressingUiEvents = true;
                int idx = (int)Math.Round(((double)nud.Value - min) / step);
                if (idx < track.Minimum) idx = track.Minimum;
                if (idx > track.Maximum) idx = track.Maximum;
                track.Value = idx;
                _isSuppressingUiEvents = false;
                onChanged(nud, EventArgs.Empty);
            };

            parent.Controls.Add(lblTitle);
            parent.Controls.Add(lblHint);
            parent.Controls.Add(track);
            parent.Controls.Add(nud);

            tb = track;
            num = nud;
            return y + 86;
        }

        private int AddSliderRow(
            Panel parent,
            string titleEs,
            string titleEn,
            string hintEs,
            string hintEn,
            double min,
            double max,
            double step,
            int decimals,
            out TrackBar tb,
            out NumericUpDown num,
            int y)
        {
            return AddBasicSliderRow(parent, titleEs, titleEn, hintEs, hintEn, min, max, step, decimals, out tb, out num, y,
                delegate { ApplyControlsToProfile(); });
        }

        private void ApplyModeVisibility()
        {
            _basicPanel.Visible = !_settings.AdvancedMode;
            _advancedPanel.Visible = _settings.AdvancedMode;
        }

        private void UpdateModelUiLabels()
        {
            if (_btnFreezeModel != null)
            {
                _btnFreezeModel.Text = _settings.LearningFrozen
                    ? Lang.T("Reanudar aprendizaje", "Resume learning")
                    : Lang.T("Congelar modelo", "Freeze model");
            }
            if (_lblModelStats != null && _userModel != null)
            {
                int confPct = (int)Math.Round(Math.Min(100.0, (_userModel.TotalLearningSeconds / 120.0) * 100.0));
                _lblModelStats.Text = string.Format(
                    Lang.T("Modelo activo: {0:F1}/{1:F1} Hz | Confianza: {2}% ({3:F0}s)", "Active model: {0:F1}/{1:F1} Hz | Confidence: {2}% ({3:F0}s)"),
                    _userModel.LearnedFreqHzX, _userModel.LearnedFreqHzY, confPct, _userModel.TotalLearningSeconds);
            }
        }

        private void ApplyLanguage()
        {
            Text = Lang.T("Handshake Stabilizer V3 (Adaptativo y Portable)", "Handshake Stabilizer V3 (Adaptive & Portable)");

            for (int i = 0; i < _localizedItems.Count; i++)
            {
                LocalizedText item = _localizedItems[i];
                string txt = Lang.T(item.Es, item.En);
                item.Target.Text = txt;
                if (item.IsTooltipSource && item.TooltipTargets != null)
                {
                    for (int j = 0; j < item.TooltipTargets.Length; j++)
                    {
                        _toolTip.SetToolTip(item.TooltipTargets[j], txt);
                    }
                }
            }

            _isSuppressingUiEvents = true;
            int modeIdx = _cmbMode.SelectedIndex;
            _cmbMode.Items[0] = Lang.T("Escritorio y Apps", "Desktop & Apps");
            _cmbMode.Items[1] = Lang.T("Gaming 3D (Hook Windows)", "Gaming 3D (Windows Hook)");
            _cmbMode.Items[2] = Lang.T("Gaming (Driver Interception)", "Gaming (Interception Driver)");
            if (modeIdx >= 0) _cmbMode.SelectedIndex = modeIdx;
            _isSuppressingUiEvents = false;

            _btnHotkey.Text = FormatHotkeyText(_settings.ToggleHotkeyVk);
            _btnAutoCal.Text = _canvas.IsCalibrating
                ? Lang.T("Cancelar", "Cancel")
                : Lang.T("Auto-Calibrar (6 pasos)", "Auto-Calibrate (6 steps)");
            _btnToggleAdv.Text = _settings.AdvancedMode
                ? Lang.T("Cambiar a Modo Básico (Simple)", "Switch to Basic Mode (Simple)")
                : Lang.T("Cambiar a Modo Avanzado (Detallado)", "Switch to Advanced Mode (Detailed)");

            UpdateModelUiLabels();

            if (_trayOpenItem != null) _trayOpenItem.Text = Lang.T("Abrir Ventana de Calibración", "Open Calibration Window");
            if (_trayUpdateItem != null) _trayUpdateItem.Text = Lang.T("Buscar actualizaciones", "Check for Updates");
            if (_trayExitItem != null) _trayExitItem.Text = Lang.T("Salir", "Exit");

            UpdateToggleVisuals();
            _canvas.Invalidate();
        }

        private void OnBasicSliderChanged(object sender, EventArgs e)
        {
            if (_activeProfile == null) return;
            double strength = (double)_numBasicStrength.Value; // 10..100
            double resp = (double)_numBasicResp.Value;         // 0..100
            double clickStr = (double)_numBasicClick.Value;    // 10..100

            double cutoff = Math.Round(2.0 - ((strength - 10.0) / 90.0) * 1.88, 2);
            if (cutoff < 0.12) cutoff = 0.12;
            double dz = Math.Round(0.5 + ((strength - 10.0) / 90.0) * 9.5, 1);
            double beta = Math.Round((resp / 100.0) * 0.04, 3);
            double clickBoost = Math.Round(1.2 + (clickStr / 100.0) * 3.8, 1);

            _activeProfile.MinCutoffX = cutoff;
            _activeProfile.MinCutoffY = cutoff;
            _activeProfile.MinCutoff = cutoff;
            _activeProfile.DeadzoneX = dz;
            _activeProfile.DeadzoneY = dz;
            _activeProfile.Beta = beta;
            _activeProfile.ClickSmoothingBoost = clickBoost;
            _activeProfile.RightClickSmoothingBoost = clickBoost;

            LoadProfileToControls();
        }

        private void LoadProfileToControls()
        {
            _isSuppressingUiEvents = true;
            StabilizerProfile p = _activeProfile;

            _cmbProfile.SelectedItem = p.Name;
            if (p.Mode == OutputMode.Aim3DInterception) _cmbMode.SelectedIndex = 2;
            else if (p.Mode == OutputMode.Aim3DRelative) _cmbMode.SelectedIndex = 1;
            else _cmbMode.SelectedIndex = 0;

            _chkAutoAdapt.Checked = p.RealTimeAutoAdapt;
            _chkWflc.Checked = p.AdaptiveNotchWflc;

            // Sync Basic sliders from profile
            double avgCutoff = 0.5 * (p.MinCutoffX + p.MinCutoffY);
            double basicStrength = Math.Max(10.0, Math.Min(100.0, Math.Round((10.0 + ((2.0 - avgCutoff) / 1.88) * 90.0) / 5.0) * 5.0));
            double basicResp = Math.Max(0.0, Math.Min(100.0, Math.Round((p.Beta / 0.04) * 100.0 / 5.0) * 5.0));
            double avgClick = 0.5 * (p.ClickSmoothingBoost + p.RightClickSmoothingBoost);
            double basicClick = Math.Max(10.0, Math.Min(100.0, Math.Round(((avgClick - 1.2) / 3.8) * 100.0 / 5.0) * 5.0));
            SetSlider(_tbBasicStrength, _numBasicStrength, basicStrength, 10.0, 5.0);
            SetSlider(_tbBasicResp, _numBasicResp, basicResp, 0.0, 5.0);
            SetSlider(_tbBasicClick, _numBasicClick, basicClick, 10.0, 5.0);

            // Sync Advanced sliders
            SetSlider(_tbMinCutoffX, _numMinCutoffX, p.MinCutoffX, 0.1, 0.05);
            SetSlider(_tbMinCutoffY, _numMinCutoffY, p.MinCutoffY, 0.1, 0.05);
            SetSlider(_tbBeta, _numBeta, p.Beta, 0.0, 0.002);
            SetSlider(_tbSlowPrecision, _numSlowPrecision, p.SlowPrecisionBoost, 1.0, 0.2);
            SetSlider(_tbCalmFloor, _numCalmFloor, p.CalmFloorStrength, 0.15, 0.05);
            SetSlider(_tbDzX, _numDzX, p.DeadzoneX, 0.0, 0.5);
            SetSlider(_tbDzY, _numDzY, p.DeadzoneY, 0.0, 0.5);
            SetSlider(_tbLeftClickBoost, _numLeftClickBoost, p.ClickSmoothingBoost, 1.0, 0.1);
            SetSlider(_tbRightClickBoost, _numRightClickBoost, p.RightClickSmoothingBoost, 1.0, 0.1);
            SetSlider(_tbClickDz, _numClickDz, p.ClickDeadzonePx, 0.0, 0.5);
            SetSlider(_tbClickFreeze, _numClickFreeze, p.ClickFreezeMs, 0.0, 10.0);
            SetSlider(_tbClickBreakout, _numClickBreakout, p.ClickBreakoutPx, 0.0, 0.5);
            SetSlider(_tbAimSens, _numAimSens, p.AimSensitivity, 0.2, 0.05);

            _isSuppressingUiEvents = false;
            _hook.SetProfile(p);
            _interceptionHook.SetProfile(p);
        }

        private static void SetSlider(TrackBar tb, NumericUpDown nud, double val, double min, double step)
        {
            decimal d = (decimal)val;
            if (d < nud.Minimum) d = nud.Minimum;
            if (d > nud.Maximum) d = nud.Maximum;
            nud.Value = d;
            int idx = (int)Math.Round(((double)d - min) / step);
            if (idx < tb.Minimum) idx = tb.Minimum;
            if (idx > tb.Maximum) idx = tb.Maximum;
            tb.Value = idx;
        }

        private void ApplyControlsToProfile()
        {
            if (_activeProfile == null) return;
            _activeProfile.MinCutoffX = (double)_numMinCutoffX.Value;
            _activeProfile.MinCutoffY = (double)_numMinCutoffY.Value;
            _activeProfile.MinCutoff = (_activeProfile.MinCutoffX + _activeProfile.MinCutoffY) / 2.0;
            _activeProfile.Beta = (double)_numBeta.Value;
            _activeProfile.SlowPrecisionBoost = (double)_numSlowPrecision.Value;
            _activeProfile.CalmFloorStrength = (double)_numCalmFloor.Value;
            _activeProfile.DeadzoneX = (double)_numDzX.Value;
            _activeProfile.DeadzoneY = (double)_numDzY.Value;
            _activeProfile.ClickSmoothingBoost = (double)_numLeftClickBoost.Value;
            _activeProfile.RightClickSmoothingBoost = (double)_numRightClickBoost.Value;
            _activeProfile.ClickDeadzonePx = (double)_numClickDz.Value;
            _activeProfile.ClickFreezeMs = (int)_numClickFreeze.Value;
            _activeProfile.ClickBreakoutPx = (double)_numClickBreakout.Value;
            _activeProfile.AimSensitivity = (double)_numAimSens.Value;
            _hook.SetProfile(_activeProfile);
            _interceptionHook.SetProfile(_activeProfile);
        }

        private void OnModeChanged(object sender, EventArgs e)
        {
            if (_isSuppressingUiEvents || _activeProfile == null) return;
            if (_cmbMode.SelectedIndex == 2) _activeProfile.Mode = OutputMode.Aim3DInterception;
            else if (_cmbMode.SelectedIndex == 1) _activeProfile.Mode = OutputMode.Aim3DRelative;
            else _activeProfile.Mode = OutputMode.DesktopAbsolute;
            _hook.SetProfile(_activeProfile);
            SyncActiveBackend();
        }

        private void OnProfileChanged(object sender, EventArgs e)
        {
            if (_isSuppressingUiEvents || _cmbProfile.SelectedItem == null) return;
            string name = _cmbProfile.SelectedItem.ToString();
            _settings.ActiveProfileName = name;
            _activeProfile = _settings.GetActiveProfile();
            LoadProfileToControls();
            SyncActiveBackend();
        }

        private void OnAutoCalibrateClick(object sender, EventArgs e)
        {
            if (_canvas.IsCalibrating)
            {
                _canvas.CancelAutoCalibration();
                _btnAutoCal.Text = Lang.T("Auto-Calibrar (6 pasos)", "Auto-Calibrate (6 steps)");
            }
            else
            {
                _btnAutoCal.Text = Lang.T("Cancelar", "Cancel");
                _canvas.StartAutoCalibration();
            }
        }

        private void OnCalibrationCompleted(object sender, CalibrationResultEventArgs e)
        {
            _btnAutoCal.Text = Lang.T("Auto-Calibrar (6 pasos)", "Auto-Calibrate (6 steps)");
            _activeProfile.MinCutoffX = e.RecommendedMinCutoffX;
            _activeProfile.MinCutoffY = e.RecommendedMinCutoffY;
            _activeProfile.MinCutoff = e.RecommendedMinCutoff;
            _activeProfile.Beta = e.RecommendedBeta;
            _activeProfile.DeadzoneX = e.RecommendedDeadzoneX;
            _activeProfile.DeadzoneY = e.RecommendedDeadzoneY;
            _activeProfile.ClickSmoothingBoost = e.RecommendedClickBoost;
            _activeProfile.RightClickSmoothingBoost = e.RecommendedRightClickBoost;
            _activeProfile.ClickDeadzonePx = e.RecommendedClickDeadzone;
            _activeProfile.ClickFreezeMs = e.RecommendedClickFreezeMs;
            _activeProfile.ClickBreakoutPx = e.RecommendedClickBreakout;
            LoadProfileToControls();
            SettingsStore.Save(_settingsPath, _settings);
        }

        private void OnUiTimerTick(object sender, EventArgs e)
        {
            TraceSample[] samples = _hook.DrainSamples();
            if (samples.Length > 0)
            {
                _canvas.AddScreenSamples(samples, _canvas.IsCalibrating);
                UpdateModelUiLabels();
            }
            else if (_canvas.IsCalibrating)
            {
                _canvas.TickAnimation();
            }
            _canvas.PruneExpired();
        }

        private void ToggleStabilizer()
        {
            _hook.Enabled = !_hook.Enabled;
            SyncActiveBackend();
            UpdateToggleVisuals();
            if (_settings.BeepOnToggle)
            {
                bool isOn = _hook.Enabled;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { Console.Beep(isOn ? 880 : 440, 90); }
                    catch { }
                });
            }
        }

        private void SyncActiveBackend()
        {
            if (_hook.Enabled && _activeProfile != null && _activeProfile.Mode == OutputMode.Aim3DInterception)
            {
                InterceptionStatus status = InterceptionHook.CheckAvailability();
                if (status == InterceptionStatus.Available && _interceptionHook.Start(_activeProfile))
                {
                    _hook.BypassOutput = true;
                    return;
                }

                _interceptionHook.Stop();
                _hook.BypassOutput = false;
                _hook.Enabled = false;
                UpdateToggleVisuals();
                ShowInterceptionSetupDialog(status);
            }
            else
            {
                _interceptionHook.Stop();
                _hook.BypassOutput = false;
            }
        }

        private void ShowInterceptionSetupDialog(InterceptionStatus status)
        {
            string reasonEs, reasonEn;
            if (status == InterceptionStatus.DllMissing)
            {
                reasonEs = "No se encontró 'interception.dll' junto al ejecutable.";
                reasonEn = "'interception.dll' was not found next to the executable.";
            }
            else if (status == InterceptionStatus.WrongArchitecture)
            {
                reasonEs = "'interception.dll' es de 32-bit; se necesita la versión x64 (64-bit).";
                reasonEn = "'interception.dll' is 32-bit; the x64 (64-bit) version is required.";
            }
            else if (status == InterceptionStatus.DriverNotInstalled)
            {
                reasonEs = "El driver de Interception no está instalado (o falta reiniciar Windows).";
                reasonEn = "The Interception driver is not installed (or Windows needs a reboot).";
            }
            else
            {
                reasonEs = "No se pudo inicializar el driver Interception.";
                reasonEn = "Could not initialize the Interception driver.";
            }

            string msg = Lang.T(
                reasonEs + "\n\nCómo activarlo para el modo Gaming (Offline / Raw Input):\n" +
                "1. Ejecutá 'Instalar_Driver_Gaming.bat' como Administrador.\n" +
                "2. Reiniciá Windows.\n" +
                "3. Asegurate de que 'interception.dll' esté en la misma carpeta que HandshakeStabilizer.exe.",
                reasonEn + "\n\nHow to enable it for Gaming mode (Offline / Raw Input):\n" +
                "1. Run 'Instalar_Driver_Gaming.bat' as Administrator.\n" +
                "2. Reboot Windows.\n" +
                "3. Make sure 'interception.dll' is in the same folder as HandshakeStabilizer.exe.");
            MessageBox.Show(this, msg, Lang.T("Driver Interception (Modo Gaming)", "Interception Driver (Gaming Mode)"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void UpdateToggleVisuals()
        {
            if (_hook.Enabled)
            {
                _btnToggle.Text = Lang.T("ESTABILIZADOR: ON", "STABILIZER: ON");
                _btnToggle.BackColor = Color.FromArgb(25, 155, 70);
                if (_trayToggleItem != null) _trayToggleItem.Text = Lang.T("Apagar Estabilizador", "Turn Stabilizer OFF");
                if (_trayIcon != null && _iconOn != null) _trayIcon.Icon = _iconOn;
                if (_trayIcon != null) _trayIcon.Text = "Handshake Stabilizer V3 (ON)";
            }
            else
            {
                _btnToggle.Text = Lang.T("ESTABILIZADOR: OFF", "STABILIZER: OFF");
                _btnToggle.BackColor = Color.FromArgb(75, 82, 92);
                if (_trayToggleItem != null) _trayToggleItem.Text = Lang.T("Encender Estabilizador", "Turn Stabilizer ON");
                if (_trayIcon != null && _iconOff != null) _trayIcon.Icon = _iconOff;
                if (_trayIcon != null) _trayIcon.Text = "Handshake Stabilizer V3 (OFF)";
            }
        }

        private void OnHotkeyButtonClick(object sender, EventArgs e)
        {
            _isListeningForHotkey = true;
            _btnHotkey.Text = Lang.T("Tocá una tecla...", "Press a key...");
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_isListeningForHotkey)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                _isListeningForHotkey = false;
                if (e.KeyCode != Keys.Escape)
                {
                    _settings.ToggleHotkeyVk = (int)e.KeyCode;
                    RegisterGlobalHotkey();
                    SettingsStore.Save(_settingsPath, _settings);
                }
                _btnHotkey.Text = FormatHotkeyText(_settings.ToggleHotkeyVk);
                return;
            }
            if (_canvas.IsCalibrating && e.KeyCode == Keys.Space)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                _canvas.SkipPrepCountdown();
                return;
            }
            base.OnKeyDown(e);
        }

        private static string FormatHotkeyText(int vk)
        {
            Keys k = (Keys)vk;
            return string.Format("{0}: {1}", Lang.T("Tecla", "Hotkey"), k.ToString());
        }

        private void RegisterGlobalHotkey()
        {
            if (!IsHandleCreated) return;
            MouseHook.UnregisterHotKey(Handle, HOTKEY_ID);
            MouseHook.RegisterHotKey(Handle, HOTKEY_ID, 0, (uint)_settings.ToggleHotkeyVk);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RegisterGlobalHotkey();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
            {
                ToggleStabilizer();
                return;
            }
            base.WndProc(ref m);
        }

        private void InitializeTray()
        {
            _iconOn = CreateStatusIcon(Color.FromArgb(25, 175, 75));
            _iconOff = CreateStatusIcon(Color.FromArgb(120, 125, 135));

            ContextMenuStrip menu = new ContextMenuStrip();
            _trayToggleItem = new ToolStripMenuItem("Toggle");
            _trayToggleItem.Click += delegate { ToggleStabilizer(); };

            _trayOpenItem = new ToolStripMenuItem("Open");
            _trayOpenItem.Click += delegate { RestoreFromTray(); };

            _trayUpdateItem = new ToolStripMenuItem("Check for Updates");
            _trayUpdateItem.Click += OnCheckUpdatesClick;

            _trayExitItem = new ToolStripMenuItem("Exit");
            _trayExitItem.Click += delegate
            {
                _allowExit = true;
                Close();
            };

            menu.Items.Add(_trayToggleItem);
            menu.Items.Add(_trayOpenItem);
            menu.Items.Add(_trayUpdateItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_trayExitItem);

            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = _iconOff;
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate { RestoreFromTray(); };
        }

        private static Icon CreateStatusIcon(Color c)
        {
            using (Bitmap bmp = new Bitmap(16, 16))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (Brush b = new SolidBrush(c))
                using (Pen p = new Pen(Color.White, 1.5f))
                {
                    g.FillEllipse(b, 2, 2, 12, 12);
                    g.DrawEllipse(p, 2, 2, 12, 12);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        private void HideToTray()
        {
            Hide();
            ShowInTaskbar = false;
        }

        private void RestoreFromTray()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private void OnCheckUpdatesClick(object sender, EventArgs e)
        {
            _btnUpdates.Enabled = false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateCheckResult res = UpdateChecker.CheckForUpdates();
                if (IsDisposed) return;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _btnUpdates.Enabled = true;
                        if (!res.Success)
                        {
                            MessageBox.Show(
                                this,
                                Lang.T("No se pudo verificar si hay actualizaciones (revisá tu conexión a internet).\n\nDetalle: ",
                                       "Could not check for updates (check your internet connection).\n\nDetail: ") + res.ErrorMessage,
                                Lang.T("Actualizaciones", "Updates"),
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Warning);
                            return;
                        }

                        if (res.UpdateAvailable)
                        {
                            DialogResult dr = MessageBox.Show(
                                this,
                                string.Format(
                                    Lang.T("¡Hay una nueva versión disponible ({0})! Tu versión actual es v{1}.\n\n¿Querés abrir la página de descargas en GitHub?",
                                           "A new version is available ({0})! Your current version is v{1}.\n\nOpen the GitHub Releases page now?"),
                                    res.LatestTag, UpdateChecker.CURRENT_VERSION),
                                Lang.T("Actualización disponible", "Update Available"),
                                MessageBoxButtons.YesNo,
                                MessageBoxIcon.Information);
                            if (dr == DialogResult.Yes)
                            {
                                try { Process.Start(res.ReleaseUrl); }
                                catch { }
                            }
                        }
                        else
                        {
                            MessageBox.Show(
                                this,
                                string.Format(
                                    Lang.T("Ya tenés la última versión (v{0}).", "You are already on the latest version (v{0})."),
                                    UpdateChecker.CURRENT_VERSION),
                                Lang.T("Actualizaciones", "Updates"),
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Information);
                        }
                    });
                }
                catch { }
            });
        }

        private void Show3DGameHelp()
        {
            string msg = Lang.T(
                "Consejos para Escritorio y Gaming (Offline / Un Jugador):\n\n" +
                "1. Escritorio y Apps: usá 'Escritorio y Apps' (Windows, diseño, juegos 2D/cursor).\n" +
                "2. Gaming 3D estándar: elegí 'Gaming 3D (Hook Windows)' y desactivá 'Raw Input' en el juego si existe.\n" +
                "3. Juegos 3D con Raw Input / DirectInput: elegí 'Gaming (Driver Interception)' " +
                "(requiere ejecutar 'Instalar_Driver_Gaming.bat' una vez y reiniciar Windows).\n" +
                "4. Usá la tecla rápida global (por defecto F8) para prender o apagar la estabilización dentro del juego.\n\n" +
                "AVISO ANTI-CHEAT: No usar en juegos multijugador online. Los anti-cheats pueden detectarlo como trampa y banear la cuenta bajo tu propia responsabilidad.",
                "Tips for Desktop & Gaming (Offline / Single-Player):\n\n" +
                "1. Desktop & Apps: use 'Desktop & Apps' for Windows, drawing, and 2D/cursor games.\n" +
                "2. Standard 3D Games: choose 'Gaming 3D (Windows Hook)' and disable 'Raw Input' in-game if available.\n" +
                "3. Raw Input / DirectInput 3D Games: choose 'Gaming (Interception Driver)' " +
                "(requires running 'Instalar_Driver_Gaming.bat' once and rebooting Windows).\n" +
                "4. Use the global Hotkey (default F8) to toggle stabilization ON/OFF inside the game.\n\n" +
                "ANTI-CHEAT NOTICE: Do not use in online multiplayer games. Anti-cheats may flag it as a cheat and ban your account at your own risk.");
            MessageBox.Show(this, msg, Lang.T("Ayuda Gaming (Offline)", "Gaming Help (Offline)"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowExit && e.CloseReason == CloseReason.UserClosing)
            {
                // Close normally and exit cleanly
            }
            if (_uiTimer != null) _uiTimer.Stop();
            if (_modelSaveTimer != null) _modelSaveTimer.Stop();
            MouseHook.UnregisterHotKey(Handle, HOTKEY_ID);
            _interceptionHook.Dispose();
            _hook.Dispose();
            SettingsStore.Save(_settingsPath, _settings);
            if (_modelDirty)
            {
                UserModelStore.Save(_userModelPath, _userModel);
                _modelDirty = false;
            }
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            base.OnFormClosing(e);
        }
    }
}
