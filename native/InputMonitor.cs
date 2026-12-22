using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace AgyComputerUse
{
    internal sealed class EscapeInterruptedException : Exception
    {
        public const string CanonicalMessage =
            "Computer Use was stopped by the user with the physical Escape key. Stop your work, do not call further Computer Use tools in this turn, and send a final message noting that the user stopped Computer Use.";

        public EscapeInterruptedException() : base(CanonicalMessage) { }
    }

    internal static class InputMonitor
    {
        private const int MouseYieldThresholdPx = 28;
        private const long AiMoveGraceMs = 160;

        private static readonly object StateLock = new object();
        private static volatile bool _escapeInterrupted = false;
        private static volatile bool _userIntervened = false;
        private static volatile string _userIntervenedReason = null;
        private static volatile bool _activeGuard = false;
        private static volatile bool _running = false;
        private static volatile bool _mouseYieldEnabled = ReadDefaultMouseYield();
        private static uint _hookThreadId = 0;
        private static Thread _hookThread = null;
        private static Action _onEscapeCallback = null;
        private static Action<string> _onUserIntervenedCallback = null;

        // Pointer tracking for user-first mouse yield
        private static int _aiMovingDepth = 0;
        private static volatile bool _dockDragging = false;
        private static volatile int _lastAiCursorX = int.MinValue;
        private static volatile int _lastAiCursorY = int.MinValue;
        private static long _lastAiMoveTimestamp = 0;
        private static volatile int _anchorX = int.MinValue;
        private static volatile int _anchorY = int.MinValue;

        // Cached FloatingDockWindow physical bounds for lock-free O(1) hook hit-testing
        private static volatile bool _dockRectValid = false;
        private static volatile int _dockLeft = 0;
        private static volatile int _dockTop = 0;
        private static volatile int _dockRight = 0;
        private static volatile int _dockBottom = 0;

        // Keep delegate references alive so GC never collects them while hooks are active
        private static Win32Native.LowLevelHookProc _kbdDelegate;
        private static Win32Native.LowLevelHookProc _mouseDelegate;
        private static IntPtr _kbdHook = IntPtr.Zero;
        private static IntPtr _mouseHook = IntPtr.Zero;

        public static bool IsEscapeInterrupted { get { return _escapeInterrupted; } }
        public static bool IsUserIntervened { get { return _userIntervened; } }
        public static string UserIntervenedReason { get { return _userIntervenedReason; } }
        public static bool IsMouseYieldEnabled { get { return _mouseYieldEnabled; } }

        private static bool ReadDefaultMouseYield()
        {
            string raw = Environment.GetEnvironmentVariable("AGY_CUA_MOUSE_YIELD");
            if (string.IsNullOrEmpty(raw)) return true;
            string s = raw.Trim().ToLowerInvariant();
            return !(s == "0" || s == "false" || s == "off");
        }

        public static void Start(Action onEscape)
        {
            Start(onEscape, null);
        }

        public static void Start(Action onEscape, Action<string> onUserIntervened)
        {
            lock (StateLock)
            {
                if (_running) return;
                _onEscapeCallback = onEscape;
                _onUserIntervenedCallback = onUserIntervened;
                _running = true;
                ManualResetEventSlim ready = new ManualResetEventSlim(false);
                _hookThread = new Thread(delegate() { HookLoop(ready); });
                _hookThread.IsBackground = true;
                _hookThread.Name = "AgyInputMonitorHookThread";
                _hookThread.Start();
                ready.Wait(3000);
            }
        }

        public static void Stop()
        {
            lock (StateLock)
            {
                if (!_running) return;
                _running = false;
                if (_hookThreadId != 0)
                {
                    Win32Native.PostThreadMessageW(_hookThreadId, 0x0012, IntPtr.Zero, IntPtr.Zero); // WM_QUIT
                }
            }
        }

        public static void SetMouseYieldEnabled(bool enabled)
        {
            _mouseYieldEnabled = enabled;
            if (!enabled && string.Equals(_userIntervenedReason, "person_moved_the_pointer", StringComparison.Ordinal))
            {
                _userIntervened = false;
                _userIntervenedReason = null;
            }
            ResetMouseAnchorToCurrent();
        }

        public static void SetDockBounds(bool visible, int left, int top, int right, int bottom)
        {
            _dockLeft = left;
            _dockTop = top;
            _dockRight = right;
            _dockBottom = bottom;
            _dockRectValid = visible && right > left && bottom > top;
        }

        public static void SetDockDragging(bool dragging)
        {
            _dockDragging = dragging;
            if (!dragging)
            {
                ResetMouseAnchorToCurrent();
            }
        }

        public static void TriggerUserStop()
        {
            _escapeInterrupted = true;
            _activeGuard = false;
            Action cb = _onEscapeCallback;
            if (cb != null)
            {
                ThreadPool.QueueUserWorkItem(delegate { try { cb(); } catch { } });
            }
        }

        public static void SetActiveControl(bool active)
        {
            bool wasActive = _activeGuard;
            _activeGuard = active;
            if (!active)
            {
                _userIntervened = false;
                _userIntervenedReason = null;
                _lastAiCursorX = int.MinValue;
                _lastAiCursorY = int.MinValue;
                _anchorX = int.MinValue;
                _anchorY = int.MinValue;
            }
            else if (!wasActive)
            {
                ResetMouseAnchorToCurrent();
            }
        }

        public static void ResetForNewTurn()
        {
            _escapeInterrupted = false;
            _userIntervened = false;
            _userIntervenedReason = null;
            _activeGuard = false;
            _lastAiCursorX = int.MinValue;
            _lastAiCursorY = int.MinValue;
            _anchorX = int.MinValue;
            _anchorY = int.MinValue;
            Interlocked.Exchange(ref _lastAiMoveTimestamp, 0);
        }

        public static void AcknowledgeObservation()
        {
            _userIntervened = false;
            _userIntervenedReason = null;
            _lastAiCursorX = int.MinValue;
            _lastAiCursorY = int.MinValue;
            ResetMouseAnchorToCurrent();
        }

        public static void BeginAiMouseMove()
        {
            Interlocked.Increment(ref _aiMovingDepth);
            Interlocked.Exchange(ref _lastAiMoveTimestamp, Stopwatch.GetTimestamp());
        }

        public static void EndAiMouseMove(int screenX, int screenY)
        {
            _lastAiCursorX = screenX;
            _lastAiCursorY = screenY;
            _anchorX = screenX;
            _anchorY = screenY;
            Interlocked.Exchange(ref _lastAiMoveTimestamp, Stopwatch.GetTimestamp());
            int depth = Interlocked.Decrement(ref _aiMovingDepth);
            if (depth < 0) Interlocked.Exchange(ref _aiMovingDepth, 0);
        }

        public static void ThrowIfStopped()
        {
            if (_escapeInterrupted)
            {
                throw new EscapeInterruptedException();
            }
        }

        public static void ThrowIfUserIntervened()
        {
            ThrowIfStopped();

            // Pre-action pointer drift check (guards against mouse moves between commands)
            if (!_userIntervened &&
                _mouseYieldEnabled &&
                _activeGuard &&
                _lastAiCursorX != int.MinValue &&
                ElapsedMs(Interlocked.Read(ref _lastAiMoveTimestamp)) >= AiMoveGraceMs)
            {
                Win32Native.POINT pt;
                if (Win32Native.GetCursorPos(out pt) && !IsPointInDock(pt.X, pt.Y))
                {
                    long dx = (long)pt.X - _lastAiCursorX;
                    long dy = (long)pt.Y - _lastAiCursorY;
                    if (dx * dx + dy * dy >= (long)MouseYieldThresholdPx * MouseYieldThresholdPx)
                    {
                        MarkUserIntervened("person_moved_the_pointer");
                    }
                }
            }

            if (_userIntervened)
            {
                if (string.Equals(_userIntervenedReason, "person_moved_the_pointer", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        "The pointer is not where Antigravity left it (person_moved_the_pointer). The user moved the mouse; call get_window_state or desktop_get_screenshot before trying again.");
                }
                throw new InvalidOperationException("user input was detected in this window; call get_window_state before continuing");
            }
        }

        private static void ResetMouseAnchorToCurrent()
        {
            Win32Native.POINT pt;
            if (Win32Native.GetCursorPos(out pt))
            {
                _anchorX = pt.X;
                _anchorY = pt.Y;
            }
            else
            {
                _anchorX = int.MinValue;
                _anchorY = int.MinValue;
            }
        }

        private static bool IsPointInDock(int x, int y)
        {
            if (!_dockRectValid) return false;
            return x >= _dockLeft && x <= _dockRight && y >= _dockTop && y <= _dockBottom;
        }

        private static long ElapsedMs(long sinceTimestamp)
        {
            if (sinceTimestamp <= 0) return long.MaxValue;
            long delta = Stopwatch.GetTimestamp() - sinceTimestamp;
            if (delta < 0) return 0;
            return (long)((delta * 1000.0) / Stopwatch.Frequency);
        }

        private static void MarkUserIntervened(string reason)
        {
            bool first = !_userIntervened;
            _userIntervened = true;
            if (string.IsNullOrEmpty(_userIntervenedReason) ||
                string.Equals(reason, "user_input", StringComparison.Ordinal))
            {
                _userIntervenedReason = reason;
            }
            if (first)
            {
                Action<string> cb = _onUserIntervenedCallback;
                if (cb != null)
                {
                    string capturedReason = _userIntervenedReason;
                    ThreadPool.QueueUserWorkItem(delegate { try { cb(capturedReason); } catch { } });
                }
            }
        }

        private static void HookLoop(ManualResetEventSlim ready)
        {
            _hookThreadId = Win32Native.GetCurrentThreadId();
            _kbdDelegate = KeyboardHookCallback;
            _mouseDelegate = MouseHookCallback;

            IntPtr hMod = Win32Native.GetModuleHandleW(null);
            _kbdHook = Win32Native.SetWindowsHookExW(Win32Native.WH_KEYBOARD_LL, _kbdDelegate, hMod, 0);
            _mouseHook = Win32Native.SetWindowsHookExW(Win32Native.WH_MOUSE_LL, _mouseDelegate, hMod, 0);
            ready.Set();

            Win32Native.MSG msg;
            while (_running && Win32Native.GetMessageW(out msg, IntPtr.Zero, 0, 0) > 0)
            {
                Win32Native.TranslateMessage(ref msg);
                Win32Native.DispatchMessageW(ref msg);
            }

            if (_kbdHook != IntPtr.Zero)
            {
                Win32Native.UnhookWindowsHookEx(_kbdHook);
                _kbdHook = IntPtr.Zero;
            }
            if (_mouseHook != IntPtr.Zero)
            {
                Win32Native.UnhookWindowsHookEx(_mouseHook);
                _mouseHook = IntPtr.Zero;
            }
        }

        private static IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && _activeGuard)
            {
                int msg = wParam.ToInt32();
                if (msg == Win32Native.WM_KEYDOWN || msg == Win32Native.WM_SYSKEYDOWN)
                {
                    Win32Native.KBDLLHOOKSTRUCT info = (Win32Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Win32Native.KBDLLHOOKSTRUCT));
                    bool isInjected = (info.flags & Win32Native.LLKHF_INJECTED) != 0;
                    if (!isInjected)
                    {
                        if (info.vkCode == Win32Native.VK_ESCAPE)
                        {
                            TriggerUserStop();
                        }
                        else
                        {
                            MarkUserIntervened("user_input");
                        }
                    }
                }
            }
            return Win32Native.CallNextHookEx(_kbdHook, nCode, wParam, lParam);
        }

        private static IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && _activeGuard)
            {
                int msg = wParam.ToInt32();
                if (msg == Win32Native.WM_LBUTTONDOWN ||
                    msg == Win32Native.WM_RBUTTONDOWN ||
                    msg == Win32Native.WM_MBUTTONDOWN ||
                    msg == Win32Native.WM_MOUSEWHEEL ||
                    msg == Win32Native.WM_MOUSEHWHEEL)
                {
                    Win32Native.MSLLHOOKSTRUCT info = (Win32Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Win32Native.MSLLHOOKSTRUCT));
                    bool isInjected = (info.flags & Win32Native.LLMHF_INJECTED) != 0;
                    if (!isInjected && !_dockDragging && !IsPointInDock(info.pt.X, info.pt.Y))
                    {
                        MarkUserIntervened("user_input");
                    }
                }
                else if (msg == Win32Native.WM_MOUSEMOVE && _mouseYieldEnabled && !_dockDragging && Volatile.Read(ref _aiMovingDepth) <= 0)
                {
                    Win32Native.MSLLHOOKSTRUCT info = (Win32Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Win32Native.MSLLHOOKSTRUCT));
                    bool isInjected = (info.flags & Win32Native.LLMHF_INJECTED) != 0;
                    if (!isInjected &&
                        !IsPointInDock(info.pt.X, info.pt.Y) &&
                        ElapsedMs(Interlocked.Read(ref _lastAiMoveTimestamp)) >= AiMoveGraceMs)
                    {
                        int ax = _anchorX;
                        int ay = _anchorY;
                        if (ax == int.MinValue || ay == int.MinValue)
                        {
                            _anchorX = info.pt.X;
                            _anchorY = info.pt.Y;
                        }
                        else
                        {
                            long dx = (long)info.pt.X - ax;
                            long dy = (long)info.pt.Y - ay;
                            if (dx * dx + dy * dy >= (long)MouseYieldThresholdPx * MouseYieldThresholdPx)
                            {
                                MarkUserIntervened("person_moved_the_pointer");
                            }
                        }
                    }
                }
            }
            return Win32Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }
    }
}
