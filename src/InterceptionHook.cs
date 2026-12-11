using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace HandshakeStabilizer
{
    public enum InterceptionStatus
    {
        Available = 0,
        DllMissing = 1,
        WrongArchitecture = 2,
        DriverNotInstalled = 3,
        Error = 4
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct InterceptionMouseStroke
    {
        public ushort State;
        public ushort Flags;
        public short Rolling;
        public int X;
        public int Y;
        public uint Information;
    }

    public sealed class InterceptionHook : IDisposable
    {
        private const ushort INTERCEPTION_FILTER_MOUSE_ALL = 0xFFFF;
        private const ushort MOUSE_MOVE_ABSOLUTE = 0x001;

        private const ushort MOUSE_LEFT_BUTTON_DOWN = 0x001;
        private const ushort MOUSE_LEFT_BUTTON_UP = 0x002;
        private const ushort MOUSE_RIGHT_BUTTON_DOWN = 0x004;
        private const ushort MOUSE_RIGHT_BUTTON_UP = 0x008;
        private const ushort MOUSE_MIDDLE_BUTTON_DOWN = 0x010;
        private const ushort MOUSE_MIDDLE_BUTTON_UP = 0x020;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int InterceptionPredicate(int device);

        [DllImport("interception.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr interception_create_context();

        [DllImport("interception.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern void interception_destroy_context(IntPtr context);

        [DllImport("interception.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern void interception_set_filter(IntPtr context, InterceptionPredicate predicate, ushort filter);

        [DllImport("interception.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int interception_wait_with_timeout(IntPtr context, uint milliseconds);

        [DllImport("interception.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int interception_receive(IntPtr context, int device, ref InterceptionMouseStroke stroke, uint nstroke);

        [DllImport("interception.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int interception_send(IntPtr context, int device, ref InterceptionMouseStroke stroke, uint nstroke);

        private readonly InterceptionPredicate _mousePredicate;
        private readonly TremorStabilizer _stabilizer;
        private readonly Stopwatch _clock;
        private readonly object _stateLock = new object();

        private StabilizerProfile _profile;
        private Thread _worker;
        private volatile bool _running;
        private IntPtr _context = IntPtr.Zero;

        private bool _leftDown;
        private bool _rightDown;
        private bool _middleDown;
        private double _lastTimestampMs;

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

        public InterceptionHook()
        {
            _mousePredicate = IsMouseDevice;
            _stabilizer = new TremorStabilizer();
            _clock = Stopwatch.StartNew();
            _profile = new StabilizerProfile();
        }

        private static int IsMouseDevice(int device)
        {
            return (device >= 11 && device <= 20) ? 1 : 0;
        }

        public bool IsRunning
        {
            get { return _running; }
        }

        public static InterceptionStatus CheckAvailability()
        {
            try
            {
                IntPtr ctx = interception_create_context();
                if (ctx == IntPtr.Zero)
                {
                    return InterceptionStatus.DriverNotInstalled;
                }
                interception_destroy_context(ctx);
                return InterceptionStatus.Available;
            }
            catch (DllNotFoundException)
            {
                return InterceptionStatus.DllMissing;
            }
            catch (BadImageFormatException)
            {
                return InterceptionStatus.WrongArchitecture;
            }
            catch
            {
                return InterceptionStatus.Error;
            }
        }

        public void SetProfile(StabilizerProfile profile)
        {
            if (profile == null) return;
            lock (_stateLock)
            {
                _profile = profile.Clone();
            }
        }

        public bool Start(StabilizerProfile profile)
        {
            if (_running)
            {
                SetProfile(profile);
                return true;
            }

            if (CheckAvailability() != InterceptionStatus.Available)
            {
                return false;
            }

            SetProfile(profile);
            _leftDown = false;
            _rightDown = false;
            _middleDown = false;
            _lastTimestampMs = 0.0;
            _stabilizer.Reset(0.0, 0.0);

            _context = interception_create_context();
            if (_context == IntPtr.Zero)
            {
                return false;
            }

            interception_set_filter(_context, _mousePredicate, INTERCEPTION_FILTER_MOUSE_ALL);
            _running = true;
            _worker = new Thread(WorkerLoop);
            _worker.IsBackground = true;
            _worker.Priority = ThreadPriority.AboveNormal;
            _worker.Start();
            return true;
        }

        public void Stop()
        {
            if (!_running && _context == IntPtr.Zero) return;
            _running = false;
            if (_worker != null && _worker.IsAlive)
            {
                _worker.Join(300);
            }
            _worker = null;
            if (_context != IntPtr.Zero)
            {
                try { interception_destroy_context(_context); }
                catch { }
                _context = IntPtr.Zero;
            }
        }

        private void WorkerLoop()
        {
            InterceptionMouseStroke stroke = new InterceptionMouseStroke();
            while (_running && _context != IntPtr.Zero)
            {
                int device = interception_wait_with_timeout(_context, 50);
                if (device <= 0) continue;

                while (_running && interception_receive(_context, device, ref stroke, 1) > 0)
                {
                    double nowMs = _clock.Elapsed.TotalMilliseconds;
                    bool clickChanged = false;

                    if ((stroke.State & MOUSE_LEFT_BUTTON_DOWN) != 0) { _leftDown = true; clickChanged = true; }
                    if ((stroke.State & MOUSE_LEFT_BUTTON_UP) != 0) { _leftDown = false; clickChanged = true; }
                    if ((stroke.State & MOUSE_RIGHT_BUTTON_DOWN) != 0) { _rightDown = true; clickChanged = true; }
                    if ((stroke.State & MOUSE_RIGHT_BUTTON_UP) != 0) { _rightDown = false; clickChanged = true; }
                    if ((stroke.State & MOUSE_MIDDLE_BUTTON_DOWN) != 0) { _middleDown = true; clickChanged = true; }
                    if ((stroke.State & MOUSE_MIDDLE_BUTTON_UP) != 0) { _middleDown = false; clickChanged = true; }

                    if (clickChanged)
                    {
                        _stabilizer.NotifyClickTransition(0.0, 0.0, nowMs);
                    }

                    bool isAbsolute = (stroke.Flags & MOUSE_MOVE_ABSOLUTE) != 0;
                    if (!isAbsolute && (stroke.X != 0 || stroke.Y != 0))
                    {
                        double dtSec = _lastTimestampMs > 0.0 ? (nowMs - _lastTimestampMs) / 1000.0 : 0.008;
                        _lastTimestampMs = nowMs;

                        StabilizerProfile p;
                        lock (_stateLock)
                        {
                            p = _profile;
                        }

                        int emitDx, emitDy;
                        double vx, vy;
                        int rawX = stroke.X;
                        int rawY = stroke.Y;
                        _stabilizer.ProcessRelative(
                            rawX, rawY, dtSec, nowMs,
                            _leftDown, _rightDown, _middleDown, p,
                            out emitDx, out emitDy, out vx, out vy);

                        if (_userModel != null && _canLearn != null && _canLearn())
                        {
                            AdaptiveTremorTelemetry tel = _stabilizer.LastTelemetry;
                            UserModelStore.UpdateOnline(_userModel, tel.BandRmsX, tel.BandRmsY, tel.FreqHzX, tel.FreqHzY, _leftDown, _rightDown, dtSec);
                            _stabilizer.ApplyLearnedModelPriors(_userModel);
                            if (_onModelDirty != null) _onModelDirty();
                        }

                        stroke.X = emitDx;
                        stroke.Y = emitDy;
                    }

                    // Always forward buttons/wheel; skip sending pure-zeroed tremor moves
                    if (stroke.State != 0 || stroke.Rolling != 0 || stroke.X != 0 || stroke.Y != 0 || isAbsolute)
                    {
                        interception_send(_context, device, ref stroke, 1);
                    }
                }
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
