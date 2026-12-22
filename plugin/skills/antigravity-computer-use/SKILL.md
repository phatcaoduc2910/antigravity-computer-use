---
name: antigravity-computer-use
description: Control Windows desktop applications through the Antigravity Computer Use sandboxed JavaScript REPL (UI Automation, occluded window capture, visual overlay, per-app approvals, and physical Esc kill-switch). Use when automating native Windows apps, desktop GUIs, or visual UI workflows outside Chrome.
---

# Antigravity Computer Use

Use the `antigravity-computer-use` MCP server tools (`js`, `js_reset`, `turn_ended`) to inspect and control Windows desktop applications safely.

## Bundled Reference Docs

Read these files relative to this skill directory when you need detailed rules or method signatures:

- `../../docs/guidance.md` - Windows automation workflow, observation patterns, and troubleshooting
- `../../docs/api.md` - Complete `sky` (window2) and `cua` (TinySky Alt) API reference
- `../../docs/confirmations.md` - Confirmation tiers, safety boundaries, and physical Escape handling

## Core Workflow

1. **Discover open apps and windows first**:
   ```js
   globalThis.apps = await cua.listApps();
   ```
   Or fetch only visible windows:
   ```js
   globalThis.windows = await cua.listWindows();
   ```
2. **Bind to a target window** using its numeric `id` (`windowId`):
   ```js
   globalThis.app = await cua.getApp({ windowId: 123456 });
   ```
   `cua.getApp` captures and emits the UI Automation accessibility tree automatically. Call `await app.getAXStateAndScreenshot()` or `await app.getScreenshot()` whenever visual layout matters.
3. **Prefer UIA element indices over raw coordinates**:
   - Click by index: `await app.click(12)`
   - Set text directly: `await app.setValue(8, "Hello")`
   - Trigger toggle/expand/select: `await app.performSecondaryAction(15, "toggle")`
   - Fall back to screenshot coordinates `[x, y]` only for custom-drawn or canvas controls, and re-capture after window moves or resizes.
4. **Verify after state-changing actions** with `await app.getAXState()` or `await app.getScreenshot()`.
5. **Release cleanly**: Always call the `turn_ended` MCP tool when finished or before waiting on the user.
6. **Reset if needed**: Call `js_reset` if `globalThis` state becomes stale or cluttered.

## Hard Safety Rules

- Do not automate terminals, password managers, antivirus/EDR tools, elevated admin windows, UAC prompts, lock screens, `Win`/`Meta` shortcuts, or Antigravity itself.
- If a native approval dialog appears, wait for the user's decision. If denied, stop and ask the user how to proceed.
- If the user presses physical `Esc`, clicks **Stop** on the floating mini-dock, or moves the physical mouse (`person_moved_the_pointer`) / types, respect the stop or pause signal immediately and re-observe (`getAXState` / `getScreenshot`) before resuming.
- Ask for explicit user confirmation before sending messages/emails, posting publicly, submitting payments, deleting data, or changing account/security settings.
