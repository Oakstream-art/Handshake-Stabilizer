using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HandshakeStabilizer
{
    public struct TraceSample
    {
        public double RawScreenX;
        public double RawScreenY;
        public double OutScreenX;
        public double OutScreenY;
        public bool AnyButtonDown;
        public bool LeftDown;
        public bool RightDown;
        public double TimestampMs;
        public double TremorActivity;
        public double EffectiveStrength;
        public double FreqHzX;
        public double FreqHzY;
    }

    public sealed class MouseHook : IDisposable
    {
        private const int WH_MOUSE_LL = 14;
        private const int WM_MOUSEMOVE = 0x0200;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_LBUTTONUP = 0x0202;
        private const int WM_RBUTTONDOWN = 0x0204;
        private const int WM_RBUTTONUP = 0x0205;
        private const int WM_MBUTTONDOWN = 0x0207;
        private const int WM_MBUTTONUP = 0x0208;

        private const uint INPUT_MOUSE = 0;
        private const uint MOUSEEVENTF_MOVE = 0x0001;

        private static readonly IntPtr MAGIC_EXTRA_INFO = new IntPtr(0x48535442); // "HSTB"

        private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct INPUT
        {
            [FieldOffset(0)]
            public uint type;
            [FieldOffset(8)]
            public MOUSEINPUT mi;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly LowLevelMouseProc _proc;
        private IntPtr _hookId = IntPtr.Zero;

        private readonly TremorStabilizer _stabilizer;
        private readonly Stopwatch _clock;
        private readonly object _sampleLock = new object();
        private readonly Queue<TraceSample> _samples = new Queue<TraceSample>(512);

        private volatile bool _enabled;
        private volatile bool _bypassOutput;
        private volatile bool _simulateTremor;
        private StabilizerProfile _profile;

        private bool _leftDown;
        private bool _rightDown;
        private bool _middleDown;

        private double _lastTimestampMs;
        private double _lastClickMs;
        private double _shadowRawX;
        private double _shadowRawY;
        private double _prevSimOffsetX;
        private double _prevSimOffsetY;
        private bool _shadowInit;

        private LearnedUserModel _userModel;
        private Func<bool> _canLearn;
        private Action _onModelDirty;

        public void AttachUserModel(LearnedUserModel model, Func<bool> canLearn, Action onModelDirty)
        {
            _userModel = model;
            _canLearn = canLearn;
            _onModelDirty = onModelDirty;
            if (model != null)
            {
                _stabilizer.ApplyLearnedModelPriors(model);
            }
        }

        public MouseHook(StabilizerProfile initialProfile)
        {
            _proc = HookCallback;
            _stabilizer = new TremorStabilizer();
            _clock = Stopwatch.StartNew();
            _profile = initialProfile.Clone();
            _enabled = false;
            _lastTimestampMs = 0.0;
        }

        public bool Enabled
        {
            get { return _enabled; }
            set
            {
                if (_enabled != value)
                {
                    _enabled = value;
                    ResetState();
                }
            }
        }

        public bool BypassOutput
        {
            get { return _bypassOutput; }
            set { _bypassOutput = value; }
        }

        public bool SimulateTremor
        {
            get { return _simulateTremor; }
            set
            {
                if (_simulateTremor != value)
                {
                    _simulateTremor = value;
                    _prevSimOffsetX = 0.0;
                    _prevSimOffsetY = 0.0;
                }
            }
        }

        public bool AnyButtonDown
        {
            get { return _leftDown || _rightDown || _middleDown; }
        }

        public void SetProfile(StabilizerProfile profile)
        {
            if (profile == null) return;
            OutputMode prevMode = _profile != null ? _profile.Mode : profile.Mode;
            _profile = profile.Clone();
            if (prevMode != _profile.Mode)
            {
                ResetState();
            }
        }

        public void ResetState()
        {
            POINT pt;
            if (GetCursorPos(out pt))
            {
                _shadowRawX = pt.x;
                _shadowRawY = pt.y;
                _shadowInit = true;
                _stabilizer.Reset(pt.x, pt.y);
            }
            else
            {
                _shadowInit = false;
                _stabilizer.Reset(0.0, 0.0);
            }
        }

        public bool Install()
        {
            if (_hookId != IntPtr.Zero) return true;
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                IntPtr hMod = GetModuleHandle(curModule != null ? curModule.ModuleName : null);
                _hookId = SetWindowsHookEx(WH_MOUSE_LL, _proc, hMod, 0);
            }
            ResetState();
            return _hookId != IntPtr.Zero;
        }

        public void Uninstall()
        {
            if (_hookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookId);
                _hookId = IntPtr.Zero;
            }
        }

        public TraceSample[] DrainSamples()
        {
            lock (_sampleLock)
            {
                if (_samples.Count == 0) return new TraceSample[0];
                TraceSample[] arr = _samples.ToArray();
                _samples.Clear();
                return arr;
            }
        }

        private void EnqueueSample(TraceSample s)
        {
            lock (_sampleLock)
            {
                if (_samples.Count >= 512)
                {
                    _samples.Dequeue();
                }
                _samples.Enqueue(s);
            }
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                MSLLHOOKSTRUCT hookStruct = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));

                if (msg == WM_LBUTTONDOWN || msg == WM_LBUTTONUP ||
                    msg == WM_RBUTTONDOWN || msg == WM_RBUTTONUP ||
                    msg == WM_MBUTTONDOWN || msg == WM_MBUTTONUP)
                {
                    if (msg == WM_LBUTTONDOWN) _leftDown = true;
                    else if (msg == WM_LBUTTONUP) _leftDown = false;
                    else if (msg == WM_RBUTTONDOWN) _rightDown = true;
                    else if (msg == WM_RBUTTONUP) _rightDown = false;
                    else if (msg == WM_MBUTTONDOWN) _middleDown = true;
                    else if (msg == WM_MBUTTONUP) _middleDown = false;

                    double nowClick = _clock.Elapsed.TotalMilliseconds;
                    _lastClickMs = nowClick;
                    if (!_shadowInit)
                    {
                        _shadowRawX = hookStruct.pt.x;
                        _shadowRawY = hookStruct.pt.y;
                        _shadowInit = true;
                    }
                    _stabilizer.NotifyClickTransition(_shadowRawX, _shadowRawY, nowClick);
                    return CallNextHookEx(_hookId, nCode, wParam, lParam);
                }

                if (msg == WM_MOUSEMOVE)
                {
                    if (hookStruct.dwExtraInfo == MAGIC_EXTRA_INFO)
                    {
                        return CallNextHookEx(_hookId, nCode, wParam, lParam);
                    }

                    double nowMs = _clock.Elapsed.TotalMilliseconds;
                    double dtSec = _lastTimestampMs > 0.0 ? (nowMs - _lastTimestampMs) / 1000.0 : 0.008;
                    _lastTimestampMs = nowMs;

                    POINT curPos;
                    if (!GetCursorPos(out curPos))
                    {
                        curPos = hookStruct.pt;
                    }

                    double rawDx = hookStruct.pt.x - curPos.x;
                    double rawDy = hookStruct.pt.y - curPos.y;

                    bool btnDown = AnyButtonDown;
                    double simOffsetX = 0.0;
                    double simOffsetY = 0.0;
                    if (_simulateTremor)
                    {
                        double t = nowMs / 1000.0;
                        double scale = btnDown ? 2.2 : 1.0;
                        double clickImpulse = 0.0;
                        double sinceClick = nowMs - _lastClickMs;
                        if (sinceClick >= 0.0 && sinceClick < 140.0)
                        {
                            clickImpulse = 9.0 * (1.0 - sinceClick / 140.0);
                        }
                        simOffsetX = (7.5 * Math.Sin(2.0 * Math.PI * 7.4 * t) + 2.8 * Math.Sin(2.0 * Math.PI * 11.3 * t)) * scale + clickImpulse;
                        simOffsetY = (6.5 * Math.Cos(2.0 * Math.PI * 6.1 * t) + 2.5 * Math.Cos(2.0 * Math.PI * 9.7 * t)) * scale - clickImpulse * 0.7;

                        rawDx += (simOffsetX - _prevSimOffsetX);
                        rawDy += (simOffsetY - _prevSimOffsetY);
                        _prevSimOffsetX = simOffsetX;
                        _prevSimOffsetY = simOffsetY;
                    }

                    if (!_shadowInit || !_enabled)
                    {
                        _shadowRawX = hookStruct.pt.x + simOffsetX;
                        _shadowRawY = hookStruct.pt.y + simOffsetY;
                        _shadowInit = true;
                    }
                    else
                    {
                        _shadowRawX += rawDx;
                        _shadowRawY += rawDy;
                        Rectangle vs = SystemInformation.VirtualScreen;
                        if (_shadowRawX < vs.Left) _shadowRawX = vs.Left;
                        if (_shadowRawX > vs.Right - 1) _shadowRawX = vs.Right - 1;
                        if (_shadowRawY < vs.Top) _shadowRawY = vs.Top;
                        if (_shadowRawY > vs.Bottom - 1) _shadowRawY = vs.Bottom - 1;
                    }

                    StabilizerProfile p = _profile;

                    if (_enabled && !_bypassOutput)
                    {
                        if (p.Mode == OutputMode.DesktopAbsolute)
                        {
                            double outX, outY;
                            _stabilizer.ProcessAbsolute(_shadowRawX, _shadowRawY, dtSec, nowMs, _leftDown, _rightDown, _middleDown, p, out outX, out outY);

                            Rectangle vs = SystemInformation.VirtualScreen;
                            int targetX = (int)Math.Round(outX);
                            int targetY = (int)Math.Round(outY);
                            if (targetX < vs.Left) targetX = vs.Left;
                            if (targetX > vs.Right - 1) targetX = vs.Right - 1;
                            if (targetY < vs.Top) targetY = vs.Top;
                            if (targetY > vs.Bottom - 1) targetY = vs.Bottom - 1;

                            SetCursorPos(targetX, targetY);

                            AdaptiveTremorTelemetry tel = _stabilizer.LastTelemetry;
                            if (_userModel != null && _canLearn != null && _canLearn())
                            {
                                UserModelStore.UpdateOnline(_userModel, tel.BandRmsX, tel.BandRmsY, tel.FreqHzX, tel.FreqHzY, _leftDown, _rightDown, dtSec);
                                _stabilizer.ApplyLearnedModelPriors(_userModel);
                                if (_onModelDirty != null) _onModelDirty();
                            }

                            TraceSample sample = new TraceSample();
                            sample.RawScreenX = _shadowRawX;
                            sample.RawScreenY = _shadowRawY;
                            sample.OutScreenX = targetX;
                            sample.OutScreenY = targetY;
                            sample.AnyButtonDown = btnDown;
                            sample.LeftDown = _leftDown;
                            sample.RightDown = _rightDown;
                            sample.TimestampMs = nowMs;
                            sample.TremorActivity = tel.TremorActivity;
                            sample.EffectiveStrength = tel.EffectiveStrength;
                            sample.FreqHzX = tel.FreqHzX;
                            sample.FreqHzY = tel.FreqHzY;
                            EnqueueSample(sample);

                            return (IntPtr)1;
                        }
                        else
                        {
                            int emitDx, emitDy;
                            double outVirtX, outVirtY;
                            _stabilizer.ProcessRelative(rawDx, rawDy, dtSec, nowMs, _leftDown, _rightDown, _middleDown, p, out emitDx, out emitDy, out outVirtX, out outVirtY);

                            if (emitDx != 0 || emitDy != 0)
                            {
                                SendRelativeMove(emitDx, emitDy);
                            }

                            AdaptiveTremorTelemetry tel = _stabilizer.LastTelemetry;
                            if (_userModel != null && _canLearn != null && _canLearn())
                            {
                                UserModelStore.UpdateOnline(_userModel, tel.BandRmsX, tel.BandRmsY, tel.FreqHzX, tel.FreqHzY, _leftDown, _rightDown, dtSec);
                                _stabilizer.ApplyLearnedModelPriors(_userModel);
                                if (_onModelDirty != null) _onModelDirty();
                            }

                            TraceSample sample = new TraceSample();
                            sample.RawScreenX = _shadowRawX;
                            sample.RawScreenY = _shadowRawY;
                            sample.OutScreenX = curPos.x + emitDx;
                            sample.OutScreenY = curPos.y + emitDy;
                            sample.AnyButtonDown = btnDown;
                            sample.LeftDown = _leftDown;
                            sample.RightDown = _rightDown;
                            sample.TimestampMs = nowMs;
                            sample.TremorActivity = tel.TremorActivity;
                            sample.EffectiveStrength = tel.EffectiveStrength;
                            sample.FreqHzX = tel.FreqHzX;
                            sample.FreqHzY = tel.FreqHzY;
                            EnqueueSample(sample);

                            return (IntPtr)1;
                        }
                    }
                    else
                    {
                        // Preview mode: show Red/Blue raw + Green stabilized preview without modifying OS cursor
                        double outX, outY;
                        _stabilizer.ProcessAbsolute(_shadowRawX, _shadowRawY, dtSec, nowMs, _leftDown, _rightDown, _middleDown, p, out outX, out outY);

                        AdaptiveTremorTelemetry tel = _stabilizer.LastTelemetry;
                        TraceSample sample = new TraceSample();
                        sample.RawScreenX = _shadowRawX;
                        sample.RawScreenY = _shadowRawY;
                        sample.OutScreenX = outX;
                        sample.OutScreenY = outY;
                        sample.AnyButtonDown = btnDown;
                        sample.LeftDown = _leftDown;
                        sample.RightDown = _rightDown;
                        sample.TimestampMs = nowMs;
                        sample.TremorActivity = tel.TremorActivity;
                        sample.EffectiveStrength = tel.EffectiveStrength;
                        sample.FreqHzX = tel.FreqHzX;
                        sample.FreqHzY = tel.FreqHzY;
                        EnqueueSample(sample);
                    }
                }
            }

            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        private static void SendRelativeMove(int dx, int dy)
        {
            INPUT[] inputs = new INPUT[1];
            inputs[0].type = INPUT_MOUSE;
            inputs[0].mi.dx = dx;
            inputs[0].mi.dy = dy;
            inputs[0].mi.mouseData = 0;
            inputs[0].mi.dwFlags = MOUSEEVENTF_MOVE;
            inputs[0].mi.time = 0;
            inputs[0].mi.dwExtraInfo = MAGIC_EXTRA_INFO;
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        public void Dispose()
        {
            Uninstall();
        }
    }
}
