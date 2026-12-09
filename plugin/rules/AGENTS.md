# Antigravity Computer Use Routing

Use the `antigravity-computer-use` MCP server (`js`, `js_reset`, `turn_ended`) when automating Windows desktop applications or interacting visually with native GUI windows that cannot be handled cleanly through files or CLI tools.

1. Keep `chrome-task-control` first for regular Chrome browsing and web tasks. Use `antigravity-computer-use` for native Windows apps, OS dialogs outside Chrome, or when `chrome-task-control` cannot handle the target UI.
2. Prefer inspecting the target window with `sky.list_windows()` / `cua.getApp({ windowId })` and using UI Automation actions (`setValue`, `click(elementIndex)`, `performSecondaryAction`) before falling back to pixel coordinates.
3. Never attempt to automate blocked security boundaries (terminals, password managers, antivirus/EDR tools, UAC prompts, lock screen, elevated windows, or Antigravity itself). If blocked, report the block to the user and ask them to handle it manually.
4. If the user stops automation with the physical `Esc` key, stop calling Computer Use tools immediately for that turn and inform the user.
5. Always call `turn_ended` when finished with desktop automation or before asking the user a question so the visual overlay and input hooks release immediately.
