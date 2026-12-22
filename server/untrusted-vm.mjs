import { randomUUID } from "node:crypto";
import vm from "node:vm";

const MAX_OUTPUT_CHARS = 80000;

function formatAccessibilityText(state) {
  const ax = state?.accessibility;
  if (!ax) return `Accessibility state unavailable for window ${state?.window?.id}.`;
  const parts = [ax.tree];
  if (ax.focused_element) parts.push(`Focused element: ${ax.focused_element}`);
  if (ax.selected_text) parts.push(`Selected text: ${ax.selected_text}`);
  if (Array.isArray(ax.selected_elements) && ax.selected_elements.length > 0) {
    parts.push(`Selected elements:\n${ax.selected_elements.join("\n")}`);
  }
  if (ax.document_text) parts.push(`Document text:\n${ax.document_text}`);
  return parts.join("\n\n");
}

function buildSkyProxy(rpcFn, methods) {
  const targetObj = { target: "windows" };
  for (const name of methods) {
    if (name === "then" || name === "drag_handle") continue;
    targetObj[name] = (...args) => rpcFn("sky", { type: "execute", method: name, args });
  }
  targetObj.drag_handle = () => {
    const id = randomUUID();
    return Object.freeze({
      start: (point) => rpcFn("sky", { type: "drag_start", handle_id: id, point }),
      move_to: (point) => rpcFn("sky", { type: "drag_move", handle_id: id, point }),
      end: () => rpcFn("sky", { type: "drag_end", handle_id: id }),
    });
  };
  Object.freeze(targetObj);
  return new Proxy(targetObj, {
    get(target, prop) {
      return Reflect.get(target, prop);
    },
    set() {
      throw new TypeError("sky runtime object is read-only");
    },
    defineProperty() {
      throw new TypeError("sky runtime object is read-only");
    },
    deleteProperty() {
      throw new TypeError("sky runtime object is read-only");
    },
  });
}

function bindWindowsApp(sky, initialWindow, writeFn) {
  let win = initialWindow;
  let screenshots = [];

  function resolveScreenshotId(opts) {
    if (opts?.screenshotId) {
      if (!screenshots.some((s) => s.id === opts.screenshotId)) {
        throw new Error("screenshotId must match a region from the latest screenshot observation.");
      }
      return opts.screenshotId;
    }
    return screenshots[0]?.id;
  }

  async function capture({ include_text, include_screenshot }) {
    screenshots = [];
    const state = await sky.get_window_state({ window: win, include_text, include_screenshot });
    if (state?.window) win = state.window;
    screenshots = Array.isArray(state?.screenshots) ? state.screenshots : [];
    return state;
  }

  return Object.freeze({
    get window() {
      return win;
    },
    async getAXState(opts) {
      const state = await capture({ include_text: true, include_screenshot: false });
      const text = formatAccessibilityText(state);
      if (opts?.emit !== false) writeFn(text);
      return text;
    },
    async getScreenshot() {
      const state = await capture({ include_text: false, include_screenshot: true });
      return state.screenshots?.[0] ?? null;
    },
    async getAXStateAndScreenshot(opts) {
      const state = await capture({ include_text: true, include_screenshot: true });
      const text = formatAccessibilityText(state);
      if (opts?.emit !== false) writeFn(text);
      return { state: text, screenshot: state.screenshots?.[0] ?? null };
    },
    click(target, opts) {
      const payload = { window: win };
      if (Array.isArray(target)) {
        payload.x = target[0];
        payload.y = target[1];
        const sid = resolveScreenshotId(opts);
        if (sid) payload.screenshotId = sid;
      } else {
        payload.element_index = target;
      }
      if (opts?.mouseButton) payload.mouse_button = opts.mouseButton;
      if (opts?.clickCount) payload.click_count = opts.clickCount;
      return sky.click(payload);
    },
    drag(from, to, opts) {
      const payload = { window: win, from_x: from[0], from_y: from[1], to_x: to[0], to_y: to[1] };
      const sid = resolveScreenshotId(opts);
      if (sid) payload.screenshotId = sid;
      return sky.drag(payload);
    },
    scroll(point, direction, opts) {
      if (!Array.isArray(point) || typeof opts?.pixels !== "number" || opts.pixels <= 0) {
        throw new Error("Windows scroll requires [x, y], direction, and { pixels > 0 }.");
      }
      const px = Math.round(opts.pixels);
      let scrollX = 0;
      let scrollY = 0;
      switch (direction) {
        case "up":
        case "u":
          scrollY = -px;
          break;
        case "down":
        case "d":
          scrollY = px;
          break;
        case "left":
        case "l":
          scrollX = -px;
          break;
        case "right":
        case "r":
          scrollX = px;
          break;
        default:
          throw new Error(`Unknown scroll direction: ${direction}`);
      }
      const payload = { window: win, x: point[0], y: point[1], scrollX, scrollY };
      const sid = resolveScreenshotId(opts);
      if (sid) payload.screenshotId = sid;
      return sky.scroll(payload);
    },
    setValue(elementIndex, value) {
      return sky.set_value({ window: win, element_index: elementIndex, value });
    },
    typeText(text) {
      return sky.type_text({ window: win, text });
    },
    paste(text) {
      return sky.type_text({ window: win, text });
    },
    pressKey(key) {
      return sky.press_key({ window: win, key });
    },
    performSecondaryAction(elementIndex, action) {
      return sky.perform_secondary_action({ window: win, element_index: elementIndex, action });
    },
    activate() {
      return sky.activate_window({ window: win });
    },
  });
}

function buildTinySkyCua(sky, writeFn) {
  return Object.freeze({
    computer: sky,
    async getState(opts) {
      const apps = await sky.list_apps();
      const state = { computer: { target: "windows", apps } };
      if (opts?.emit !== false) writeFn(JSON.stringify(state, null, 2));
      return state;
    },
    async listApps(opts) {
      const apps = await sky.list_apps();
      if (opts?.emit !== false) writeFn(JSON.stringify(apps, null, 2));
      return apps;
    },
    async listWindows(opts) {
      const windows = await sky.list_windows();
      if (opts?.emit !== false) writeFn(JSON.stringify(windows, null, 2));
      return windows;
    },
    async getApp(selector) {
      if (!selector || typeof selector !== "object" || !Number.isSafeInteger(selector.windowId) || selector.windowId <= 0) {
        throw new Error("Windows getApp requires { windowId } from listApps() or listWindows().");
      }
      const win = await sky.get_window({ id: selector.windowId });
      const app = bindWindowsApp(sky, win, writeFn);
      await app.getAXState({ emit: true });
      return app;
    },
    setDockMode(mode) {
      return sky.set_dock_mode({ mode });
    },
    repinDock() {
      return sky.repin_dock();
    },
    setMouseYield(enabled) {
      return sky.set_mouse_yield({ enabled: Boolean(enabled) });
    },
    desktop: Object.freeze({
      getScreenshot: () => sky.desktop_get_screenshot(),
      click: (input) => sky.desktop_click(input),
      move: (input) => sky.desktop_move(input),
      scroll: (input) => sky.desktop_scroll(input),
      typeText: (text) => sky.desktop_type_text({ text }),
      pressKey: (key) => sky.desktop_press_key({ key }),
      close: () => sky.desktop_close(),
    }),
  });
}

export class SandboxedReplVm {
  constructor({ trustedService }) {
    this.trustedService = trustedService;
    this.context = null;
    this.currentOutputs = [];
    this.currentOutputBytes = 0;
  }

  async ensureInitialized() {
    if (this.context) return;
    const setup = await this.trustedService.handleRpc({ type: "setup" });
    const rpcFn = (service, req) => {
      if (service !== "sky") throw new Error(`Unknown trusted service: ${service}`);
      return this.trustedService.handleRpc(req);
    };

    const writeFn = (val) => {
      const str = typeof val === "string" ? val : JSON.stringify(val, null, 2);
      if (this.currentOutputBytes < MAX_OUTPUT_CHARS) {
        const remaining = MAX_OUTPUT_CHARS - this.currentOutputBytes;
        const slice = str.length > remaining ? `${str.slice(0, remaining)}\n...[truncated]` : str;
        this.currentOutputs.push(slice);
        this.currentOutputBytes += slice.length;
      }
    };

    // Frozen allowlisted environment snapshot (no host secrets, no process.env)
    const safeEnv = Object.freeze({
      CUA_REPL_ENABLED_SURFACES: "computer",
      AGY_CUA_PLATFORM: "windows",
    });

    const nodeRepl = Object.freeze({
      write: writeFn,
      rpc: rpcFn,
      env: safeEnv,
    });

    const sky = buildSkyProxy(rpcFn, setup.methods);
    const cua = buildTinySkyCua(sky, writeFn);

    const sandboxGlobals = {
      nodeRepl,
      sky,
      cua,
      sleep: (ms) => new Promise((r) => setTimeout(r, Math.max(0, Math.min(30000, Number(ms) || 0)))),
      console: Object.freeze({
        log: (...args) => writeFn(args.map((a) => (typeof a === "string" ? a : JSON.stringify(a))).join(" ")),
        warn: (...args) => writeFn(args.map((a) => (typeof a === "string" ? a : JSON.stringify(a))).join(" ")),
        error: (...args) => writeFn(args.map((a) => (typeof a === "string" ? a : JSON.stringify(a))).join(" ")),
      }),
      setTimeout,
      clearTimeout,
      URL,
      URLSearchParams,
      TextEncoder,
      TextDecoder,
    };

    // Isolate VM: disallow eval/new Function/WASM codegen, expose no host Node APIs
    this.context = vm.createContext(sandboxGlobals, {
      name: "antigravity-cua-untrusted-vm",
      codeGeneration: { strings: false, wasm: false },
    });
  }

  reset() {
    this.context = null;
    this.currentOutputs = [];
    this.currentOutputBytes = 0;
  }

  async runCell(code) {
    await this.ensureInitialized();
    this.currentOutputs = [];
    this.currentOutputBytes = 0;

    // Wrap user cell in async IIFE so top-level await works while globalThis persists across cells
    const wrapped = `(async () => {\n${code}\n})()`;
    const script = new vm.Script(wrapped, { filename: "cua-cell.js" });
    const value = await script.runInContext(this.context, { timeout: 30000 });

    if (this.currentOutputs.length === 0 && value !== undefined) {
      const formatted = typeof value === "string" ? value : JSON.stringify(value, null, 2);
      if (formatted !== undefined) this.currentOutputs.push(formatted);
    }

    return this.currentOutputs.join("\n");
  }
}
