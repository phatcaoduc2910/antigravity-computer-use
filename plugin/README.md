# Antigravity Computer Use

Native Windows desktop automation plugin for Antigravity.

## Architecture

1. **Sandboxed JavaScript REPL (`server/mcp-server.mjs`, `server/untrusted-vm.mjs`)**
   - Exposes `js`, `js_reset`, and `turn_ended` over MCP stdio.
   - Executes cells in a persistent `node:vm` context with dynamic codegen and WebAssembly disabled, no `process`, `fs`, `child_process`, or network globals.
   - Preloads frozen `sky` (window2 API), `cua` (TinySky Alt API), and `nodeRepl` bridges.
2. **Named Pipe Host Broker (`server/pipe-broker.mjs`, `server/trusted-service.mjs`)**
   - Communicates over a per-session Windows Named Pipe (`\\.\pipe\antigravity-cua-<pid>-<rand>`) using 4-byte little-endian length-prefixed JSON-RPC 2.0 frames.
   - Persists per-app approvals in `%PLUGIN_DATA%\approvals.json` (or `%LOCALAPPDATA%\AntigravityComputerUse\approvals.json`) and tracks Escape-interrupted turns on disk.
3. **Native Windows Helper (`bin/agy-computer-use.exe`)**
   - Captures occluded windows via `PrintWindow(PW_RENDERFULLCONTENT)` with DWM frame cropping and exact DPI coordinate mapping.
   - Builds indexed UI Automation (`UIAutomationClient`) trees with batched `CacheRequest` and automatic password redaction (`[password]`).
   - Enforces a native product blocklist (terminals, password managers, antivirus/EDR consoles, UAC/Lock screen, elevated targets, `Win`/`Meta` keys, and Antigravity self-automation).
   - Displays a click-through WPF glow border and animated cursor paired with an interactive, draggable Material You floating mini-dock (`WDA_EXCLUDEFROMCAPTURE`, automatic z-order repinning, temporary click pass-through if a target coordinate lies underneath, live action feed drawer, mouse-yield toggle, and post-turn idle hold).
   - Runs a dedicated `WH_KEYBOARD_LL` and `WH_MOUSE_LL` monitor: pressing physical `Esc` or clicking **Stop** on the mini-dock stops automation immediately (exit code `130`), and physical user mouse movement (`person_moved_the_pointer`) or keyboard/click input pauses further injected actions until the next observation.
   - Prompts with a native WPF approval dialog (showing app icon, Authenticode publisher, and risk badge) before first access to an unapproved application.
4. **Stop Hook (`hooks.json`, `server/stop-hook.mjs`)**
   - Signals `Local\AntigravityComputerUseTurnEnded` at turn completion so the overlay and input monitor always release cleanly.

## Usage Notes

- Press physical **Esc** or click **Stop** on the floating mini-dock at any time to stop Computer Use immediately.
- Drag the floating mini-dock to any corner, toggle between compact and expanded action-log views, or toggle **Yield mouse** directly from the drawer (or via `AGY_CUA_MOUSE_YIELD=0` / `cua.setMouseYield(false)`). Configure post-turn idle hold with `AGY_CUA_DOCK_IDLE_MS` (default `8000` ms, `0` hides immediately on `turn_ended`).
- Manage saved app approvals from the REPL via `await sky.list_approvals()` and `await sky.revoke_approval({ app })`, or edit `approvals.json` inside the plugin data directory.
- To rebuild from source and reinstall the plugin:
  ```powershell
  node build.mjs -InstallPlugin
  ```
