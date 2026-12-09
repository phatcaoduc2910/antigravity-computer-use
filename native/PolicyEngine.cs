using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace AgyComputerUse
{
    internal sealed class ApprovalRequiredException : Exception
    {
        public string AppId;
        public string DisplayName;
        public string ExePath;
        public string Publisher;
        public string RiskLevel;
        public bool AllowPersistentApproval;

        public ApprovalRequiredException(
            string appId,
            string displayName,
            string exePath,
            string publisher,
            string riskLevel,
            bool allowPersistentApproval)
            : base("App approval required: " + displayName)
        {
            AppId = appId;
            DisplayName = displayName;
            ExePath = exePath;
            Publisher = publisher;
            RiskLevel = riskLevel;
            AllowPersistentApproval = allowPersistentApproval;
        }
    }

    internal static class PolicyEngine
    {
        private static readonly HashSet<string> ForbiddenProcessNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Terminals and shells
            "cmd", "powershell", "powershell_ise", "pwsh", "wt", "windowsterminal",
            "conhost", "openconsole", "wsl", "bash", "git-bash", "mintty",
            "alacritty", "wezterm", "wezterm-gui", "kitty", "hyper", "warp",
            "tabby", "cmder", "conemu", "conemu64", "conemu64c", "conemuc",
            "putty", "puttytel", "mobaxterm", "termius", "terminus", "ttermpro",
            "fluentterminal", "terminal",
            // Password managers
            "1password", "1password-browsersupport", "bitwarden", "keepass",
            "keepassxc", "lastpass", "dashlane", "enpass", "nordpass",
            "protonpass", "roboform", "keeperpasswordmanager", "icloudpasswords",
            "identities",
            // Antivirus / EDR / security consoles
            "sechealthui", "securityhealthsystray", "msmpeng", "csfalconcontainer",
            "csfalconservice", "bdagent", "seccenter", "avpui", "avp", "egui",
            "avastui", "avgui", "avgnt", "avira.systray", "avira.oe.systray",
            "avktray", "mbam", "mbamgui", "mcuicnt", "nortonsecurity", "pccntmon",
            "psuaconsole", "cistray", "dwservice", "fs_ui_32", "uistub", "uiwinmgr",
            "zatray", "zlclient", "wrsa", "a2start", "gdsc",
            // OS shell, lock screen, UAC, input hosts
            "lockapp", "consent", "credentialuibroker", "shellexperiencehost",
            "startmenuexperiencehost", "searchapp", "searchhost", "runtimebroker",
            "applicationframehost", "textinputhost", "inputapp", "sihost",
            "ctfmon", "tabtip", "clicktodoapp", "backgroundtaskhost", "csrss",
            // Self-automation prevention
            "antigravity", "agy-computer-use"
        };

        private static readonly string[] ForbiddenDisplaySubstrings = new string[]
        {
            "windows terminal", "command prompt", "windows powershell", "git bash",
            "1password", "bitwarden", "keepass", "lastpass", "dashlane",
            "enpass password manager", "keeper password manager", "icloud passwords",
            "proton pass", "nordpass", "roboform",
            "microsoft defender", "windows security", "crowdstrike", "bitdefender",
            "kaspersky", "eset", "norton", "mcafee", "avast", "avg antivirus",
            "avira", "malwarebytes", "sophos", "trend micro", "webroot",
            "zonealarm", "cloudflare one", "cloudflare warp", "comodo", "dr.web",
            "emsisoft", "f-secure", "g data", "panda dome", "totalav", "clamwin"
        };

        private static readonly HashSet<string> HighRiskProcessNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "regedit", "mmc", "taskmgr", "explorer", "control", "mstsc",
            "teamviewer", "anydesk", "rustdesk", "parsec"
        };

        private static readonly HashSet<string> SessionApprovedApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly object ApprovalLock = new object();

        public static bool AllowsForbiddenTargets()
        {
            return string.Equals(
                Environment.GetEnvironmentVariable("AGY_CUA_ALLOW_FORBIDDEN_TARGETS"),
                "1",
                StringComparison.OrdinalIgnoreCase);
        }

        public static string NormalizeProcessStem(string exePathOrName)
        {
            if (string.IsNullOrEmpty(exePathOrName)) return "";
            string s = exePathOrName.Trim();
            if (s.StartsWith("process:", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring("process:".Length).Trim();
            }
            string file = Path.GetFileNameWithoutExtension(s);
            return (file ?? s).Trim().ToLowerInvariant();
        }

        public static bool IsForbiddenTarget(string exePathOrAppId, string displayName)
        {
            if (AllowsForbiddenTargets()) return false;
            string stem = NormalizeProcessStem(exePathOrAppId);
            if (!string.IsNullOrEmpty(stem) && ForbiddenProcessNames.Contains(stem))
            {
                return true;
            }
            string lowerId = (exePathOrAppId ?? "").ToLowerInvariant();
            if (lowerId.Contains("windowsterminal")) return true;

            string lowerName = (displayName ?? "").ToLowerInvariant();
            for (int i = 0; i < ForbiddenDisplaySubstrings.Length; i++)
            {
                if (lowerName.Contains(ForbiddenDisplaySubstrings[i])) return true;
            }
            return false;
        }

        public static string GetRiskLevel(string exePathOrAppId)
        {
            string stem = NormalizeProcessStem(exePathOrAppId);
            if (HighRiskProcessNames.Contains(stem)) return "high";
            return "low";
        }

        public static void AssertSafeDesktopState()
        {
            string desk = Win32Native.GetInputDesktopName();
            if (desk == null)
            {
                throw new InvalidOperationException(
                    "WINDOWS_SECURE_DESKTOP_BLOCKED: Windows is currently on a secure desktop (UAC or lock screen). Input remains blocked.");
            }
            if (!string.Equals(desk, "Default", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "WINDOWS_SECURE_DESKTOP_BLOCKED: Active input desktop is '" + desk + "'. Input remains blocked.");
            }

            IntPtr fg = Win32Native.GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                uint fgPid;
                Win32Native.GetWindowThreadProcessId(fg, out fgPid);
                string fgPath = Win32Native.GetProcessImagePath(fgPid);
                string fgStem = NormalizeProcessStem(fgPath);
                if (string.Equals(fgStem, "lockapp", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "WINDOWS_SECURE_DESKTOP_BLOCKED: foreground process is LockApp.exe. Ask the user to unlock Windows.");
                }
                if (string.Equals(fgStem, "consent", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "WINDOWS_ELEVATION_PROMPT_BLOCKED: foreground process is Consent.exe (UAC elevation prompt).");
                }
            }
        }

        public static void AssertWindowAllowedForInput(IntPtr hwnd, string appId, string displayName)
        {
            AssertSafeDesktopState();

            if (!Win32Native.IsWindow(hwnd))
            {
                throw new InvalidOperationException("Target window is no longer valid.");
            }

            uint targetPid = AppCatalog.ResolveRealWindowPid(hwnd);
            if (targetPid == 0) Win32Native.GetWindowThreadProcessId(hwnd, out targetPid);
            string exePath = Win32Native.GetProcessImagePath(targetPid);
            string effectiveApp = !string.IsNullOrEmpty(exePath) ? exePath : appId;

            if (IsForbiddenTarget(effectiveApp, displayName))
            {
                throw new InvalidOperationException(
                    "product policy blocks this app: " + (string.IsNullOrEmpty(displayName) ? effectiveApp : displayName));
            }

            int myIntegrity = Win32Native.GetProcessIntegrityLevel((uint)Process.GetCurrentProcess().Id);
            int targetIntegrity = Win32Native.GetProcessIntegrityLevel(targetPid);
            if (targetIntegrity < 0)
            {
                throw new InvalidOperationException(
                    "WINDOWS_INPUT_INTEGRITY_BLOCKED: target process integrity level could not be verified (likely elevated). Input remains blocked.");
            }
            if (myIntegrity > 0 && targetIntegrity > myIntegrity)
            {
                throw new InvalidOperationException(
                    "WINDOWS_ELEVATED_TARGET_BLOCKED: target process has a higher Windows integrity level than the helper. Input remains blocked.");
            }
        }

        public static void AssertAppApproved(string appId, string displayName, string exePath, Dictionary<string, object> meta)
        {
            if (string.Equals(Environment.GetEnvironmentVariable("AGY_CUA_SKIP_APPROVAL"), "1", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string canonical = CanonicalApprovalKey(appId, exePath);
            string approvedInMeta = JsonCodec.GetString(meta, "x-agy-cua-approved-app", null);
            lock (ApprovalLock)
            {
                if (!string.IsNullOrEmpty(approvedInMeta) &&
                    (string.Equals(approvedInMeta, canonical, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(approvedInMeta, appId, StringComparison.OrdinalIgnoreCase)))
                {
                    SessionApprovedApps.Add(canonical);
                    return;
                }
                if (SessionApprovedApps.Contains(canonical))
                {
                    return;
                }
            }

            string publisher = GetAuthenticodePublisher(exePath);
            string risk = GetRiskLevel(exePath ?? appId);
            throw new ApprovalRequiredException(
                canonical,
                string.IsNullOrEmpty(displayName) ? Path.GetFileName(exePath ?? appId) : displayName,
                exePath ?? "",
                publisher ?? "Unknown publisher",
                risk,
                true);
        }

        public static string CanonicalApprovalKey(string appId, string exePath)
        {
            if (!string.IsNullOrEmpty(exePath))
            {
                return "process:" + exePath.Trim();
            }
            return (appId ?? "").Trim();
        }

        public static string GetAuthenticodePublisher(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return null;
            try
            {
                X509Certificate cert = X509Certificate.CreateFromSignedFile(filePath);
                if (cert != null)
                {
                    X509Certificate2 cert2 = new X509Certificate2(cert);
                    string cn = cert2.GetNameInfo(X509NameType.SimpleName, false);
                    bool trusted = VerifyAuthenticodeSignature(filePath);
                    return trusted ? (cn + " (Verified)") : (cn + " (Unverified signature)");
                }
            }
            catch { }
            return null;
        }

        public static bool VerifyAuthenticodeSignature(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;
            IntPtr pathPtr = Marshal.StringToCoTaskMemUni(filePath);
            IntPtr fileInfoPtr = IntPtr.Zero;
            try
            {
                Win32Native.WINTRUST_FILE_INFO fileInfo = new Win32Native.WINTRUST_FILE_INFO();
                fileInfo.cbStruct = (uint)Marshal.SizeOf(typeof(Win32Native.WINTRUST_FILE_INFO));
                fileInfo.pcwszFilePath = pathPtr;

                fileInfoPtr = Marshal.AllocCoTaskMem(Marshal.SizeOf(typeof(Win32Native.WINTRUST_FILE_INFO)));
                Marshal.StructureToPtr(fileInfo, fileInfoPtr, false);

                Win32Native.WINTRUST_DATA data = new Win32Native.WINTRUST_DATA();
                data.cbStruct = (uint)Marshal.SizeOf(typeof(Win32Native.WINTRUST_DATA));
                data.dwUIChoice = 2; // WTD_UI_NONE
                data.fdwRevocationChecks = 0; // WTD_REVOKE_NONE
                data.dwUnionChoice = 1; // WTD_CHOICE_FILE
                data.pFile = fileInfoPtr;
                data.dwStateAction = 1; // WTD_STATEACTION_VERIFY
                data.dwProvFlags = 0x00000010; // WTD_REVOCATION_CHECK_NONE

                Guid action = Win32Native.WINTRUST_ACTION_GENERIC_VERIFY_V2;
                int hr = Win32Native.WinVerifyTrust(IntPtr.Zero, ref action, ref data);

                data.dwStateAction = 2; // WTD_STATEACTION_CLOSE
                Win32Native.WinVerifyTrust(IntPtr.Zero, ref action, ref data);
                return hr == 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (fileInfoPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(fileInfoPtr);
                if (pathPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(pathPtr);
            }
        }
    }
}
