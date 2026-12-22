# Windows Computer Use Guidance

## 1. Execution Model

- All automation runs inside a persistent sandboxed JavaScript REPL (`js` tool).
- Store handles (`globalThis.app`, `globalThis.windows`, `globalThis.win`) on `globalThis` to reuse them across cells.
- Emit text with `nodeRepl.write(...)` or `console.log(...)`.
- Screenshots captured via `app.getScreenshot()`, `app.getAXStateAndScreenshot()`, `sky.get_window_state({ ..., include_screenshot: true })`, or `cua.desktop.getScreenshot()` are automatically attached as MCP image blocks.

## 2. Prefer Window-Scoped Control Over Full Desktop

- Start with `await cua.listWindows()` or `await cua.listApps()`.
- Bind to the target window with `globalThis.app = await cua.getApp({ windowId })`.
- Window capture uses `PrintWindow(PW_RENDERFULLCONTENT)` and works even when another window covers the target.
- Only use `cua.desktop.*` when you must interact with menus, popups, or multi-window regions that do not belong to a single window handle.

## 3. Accessibility First, Coordinates Second

- Read the indexed UI Automation tree (`[index] Role "Name" ...`) first.
- Password fields are automatically redacted as `[password]`.
- Use `app.click(index)`, `app.setValue(index, value)`, `app.performSecondaryAction(index, action)`, and `sky.scroll_element(...)` whenever the control appears in the UIA tree.
- When using pixel coordinates (`app.click([x, y])`, `app.drag([x1, y1], [x2, y2])`, `app.scroll([x, y], "down", { pixels: 300 })`), coordinates are relative to the latest screenshot emitted for that window. If the window moves or resizes, capture a fresh screenshot before clicking.

## 4. Handling Common Errors

- **Stale element index or stale screenshot**: Call `await app.getAXState()` or `await app.getScreenshot()` to refresh, then retry with the updated index or coordinates.
- **User intervention & mouse-yield pause (`person_moved_the_pointer`)**: If the user moves the physical mouse beyond the yield threshold (`28px`), clicks, or types while automation is active, input calls refuse immediately and the floating mini-dock shows a paused warning until a fresh observation (`getAXState`, `getScreenshot`, or `desktop.getScreenshot`) confirms the current screen state.
- **Physical Escape or Dock Stop**: Pressing `Esc` or clicking **Stop** on the floating mini-dock stops automation immediately for the current turn. Do not call more Computer Use tools in that turn; inform the user that automation was stopped.
- **Blocked target (`WINDOWS_ELEVATED_TARGET_BLOCKED`, `WINDOWS_SECURE_DESKTOP_BLOCKED`, `product policy blocks this app`)**: Do not retry or try to work around the block. Explain what was blocked and ask the user to perform that step manually.

## 5. Clean Turn Shutdown

Always call `turn_ended` before finishing your reply or asking the user a question. The bundled `Stop` hook also sends a turn-ended signal as a safety net so the overlay and input hooks never remain stuck on screen.
