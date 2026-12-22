using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace AgyComputerUse
{
    internal static class InputEngine
    {
        private static readonly HashSet<string> BlockedMetaKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "meta", "meta_l", "meta_r", "super", "super_l", "super_r",
            "win", "lwin", "rwin", "windows", "cmd", "command", "os"
        };

        private static readonly Dictionary<string, ushort> KeyMap = BuildKeyMap();

        private static Dictionary<string, ushort> BuildKeyMap()
        {
            Dictionary<string, ushort> m = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase);
            // Modifiers
            m["control"] = 0x11; m["ctrl"] = 0x11; m["control_l"] = 0xA2; m["ctrl_l"] = 0xA2; m["control_r"] = 0xA3; m["ctrl_r"] = 0xA3;
            m["shift"] = 0x10; m["shift_l"] = 0xA0; m["shift_r"] = 0xA1;
            m["alt"] = 0x12; m["alt_l"] = 0xA4; m["alt_r"] = 0xA5; m["option"] = 0x12;
            // Navigation & editing
            m["return"] = 0x0D; m["enter"] = 0x0D; m["kp_enter"] = 0x0D; m["numpad_enter"] = 0x0D;
            m["tab"] = 0x09; m["iso_left_tab"] = 0x09;
            m["space"] = 0x20;
            m["backspace"] = 0x08; m["back"] = 0x08;
            m["escape"] = 0x1B; m["esc"] = 0x1B;
            m["delete"] = 0x2E; m["del"] = 0x2E;
            m["insert"] = 0x2D; m["ins"] = 0x2D;
            m["home"] = 0x24; m["end"] = 0x23;
            m["page_up"] = 0x21; m["pageup"] = 0x21; m["prior"] = 0x21;
            m["page_down"] = 0x22; m["pagedown"] = 0x22; m["next"] = 0x22;
            m["left"] = 0x25; m["arrowleft"] = 0x25;
            m["up"] = 0x26; m["arrowup"] = 0x26;
            m["right"] = 0x27; m["arrowright"] = 0x27;
            m["down"] = 0x28; m["arrowdown"] = 0x28;
            m["caps_lock"] = 0x14; m["capslock"] = 0x14;
            m["num_lock"] = 0x90; m["numlock"] = 0x90;
            m["print"] = 0x2C; m["printscreen"] = 0x2C;
            m["pause"] = 0x13;
            // Punctuation aliases (X11 keysyms)
            m["period"] = 0xBE; m["greater"] = 0xBE; m["."] = 0xBE;
            m["comma"] = 0xBC; m["less"] = 0xBC; m[","] = 0xBC;
            m["slash"] = 0xBF; m["question"] = 0xBF; m["/"] = 0xBF;
            m["semicolon"] = 0xBA; m["colon"] = 0xBA; m[";"] = 0xBA;
            m["apostrophe"] = 0xDE; m["quotedbl"] = 0xDE; m["'"] = 0xDE;
            m["bracketleft"] = 0xDB; m["braceleft"] = 0xDB; m["["] = 0xDB;
            m["bracketright"] = 0xDD; m["braceright"] = 0xDD; m["]"] = 0xDD;
            m["backslash"] = 0xDC; m["bar"] = 0xDC; m["\\"] = 0xDC;
            m["minus"] = 0xBD; m["underscore"] = 0xBD; m["-"] = 0xBD;
            m["equal"] = 0xBB; m["plus"] = 0xBB; m["="] = 0xBB;
            m["grave"] = 0xC0; m["asciitilde"] = 0xC0; m["`"] = 0xC0;
            // Numpad
            for (int d = 0; d <= 9; d++)
            {
                m["kp_" + d] = (ushort)(0x60 + d);
                m["numpad_" + d] = (ushort)(0x60 + d);
            }
            m["kp_multiply"] = 0x6A; m["numpad_multiply"] = 0x6A;
            m["kp_add"] = 0x6B; m["numpad_add"] = 0x6B;
            m["kp_subtract"] = 0x6D; m["numpad_subtract"] = 0x6D;
            m["kp_decimal"] = 0x6E; m["numpad_decimal"] = 0x6E;
            m["kp_divide"] = 0x6F; m["numpad_divide"] = 0x6F;
            // Function keys F1..F24
            for (int f = 1; f <= 24; f++)
            {
                m["f" + f] = (ushort)(0x70 + (f - 1));
            }
            return m;
        }

        private static bool IsExtendedKey(ushort vk)
        {
            return vk == 0x21 || vk == 0x22 || vk == 0x23 || vk == 0x24 ||
                   vk == 0x25 || vk == 0x26 || vk == 0x27 || vk == 0x28 ||
                   vk == 0x2D || vk == 0x2E || vk == 0xA3 || vk == 0xA5 || vk == 0x6F;
        }

        public static void MoveScreen(int screenX, int screenY, OverlayController overlay)
        {
            InputMonitor.ThrowIfUserIntervened();
            if (overlay != null)
            {
                overlay.AnimateCursorTo(screenX, screenY, false);
            }
            InputMonitor.ThrowIfUserIntervened();
            SendMouseAbsoluteMove(screenX, screenY);
        }

        public static void ClickScreen(int screenX, int screenY, string mouseButton, int clickCount, OverlayController overlay)
        {
            int count = Math.Max(1, clickCount);
            string btn = (mouseButton ?? "left").Trim().ToLowerInvariant();
            uint downFlag = Win32Native.MOUSEEVENTF_LEFTDOWN;
            uint upFlag = Win32Native.MOUSEEVENTF_LEFTUP;

            if (btn == "right" || btn == "r")
            {
                if (count > 1) throw new ArgumentException("right double click is not supported");
                downFlag = Win32Native.MOUSEEVENTF_RIGHTDOWN;
                upFlag = Win32Native.MOUSEEVENTF_RIGHTUP;
            }
            else if (btn == "middle" || btn == "m")
            {
                downFlag = Win32Native.MOUSEEVENTF_MIDDLEDOWN;
                upFlag = Win32Native.MOUSEEVENTF_MIDDLEUP;
            }

            InputMonitor.ThrowIfUserIntervened();
            if (overlay != null)
            {
                overlay.AnimateCursorTo(screenX, screenY, true);
            }
            InputMonitor.ThrowIfUserIntervened();

            bool passThrough = overlay != null && overlay.BeginDockPassThroughIfCovering(screenX, screenY);
            try
            {
                SendMouseAbsoluteMove(screenX, screenY);
                Thread.Sleep(25);

                for (int i = 0; i < count; i++)
                {
                    InputMonitor.ThrowIfUserIntervened();
                    SendMouseButton(downFlag);
                    Thread.Sleep(28);
                    SendMouseButton(upFlag);
                    if (i + 1 < count) Thread.Sleep(45);
                }
            }
            finally
            {
                if (passThrough) overlay.EndDockPassThrough();
            }
        }

        public static void MouseDownScreen(int screenX, int screenY, OverlayController overlay)
        {
            InputMonitor.ThrowIfUserIntervened();
            if (overlay != null) overlay.AnimateCursorTo(screenX, screenY, true);
            InputMonitor.ThrowIfUserIntervened();
            bool passThrough = overlay != null && overlay.BeginDockPassThroughIfCovering(screenX, screenY);
            try
            {
                SendMouseAbsoluteMove(screenX, screenY);
                Thread.Sleep(20);
                SendMouseButton(Win32Native.MOUSEEVENTF_LEFTDOWN);
            }
            finally
            {
                if (passThrough) overlay.EndDockPassThrough();
            }
        }

        public static void MouseUpScreen()
        {
            SendMouseButton(Win32Native.MOUSEEVENTF_LEFTUP);
        }

        public static void DragScreen(int fromX, int fromY, int toX, int toY, OverlayController overlay)
        {
            InputMonitor.ThrowIfUserIntervened();
            if (overlay != null) overlay.AnimateCursorTo(fromX, fromY, true);
            InputMonitor.ThrowIfUserIntervened();

            bool passThrough = overlay != null &&
                (overlay.BeginDockPassThroughIfCovering(fromX, fromY) ||
                 overlay.BeginDockPassThroughIfCovering(toX, toY));
            try
            {
                SendMouseAbsoluteMove(fromX, fromY);
                Thread.Sleep(30);
                SendMouseButton(Win32Native.MOUSEEVENTF_LEFTDOWN);
                Thread.Sleep(40);

                int steps = 16;
                for (int i = 1; i <= steps; i++)
                {
                    InputMonitor.ThrowIfUserIntervened();
                    double t = (double)i / (double)steps;
                    double eased = t < 0.5 ? 2.0 * t * t : 1.0 - Math.Pow(-2.0 * t + 2.0, 2.0) / 2.0;
                    int x = (int)Math.Round(fromX + (toX - fromX) * eased);
                    int y = (int)Math.Round(fromY + (toY - fromY) * eased);
                    SendMouseAbsoluteMove(x, y);
                    if (overlay != null) overlay.SetCursorImmediate(x, y);
                    Thread.Sleep(14);
                }

                SendMouseButton(Win32Native.MOUSEEVENTF_LEFTUP);
                Thread.Sleep(25);
            }
            finally
            {
                if (passThrough) overlay.EndDockPassThrough();
            }
        }

        public static void ScrollScreen(int screenX, int screenY, int scrollX, int scrollY, OverlayController overlay)
        {
            InputMonitor.ThrowIfUserIntervened();
            if (overlay != null) overlay.AnimateCursorTo(screenX, screenY, false);
            InputMonitor.ThrowIfUserIntervened();

            bool passThrough = overlay != null && overlay.BeginDockPassThroughIfCovering(screenX, screenY);
            try
            {
                SendMouseAbsoluteMove(screenX, screenY);
                Thread.Sleep(25);

                // Note: Sky convention: positive scrollY scrolls DOWN -> Windows WHEEL delta is negative
                if (scrollY != 0)
                {
                    int wheelDelta = -(int)Math.Round(scrollY * 1.2);
                    SendMouseWheel(Win32Native.MOUSEEVENTF_WHEEL, wheelDelta);
                }
                if (scrollX != 0)
                {
                    int hDelta = (int)Math.Round(scrollX * 1.2);
                    SendMouseWheel(Win32Native.MOUSEEVENTF_HWHEEL, hDelta);
                }
            }
            finally
            {
                if (passThrough) overlay.EndDockPassThrough();
            }
        }

        public static void TypeText(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            for (int i = 0; i < text.Length; i++)
            {
                InputMonitor.ThrowIfStopped();
                char ch = text[i];
                if (ch == '\r') continue;
                if (ch == '\n')
                {
                    PressSingleVk(0x0D);
                    continue;
                }
                if (ch == '\t')
                {
                    PressSingleVk(0x09);
                    continue;
                }

                Win32Native.INPUT[] inputs = new Win32Native.INPUT[2];
                inputs[0].type = Win32Native.INPUT_KEYBOARD;
                inputs[0].U.ki.wScan = ch;
                inputs[0].U.ki.dwFlags = Win32Native.KEYEVENTF_UNICODE;

                inputs[1].type = Win32Native.INPUT_KEYBOARD;
                inputs[1].U.ki.wScan = ch;
                inputs[1].U.ki.dwFlags = Win32Native.KEYEVENTF_UNICODE | Win32Native.KEYEVENTF_KEYUP;

                Win32Native.SendInput(2, inputs, Marshal.SizeOf(typeof(Win32Native.INPUT)));
                if ((i & 7) == 7) Thread.Sleep(4);
            }
        }

        public static void PressKeyChord(string chord)
        {
            if (string.IsNullOrEmpty(chord) || chord.Trim().Length == 0)
            {
                throw new ArgumentException("key is required");
            }
            string[] parts = chord.Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) throw new ArgumentException("key is required");

            List<ushort> vks = new List<ushort>();
            for (int i = 0; i < parts.Length; i++)
            {
                string token = parts[i].Trim();
                if (BlockedMetaKeys.Contains(token))
                {
                    throw new InvalidOperationException(
                        "product policy blocks Windows/Meta/Super key shortcuts: " + chord);
                }
                ushort vk = ResolveKeyToken(token);
                vks.Add(vk);
            }

            List<Win32Native.INPUT> seq = new List<Win32Native.INPUT>();
            for (int i = 0; i < vks.Count; i++)
            {
                seq.Add(MakeKeyInput(vks[i], false));
            }
            for (int i = vks.Count - 1; i >= 0; i--)
            {
                seq.Add(MakeKeyInput(vks[i], true));
            }
            Win32Native.SendInput((uint)seq.Count, seq.ToArray(), Marshal.SizeOf(typeof(Win32Native.INPUT)));
        }

        private static ushort ResolveKeyToken(string token)
        {
            ushort vk;
            if (KeyMap.TryGetValue(token, out vk)) return vk;
            if (token.Length == 1)
            {
                char c = token[0];
                if (c >= 'a' && c <= 'z') return (ushort)char.ToUpperInvariant(c);
                if (c >= 'A' && c <= 'Z') return (ushort)c;
                if (c >= '0' && c <= '9') return (ushort)c;
                short mapped = Win32Native.VkKeyScanW(c);
                if (mapped != -1) return (ushort)(mapped & 0xFF);
            }
            throw new ArgumentException("Unsupported key token: " + token);
        }

        private static void PressSingleVk(ushort vk)
        {
            Win32Native.INPUT[] seq = new Win32Native.INPUT[] { MakeKeyInput(vk, false), MakeKeyInput(vk, true) };
            Win32Native.SendInput(2, seq, Marshal.SizeOf(typeof(Win32Native.INPUT)));
        }

        private static Win32Native.INPUT MakeKeyInput(ushort vk, bool keyUp)
        {
            Win32Native.INPUT inp = new Win32Native.INPUT();
            inp.type = Win32Native.INPUT_KEYBOARD;
            inp.U.ki.wVk = vk;
            uint flags = 0;
            if (IsExtendedKey(vk)) flags |= Win32Native.KEYEVENTF_EXTENDEDKEY;
            if (keyUp) flags |= Win32Native.KEYEVENTF_KEYUP;
            inp.U.ki.dwFlags = flags;
            return inp;
        }

        private static void SendMouseAbsoluteMove(int screenX, int screenY)
        {
            int vx = Win32Native.GetSystemMetrics(Win32Native.SM_XVIRTUALSCREEN);
            int vy = Win32Native.GetSystemMetrics(Win32Native.SM_YVIRTUALSCREEN);
            int vw = Math.Max(1, Win32Native.GetSystemMetrics(Win32Native.SM_CXVIRTUALSCREEN));
            int vh = Math.Max(1, Win32Native.GetSystemMetrics(Win32Native.SM_CYVIRTUALSCREEN));

            if (screenX < vx || screenY < vy || screenX >= vx + vw || screenY >= vy + vh)
            {
                throw new InvalidOperationException("cursor location is outside the virtual screen");
            }

            int normX = (int)Math.Round(((double)(screenX - vx) * 65535.0) / (double)Math.Max(1, vw - 1));
            int normY = (int)Math.Round(((double)(screenY - vy) * 65535.0) / (double)Math.Max(1, vh - 1));

            InputMonitor.BeginAiMouseMove();
            try
            {
                Win32Native.INPUT[] inputs = new Win32Native.INPUT[1];
                inputs[0].type = Win32Native.INPUT_MOUSE;
                inputs[0].U.mi.dx = normX;
                inputs[0].U.mi.dy = normY;
                inputs[0].U.mi.dwFlags = Win32Native.MOUSEEVENTF_MOVE | Win32Native.MOUSEEVENTF_ABSOLUTE | Win32Native.MOUSEEVENTF_VIRTUALDESK;
                Win32Native.SendInput(1, inputs, Marshal.SizeOf(typeof(Win32Native.INPUT)));
                Win32Native.SetCursorPos(screenX, screenY);
            }
            finally
            {
                InputMonitor.EndAiMouseMove(screenX, screenY);
            }
        }

        private static void SendMouseButton(uint flag)
        {
            Win32Native.INPUT[] inputs = new Win32Native.INPUT[1];
            inputs[0].type = Win32Native.INPUT_MOUSE;
            inputs[0].U.mi.dwFlags = flag;
            Win32Native.SendInput(1, inputs, Marshal.SizeOf(typeof(Win32Native.INPUT)));
        }

        private static void SendMouseWheel(uint flag, int delta)
        {
            Win32Native.INPUT[] inputs = new Win32Native.INPUT[1];
            inputs[0].type = Win32Native.INPUT_MOUSE;
            inputs[0].U.mi.dwFlags = flag;
            inputs[0].U.mi.mouseData = unchecked((uint)delta);
            Win32Native.SendInput(1, inputs, Marshal.SizeOf(typeof(Win32Native.INPUT)));
        }
    }
}
