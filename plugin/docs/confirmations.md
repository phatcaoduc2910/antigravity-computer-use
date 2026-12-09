# Confirmations and Safety Policy

## 1. Native Hard Blocks (Always Enforced in Helper)

The native helper blocks these targets before any screenshot or input is sent:

- **Terminals and shells**: Command Prompt, PowerShell, Windows Terminal, WSL, Git Bash, PuTTY, and third-party terminal emulators.
- **Password managers**: 1Password, Bitwarden, KeePass, KeePassXC, LastPass, Dashlane, Enpass, NordPass, Proton Pass, RoboForm, Keeper, iCloud Passwords.
- **Antivirus, EDR, and security consoles**: Windows Security, Microsoft Defender, CrowdStrike, Bitdefender, Kaspersky, ESET, Norton, McAfee, Avast, AVG, Malwarebytes, and similar tools.
- **System boundaries**: UAC prompts (`Consent.exe`), Lock screen (`LockApp.exe`), non-Default secure desktops, elevated higher-integrity windows, and `Win`/`Meta`/`Super` key chords.
- **Self-automation**: Antigravity and `agy-computer-use.exe` windows cannot be controlled.

Never try to circumvent these blocks.

## 2. Per-App Approval Modal

Before accessing an unapproved application for the first time, the native helper triggers a WPF approval modal showing:
- Application icon and display name
- Authenticode publisher verification status
- Risk level (`low` or `high`, where system/remote admin apps like `regedit`, `taskmgr`, `explorer`, `mstsc`, `TeamViewer`, and `AnyDesk` are marked high risk)
- User choices: **Allow once** (current session), **Always allow** (saved to `approvals.json`), or **Deny**

## 3. Action Confirmation Tiers

Even after an app is approved, confirm explicitly with the user before executing high-impact UI actions:

1. **Read and navigate** (listing windows, inspecting UIA trees, taking screenshots, scrolling, switching tabs): proceed normally within the user's request.
2. **Local reversible edits** (typing into a draft, editing local notes, selecting filters): proceed when clearly part of the requested task.
3. **External side effects** (sending messages or emails, posting publicly, submitting web forms, inviting/sharing files, placing orders or payments, booking): stop, call `turn_ended`, summarize the exact details, and ask for explicit user confirmation first.
4. **Destructive or security-sensitive actions** (deleting files or accounts, emptying trash, changing passwords/MFA/permissions, installing software, modifying system settings): stop, call `turn_ended`, and require explicit confirmation or ask the user to perform the step directly.

## 4. Physical Escape and User Takeover

- Pressing physical **Esc** terminates the active turn immediately with exit code `130`. Stop all further Computer Use calls in that turn and notify the user.
- Moving the physical mouse or pressing keys during automation triggers a user-intervention pause until the next explicit observation confirms the user is not actively typing or clicking.
