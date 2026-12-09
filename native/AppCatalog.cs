using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace AgyComputerUse
{
    internal sealed class WindowRecord
    {
        public IntPtr Hwnd;
        public long Id;
        public string AppId;
        public string DisplayName;
        public string Title;
        public string ExePath;
        public uint Pid;
    }

    internal sealed class UsageInfo
    {
        public int UseCount;
        public DateTime LastUsedUtc;
    }

    internal static class AppCatalog
    {
        public static List<WindowRecord> ListWindows(IntPtr overlayHwnd)
        {
            List<WindowRecord> list = new List<WindowRecord>();
            uint myPid = (uint)Process.GetCurrentProcess().Id;

            Win32Native.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (hWnd == overlayHwnd) return true;
                if (!Win32Native.IsWindowVisible(hWnd)) return true;
                if (Win32Native.IsWindowCloaked(hWnd)) return true;

                uint pid = ResolveRealWindowPid(hWnd);
                if (pid == 0 || pid == myPid) return true;

                string title = Win32Native.GetWindowTitle(hWnd);
                string cls = Win32Native.GetWindowClassName(hWnd);
                if (string.IsNullOrEmpty(title)) return true;
                if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" || cls == "WorkerW" || cls == "Progman") return true;

                Win32Native.RECT rect = Win32Native.GetAccurateWindowRect(hWnd);
                if (!Win32Native.IsIconic(hWnd) && (rect.Width < 30 || rect.Height < 30)) return true;

                string exePath = Win32Native.GetProcessImagePath(pid);
                if (string.IsNullOrEmpty(exePath)) return true;

                string displayName = GetExecutableDisplayName(exePath);
                if (PolicyEngine.IsForbiddenTarget(exePath, displayName)) return true;

                WindowRecord rec = new WindowRecord();
                rec.Hwnd = hWnd;
                rec.Id = hWnd.ToInt64();
                rec.ExePath = exePath;
                rec.AppId = "process:" + exePath;
                rec.DisplayName = displayName;
                rec.Title = title;
                rec.Pid = pid;
                list.Add(rec);
                return true;
            }, IntPtr.Zero);

            return list;
        }

        public static uint ResolveRealWindowPid(IntPtr hWnd)
        {
            uint pid;
            Win32Native.GetWindowThreadProcessId(hWnd, out pid);
            if (pid == 0) return 0;

            string exe = Win32Native.GetProcessImagePath(pid);
            if (!string.IsNullOrEmpty(exe) &&
                string.Equals(Path.GetFileName(exe), "ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                uint childPid = 0;
                Win32Native.EnumChildWindows(hWnd, delegate(IntPtr child, IntPtr lParam)
                {
                    uint cpid;
                    Win32Native.GetWindowThreadProcessId(child, out cpid);
                    if (cpid != 0 && cpid != pid)
                    {
                        childPid = cpid;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);
                return childPid;
            }
            return pid;
        }

        public static WindowRecord GetWindowById(long id, IntPtr overlayHwnd)
        {
            IntPtr hWnd = new IntPtr(id);
            if (hWnd == IntPtr.Zero || hWnd == overlayHwnd || !Win32Native.IsWindow(hWnd))
            {
                throw new InvalidOperationException("Window " + id + " is unavailable.");
            }
            uint pid = ResolveRealWindowPid(hWnd);
            if (pid == 0) Win32Native.GetWindowThreadProcessId(hWnd, out pid);
            string exePath = Win32Native.GetProcessImagePath(pid);
            string displayName = GetExecutableDisplayName(exePath);
            if (PolicyEngine.IsForbiddenTarget(exePath, displayName))
            {
                throw new InvalidOperationException("product policy blocks this app: " + displayName);
            }

            WindowRecord rec = new WindowRecord();
            rec.Hwnd = hWnd;
            rec.Id = hWnd.ToInt64();
            rec.ExePath = exePath;
            rec.AppId = !string.IsNullOrEmpty(exePath) ? ("process:" + exePath) : ("pid:" + pid);
            rec.DisplayName = displayName;
            rec.Title = Win32Native.GetWindowTitle(hWnd);
            rec.Pid = pid;
            return rec;
        }

        public static List<Dictionary<string, object>> ListApps(IntPtr overlayHwnd)
        {
            List<WindowRecord> openWindows = ListWindows(overlayHwnd);
            Dictionary<string, UsageInfo> usageMap = ReadUserAssistUsage();

            Dictionary<string, Dictionary<string, object>> appMap =
                new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);

            // 1. Add running apps with open windows
            for (int i = 0; i < openWindows.Count; i++)
            {
                WindowRecord w = openWindows[i];
                Dictionary<string, object> entry;
                if (!appMap.TryGetValue(w.AppId, out entry))
                {
                    entry = CreateAppEntry(w.AppId, w.DisplayName, true, w.ExePath, usageMap);
                    appMap[w.AppId] = entry;
                }
                List<object> wins = (List<object>)entry["windows"];
                wins.Add(ToWindowDto(w));
            }

            // 2. Scan installed apps from Registry App Paths & Uninstall (bounded, fast)
            ScanAppPaths(appMap, usageMap);
            ScanUninstallApps(appMap, usageMap);

            List<Dictionary<string, object>> result = new List<Dictionary<string, object>>(appMap.Values);
            result.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b)
            {
                bool aRun = JsonCodec.GetBool(a, "isRunning", false);
                bool bRun = JsonCodec.GetBool(b, "isRunning", false);
                if (aRun != bRun) return bRun.CompareTo(aRun);
                int aUse = JsonCodec.GetInt(a, "useCount", 0);
                int bUse = JsonCodec.GetInt(b, "useCount", 0);
                if (aUse != bUse) return bUse.CompareTo(aUse);
                return string.Compare(
                    JsonCodec.GetString(a, "displayName", ""),
                    JsonCodec.GetString(b, "displayName", ""),
                    StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        private static Dictionary<string, object> CreateAppEntry(
            string id,
            string displayName,
            bool isRunning,
            string exePath,
            Dictionary<string, UsageInfo> usageMap)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = id;
            d["displayName"] = displayName;
            d["isRunning"] = isRunning;
            d["windows"] = new List<object>();

            UsageInfo usage = FindUsage(usageMap, exePath);
            if (usage != null)
            {
                if (usage.UseCount > 0) d["useCount"] = usage.UseCount;
                if (usage.LastUsedUtc > DateTime.MinValue)
                {
                    d["lastUsedDate"] = usage.LastUsedUtc.ToString("yyyy-MM-ddTHH:mm:ssZ");
                }
            }
            return d;
        }

        private static void ScanAppPaths(
            Dictionary<string, Dictionary<string, object>> appMap,
            Dictionary<string, UsageInfo> usageMap)
        {
            RegistryKey[] roots = new RegistryKey[] { Registry.CurrentUser, Registry.LocalMachine };
            for (int r = 0; r < roots.Length; r++)
            {
                try
                {
                    using (RegistryKey key = roots[r].OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths"))
                    {
                        if (key == null) continue;
                        string[] subs = key.GetSubKeyNames();
                        for (int i = 0; i < subs.Length; i++)
                        {
                            try
                            {
                                using (RegistryKey sub = key.OpenSubKey(subs[i]))
                                {
                                    if (sub == null) continue;
                                    string raw = sub.GetValue(null) as string;
                                    string exe = CleanExePath(raw);
                                    if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) continue;
                                    string name = GetExecutableDisplayName(exe);
                                    if (PolicyEngine.IsForbiddenTarget(exe, name)) continue;
                                    string id = "process:" + exe;
                                    if (!appMap.ContainsKey(id))
                                    {
                                        appMap[id] = CreateAppEntry(id, name, false, exe, usageMap);
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
        }

        private static void ScanUninstallApps(
            Dictionary<string, Dictionary<string, object>> appMap,
            Dictionary<string, UsageInfo> usageMap)
        {
            string[] paths = new string[]
            {
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall",
                @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            };
            RegistryKey[] roots = new RegistryKey[] { Registry.CurrentUser, Registry.LocalMachine };
            for (int r = 0; r < roots.Length; r++)
            {
                for (int p = 0; p < paths.Length; p++)
                {
                    try
                    {
                        using (RegistryKey key = roots[r].OpenSubKey(paths[p]))
                        {
                            if (key == null) continue;
                            string[] subs = key.GetSubKeyNames();
                            for (int i = 0; i < subs.Length; i++)
                            {
                                try
                                {
                                    using (RegistryKey sub = key.OpenSubKey(subs[i]))
                                    {
                                        if (sub == null) continue;
                                        string disp = sub.GetValue("DisplayName") as string;
                                        string icon = sub.GetValue("DisplayIcon") as string;
                                        if (string.IsNullOrEmpty(disp) || string.IsNullOrEmpty(icon)) continue;
                                        string exe = CleanExePath(icon);
                                        if (string.IsNullOrEmpty(exe) || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe)) continue;
                                        string lower = Path.GetFileName(exe).ToLowerInvariant();
                                        if (lower.Contains("unins") || lower.Contains("setup") || lower.Contains("update")) continue;
                                        if (PolicyEngine.IsForbiddenTarget(exe, disp)) continue;
                                        string id = "process:" + exe;
                                        if (!appMap.ContainsKey(id))
                                        {
                                            appMap[id] = CreateAppEntry(id, disp.Trim(), false, exe, usageMap);
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }
            }
        }

        private static string CleanExePath(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string s = Environment.ExpandEnvironmentVariables(raw.Trim());
            if (s.StartsWith("\""))
            {
                int end = s.IndexOf('"', 1);
                if (end > 1) s = s.Substring(1, end - 1);
            }
            int comma = s.IndexOf(',');
            if (comma > 0) s = s.Substring(0, comma);
            s = s.Trim().Trim('"');
            return s;
        }

        private static Dictionary<string, UsageInfo> ReadUserAssistUsage()
        {
            Dictionary<string, UsageInfo> map = new Dictionary<string, UsageInfo>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey ua = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist"))
                {
                    if (ua == null) return map;
                    string[] guids = ua.GetSubKeyNames();
                    for (int g = 0; g < guids.Length; g++)
                    {
                        using (RegistryKey countKey = ua.OpenSubKey(guids[g] + @"\Count"))
                        {
                            if (countKey == null) continue;
                            string[] names = countKey.GetValueNames();
                            for (int i = 0; i < names.Length; i++)
                            {
                                byte[] data = countKey.GetValue(names[i]) as byte[];
                                if (data == null || data.Length < 72) continue;
                                string decoded = Rot13(names[i]);
                                int count = BitConverter.ToInt32(data, 4);
                                long fileTime = BitConverter.ToInt64(data, 60);
                                DateTime dt = DateTime.MinValue;
                                if (fileTime > 0)
                                {
                                    try { dt = DateTime.FromFileTimeUtc(fileTime); } catch { }
                                }
                                string fileName = Path.GetFileName(decoded);
                                if (string.IsNullOrEmpty(fileName)) continue;
                                UsageInfo existing;
                                if (!map.TryGetValue(fileName, out existing))
                                {
                                    existing = new UsageInfo();
                                    map[fileName] = existing;
                                }
                                existing.UseCount += Math.Max(0, count);
                                if (dt > existing.LastUsedUtc) existing.LastUsedUtc = dt;
                            }
                        }
                    }
                }
            }
            catch { }
            return map;
        }

        private static UsageInfo FindUsage(Dictionary<string, UsageInfo> map, string exePath)
        {
            if (map == null || string.IsNullOrEmpty(exePath)) return null;
            string fn = Path.GetFileName(exePath);
            if (string.IsNullOrEmpty(fn)) return null;
            UsageInfo u;
            return map.TryGetValue(fn, out u) ? u : null;
        }

        private static string Rot13(string input)
        {
            char[] arr = input.ToCharArray();
            for (int i = 0; i < arr.Length; i++)
            {
                char c = arr[i];
                if (c >= 'a' && c <= 'z') arr[i] = (char)('a' + ((c - 'a' + 13) % 26));
                else if (c >= 'A' && c <= 'Z') arr[i] = (char)('A' + ((c - 'A' + 13) % 26));
            }
            return new string(arr);
        }

        public static string GetExecutableDisplayName(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return "Unknown App";
            try
            {
                FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrEmpty(fvi.FileDescription) && fvi.FileDescription.Trim().Length > 0)
                {
                    return fvi.FileDescription.Trim();
                }
                if (!string.IsNullOrEmpty(fvi.ProductName) && fvi.ProductName.Trim().Length > 0)
                {
                    return fvi.ProductName.Trim();
                }
            }
            catch { }
            return Path.GetFileNameWithoutExtension(exePath);
        }

        public static void LaunchApp(string appSpec, Dictionary<string, object> meta)
        {
            PolicyEngine.AssertSafeDesktopState();
            if (string.IsNullOrEmpty(appSpec) || appSpec.Trim().Length == 0)
            {
                throw new ArgumentException("app is required");
            }
            string raw = appSpec.Trim();
            if (raw.StartsWith("pid:", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("launch_app does not support pid app identifiers");
            }
            string target = raw;
            if (target.StartsWith("process:", StringComparison.OrdinalIgnoreCase))
            {
                target = target.Substring("process:".Length).Trim();
            }

            if (PolicyEngine.IsForbiddenTarget(target, target))
            {
                throw new InvalidOperationException("product policy blocks this app: " + target);
            }

            string resolved = ResolveLaunchTarget(target);
            if (string.IsNullOrEmpty(resolved))
            {
                throw new InvalidOperationException("launch_app requires an installed app id from list_apps or a launchable executable path");
            }

            string displayName = GetExecutableDisplayName(resolved);
            if (PolicyEngine.IsForbiddenTarget(resolved, displayName))
            {
                throw new InvalidOperationException("product policy blocks this app: " + displayName);
            }

            PolicyEngine.AssertAppApproved("process:" + resolved, displayName, resolved, meta);

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = resolved;
            psi.UseShellExecute = true;
            Process.Start(psi);
        }

        private static string ResolveLaunchTarget(string target)
        {
            if (File.Exists(target)) return Path.GetFullPath(target);
            string[] dirs = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps")
            };
            string candidate = target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? target : (target + ".exe");
            for (int i = 0; i < dirs.Length; i++)
            {
                string full = Path.Combine(dirs[i], candidate);
                if (File.Exists(full)) return full;
            }
            return null;
        }

        public static void ActivateWindow(IntPtr hwnd)
        {
            if (!Win32Native.IsWindow(hwnd))
            {
                throw new InvalidOperationException("Window is no longer valid.");
            }
            if (Win32Native.IsIconic(hwnd))
            {
                Win32Native.ShowWindow(hwnd, Win32Native.SW_RESTORE);
            }
            else if (!Win32Native.IsWindowVisible(hwnd))
            {
                Win32Native.ShowWindow(hwnd, Win32Native.SW_SHOW);
            }

            IntPtr fg = Win32Native.GetForegroundWindow();
            if (fg == hwnd)
            {
                return;
            }

            uint fgPid;
            uint fgThread = fg != IntPtr.Zero ? Win32Native.GetWindowThreadProcessId(fg, out fgPid) : 0;
            uint targetPid;
            uint targetThread = Win32Native.GetWindowThreadProcessId(hwnd, out targetPid);
            uint myThread = Win32Native.GetCurrentThreadId();

            bool attachedFg = false;
            bool attachedTarget = false;
            try
            {
                if (fgThread != 0 && fgThread != myThread)
                {
                    attachedFg = Win32Native.AttachThreadInput(myThread, fgThread, true);
                }
                if (targetThread != 0 && targetThread != myThread)
                {
                    attachedTarget = Win32Native.AttachThreadInput(myThread, targetThread, true);
                }
                Win32Native.BringWindowToTop(hwnd);
                Win32Native.SetForegroundWindow(hwnd);
            }
            finally
            {
                if (attachedTarget) Win32Native.AttachThreadInput(myThread, targetThread, false);
                if (attachedFg) Win32Native.AttachThreadInput(myThread, fgThread, false);
            }
        }

        public static Dictionary<string, object> ToWindowDto(WindowRecord w)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["app"] = w.AppId;
            d["id"] = w.Id;
            if (!string.IsNullOrEmpty(w.Title)) d["title"] = w.Title;
            return d;
        }
    }
}
