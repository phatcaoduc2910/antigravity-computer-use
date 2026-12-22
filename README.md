# Antigravity Computer Use

Plugin điều khiển ứng dụng desktop Windows cho Antigravity, sử dụng JavaScript REPL chạy trong sandbox kết hợp với helper native (.NET Framework 4.8 + WPF + COM UI Automation + Win32).

## Tính năng chính

- **Sandboxed JavaScript REPL (MCP stdio)**: Cung cấp 3 tool `js`, `js_reset`, `turn_ended` chạy trong `node:vm` cô lập (khóa `eval`, `Function`, WebAssembly, không lộ `process`/`fs`/`child_process`). Tích hợp sẵn 2 API `cua` (cấp cao) và `sky` (cấp thấp).
- **Named Pipe Host Broker**: Giao tiếp giữa REPL và helper native qua Windows Named Pipe (`\\.\pipe\antigravity-cua-<pid>-<rand>`) với khung JSON-RPC 2.0 4-byte little-endian.
- **Chụp cửa sổ bị che và UI Automation**:
  - Chụp cửa sổ nền/bị che bằng `PrintWindow(PW_RENDERFULLCONTENT)` kèm cắt viền DWM và ánh xạ tọa độ DPI.
  - Quét cây UI Automation (`UIAutomationClient`) có đánh số phần tử, tự động che trường mật khẩu thành `[password]`.
- **Giao diện trực quan và kiểm soát an toàn**:
  - Lớp phủ WPF xuyên click kết hợp **cửa sổ nổi thu gọn Material You (Floating Mini-Dock)** có thể kéo vị trí, chuyển đổi mượt (`220ms`) giữa thanh gọn (`356x76`) và bảng mở rộng nhật ký thao tác (`356x236`), luôn ẩn khỏi ảnh chụp (`WDA_EXCLUDEFROMCAPTURE`), tự ghim lại lớp trên cùng nếu Windows làm tụt z-order (`repin_dock`), tự bật xuyên click tạm thời nếu mục tiêu nằm ngay bên dưới, và giữ thông báo hoàn tất ngắn sau `turn_ended` (`AGY_CUA_DOCK_IDLE_MS`, mặc định `8000ms`).
  - **Nhường chuột người dùng (`person_moved_the_pointer`)**: hook `WH_MOUSE_LL` phát hiện người dùng di chuột vật lý (>= `28px`) và tự tạm dừng AI ngay lập tức cho đến khi chụp quan sát lại (bật/tắt nhanh ngay trên bảng mở rộng hoặc qua `cua.setMouseYield(bool)`).
  - Hộp thoại xin quyền từng ứng dụng trước lần truy cập đầu tiên (hiển thị icon app, trạng thái chữ ký Authenticode, mức rủi ro, tùy chọn `Allow once` / `Always allow` / `Deny`).
  - Phím cứng **Esc** hoặc nút **Stop** trên cửa sổ nổi dừng ngay lập tức (exit code `130`).
  - Chặn cứng trong native policy: terminal/shell, trình quản lý mật khẩu, phần mềm diệt virus/EDR, UAC/Lock screen, cửa sổ quyền quản trị cao hơn, tổ hợp phím `Win`/`Meta`, và tự thao tác lên chính Antigravity.
- **Stop Hook tự động dọn dẹp**: Khi kết thúc lượt chat, `hooks.json` gọi `server/stop-hook.mjs` gửi tín hiệu tắt overlay và nhả hook nhập liệu.

## Yêu cầu hệ thống

- Windows 10 hoặc Windows 11 (x64)
- Node.js >= 20 (`node` có trong `PATH`)
- .NET Framework 4.8 (có sẵn trên Windows 10/11, không cần cài Visual Studio hay .NET SDK)
- Antigravity đã cài trên máy

## Hướng dẫn cài đặt

### Bước 1: Clone repository

```powershell
git clone https://github.com/phatcaoduc2910/antigravity-computer-use.git
cd antigravity-computer-use
```

### Bước 2: Build helper native và cài plugin vào Antigravity

Chạy một lệnh duy nhất (tự biên dịch `bin\agy-computer-use.exe` bằng `csc.exe` có sẵn trên Windows và sao chép toàn bộ plugin vào `%USERPROFILE%\.gemini\config\plugins\antigravity-computer-use`):

```powershell
node build.mjs -InstallPlugin
```

Nếu muốn chỉ build mà chưa cài plugin:

```powershell
node build.mjs
```

> **Lưu ý về Windows Smart App Control**: Biên dịch trực tiếp trên máy bằng `csc.exe` giúp file `bin\agy-computer-use.exe` được hệ thống tin cậy mà không bị chặn như binary tải sẵn.

### Bước 3: Kiểm tra plugin trong Antigravity

1. Mở lại hoặc bắt đầu lượt mới trong Antigravity.
2. Vào mục quản lý Plugins / Customizations, xác nhận **Antigravity Computer Use** đã bật (`enabled`).
3. Thử yêu cầu Antigravity liệt kê cửa sổ đang mở hoặc thao tác trên Notepad.

## Kiểm thử

### Chạy bộ kiểm thử tự động (E2E)

```powershell
node tests/e2e-test.mjs
```

Bộ test kiểm tra đầy đủ: WPF overlay self-test, `Stop` hook, MCP handshake, cách ly `node:vm`, chặn policy (`cmd.exe`, `powershell.exe`, `Antigravity`, `Win+r`), và thao tác GUI trực tiếp trên cửa sổ WPF thử nghiệm.

### Xem thử giao diện Overlay, cửa sổ nổi và hộp thoại xin quyền

```powershell
.\bin\agy-computer-use.exe --test-overlay 3500
.\bin\agy-computer-use.exe --test-dock 5000
.\bin\agy-computer-use.exe --test-approval
```

## Quản lý quyền ứng dụng

- Nhấn phím cứng **Esc** bất cứ lúc nào để ngắt điều khiển ngay lập tức.
- Danh sách ứng dụng đã chọn `Always allow` được lưu tại `approvals.json` trong thư mục dữ liệu plugin (`%USERPROFILE%\.gemini\antigravity\plugin_data\antigravity-computer-use\approvals.json` hoặc `%LOCALAPPDATA%\AntigravityComputerUse\approvals.json`).
- Có thể xem hoặc thu hồi quyền ngay trong REPL:
  ```js
  await sky.list_approvals();
  await sky.revoke_approval({ app: "process:C:\\Windows\\System32\\notepad.exe" });
  ```

## Cấu trúc thư mục

```text
antigravity-computer-use/
├── assets/        # Icon Antigravity (.ico, .png)
├── native/        # Mã nguồn C# helper Windows (UIA, Capture, Overlay, Policy, Input)
├── server/        # MCP stdio server, node:vm sandbox, Named Pipe broker, Stop hook
├── plugin/        # Manifest plugin.json, mcp_config.json, hooks.json, skill, rules, docs
├── tests/         # Bộ test E2E
├── build.ps1      # Script biên dịch và cài plugin
└── build.mjs      # Wrapper chạy build qua Node.js
```

## Cập nhật trên máy khác và đồng bộ rule định tuyến

Khi cập nhật mã nguồn trên máy khác (ví dụ laptop):

```powershell
git pull
node build.mjs -InstallPlugin
```

Lệnh trên sẽ tự động biên dịch lại helper native (giao diện Material You) và ghi đè `plugin/rules/AGENTS.md` vào plugin đã cài.

Nếu máy đó có quy tắc định tuyến cũ trong `~/.gemini/config/GEMINI.md` (ví dụ ép `chrome-task-control` / `windows-mcp`), thay đoạn rule cũ bằng mục sau để đồng bộ ưu tiên giữa `antigravity-browser` và `antigravity-computer-use`:

```markdown
# Browser & Desktop Automation Routing (`antigravity-browser` & `antigravity-computer-use`)

Regardless of the active model, when a task requires interacting with Chrome web pages or Windows desktop GUIs and cannot be completed cleanly via CLI, file tools, or dedicated API plugins (`gmail`, `gdrive`, `gsheets`, `search_web`):

1. **Chrome / Web Tasks -> `antigravity-browser` First**:
   - Use `antigravity-browser` (`browser_status`, `js`, `turn_ended`) for all in-Chrome tasks: navigating URLs, inspecting Accessibility Trees/DOM, clicking or filling web forms, working with authenticated tabs, multi-tab workflows, Google Docs/Sheets/Slides export, YouTube transcripts, page screenshots, and WebMCP.
   - Do not use desktop automation (`antigravity-computer-use`) to click or read inside Chrome tabs when `antigravity-browser` can handle it.
   - Only fall back to `chrome-task-control` if `antigravity-browser` is disconnected or unavailable. Only use `chrome-devtools` when the user explicitly asks for DevTools debugging/profiling (LCP, performance trace, heap snapshot, network waterfall, cookie or CSS audit).
2. **Windows Desktop & OS Dialogs -> `antigravity-computer-use` First**:
   - Proactively use `antigravity-computer-use` (`js`, `js_reset`, `turn_ended`) for native Windows desktop apps (Notepad, Office, File Explorer, chat apps, Settings, Win32/WPF/Electron apps outside Chrome), OS dialogs outside Chrome's DOM (Windows Open/Save File dialogs, OS Print dialogs, taskbar/tray, remote desktop windows like TeamViewer/AnyDesk), or browser-chrome UI outside the web page.
   - For cross-app workflows (web + desktop), pair `antigravity-browser` for the web portion with `antigravity-computer-use` for the Windows desktop portion.
   - Prefer UI Automation (`cua.getApp({ windowId })`, `setValue`, `click(elementIndex)`) over raw pixel coordinates; use screenshot coordinates only for canvas or remote-desktop windows.
   - Only fall back to `windows-mcp` if `antigravity-computer-use` is unavailable.
3. **Release When Done**:
   - Always call `turn_ended` on `antigravity-browser` and/or `antigravity-computer-use` when finished or before waiting on the user so overlays, debuggers, input hooks, and temporary Tab Groups release cleanly.
4. **Safety & Handoff**:
   - On login, 2FA/OTP, payment, or CAPTCHA screens, hand off to the user instead of asking for credentials or trying to bypass protections.
   - Always confirm with the user before destructive, irreversible, or external side-effect actions (sending messages/emails, submitting payments, deleting data).
```

Nếu máy đó đang bật plugin `chrome-task-control` cũ và không dùng song song, nên tắt plugin đó trong trang Customizations để tránh xung đột rule.

## Gỡ cài đặt

Xóa thư mục `%USERPROFILE%\.gemini\config\plugins\antigravity-computer-use` (hoặc tắt/gỡ trực tiếp trong trang quản lý Plugin của Antigravity).
