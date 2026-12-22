# Antigravity Computer Use API Reference

Two frozen global APIs are preloaded in every `js` REPL cell: `cua` (high-level TinySky Alt helper) and `sky` (low-level Windows window2 runtime).

## Globals

- `cua`: High-level Windows window and desktop helper.
- `sky`: Frozen RPC proxy for all native helper methods (`sky.target === "windows"`).
- `nodeRepl.write(value)`: Append text or JSON to the cell output.
- `nodeRepl.env`: Frozen allowlisted environment (`CUA_REPL_ENABLED_SURFACES`, `AGY_CUA_PLATFORM`).
- `sleep(ms)`: Async delay (clamped to `0..30000` ms).
- `console.log / warn / error`: Mirrors output to `nodeRepl.write`.

## High-Level API (`cua`)

### Discovery
- `await cua.getState({ emit = true })` -> `{ computer: { target: "windows", apps } }`
- `await cua.listApps({ emit = true })` -> running apps (with `windows`) and installed apps sorted by usage/recency.
- `await cua.listWindows({ emit = true })` -> visible, non-blocked top-level windows `{ app, id, title, displayName, bounds }`.
- `await cua.getApp({ windowId })` -> binds a window handle and captures its initial UIA tree.

### Bound App Handle (`app`)
- `app.window` -> latest `{ app, id, title, displayName, bounds }`.
- `await app.getAXState({ emit = true })` -> formatted UIA tree, focus, selection, and document text.
- `await app.getScreenshot()` -> captures and emits the window JPEG screenshot `{ id, width, height, scale, bounds, url }`.
- `await app.getAXStateAndScreenshot({ emit = true })` -> captures both UIA tree and screenshot.
- `await app.click(elementIndex | [x, y], { mouseButton = "left", clickCount = 1, screenshotId })`
- `await app.drag([fromX, fromY], [toX, toY], { screenshotId })`
- `await app.scroll([x, y], "up" | "down" | "left" | "right", { pixels, screenshotId })`
- `await app.setValue(elementIndex, value)` -> sets text via UIA `ValuePattern`.
- `await app.typeText(text)` / `await app.paste(text)` -> injects Unicode text via `SendInput`.
- `await app.pressKey(key)` -> sends a key or chord (for example `"Return"`, `"Ctrl+s"`, `"Alt+F4"`, `"Shift+Tab"`). `Win`/`Meta`/`Super` keys are blocked.
- `await app.performSecondaryAction(elementIndex, action)` -> supports `"toggle"`, `"expand"`, `"collapse"`, `"select"`, `"focus"`, `"scroll down"`, `"scroll up"`, `"scroll left"`, `"scroll right"`.
- `await app.activate()` -> restores and foregrounds the window.

### Floating Mini-Dock & Mouse Yield
- `await cua.setDockMode("compact" | "expanded" | "hidden")` -> switches the floating Material You status/control dock between compact strip (`356x76`), expanded live action drawer (`356x236`), or hidden.
- `await cua.repinDock()` -> verifies `WDA_EXCLUDEFROMCAPTURE` and repins the floating mini-dock topmost if another unpinned window slipped above it.
- `await cua.setMouseYield(true | false)` -> enables or disables automatic pause when physical user mouse movement is detected (`person_moved_the_pointer`).

### Full Desktop (`cua.desktop`)
- `await cua.desktop.getScreenshot()`
- `await cua.desktop.click({ x, y, mouse_button = "left", click_count = 1 })`
- `await cua.desktop.move({ x, y })`
- `await cua.desktop.scroll({ x, y, scrollX = 0, scrollY = 0 })`
- `await cua.desktop.typeText(text)`
- `await cua.desktop.pressKey(key)`
- `await cua.desktop.close()`

## Low-Level API (`sky`)

- `await sky.service_info()`
- `await sky.list_apps()`
- `await sky.list_windows()`
- `await sky.get_window({ id })`
- `await sky.launch_app({ app })` (accepts `process:<path>`, executable path, or installed app name)
- `await sky.activate_window({ window })`
- `await sky.get_window_state({ window, include_screenshot = true, include_text = false })`
- `await sky.click({ window, element_index | x, y, screenshotId, mouse_button, click_count })`
- `await sky.move({ window, x, y, screenshotId })`
- `await sky.drag({ window, from_x, from_y, to_x, to_y, screenshotId })`
- `await sky.scroll({ window, x, y, scrollX, scrollY, screenshotId })`
- `await sky.scroll_element({ window, element_index, direction, pages = 1 })`
- `await sky.type_text({ window, text })`
- `await sky.press_key({ window, key })`
- `await sky.set_value({ window, element_index, value })`
- `await sky.perform_secondary_action({ window, element_index, action })`
- `await sky.diagnostic_state()`
- `await sky.list_approvals()`
- `await sky.revoke_approval({ app })`
- `await sky.set_dock_mode({ mode: "compact" | "expanded" | "hidden" })`
- `await sky.repin_dock()`
- `await sky.set_mouse_yield({ enabled: true | false })`
- `const drag = sky.drag_handle(); await drag.start({ x, y }); await drag.move_to({ x, y }); await drag.end();`
