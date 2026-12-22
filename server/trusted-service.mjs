import { randomUUID } from "node:crypto";
import net from "node:net";
import { decodeFrames, encodeFrame } from "./pipe-broker.mjs";

const MAX_RECV_FRAME_BYTES = 64 * 1024 * 1024;

function requireFinite(value, label) {
  if (typeof value !== "number" || !Number.isFinite(value)) {
    throw new TypeError(`${label} must be a finite number`);
  }
  return Math.round(value);
}

function requirePositiveInt(value, label) {
  const n = requireFinite(value, label);
  if (n < 1) throw new TypeError(`${label} must be >= 1`);
  return n;
}

function requireNonNegativeInt(value, label) {
  const n = typeof value === "string" && value.trim() !== "" ? Number(value) : value;
  if (!Number.isInteger(n) || n < 0) {
    throw new TypeError(`${label} must be an integer >= 0`);
  }
  return n;
}

function normalizeWindow(win) {
  if (!win || typeof win !== "object" || Array.isArray(win)) {
    throw new TypeError("window must be a Window object returned by list_apps() or list_windows()");
  }
  const id = requireNonNegativeInt(win.id, "window.id");
  const app = typeof win.app === "string" && win.app.trim() ? win.app.trim() : null;
  if (!app) throw new TypeError("window.app must be a non-empty string");
  const normalized = { app, id };
  if (typeof win.title === "string") normalized.title = win.title;
  return normalized;
}

class NamedPipeClient {
  constructor(pipePath) {
    this.pipePath = pipePath;
    this.socket = null;
    this.connecting = null;
    this.nextId = 1;
    this.pending = new Map();
    this.recvBuf = Buffer.alloc(0);
    this.queue = Promise.resolve();
  }

  ensureConnected() {
    if (this.socket && !this.socket.destroyed) return Promise.resolve(this.socket);
    if (this.connecting) return this.connecting;

    this.connecting = new Promise((resolve, reject) => {
      const sock = net.createConnection(this.pipePath);
      const timer = setTimeout(() => {
        sock.destroy();
        reject(new Error("Computer Use native pipe connection timed out"));
      }, 5000);

      sock.once("connect", () => {
        clearTimeout(timer);
        this.socket = sock;
        this.connecting = null;
        this.recvBuf = Buffer.alloc(0);
        sock.on("data", (chunk) => this.onData(sock, chunk));
        sock.on("error", (err) => this.onDisconnect(sock, err));
        sock.on("close", () => this.onDisconnect(sock, new Error("Computer Use native pipe closed")));
        resolve(sock);
      });
      sock.once("error", (err) => {
        clearTimeout(timer);
        this.connecting = null;
        reject(err);
      });
    });
    return this.connecting;
  }

  onData(sock, chunk) {
    if (this.socket !== sock) return;
    this.recvBuf = Buffer.concat([this.recvBuf, Buffer.isBuffer(chunk) ? chunk : Buffer.from(chunk)]);
    let decoded;
    try {
      decoded = decodeFrames(this.recvBuf, MAX_RECV_FRAME_BYTES);
    } catch (err) {
      this.onDisconnect(sock, err);
      sock.destroy();
      return;
    }
    this.recvBuf = decoded.remaining;
    for (const msg of decoded.messages) {
      if (typeof msg.id !== "number") continue;
      const entry = this.pending.get(msg.id);
      if (!entry) continue;
      clearTimeout(entry.timeout);
      this.pending.delete(msg.id);
      if (msg.error) {
        entry.reject(new Error(msg.error.message || "Computer Use native pipe error"));
      } else {
        entry.resolve(msg.result);
      }
    }
  }

  onDisconnect(sock, err) {
    if (this.socket === sock) this.socket = null;
    for (const [id, entry] of this.pending.entries()) {
      clearTimeout(entry.timeout);
      entry.reject(err);
      this.pending.delete(id);
    }
  }

  call(rpcMethod, params, timeoutMs = 310000) {
    const run = this.queue.then(async () => {
      const sock = await this.ensureConnected();
      const id = this.nextId++;
      return new Promise((resolve, reject) => {
        const timeout = setTimeout(() => {
          this.pending.delete(id);
          reject(new Error(`Computer Use native pipe timed out: ${rpcMethod}`));
        }, timeoutMs);
        this.pending.set(id, { resolve, reject, timeout });
        sock.write(encodeFrame({ jsonrpc: "2.0", id, method: rpcMethod, params }));
      });
    });
    this.queue = run.then(
      () => {},
      () => {},
    );
    return run;
  }

  close() {
    if (this.socket && !this.socket.destroyed) {
      this.socket.end();
    }
    this.socket = null;
  }
}

export class TrustedSkyService {
  constructor({ pipePath, onEmitImage }) {
    this.client = new NamedPipeClient(pipePath);
    this.onEmitImage = onEmitImage;
    this.dragHandles = new Map();
    this.sessionId = `agy-${randomUUID()}`;
    this.turnCounter = 1;
    this.currentTurnId = `turn-1`;
  }

  getTurnMetadata() {
    return {
      session_id: this.sessionId,
      turn_id: this.currentTurnId,
    };
  }

  async sendHelper(method, params = {}) {
    return this.client.call("request", {
      method,
      params,
      turnMetadata: this.getTurnMetadata(),
    });
  }

  async endTurn() {
    this.dragHandles.clear();
    const res = await this.sendHelper("end_turn", {});
    this.turnCounter += 1;
    this.currentTurnId = `turn-${this.turnCounter}`;
    return res;
  }

  emitDataUrl(dataUrl) {
    if (typeof dataUrl === "string" && dataUrl.startsWith("data:image/") && typeof this.onEmitImage === "function") {
      this.onEmitImage(dataUrl);
    }
  }

  getMethods() {
    return [
      "service_info",
      "list_apps",
      "list_windows",
      "get_window",
      "launch_app",
      "activate_window",
      "get_window_state",
      "click",
      "move",
      "scroll",
      "scroll_element",
      "drag",
      "type_text",
      "press_key",
      "set_value",
      "perform_secondary_action",
      "diagnostic_state",
      "desktop_get_screenshot",
      "desktop_click",
      "desktop_move",
      "desktop_scroll",
      "desktop_type_text",
      "desktop_press_key",
      "desktop_close",
      "list_approvals",
      "revoke_approval",
      "set_dock_mode",
      "repin_dock",
      "set_mouse_yield",
      "drag_handle",
    ];
  }

  async handleRpc(req) {
    if (!req || typeof req !== "object") throw new Error("Invalid sky RPC payload");

    if (req.type === "setup") {
      return { target: "windows", methods: this.getMethods() };
    }

    if (req.type === "drag_start") {
      const id = String(req.handle_id || randomUUID());
      if (this.dragHandles.has(id)) throw new Error("drag handle already started");
      const pt = req.point || {};
      await this.sendHelper("desktop_mouse_down", {
        x: requireFinite(pt.x, "point.x"),
        y: requireFinite(pt.y, "point.y"),
        drag_id: id,
      });
      this.dragHandles.set(id, true);
      return;
    }

    if (req.type === "drag_move") {
      const id = String(req.handle_id || "");
      if (!this.dragHandles.has(id)) throw new Error("drag handle has not been started");
      const pt = req.point || {};
      await this.sendHelper("desktop_move", {
        x: requireFinite(pt.x, "point.x"),
        y: requireFinite(pt.y, "point.y"),
        drag_id: id,
      });
      return;
    }

    if (req.type === "drag_end") {
      const id = String(req.handle_id || "");
      this.dragHandles.delete(id);
      await this.sendHelper("desktop_mouse_up", { drag_id: id });
      return;
    }

    if (req.type !== "execute") {
      throw new Error(`Unknown sky RPC type: ${req.type}`);
    }

    const method = req.method;
    const args = Array.isArray(req.args) ? req.args : [];
    const input = args[0] && typeof args[0] === "object" ? args[0] : {};

    switch (method) {
      case "service_info":
      case "list_apps":
      case "list_windows":
      case "diagnostic_state":
      case "list_approvals":
      case "desktop_close":
      case "repin_dock":
        return this.sendHelper(method, {});

      case "set_dock_mode": {
        const mode = typeof input === "string" ? input : input.mode;
        if (typeof mode !== "string" || !mode.trim()) throw new TypeError("mode is required ('compact' | 'expanded' | 'hidden')");
        return this.sendHelper("set_dock_mode", { mode: mode.trim() });
      }

      case "set_mouse_yield": {
        const enabled = typeof input === "boolean" ? input : Boolean(input.enabled);
        return this.sendHelper("set_mouse_yield", { enabled });
      }

      case "revoke_approval": {
        const app = typeof input === "string" ? input : input.app;
        if (typeof app !== "string" || !app.trim()) throw new TypeError("app is required");
        return this.sendHelper("revoke_approval", { app: app.trim() });
      }

      case "get_window": {
        const id = requireNonNegativeInt(input.id, "id");
        const params = { id };
        if (typeof input.app === "string" && input.app.trim()) params.app = input.app.trim();
        return this.sendHelper("get_window", params);
      }

      case "launch_app": {
        const app = typeof input.app === "string" && input.app.trim() ? input.app.trim() : null;
        if (!app) throw new TypeError("app is required");
        return this.sendHelper("launch_app", { app });
      }

      case "activate_window":
        return this.sendHelper("activate_window", { window: normalizeWindow(input.window) });

      case "get_window_state": {
        const include_screenshot = input.include_screenshot !== undefined ? Boolean(input.include_screenshot) : true;
        const include_text = input.include_text !== undefined ? Boolean(input.include_text) : false;
        if (!include_screenshot && !include_text) {
          throw new TypeError("get_window_state must request include_text, include_screenshot, or both");
        }
        const state = await this.sendHelper("get_window_state", {
          window: normalizeWindow(input.window),
          include_screenshot,
          include_text,
        });
        if (state && Array.isArray(state.screenshots)) {
          for (const s of state.screenshots) {
            this.emitDataUrl(s.url);
          }
        }
        return state;
      }

      case "click": {
        const win = normalizeWindow(input.window);
        const click_count = input.click_count !== undefined ? requirePositiveInt(input.click_count, "click_count") : 1;
        const mouse_button = input.mouse_button || "left";
        const elemIdx = input.element_index ?? input.elementIndex ?? input.element;
        if (elemIdx !== undefined && elemIdx !== null) {
          return this.sendHelper("click_element", {
            window: win,
            element_index: requireNonNegativeInt(elemIdx, "element_index"),
            click_count,
            mouse_button,
          });
        }
        const params = {
          window: win,
          x: requireFinite(input.x, "x"),
          y: requireFinite(input.y, "y"),
          click_count,
          mouse_button,
        };
        if (input.screenshotId) params.screenshotId = String(input.screenshotId);
        return this.sendHelper("click", params);
      }

      case "move": {
        const params = {
          window: normalizeWindow(input.window),
          x: requireFinite(input.x, "x"),
          y: requireFinite(input.y, "y"),
        };
        if (input.screenshotId) params.screenshotId = String(input.screenshotId);
        return this.sendHelper("move", params);
      }

      case "drag": {
        const params = {
          window: normalizeWindow(input.window),
          from_x: requireFinite(input.from_x, "from_x"),
          from_y: requireFinite(input.from_y, "from_y"),
          to_x: requireFinite(input.to_x, "to_x"),
          to_y: requireFinite(input.to_y, "to_y"),
        };
        if (input.screenshotId) params.screenshotId = String(input.screenshotId);
        return this.sendHelper("drag", params);
      }

      case "scroll": {
        const params = {
          window: normalizeWindow(input.window),
          x: requireFinite(input.x, "x"),
          y: requireFinite(input.y, "y"),
          scrollX: requireFinite(input.scrollX ?? 0, "scrollX"),
          scrollY: requireFinite(input.scrollY ?? 0, "scrollY"),
        };
        if (input.screenshotId) params.screenshotId = String(input.screenshotId);
        return this.sendHelper("scroll", params);
      }

      case "scroll_element":
        return this.sendHelper("scroll_element", {
          window: normalizeWindow(input.window),
          element_index: requireNonNegativeInt(input.element_index, "element_index"),
          direction: String(input.direction || "down"),
          pages: requirePositiveInt(input.pages ?? 1, "pages"),
        });

      case "type_text": {
        if (typeof input.text !== "string") throw new TypeError("text is required");
        return this.sendHelper("type_text", { window: normalizeWindow(input.window), text: input.text });
      }

      case "press_key": {
        if (typeof input.key !== "string" || !input.key.trim()) throw new TypeError("key is required");
        return this.sendHelper("press_key", { window: normalizeWindow(input.window), key: input.key.trim() });
      }

      case "set_value": {
        if (typeof input.value !== "string") throw new TypeError("value is required");
        return this.sendHelper("set_value", {
          window: normalizeWindow(input.window),
          element_index: requireNonNegativeInt(input.element_index, "element_index"),
          value: input.value,
        });
      }

      case "perform_secondary_action": {
        if (typeof input.action !== "string" || !input.action.trim()) throw new TypeError("action is required");
        return this.sendHelper("perform_secondary_action", {
          window: normalizeWindow(input.window),
          element_index: requireNonNegativeInt(input.element_index, "element_index"),
          action: input.action.trim(),
        });
      }

      case "desktop_get_screenshot": {
        const shot = await this.sendHelper("desktop_get_screenshot", {});
        if (shot && shot.url) this.emitDataUrl(shot.url);
        return shot;
      }

      case "desktop_click":
        return this.sendHelper("desktop_click", {
          x: requireFinite(input.x, "x"),
          y: requireFinite(input.y, "y"),
          mouse_button: input.mouse_button || input.button || "left",
          click_count: input.click_count !== undefined ? requirePositiveInt(input.click_count, "click_count") : 1,
        });

      case "desktop_move":
        return this.sendHelper("desktop_move", {
          x: requireFinite(input.x, "x"),
          y: requireFinite(input.y, "y"),
        });

      case "desktop_scroll":
        return this.sendHelper("desktop_scroll", {
          x: requireFinite(input.x, "x"),
          y: requireFinite(input.y, "y"),
          scrollX: requireFinite(input.scrollX ?? 0, "scrollX"),
          scrollY: requireFinite(input.scrollY ?? 0, "scrollY"),
        });

      case "desktop_type_text":
        if (typeof input.text !== "string") throw new TypeError("text is required");
        return this.sendHelper("desktop_type_text", { text: input.text });

      case "desktop_press_key":
        if (typeof input.key !== "string" || !input.key.trim()) throw new TypeError("key is required");
        return this.sendHelper("desktop_press_key", { key: input.key.trim() });

      default:
        throw new Error(`Sky runtime method is not available: ${method}`);
    }
  }

  close() {
    this.client.close();
  }
}
