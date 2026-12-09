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
        private static readonly object StateLock = new object();
        private static volatile bool _escapeInterrupted = false;
        private static volatile bool _userIntervened = false;
        private static volatile bool _activeGuard = false;
        private static volatile bool _running = false;
        private static uint _hookThreadId = 0;
        private static Thread _hookThread = null;
        private static Action _onEscapeCallback = null;

        // Keep delegate references alive so GC never collects them while hooks are active
        private static Win32Native.LowLevelHookProc _kbdDelegate;
        private static Win32Native.LowLevelHookProc _mouseDelegate;
        private static IntPtr _kbdHook = IntPtr.Zero;
        private static IntPtr _mouseHook = IntPtr.Zero;

        public static bool IsEscapeInterrupted { get { return _escapeInterrupted; } }
        public static bool IsUserIntervened { get { return _userIntervened; } }

        public static void Start(Action onEscape)
        {
            lock (StateLock)
            {
                if (_running) return;
                _onEscapeCallback = onEscape;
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

        public static void SetActiveControl(bool active)
        {
            _activeGuard = active;
            if (!active)
            {
                _userIntervened = false;
            }
        }

        public static void ResetForNewTurn()
        {
            _escapeInterrupted = false;
            _userIntervened = false;
            _activeGuard = false;
        }

        public static void AcknowledgeObservation()
        {
            _userIntervened = false;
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
            if (_userIntervened)
            {
                throw new InvalidOperationException("user input was detected in this window; call get_window_state before continuing");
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
                            _escapeInterrupted = true;
                            _activeGuard = false;
                            Action cb = _onEscapeCallback;
                            if (cb != null)
                            {
                                ThreadPool.QueueUserWorkItem(delegate { try { cb(); } catch { } });
                            }
                        }
                        else
                        {
                            _userIntervened = true;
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
                    if (!isInjected)
                    {
                        _userIntervened = true;
                    }
                }
            }
            return Win32Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }
    }
}
