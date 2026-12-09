using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace AgyComputerUse
{
    internal sealed class CachedUiElement
    {
        public int Index;
        public AutomationElement Element;
        public Rect Bounds;
        public string Role;
        public string Name;
        public bool IsPassword;
    }

    internal sealed class UiaSnapshotResult
    {
        public string Tree;
        public string FocusedElement;
        public string SelectedText;
        public List<string> SelectedElements;
        public string DocumentText;
        public long Revision;
    }

    internal static class UiaEngine
    {
        private const int MaxElements = 450;
        private const int MaxDepth = 16;

        private static readonly object UiaLock = new object();
        private static IntPtr _cachedHwnd = IntPtr.Zero;
        private static Win32Native.RECT _cachedWindowBounds;
        private static long _revision = 0;
        private static Dictionary<int, CachedUiElement> _elements = new Dictionary<int, CachedUiElement>();

        public static long CurrentRevision
        {
            get { lock (UiaLock) { return _revision; } }
        }

        public static int CachedElementCount
        {
            get { lock (UiaLock) { return _elements.Count; } }
        }

        public static UiaSnapshotResult CaptureTree(IntPtr hwnd)
        {
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            if (root == null)
            {
                throw new InvalidOperationException("Unable to acquire UI Automation root element for window.");
            }

            Win32Native.RECT winRect = Win32Native.GetAccurateWindowRect(hwnd);

            StringBuilder treeBuilder = new StringBuilder();
            Dictionary<int, CachedUiElement> indexed = new Dictionary<int, CachedUiElement>();
            List<string> selectedElements = new List<string>();
            string focusedLine = null;
            string selectedText = null;
            string documentText = null;
            int nextIndex = 0;

            // Build CacheRequest for fast batched reads
            CacheRequest req = new CacheRequest();
            req.TreeScope = TreeScope.Element | TreeScope.Children;
            req.TreeFilter = Automation.ControlViewCondition;
            req.Add(AutomationElement.NameProperty);
            req.Add(AutomationElement.ControlTypeProperty);
            req.Add(AutomationElement.LocalizedControlTypeProperty);
            req.Add(AutomationElement.AutomationIdProperty);
            req.Add(AutomationElement.BoundingRectangleProperty);
            req.Add(AutomationElement.IsEnabledProperty);
            req.Add(AutomationElement.IsPasswordProperty);
            req.Add(AutomationElement.HasKeyboardFocusProperty);
            req.Add(AutomationElement.IsKeyboardFocusableProperty);
            req.Add(AutomationElement.IsOffscreenProperty);
            req.Add(ValuePattern.Pattern);
            req.Add(ValuePattern.ValueProperty);
            req.Add(ValuePattern.IsReadOnlyProperty);
            req.Add(TogglePattern.Pattern);
            req.Add(TogglePattern.ToggleStateProperty);
            req.Add(ExpandCollapsePattern.Pattern);
            req.Add(ExpandCollapsePattern.ExpandCollapseStateProperty);
            req.Add(SelectionItemPattern.Pattern);
            req.Add(SelectionItemPattern.IsSelectedProperty);
            req.Add(InvokePattern.Pattern);
            req.Add(ScrollPattern.Pattern);
            req.Add(RangeValuePattern.Pattern);
            req.Add(RangeValuePattern.ValueProperty);

            using (req.Activate())
            {
                TraverseNode(
                    root,
                    req,
                    0,
                    ref nextIndex,
                    indexed,
                    treeBuilder,
                    selectedElements,
                    ref focusedLine,
                    ref selectedText,
                    ref documentText);
            }

            // Fallback focused element check
            if (focusedLine == null)
            {
                try
                {
                    AutomationElement focused = AutomationElement.FocusedElement;
                    if (focused != null)
                    {
                        uint fPid = (uint)focused.Current.ProcessId;
                        uint wPid;
                        Win32Native.GetWindowThreadProcessId(hwnd, out wPid);
                        if (fPid == wPid)
                        {
                            focusedLine = FormatStandaloneElement(focused);
                            if (selectedText == null) selectedText = TryReadSelectedText(focused);
                            if (documentText == null) documentText = TryReadDocumentText(focused);
                        }
                    }
                }
                catch { }
            }

            long rev;
            lock (UiaLock)
            {
                _revision++;
                rev = _revision;
                _cachedHwnd = hwnd;
                _cachedWindowBounds = winRect;
                _elements = indexed;
            }

            UiaSnapshotResult res = new UiaSnapshotResult();
            res.Tree = treeBuilder.ToString().TrimEnd();
            res.FocusedElement = focusedLine;
            res.SelectedText = selectedText;
            res.SelectedElements = selectedElements.Count > 0 ? selectedElements : null;
            res.DocumentText = documentText;
            res.Revision = rev;
            return res;
        }

        private static void TraverseNode(
            AutomationElement rawEl,
            CacheRequest req,
            int depth,
            ref int nextIndex,
            Dictionary<int, CachedUiElement> indexed,
            StringBuilder sb,
            List<string> selectedElements,
            ref string focusedLine,
            ref string selectedText,
            ref string documentText)
        {
            if (rawEl == null || depth > MaxDepth || nextIndex >= MaxElements) return;

            AutomationElement el;
            try
            {
                el = rawEl.GetUpdatedCache(req);
            }
            catch
            {
                return;
            }

            string role = "Element";
            string name = "";
            string autoId = "";
            bool isEnabled = true;
            bool isPassword = false;
            bool hasFocus = false;
            bool isOffscreen = false;
            Rect bounds = Rect.Empty;

            try
            {
                ControlType ct = el.Cached.ControlType;
                if (ct != null && ct.ProgrammaticName != null)
                {
                    role = ct.ProgrammaticName.Replace("ControlType.", "");
                }
                name = Sanitize(el.Cached.Name, 140);
                autoId = Sanitize(el.Cached.AutomationId, 60);
                isEnabled = el.Cached.IsEnabled;
                isPassword = el.Cached.IsPassword;
                hasFocus = el.Cached.HasKeyboardFocus;
                isOffscreen = el.Cached.IsOffscreen;
                bounds = el.Cached.BoundingRectangle;
            }
            catch
            {
                return;
            }

            List<string> actions = new List<string>();
            string valStr = null;
            string stateStr = null;
            bool isSelected = false;

            object patObj;
            if (el.TryGetCachedPattern(InvokePattern.Pattern, out patObj)) actions.Add("Invoke");
            if (el.TryGetCachedPattern(TogglePattern.Pattern, out patObj))
            {
                TogglePattern tp = (TogglePattern)patObj;
                actions.Add("Toggle");
                try { stateStr = "toggle=" + tp.Cached.ToggleState.ToString(); } catch { }
            }
            if (el.TryGetCachedPattern(ExpandCollapsePattern.Pattern, out patObj))
            {
                ExpandCollapsePattern ecp = (ExpandCollapsePattern)patObj;
                try
                {
                    ExpandCollapseState ecs = ecp.Cached.ExpandCollapseState;
                    if (ecs == ExpandCollapseState.Collapsed) actions.Add("Expand");
                    else if (ecs == ExpandCollapseState.Expanded) actions.Add("Collapse");
                    stateStr = (stateStr == null ? "" : stateStr + ", ") + "expand=" + ecs.ToString();
                }
                catch { }
            }
            if (el.TryGetCachedPattern(SelectionItemPattern.Pattern, out patObj))
            {
                SelectionItemPattern sip = (SelectionItemPattern)patObj;
                actions.Add("Select");
                try { isSelected = sip.Cached.IsSelected; } catch { }
            }
            if (el.TryGetCachedPattern(ValuePattern.Pattern, out patObj))
            {
                ValuePattern vp = (ValuePattern)patObj;
                try
                {
                    if (isPassword)
                    {
                        valStr = "[password]";
                    }
                    else
                    {
                        string rawVal = vp.Cached.Value;
                        if (!string.IsNullOrEmpty(rawVal)) valStr = Sanitize(rawVal, 120);
                    }
                    if (!vp.Cached.IsReadOnly) actions.Add("SetValue");
                }
                catch { }
            }
            if (el.TryGetCachedPattern(RangeValuePattern.Pattern, out patObj))
            {
                RangeValuePattern rvp = (RangeValuePattern)patObj;
                try
                {
                    valStr = rvp.Cached.Value.ToString("G");
                    actions.Add("SetValue");
                }
                catch { }
            }
            if (el.TryGetCachedPattern(ScrollPattern.Pattern, out patObj))
            {
                actions.Add("Scroll");
            }

            bool isInteractive =
                actions.Count > 0 ||
                role == "Button" || role == "Edit" || role == "CheckBox" || role == "RadioButton" ||
                role == "ComboBox" || role == "MenuItem" || role == "TabItem" || role == "ListItem" ||
                role == "TreeItem" || role == "Hyperlink" || role == "Slider" || role == "Document";

            bool meaningful =
                depth == 0 ||
                isInteractive ||
                hasFocus ||
                isSelected ||
                !string.IsNullOrEmpty(name) ||
                !string.IsNullOrEmpty(valStr);

            bool invisibleEmptyOffscreen =
                isOffscreen &&
                depth > 0 &&
                (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0) &&
                !isInteractive &&
                string.IsNullOrEmpty(valStr);

            if (meaningful && !invisibleEmptyOffscreen)
            {
                int idx = nextIndex++;
                CachedUiElement item = new CachedUiElement();
                item.Index = idx;
                item.Element = el;
                item.Bounds = bounds;
                item.Role = role;
                item.Name = isPassword ? "[password]" : name;
                item.IsPassword = isPassword;
                indexed[idx] = item;

                StringBuilder line = new StringBuilder();
                line.Append(' ', Math.Min(depth, 10) * 2);
                line.Append("[").Append(idx).Append("] ").Append(role);
                if (!string.IsNullOrEmpty(name))
                {
                    line.Append(" \"").Append(isPassword ? "[password]" : name).Append("\"");
                }
                if (!string.IsNullOrEmpty(valStr))
                {
                    line.Append(" value=\"").Append(valStr).Append("\"");
                }
                if (!string.IsNullOrEmpty(stateStr))
                {
                    line.Append(" (").Append(stateStr).Append(")");
                }
                if (hasFocus) line.Append(" [focused]");
                if (isSelected) line.Append(" [selected]");
                if (!isEnabled) line.Append(" [disabled]");
                if (!string.IsNullOrEmpty(autoId) && string.IsNullOrEmpty(name))
                {
                    line.Append(" id=").Append(autoId);
                }
                if (actions.Count > 0)
                {
                    line.Append(" actions=[").Append(string.Join(",", actions.ToArray())).Append("]");
                }

                string formatted = line.ToString();
                sb.AppendLine(formatted);

                if (hasFocus)
                {
                    focusedLine = formatted.Trim();
                    if (!isPassword && selectedText == null) selectedText = TryReadSelectedText(el);
                }
                if (isSelected)
                {
                    selectedElements.Add(formatted.Trim());
                }
                if (!isPassword && documentText == null && (role == "Document" || (hasFocus && role == "Edit")))
                {
                    documentText = TryReadDocumentText(el);
                }
            }

            AutomationElementCollection children = null;
            try
            {
                children = el.CachedChildren;
            }
            catch { }

            if (children != null)
            {
                for (int i = 0; i < children.Count && nextIndex < MaxElements; i++)
                {
                    TraverseNode(
                        children[i],
                        req,
                        depth + 1,
                        ref nextIndex,
                        indexed,
                        sb,
                        selectedElements,
                        ref focusedLine,
                        ref selectedText,
                        ref documentText);
                }
            }
        }

        public static CachedUiElement ResolveElement(IntPtr hwnd, int elementIndex)
        {
            lock (UiaLock)
            {
                if (_cachedHwnd == IntPtr.Zero)
                {
                    throw new InvalidOperationException("call get_window_state with include_text before using an accessibility element");
                }
                if (_cachedHwnd != hwnd)
                {
                    throw new InvalidOperationException("window changed; call get_window_state before using an accessibility element");
                }
                Win32Native.RECT cur = Win32Native.GetAccurateWindowRect(hwnd);
                if (Math.Abs(cur.Left - _cachedWindowBounds.Left) > 8 ||
                    Math.Abs(cur.Top - _cachedWindowBounds.Top) > 8 ||
                    Math.Abs(cur.Width - _cachedWindowBounds.Width) > 8 ||
                    Math.Abs(cur.Height - _cachedWindowBounds.Height) > 8)
                {
                    throw new InvalidOperationException("window bounds changed; call get_window_state before retrying");
                }
                CachedUiElement item;
                if (!_elements.TryGetValue(elementIndex, out item))
                {
                    throw new InvalidOperationException("accessibility element index " + elementIndex + " not found; call get_window_state before retrying");
                }
                return item;
            }
        }

        public static void ClickElement(IntPtr hwnd, int elementIndex, string mouseButton, int clickCount, OverlayController overlay)
        {
            CachedUiElement item = ResolveElement(hwnd, elementIndex);
            bool leftSingle = (string.IsNullOrEmpty(mouseButton) || mouseButton == "left" || mouseButton == "l") && clickCount == 1;

            if (leftSingle)
            {
                object pat;
                if (item.Element.TryGetCurrentPattern(InvokePattern.Pattern, out pat))
                {
                    try
                    {
                        MoveOverlayToElement(item, overlay);
                        ((InvokePattern)pat).Invoke();
                        return;
                    }
                    catch (InvalidOperationException)
                    {
                        // Fall through to coordinate click when the UIA provider rejects Invoke
                    }
                }
                if (item.Element.TryGetCurrentPattern(TogglePattern.Pattern, out pat))
                {
                    try
                    {
                        MoveOverlayToElement(item, overlay);
                        ((TogglePattern)pat).Toggle();
                        return;
                    }
                    catch (InvalidOperationException)
                    {
                    }
                }
                if (item.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pat))
                {
                    try
                    {
                        MoveOverlayToElement(item, overlay);
                        ((SelectionItemPattern)pat).Select();
                        return;
                    }
                    catch (InvalidOperationException)
                    {
                    }
                }
            }

            Rect rect = item.Bounds;
            try
            {
                Rect fresh = item.Element.Current.BoundingRectangle;
                if (!fresh.IsEmpty && fresh.Width > 0 && fresh.Height > 0) rect = fresh;
            }
            catch { }

            if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0)
            {
                throw new InvalidOperationException("accessibility element has no clickable bounding box");
            }

            int cx = (int)Math.Round(rect.Left + rect.Width / 2.0);
            int cy = (int)Math.Round(rect.Top + rect.Height / 2.0);
            InputEngine.ClickScreen(cx, cy, mouseButton, clickCount, overlay);
        }

        public static void SetElementValue(IntPtr hwnd, int elementIndex, string value)
        {
            CachedUiElement item = ResolveElement(hwnd, elementIndex);
            object pat;
            if (item.Element.TryGetCurrentPattern(ValuePattern.Pattern, out pat))
            {
                ((ValuePattern)pat).SetValue(value ?? "");
                return;
            }
            if (item.Element.TryGetCurrentPattern(RangeValuePattern.Pattern, out pat))
            {
                double num;
                if (!double.TryParse(value, out num))
                {
                    throw new ArgumentException("RangeValue element requires a numeric value.");
                }
                ((RangeValuePattern)pat).SetValue(num);
                return;
            }
            throw new InvalidOperationException("Element [" + elementIndex + "] does not support SetValue.");
        }

        public static void PerformSecondaryAction(IntPtr hwnd, int elementIndex, string action)
        {
            CachedUiElement item = ResolveElement(hwnd, elementIndex);
            string act = (action ?? "").Trim().ToLowerInvariant();
            object pat;

            if (act == "raise" || act == "focus")
            {
                item.Element.SetFocus();
                return;
            }
            if (act == "expand")
            {
                if (item.Element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out pat))
                {
                    ((ExpandCollapsePattern)pat).Expand();
                    return;
                }
                throw new InvalidOperationException("Element does not support Expand.");
            }
            if (act == "collapse")
            {
                if (item.Element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out pat))
                {
                    ((ExpandCollapsePattern)pat).Collapse();
                    return;
                }
                throw new InvalidOperationException("Element does not support Collapse.");
            }
            if (act == "toggle")
            {
                if (item.Element.TryGetCurrentPattern(TogglePattern.Pattern, out pat))
                {
                    ((TogglePattern)pat).Toggle();
                    return;
                }
                throw new InvalidOperationException("Element does not support Toggle.");
            }
            if (act == "select")
            {
                if (item.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pat))
                {
                    ((SelectionItemPattern)pat).Select();
                    return;
                }
                throw new InvalidOperationException("Element does not support Select.");
            }
            if (act == "scroll up" || act == "scroll down" || act == "scroll left" || act == "scroll right")
            {
                if (!item.Element.TryGetCurrentPattern(ScrollPattern.Pattern, out pat))
                {
                    throw new InvalidOperationException("Element does not support ScrollPattern.");
                }
                ScrollPattern sp = (ScrollPattern)pat;
                if (act == "scroll up") sp.Scroll(ScrollAmount.NoAmount, ScrollAmount.LargeDecrement);
                else if (act == "scroll down") sp.Scroll(ScrollAmount.NoAmount, ScrollAmount.LargeIncrement);
                else if (act == "scroll left") sp.Scroll(ScrollAmount.LargeDecrement, ScrollAmount.NoAmount);
                else if (act == "scroll right") sp.Scroll(ScrollAmount.LargeIncrement, ScrollAmount.NoAmount);
                return;
            }
            throw new ArgumentException("Unsupported secondary action: " + action);
        }

        private static void MoveOverlayToElement(CachedUiElement item, OverlayController overlay)
        {
            if (overlay == null || item.Bounds.IsEmpty) return;
            int cx = (int)Math.Round(item.Bounds.Left + item.Bounds.Width / 2.0);
            int cy = (int)Math.Round(item.Bounds.Top + item.Bounds.Height / 2.0);
            overlay.AnimateCursorTo(cx, cy, true);
        }

        private static string FormatStandaloneElement(AutomationElement el)
        {
            try
            {
                string role = el.Current.ControlType != null ? el.Current.ControlType.ProgrammaticName.Replace("ControlType.", "") : "Element";
                string name = el.Current.IsPassword ? "[password]" : Sanitize(el.Current.Name, 120);
                return role + (string.IsNullOrEmpty(name) ? "" : (" \"" + name + "\"")) + " [focused]";
            }
            catch { return null; }
        }

        private static string TryReadSelectedText(AutomationElement el)
        {
            try
            {
                object pat;
                if (el.TryGetCurrentPattern(TextPattern.Pattern, out pat))
                {
                    TextPatternRange[] ranges = ((TextPattern)pat).GetSelection();
                    if (ranges != null && ranges.Length > 0)
                    {
                        string t = ranges[0].GetText(500);
                        if (!string.IsNullOrEmpty(t)) return t;
                    }
                }
            }
            catch { }
            return null;
        }

        private static string TryReadDocumentText(AutomationElement el)
        {
            try
            {
                object pat;
                if (el.TryGetCurrentPattern(TextPattern.Pattern, out pat))
                {
                    TextPatternRange doc = ((TextPattern)pat).DocumentRange;
                    if (doc != null)
                    {
                        string t = doc.GetText(4000);
                        if (!string.IsNullOrEmpty(t)) return t;
                    }
                }
            }
            catch { }
            return null;
        }

        private static string Sanitize(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string clean = s.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Trim();
            if (clean.Length > maxLen) return clean.Substring(0, maxLen) + "...";
            return clean;
        }
    }
}
