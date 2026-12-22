# Antigravity Computer Use Routing

Use the `antigravity-computer-use` MCP server (`js`, `js_reset`, `turn_ended`) when automating Windows desktop applications or interacting visually with native GUI windows that cannot be handled cleanly through files or CLI tools.

1. Keep `antigravity-browser` first for all in-Chrome browsing and web page tasks. Use `antigravity-computer-use` for native Windows apps outside Chrome, OS dialogs that Chrome extensions cannot access (Windows Open/Save File dialogs, OS Print dialogs, taskbar/tray, remote desktop windows), browser-chrome UI outside the DOM, or when `antigravity-browser` cannot handle the target UI.
2. Prefer inspecting the target window with `sky.list_windows()` / `cua.getApp({ windowId })` and using UI Automation actions (`setValue`, `click(elementIndex)`, `performSecondaryAction`) before falling back to pixel coordinates.
3. Never attempt to automate blocked security boundaries (terminals, password managers, antivirus/EDR tools, UAC prompts, lock screen, elevated windows, or Antigravity itself). If blocked, report the block to the user and ask them to handle it manually.
4. If the user stops automation with the physical `Esc` key, stop calling Computer Use tools immediately for that turn and inform the user.
5. Always call `turn_ended` when finished with desktop automation or before asking the user a question so the visual overlay and input hooks release immediately.
