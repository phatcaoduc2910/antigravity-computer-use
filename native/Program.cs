using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace AgyComputerUse
{
    internal static class Program
    {
        private const string TurnEndedEventName = @"Local\AntigravityComputerUseTurnEnded";

        private static OverlayController _overlay;
        private static EventWaitHandle _turnEndedEvent;
        private static readonly object StdoutLock = new object();
        private static volatile bool _shuttingDown = false;
        private static string _activeDragId = null;

        [STAThread]
        public static int Main(string[] args)
        {
            Win32Native.EnablePerMonitorDpiAwareness();

            // Subcommand: turn-ended (called by Antigravity Stop hook to dismiss overlay immediately)
            if (args.Length > 0 && string.Equals(args[0], "turn-ended", StringComparison.OrdinalIgnoreCase))
            {
                SignalTurnEndedEvent();
                return 0;
            }

            // Visual test mode: preview overlay + interactive floating mini-dock briefly
            if (args.Length > 0 && string.Equals(args[0], "--test-overlay", StringComparison.OrdinalIgnoreCase))
            {
                int ms = 3200;
                if (args.Length > 1) int.TryParse(args[1], out ms);
                int clamped = Math.Max(300, Math.Min(15000, ms));
                using (OverlayController ov = new OverlayController())
                {
                    ov.Show("Antigravity · Notepad");
                    ov.RecordAction("get_window_state · UIA tree + screenshot");
                    ov.AnimateCursorTo(500, 380, true);
                    if (clamped >= 1200)
                    {
                        Thread.Sleep(clamped / 3);
                        ov.RecordAction("set_value [8] · Hello Antigravity");
                        ov.SetDockMode("expanded");
                        Thread.Sleep(clamped / 3);
                        ov.RecordAction("click [12] · Apply Now");
                        Thread.Sleep(clamped / 3);
                    }
                    else
                    {
                        Thread.Sleep(clamped);
                    }
                    ov.Hide();
                }
                return 0;
            }

            // Visual test mode: preview interactive Material You floating mini-dock standalone
            if (args.Length > 0 && string.Equals(args[0], "--test-dock", StringComparison.OrdinalIgnoreCase))
            {
                int ms = 6000;
                if (args.Length > 1) int.TryParse(args[1], out ms);
                int clamped = Math.Max(400, Math.Min(30000, ms));
                using (OverlayController ov = new OverlayController())
                {
                    InputMonitor.Start(delegate { try { ov.Hide(); } catch { } }, delegate(string r) { ov.NotifyUserPaused(r); });
                    ov.ShowDockOnly("Antigravity · Notepad");
                    ov.RecordAction("get_window_state · UIA ready");
                    Thread.Sleep(Math.Min(1200, clamped / 3));
                    ov.RecordAction("set_value [8] · Draft updated");
                    ov.SetDockMode("expanded");
                    Thread.Sleep(Math.Max(200, clamped - Math.Min(1200, clamped / 3)));
                    ov.Hide();
                    InputMonitor.Stop();
                }
                return 0;
            }

            // Visual test mode: test approval dialog
            if (args.Length > 0 && string.Equals(args[0], "--test-approval", StringComparison.OrdinalIgnoreCase))
            {
                using (OverlayController ov = new OverlayController())
                {
                    Dictionary<string, object> res = ApprovalDialog.Show(
                        ov.UiDispatcher,
                        "process:notepad.exe",
                        "Notepad",
                        @"C:\Windows\System32\notepad.exe",
                        "Microsoft Windows (Verified)",
                        "low",
                        true);
                    Console.WriteLine(JsonCodec.Serialize(res));
                }
                return 0;
            }

            int parentPid = -1;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--parent-pid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    int.TryParse(args[i + 1], out parentPid);
                }
            }

            Console.InputEncoding = new UTF8Encoding(false);
            Console.OutputEncoding = new UTF8Encoding(false);

            _overlay = new OverlayController();

            InputMonitor.Start(
                delegate()
                {
                    try { _overlay.Hide(); } catch { }
                },
                delegate(string reason)
                {
                    try { if (_overlay != null) _overlay.NotifyUserPaused(reason); } catch { }
                });

            StartTurnEndedWatcher();
            if (parentPid > 0)
            {
                StartParentPidWatchdog(parentPid);
            }

            try
            {
                string line;
                while (!_shuttingDown && (line = Console.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0) continue;
                    HandleLine(line);
                }
            }
            finally
            {
                Cleanup();
            }

            return InputMonitor.IsEscapeInterrupted ? 130 : 0;
        }

        private static void SignalTurnEndedEvent()
        {
            try
            {
                EventWaitHandle ev = EventWaitHandle.OpenExisting(TurnEndedEventName);
                using (ev)
                {
                    ev.Set();
                }
            }
            catch { }
        }

        private static void StartTurnEndedWatcher()
        {
            try
            {
                bool created;
                _turnEndedEvent = new EventWaitHandle(false, EventResetMode.AutoReset, TurnEndedEventName, out created);
                Thread t = new Thread(delegate()
                {
                    while (!_shuttingDown)
                    {
                        try
                        {
                            if (_turnEndedEvent.WaitOne(500))
                            {
                                InputMonitor.SetActiveControl(false);
                                if (_overlay != null) _overlay.Hide();
                            }
                        }
                        catch { break; }
                    }
                });
                t.IsBackground = true;
                t.Name = "AgyTurnEndedWatcher";
                t.Start();
            }
            catch { }
        }

        private static void StartParentPidWatchdog(int parentPid)
        {
            Thread t = new Thread(delegate()
            {
                while (!_shuttingDown)
                {
                    try
                    {
                        Process p = Process.GetProcessById(parentPid);
                        if (p.HasExited)
                        {
                            _shuttingDown = true;
                            Cleanup();
                            Environment.Exit(0);
                        }
                    }
                    catch
                    {
                        _shuttingDown = true;
                        Cleanup();
                        Environment.Exit(0);
                    }
                    Thread.Sleep(1500);
                }
            });
            t.IsBackground = true;
            t.Name = "AgyParentPidWatchdog";
            t.Start();
        }

        private static void Cleanup()
        {
            try { InputMonitor.SetActiveControl(false); } catch { }
            try { InputMonitor.Stop(); } catch { }
            try { if (_overlay != null) _overlay.Dispose(); } catch { }
            try { if (_turnEndedEvent != null) _turnEndedEvent.Close(); } catch { }
        }

        private static void WriteResponse(Dictionary<string, object> payload)
        {
            string json = JsonCodec.Serialize(payload);
            lock (StdoutLock)
            {
                Console.Out.WriteLine(json);
                Console.Out.Flush();
            }
        }

        private static void HandleLine(string line)
        {
            object id = null;
            try
            {
                Dictionary<string, object> req = JsonCodec.DeserializeObject(line);
                if (req.ContainsKey("id")) id = req["id"];
                string method = JsonCodec.GetString(req, "method", "");
                Dictionary<string, object> p = JsonCodec.GetDict(req, "params") ?? new Dictionary<string, object>();
                Dictionary<string, object> meta = JsonCodec.GetDict(req, "meta") ?? new Dictionary<string, object>();

                object result = Dispatch(method, p, meta);

                Dictionary<string, object> ok = new Dictionary<string, object>();
                ok["id"] = id;
                ok["ok"] = true;
                ok["result"] = result;
                WriteResponse(ok);
            }
            catch (ApprovalRequiredException are)
            {
                Dictionary<string, object> ar = new Dictionary<string, object>();
                ar["app"] = are.AppId;
                ar["displayName"] = are.DisplayName;
                ar["exePath"] = are.ExePath;
                ar["publisher"] = are.Publisher;
                ar["riskLevel"] = are.RiskLevel;
                ar["allowPersistentApproval"] = are.AllowPersistentApproval;

                Dictionary<string, object> resp = new Dictionary<string, object>();
                resp["id"] = id;
                resp["ok"] = false;
                resp["approvalRequest"] = ar;
                resp["error"] = are.Message;
                WriteResponse(resp);
            }
            catch (EscapeInterruptedException eie)
            {
                if (_overlay != null) _overlay.Hide();
                Dictionary<string, object> resp = new Dictionary<string, object>();
                resp["id"] = id;
                resp["ok"] = false;
                resp["error"] = eie.Message;
                WriteResponse(resp);
            }
            catch (Exception ex)
            {
                Dictionary<string, object> resp = new Dictionary<string, object>();
                resp["id"] = id;
                resp["ok"] = false;
                resp["error"] = ex.Message;
                WriteResponse(resp);
            }
        }

        private static object Dispatch(string method, Dictionary<string, object> p, Dictionary<string, object> meta)
        {
            if (method == "service_info")
            {
                Dictionary<string, object> info = new Dictionary<string, object>();
                info["name"] = "agy-computer-use";
                info["version"] = "1.1.0";
                info["platform"] = "windows";
                info["pid"] = Process.GetCurrentProcess().Id;
                info["capabilities"] = new string[]
                {
                    "window2",
                    "full_desktop_v1",
                    "uia_cached",
                    "overlay_wda",
                    "floating_mini_dock",
                    "dock_repin",
                    "mouse_yield",
                    "physical_escape_hook"
                };
                return info;
            }

            if (method == "end_turn")
            {
                InputMonitor.ResetForNewTurn();
                _activeDragId = null;
                if (_overlay != null) _overlay.EndTurnToIdle();
                return null;
            }

            if (method == "set_dock_mode")
            {
                string mode = JsonCodec.GetString(p, "mode", "compact");
                if (_overlay != null)
                {
                    _overlay.SetDockMode(mode);
                    return _overlay.GetDockDiagnostics();
                }
                return new Dictionary<string, object> { { "dockMode", "hidden" } };
            }

            if (method == "repin_dock")
            {
                if (_overlay != null) return _overlay.RepinDock();
                return new Dictionary<string, object> { { "repinned", false }, { "excludedFromCapture", false } };
            }

            if (method == "set_mouse_yield")
            {
                bool enabled = JsonCodec.GetBool(p, "enabled", true);
                InputMonitor.SetMouseYieldEnabled(enabled);
                if (_overlay != null) _overlay.RefreshMouseYieldUi();
                return new Dictionary<string, object> { { "mouseYieldEnabled", InputMonitor.IsMouseYieldEnabled } };
            }

            if (method == "close")
            {
                InputMonitor.SetActiveControl(false);
                if (_overlay != null) _overlay.Hide();
                _shuttingDown = true;
                return new Dictionary<string, object> { { "closed", true } };
            }

            if (method == "show_approval_dialog")
            {
                return ApprovalDialog.Show(
                    _overlay != null ? _overlay.UiDispatcher : null,
                    JsonCodec.GetString(p, "app", ""),
                    JsonCodec.GetString(p, "displayName", ""),
                    JsonCodec.GetString(p, "exePath", ""),
                    JsonCodec.GetString(p, "publisher", "Unknown publisher"),
                    JsonCodec.GetString(p, "riskLevel", "low"),
                    JsonCodec.GetBool(p, "allowPersistentApproval", true));
            }

            // All active CUA methods check physical Escape kill-switch first
            InputMonitor.ThrowIfStopped();

            if (method == "list_windows")
            {
                List<WindowRecord> wins = AppCatalog.ListWindows(_overlay != null ? _overlay.Hwnd : IntPtr.Zero);
                List<object> arr = new List<object>();
                for (int i = 0; i < wins.Count; i++) arr.Add(AppCatalog.ToWindowDto(wins[i]));
                return arr;
            }

            if (method == "list_apps")
            {
                return AppCatalog.ListApps(_overlay != null ? _overlay.Hwnd : IntPtr.Zero);
            }

            if (method == "get_window")
            {
                long id = JsonCodec.GetLong(p, "id", 0);
                WindowRecord w = AppCatalog.GetWindowById(id, _overlay != null ? _overlay.Hwnd : IntPtr.Zero);
                return AppCatalog.ToWindowDto(w);
            }

            if (method == "diagnostic_state")
            {
                Dictionary<string, object> diag = new Dictionary<string, object>();
                diag["pid"] = Process.GetCurrentProcess().Id;
                diag["accessibilityRevision"] = UiaEngine.CurrentRevision;
                diag["accessibilitySnapshotCount"] = UiaEngine.CachedElementCount;
                diag["captureCachedSessionCount"] = CaptureEngine.GetCachedCount();
                diag["escapeInterrupted"] = InputMonitor.IsEscapeInterrupted;
                diag["userIntervened"] = InputMonitor.IsUserIntervened;
                diag["userIntervenedReason"] = InputMonitor.UserIntervenedReason;
                diag["mouseYieldEnabled"] = InputMonitor.IsMouseYieldEnabled;
                diag["inputDesktop"] = Win32Native.GetInputDesktopName();
                if (_overlay != null)
                {
                    Dictionary<string, object> dockDiag = _overlay.GetDockDiagnostics();
                    foreach (KeyValuePair<string, object> kv in dockDiag)
                    {
                        diag[kv.Key] = kv.Value;
                    }
                }
                return diag;
            }

            if (method == "launch_app")
            {
                string app = JsonCodec.GetString(p, "app", "");
                AppCatalog.LaunchApp(app, meta);
                return null;
            }

            if (method == "activate_window")
            {
                WindowRecord w = ResolveApprovedWindow(p, meta);
                EngageOverlay(w.DisplayName, "activate_window · " + w.DisplayName);
                AppCatalog.ActivateWindow(w.Hwnd);
                return null;
            }

            if (method == "get_window_state")
            {
                WindowRecord w = ResolveApprovedWindow(p, meta);
                bool includeScreenshot = JsonCodec.GetBool(p, "include_screenshot", true);
                bool includeText = JsonCodec.GetBool(p, "include_text", false);
                if (!includeScreenshot && !includeText)
                {
                    throw new ArgumentException("get_window_state must request include_text, include_screenshot, or both");
                }

                string obsDetail = (includeText && includeScreenshot)
                    ? "inspect UIA + screenshot"
                    : (includeText ? "inspect UIA tree" : "capture screenshot");
                EngageOverlay(w.DisplayName, obsDetail);
                InputMonitor.AcknowledgeObservation();

                List<object> shots = new List<object>();
                if (includeScreenshot)
                {
                    if (_overlay != null) _overlay.PrepareBeforeCapture();
                    try
                    {
                        ScreenshotEntry se = CaptureEngine.CaptureWindow(w.Hwnd);
                        shots.Add(CaptureEngine.ToDto(se));
                    }
                    finally
                    {
                        if (_overlay != null) _overlay.RestoreAfterCapture();
                    }
                }

                Dictionary<string, object> axObj = null;
                if (includeText)
                {
                    UiaSnapshotResult uia = UiaEngine.CaptureTree(w.Hwnd);
                    axObj = new Dictionary<string, object>();
                    axObj["tree"] = uia.Tree;
                    if (!string.IsNullOrEmpty(uia.FocusedElement)) axObj["focused_element"] = uia.FocusedElement;
                    if (!string.IsNullOrEmpty(uia.SelectedText)) axObj["selected_text"] = uia.SelectedText;
                    if (uia.SelectedElements != null && uia.SelectedElements.Count > 0) axObj["selected_elements"] = uia.SelectedElements;
                    if (!string.IsNullOrEmpty(uia.DocumentText)) axObj["document_text"] = uia.DocumentText;
                }

                Dictionary<string, object> state = new Dictionary<string, object>();
                state["window"] = AppCatalog.ToWindowDto(w);
                state["screenshots"] = shots;
                state["accessibility"] = axObj;
                return state;
            }

            if (method == "click_element")
            {
                WindowRecord w = ResolveApprovedWindowForInput(p, meta);
                int idx = JsonCodec.GetInt(p, "element_index", -1);
                string btn = JsonCodec.GetString(p, "mouse_button", "left");
                int count = JsonCodec.GetInt(p, "click_count", 1);
                EngageOverlay(w.DisplayName, "click [" + idx + "] (" + btn + ")");
                AppCatalog.ActivateWindow(w.Hwnd);
                Thread.Sleep(60);
                UiaEngine.ClickElement(w.Hwnd, idx, btn, count, _overlay);
                return null;
            }

            if (method == "click")
            {
                WindowRecord w = ResolveApprovedWindowForInput(p, meta);
                double x = JsonCodec.GetDouble(p, "x", double.NaN);
                double y = JsonCodec.GetDouble(p, "y", double.NaN);
                string shotId = JsonCodec.GetString(p, "screenshotId", null);
                string btn = JsonCodec.GetString(p, "mouse_button", "left");
                int count = JsonCodec.GetInt(p, "click_count", 1);
                EngageOverlay(w.DisplayName, "click (" + Math.Round(x) + ", " + Math.Round(y) + ")");
                AppCatalog.ActivateWindow(w.Hwnd);
                Thread.Sleep(60);
                Win32Native.POINT pt = CaptureEngine.MapWindowCoordsToScreen(w.Hwnd, x, y, shotId);
                InputEngine.ClickScreen(pt.X, pt.Y, btn, count, _overlay);
                return null;
            }

            if (method == "move")
            {
                WindowRecord w = ResolveApprovedWindowForInput(p, meta);
                double x = JsonCodec.GetDouble(p, "x", double.NaN);
                double y = JsonCodec.GetDouble(p, "y", double.NaN);
                string shotId = JsonCodec.GetString(p, "screenshotId", JsonCodec.GetString(p, "screenshot_id", null));
                EngageOverlay(w.DisplayName, "move (" + Math.Round(x) + ", " + Math.Round(y) + ")");
                Win32Native.POINT pt = CaptureEngine.MapWindowCoordsToScreen(w.Hwnd, x, y, shotId);
                InputEngine.MoveScreen(pt.X, pt.Y, _overlay);
                return null;
            }

            if (method == "drag")
            {
                WindowRecord w = ResolveApprovedWindowForInput(p, meta);
                double fx = JsonCodec.GetDouble(p, "from_x", 0);
                double fy = JsonCodec.GetDouble(p, "from_y", 0);
                double tx = JsonCodec.GetDouble(p, "to_x", 0);
                double ty = JsonCodec.GetDouble(p, "to_y", 0);
                string shotId = JsonCodec.GetString(p, "screenshotId", null);
                EngageOverlay(w.DisplayName, "drag (" + Math.Round(fx) + "," + Math.Round(fy) + ") to (" + Math.Round(tx) + "," + Math.Round(ty) + ")");
                AppCatalog.ActivateWindow(w.Hwnd);
                Thread.Sleep(60);
                Win32Native.POINT fromPt = CaptureEngine.MapWindowCoordsToScreen(w.Hwnd, fx, fy, shotId);
                Win32Native.POINT toPt = CaptureEngine.MapWindowCoordsToScreen(w.Hwnd, tx, ty, shotId);
                InputEngine.DragScreen(fromPt.X, fromPt.Y, toPt.X, toPt.Y, _overlay);
                return null;
            }

            if (method == "scroll_element")
            {
                WindowRecord w = ResolveApprovedWindowForInput(p, meta);
                int idx = JsonCodec.GetInt(p, "element_index", -1);
                string dir = JsonCodec.GetString(p, "direction", "down").Trim().ToLowerInvariant();
                int pages = Math.Max(1, JsonCodec.GetInt(p, "pages", 1));
                string act = dir == "up" ? "scroll up" : (dir == "left" ? "scroll left" : (dir == "right" ? "scroll right" : "scroll down"));
                EngageOverlay(w.DisplayName, act + " [" + idx + "]");
                for (int i = 0; i < pages; i++) UiaEngine.PerformSecondaryAction(w.Hwnd, idx, act);
                return null;
            }

            if (method == "scroll")
            {
                WindowRecord w = ResolveApprovedWindowForInput(p, meta);
                double x = JsonCodec.GetDouble(p, "x", 0);
                double y = JsonCodec.GetDouble(p, "y", 0);
                int sx = JsonCodec.GetInt(p, "scrollX", 0);
                int sy = JsonCodec.GetInt(p, "scrollY", 0);
                string shotId = JsonCodec.GetString(p, "screenshotId", null);
                EngageOverlay(w.DisplayName, "scroll (" + sx + ", " + sy + ")");
                AppCatalog.ActivateWindow(w.Hwnd);
                Thread.Sleep(40);
                Win32Native.POINT pt = CaptureEngine.MapWindowCoordsToScreen(w.Hwnd, x, y, shotId);
                InputEngine.ScrollScreen(pt.X, pt.Y, sx, sy, _overlay);
                return null;
            }

            if (method == "type_text")
            {
                WindowRecord w = ResolveApprovedWindowForInput(p, meta);
                string text = JsonCodec.GetString(p, "text", "");
                EngageOverlay(w.DisplayName, "type_text (" + text.Length + " chars)");
                AppCatalog.ActivateWindow(w.Hwnd);
                Thread.Sleep(50);
                InputEngine.TypeText(text);
                return null;
            }

            if (method == "press_key")
            {
                WindowRecord w = ResolveApprovedWindowForInput(p, meta);
                string key = JsonCodec.GetString(p, "key", "");
                EngageOverlay(w.DisplayName, "press_key " + key);
                AppCatalog.ActivateWindow(w.Hwnd);
                Thread.Sleep(50);
                InputEngine.PressKeyChord(key);
                return null;
            }

            if (method == "set_value")
            {
                WindowRecord w = ResolveApprovedWindowForInput(p, meta);
                int idx = JsonCodec.GetInt(p, "element_index", -1);
                string val = JsonCodec.GetString(p, "value", "");
                EngageOverlay(w.DisplayName, "set_value [" + idx + "] (" + val.Length + " chars)");
                UiaEngine.SetElementValue(w.Hwnd, idx, val);
                return null;
            }

            if (method == "perform_secondary_action")
            {
                WindowRecord w = ResolveApprovedWindowForInput(p, meta);
                int idx = JsonCodec.GetInt(p, "element_index", -1);
                string act = JsonCodec.GetString(p, "action", "");
                EngageOverlay(w.DisplayName, act + " [" + idx + "]");
                UiaEngine.PerformSecondaryAction(w.Hwnd, idx, act);
                return null;
            }

            // Full-desktop compatibility methods (mirroring windows_desktop target)
            if (method == "desktop_get_screenshot")
            {
                PolicyEngine.AssertSafeDesktopState();
                EngageOverlay(null, "desktop screenshot");
                InputMonitor.AcknowledgeObservation();
                if (_overlay != null) _overlay.PrepareBeforeCapture();
                try
                {
                    ScreenshotEntry se = CaptureEngine.CaptureDesktop();
                    return CaptureEngine.ToDto(se);
                }
                finally
                {
                    if (_overlay != null) _overlay.RestoreAfterCapture();
                }
            }

            if (method == "desktop_click")
            {
                AssertDesktopInputAllowed();
                int x = JsonCodec.GetInt(p, "x", 0);
                int y = JsonCodec.GetInt(p, "y", 0);
                string btn = JsonCodec.GetString(p, "button", JsonCodec.GetString(p, "mouse_button", "left"));
                int count = JsonCodec.GetInt(p, "click_count", 1);
                EngageOverlay(null, "desktop click (" + x + ", " + y + ")");
                Win32Native.POINT pt = CaptureEngine.MapWindowCoordsToScreen(IntPtr.Zero, x, y, null);
                AssertPointAllowed(pt);
                InputEngine.ClickScreen(pt.X, pt.Y, btn, count, _overlay);
                return null;
            }

            if (method == "desktop_move")
            {
                AssertDesktopInputAllowed();
                int x = JsonCodec.GetInt(p, "x", 0);
                int y = JsonCodec.GetInt(p, "y", 0);
                EngageOverlay(null, "desktop move (" + x + ", " + y + ")");
                Win32Native.POINT pt = CaptureEngine.MapWindowCoordsToScreen(IntPtr.Zero, x, y, null);
                InputEngine.MoveScreen(pt.X, pt.Y, _overlay);
                return null;
            }

            if (method == "desktop_mouse_down")
            {
                AssertDesktopInputAllowed();
                int x = JsonCodec.GetInt(p, "x", 0);
                int y = JsonCodec.GetInt(p, "y", 0);
                _activeDragId = JsonCodec.GetString(p, "drag_id", "default");
                EngageOverlay(null, "desktop drag start (" + x + ", " + y + ")");
                Win32Native.POINT pt = CaptureEngine.MapWindowCoordsToScreen(IntPtr.Zero, x, y, null);
                AssertPointAllowed(pt);
                InputEngine.MouseDownScreen(pt.X, pt.Y, _overlay);
                return null;
            }

            if (method == "desktop_mouse_up")
            {
                _activeDragId = null;
                InputEngine.MouseUpScreen();
                return null;
            }

            if (method == "desktop_scroll")
            {
                AssertDesktopInputAllowed();
                int x = JsonCodec.GetInt(p, "x", 0);
                int y = JsonCodec.GetInt(p, "y", 0);
                int sx = JsonCodec.GetInt(p, "scrollX", JsonCodec.GetInt(p, "scroll_x", 0));
                int sy = JsonCodec.GetInt(p, "scrollY", JsonCodec.GetInt(p, "scroll_y", 0));
                EngageOverlay(null, "desktop scroll (" + sx + ", " + sy + ")");
                Win32Native.POINT pt = CaptureEngine.MapWindowCoordsToScreen(IntPtr.Zero, x, y, null);
                AssertPointAllowed(pt);
                InputEngine.ScrollScreen(pt.X, pt.Y, sx, sy, _overlay);
                return null;
            }

            if (method == "desktop_type_text" || method == "desktop_paste")
            {
                AssertDesktopInputAllowed();
                string text = JsonCodec.GetString(p, "text", "");
                EngageOverlay(null, "desktop type (" + text.Length + " chars)");
                InputEngine.TypeText(text);
                return null;
            }

            if (method == "desktop_press_key")
            {
                AssertDesktopInputAllowed();
                string key = JsonCodec.GetString(p, "key", "");
                EngageOverlay(null, "desktop key " + key);
                InputEngine.PressKeyChord(key);
                return null;
            }

            if (method == "desktop_cancel" || method == "desktop_close")
            {
                if (_activeDragId != null)
                {
                    _activeDragId = null;
                    InputEngine.MouseUpScreen();
                }
                InputMonitor.SetActiveControl(false);
                if (_overlay != null) _overlay.Hide();
                return new Dictionary<string, object> { { "stopped", InputMonitor.IsEscapeInterrupted } };
            }

            throw new InvalidOperationException("Unsupported method: " + method);
        }

        private static void EngageOverlay(string appDisplayName, string actionSummary)
        {
            InputMonitor.SetActiveControl(true);
            if (_overlay != null)
            {
                string label = string.IsNullOrEmpty(appDisplayName)
                    ? "Antigravity Computer Use"
                    : ("Antigravity · " + appDisplayName);
                _overlay.Show(label);
                if (!string.IsNullOrEmpty(actionSummary))
                {
                    _overlay.RecordAction(actionSummary);
                }
            }
        }

        private static WindowRecord ResolveApprovedWindow(Dictionary<string, object> p, Dictionary<string, object> meta)
        {
            Dictionary<string, object> winObj = JsonCodec.GetDict(p, "window");
            if (winObj == null) throw new ArgumentException("window is required");
            long id = JsonCodec.GetLong(winObj, "id", 0);
            if (_overlay != null && _overlay.IsOwnWindow(new IntPtr(id)))
            {
                throw new InvalidOperationException("Window " + id + " is unavailable.");
            }
            WindowRecord w = AppCatalog.GetWindowById(id, _overlay != null ? _overlay.Hwnd : IntPtr.Zero);
            PolicyEngine.AssertWindowAllowedForInput(w.Hwnd, w.AppId, w.DisplayName);
            PolicyEngine.AssertAppApproved(w.AppId, w.DisplayName, w.ExePath, meta);
            return w;
        }

        private static WindowRecord ResolveApprovedWindowForInput(Dictionary<string, object> p, Dictionary<string, object> meta)
        {
            InputMonitor.ThrowIfUserIntervened();
            return ResolveApprovedWindow(p, meta);
        }

        private static void AssertDesktopInputAllowed()
        {
            InputMonitor.ThrowIfUserIntervened();
            PolicyEngine.AssertSafeDesktopState();
            IntPtr fg = Win32Native.GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                if (_overlay != null && _overlay.IsOwnWindow(fg)) return;
                uint pid;
                Win32Native.GetWindowThreadProcessId(fg, out pid);
                string exe = Win32Native.GetProcessImagePath(pid);
                string name = AppCatalog.GetExecutableDisplayName(exe);
                PolicyEngine.AssertWindowAllowedForInput(fg, exe, name);
            }
        }

        private static void AssertPointAllowed(Win32Native.POINT pt)
        {
            IntPtr hit = Win32Native.WindowFromPoint(pt);
            if (hit == IntPtr.Zero) return;
            IntPtr root = Win32Native.GetAncestor(hit, Win32Native.GA_ROOT);
            if (root == IntPtr.Zero) root = hit;
            if (_overlay != null && _overlay.IsOwnWindow(root)) return;
            uint pid;
            Win32Native.GetWindowThreadProcessId(root, out pid);
            string exe = Win32Native.GetProcessImagePath(pid);
            string name = AppCatalog.GetExecutableDisplayName(exe);
            PolicyEngine.AssertWindowAllowedForInput(root, exe, name);
        }
    }
}
