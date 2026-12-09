import { spawn } from "node:child_process";
import { randomBytes, randomUUID } from "node:crypto";
import { existsSync, mkdirSync, readFileSync, renameSync, writeFileSync } from "node:fs";
import net from "node:net";
import os from "node:os";
import path from "node:path";

const MAX_SEND_FRAME_BYTES = 8 * 1024 * 1024;
const MAX_RECV_FRAME_BYTES = 64 * 1024 * 1024;
const ESCAPE_STOP_MESSAGE =
  "Computer Use was stopped by the user with the physical Escape key. Stop your work, do not call further Computer Use tools in this turn, and send a final message noting that the user stopped Computer Use.";

function defaultDataDir() {
  const fromEnv = process.env.AGY_CUA_DATA_DIR?.trim();
  if (fromEnv) return fromEnv;
  const localAppData = process.env.LOCALAPPDATA?.trim();
  if (localAppData) return path.join(localAppData, "AntigravityComputerUse");
  return path.join(os.homedir(), ".antigravity-computer-use");
}

function sanitizeSegment(value) {
  return String(value || "default").replace(/[^A-Za-z0-9._-]/g, "_");
}

function defaultTimeoutForMethod(method) {
  switch (method) {
    case "launch_app":
    case "desktop_get_screenshot":
    case "desktop_type_text":
    case "desktop_paste":
    case "get_window_state":
      return 15000;
    case "show_approval_dialog":
      return 300000;
    default:
      return 10000;
  }
}

export function encodeFrame(payload) {
  const body = Buffer.from(JSON.stringify(payload), "utf8");
  if (body.length > MAX_SEND_FRAME_BYTES) {
    throw new Error(`Computer Use native pipe frame is too large: ${body.length}`);
  }
  const frame = Buffer.allocUnsafe(4 + body.length);
  frame.writeUInt32LE(body.length, 0);
  body.copy(frame, 4);
  return frame;
}

export function decodeFrames(buffer, maxFrameBytes = MAX_RECV_FRAME_BYTES) {
  const messages = [];
  let offset = 0;
  while (buffer.length - offset >= 4) {
    const len = buffer.readUInt32LE(offset);
    if (len > maxFrameBytes) {
      throw new Error(`Computer Use native pipe frame exceeds limit: ${len}`);
    }
    if (buffer.length - offset < 4 + len) break;
    const raw = buffer.subarray(offset + 4, offset + 4 + len).toString("utf8");
    messages.push(JSON.parse(raw));
    offset += 4 + len;
  }
  return { messages, remaining: buffer.subarray(offset) };
}

class ApprovalStore {
  constructor(dataDir) {
    this.dataDir = dataDir;
    this.filePath = path.join(dataDir, "approvals.json");
    this.sessionApproved = new Set();
    this.persistentApproved = new Map();
    this.load();
  }

  load() {
    try {
      if (!existsSync(this.filePath)) return;
      const parsed = JSON.parse(readFileSync(this.filePath, "utf8"));
      if (parsed && typeof parsed === "object" && parsed.apps && typeof parsed.apps === "object") {
        for (const [k, v] of Object.entries(parsed.apps)) {
          this.persistentApproved.set(k.toLowerCase(), v);
        }
      }
    } catch {
      // Ignore malformed cache file
    }
  }

  save() {
    mkdirSync(this.dataDir, { recursive: true });
    const appsObj = {};
    for (const [, v] of this.persistentApproved.entries()) {
      appsObj[v.app] = v;
    }
    const tmp = `${this.filePath}.tmp-${randomUUID()}`;
    writeFileSync(tmp, JSON.stringify({ version: 1, apps: appsObj }, null, 2), "utf8");
    renameSync(tmp, this.filePath);
  }

  isApproved(appKey) {
    const k = String(appKey || "").toLowerCase();
    return this.sessionApproved.has(k) || this.persistentApproved.has(k);
  }

  grant(appKey, displayName, publisher, persist) {
    const k = String(appKey || "").toLowerCase();
    if (persist === "always") {
      this.persistentApproved.set(k, {
        app: appKey,
        displayName,
        publisher,
        grantedAt: new Date().toISOString(),
        scope: "always",
      });
      this.save();
    } else {
      this.sessionApproved.add(k);
    }
  }

  revoke(appKey) {
    const k = String(appKey || "").toLowerCase();
    const removedSession = this.sessionApproved.delete(k);
    const removedPersist = this.persistentApproved.delete(k);
    if (removedPersist) this.save();
    return removedSession || removedPersist;
  }

  list() {
    return {
      session: [...this.sessionApproved],
      always: [...this.persistentApproved.values()],
      filePath: this.filePath,
    };
  }
}

class NativeHelperProcess {
  constructor({ helperPath, dataDir, helperEnv }) {
    this.helperPath = helperPath;
    this.dataDir = dataDir;
    this.helperEnv = helperEnv || {};
    this.child = null;
    this.nextId = 1;
    this.pending = new Map();
    this.stdoutBuf = "";
    this.stderrBuf = "";
    this.interruptedTurnKey = null;
    this.activeTurnScope = null;
  }

  interruptFileFor(scope) {
    if (!scope) return null;
    return path.join(
      this.dataDir,
      "interrupts",
      sanitizeSegment(scope.sessionId),
      sanitizeSegment(scope.turnId),
    );
  }

  markTurnInterrupted(scope) {
    if (!scope) return;
    this.interruptedTurnKey = `${scope.sessionId}\0${scope.turnId}`;
    const file = this.interruptFileFor(scope);
    try {
      mkdirSync(path.dirname(file), { recursive: true });
      writeFileSync(file, new Date().toISOString(), "utf8");
    } catch {
      // Best-effort marker write
    }
  }

  isTurnInterrupted(scope) {
    if (!scope) return false;
    const key = `${scope.sessionId}\0${scope.turnId}`;
    if (this.interruptedTurnKey === key) return true;
    const file = this.interruptFileFor(scope);
    return file != null && existsSync(file);
  }

  ensureSpawned() {
    if (this.child && this.child.exitCode === null && this.child.signalCode === null) {
      return this.child;
    }
    if (!existsSync(this.helperPath)) {
      throw new Error(`Native helper executable not found: ${this.helperPath}`);
    }
    const child = spawn(this.helperPath, ["--parent-pid", String(process.pid)], {
      env: { ...process.env, ...this.helperEnv },
      stdio: ["pipe", "pipe", "pipe"],
      windowsHide: true,
    });
    this.child = child;
    this.stdoutBuf = "";
    this.stderrBuf = "";

    child.stdout.setEncoding("utf8");
    child.stderr.setEncoding("utf8");
    child.stdout.on("data", (chunk) => this.onStdout(child, chunk));
    child.stderr.on("data", (chunk) => {
      if (this.child === child) this.stderrBuf += chunk;
    });
    child.on("exit", (code, signal) => {
      if (code === 130) {
        this.markTurnInterrupted(this.activeTurnScope);
      }
      const err =
        code === 130
          ? new Error(ESCAPE_STOP_MESSAGE)
          : new Error(
              `computer-use helper exited (${signal ? `signal ${signal}` : `code ${code}`})${
                this.stderrBuf.trim() ? `: ${this.stderrBuf.trim()}` : ""
              }`,
            );
      this.rejectAllFor(child, err);
      if (this.child === child) this.child = null;
    });
    child.on("error", (err) => {
      this.rejectAllFor(child, err);
      if (this.child === child) this.child = null;
    });
    return child;
  }

  onStdout(child, chunk) {
    if (this.child !== child) return;
    this.stdoutBuf += chunk;
    for (;;) {
      const nl = this.stdoutBuf.indexOf("\n");
      if (nl === -1) return;
      const line = this.stdoutBuf.slice(0, nl).trim();
      this.stdoutBuf = this.stdoutBuf.slice(nl + 1);
      if (!line) continue;
      let msg;
      try {
        msg = JSON.parse(line);
      } catch {
        continue;
      }
      const entry = this.pending.get(msg.id);
      if (!entry) continue;
      clearTimeout(entry.timeout);
      this.pending.delete(msg.id);
      if (msg.ok) {
        entry.resolve({ kind: "result", result: msg.result });
      } else if (msg.approvalRequest) {
        entry.resolve({ kind: "approval", approvalRequest: msg.approvalRequest });
      } else {
        const errMsg = typeof msg.error === "string" ? msg.error : "computer-use helper request failed";
        if (errMsg.startsWith("Computer Use was stopped by the user with the physical Escape key")) {
          this.markTurnInterrupted(entry.turnScope);
        }
        entry.reject(new Error(errMsg));
      }
    }
  }

  rejectAllFor(child, err) {
    for (const [id, entry] of this.pending.entries()) {
      if (entry.child === child) {
        clearTimeout(entry.timeout);
        entry.reject(err);
        this.pending.delete(id);
      }
    }
  }

  rawRequest(method, params, meta, timeoutMs) {
    const child = this.ensureSpawned();
    const id = this.nextId++;
    const effectiveTimeout = timeoutMs ?? defaultTimeoutForMethod(method);
    const turnScope =
      meta && typeof meta.session_id === "string" && typeof meta.turn_id === "string"
        ? { sessionId: meta.session_id, turnId: meta.turn_id }
        : null;
    if (turnScope) this.activeTurnScope = turnScope;

    const payload = {
      window_protocol_version: 1,
      id,
      method,
      params: params ?? {},
      meta: { ...(meta || {}), "x-agy-cua-request-budget-ms": effectiveTimeout },
    };

    return new Promise((resolve, reject) => {
      const timeout = setTimeout(() => {
        if (!this.pending.has(id)) return;
        this.pending.delete(id);
        reject(new Error(`computer-use request timed out: ${method}`));
      }, effectiveTimeout);
      this.pending.set(id, { child, resolve, reject, timeout, turnScope });
      child.stdin.write(`${JSON.stringify(payload)}\n`, "utf8", (err) => {
        if (err) {
          clearTimeout(timeout);
          this.pending.delete(id);
          reject(err);
        }
      });
    });
  }

  async close() {
    const child = this.child;
    if (!child) return;
    try {
      await this.rawRequest("close", {}, {}, 1500);
    } catch {
      try {
        child.kill();
      } catch {
        // Ignore
      }
    }
    this.child = null;
  }
}

export class ComputerUsePipeBroker {
  constructor({ helperPath, dataDir = defaultDataDir(), helperEnv = {} }) {
    this.helperPath = helperPath;
    this.dataDir = dataDir;
    this.approvals = new ApprovalStore(dataDir);
    this.helper = new NativeHelperProcess({ helperPath, dataDir, helperEnv });
    this.pipePath = `\\\\.\\pipe\\antigravity-cua-${process.pid}-${randomBytes(6).toString("hex")}`;
    this.server = null;
    this.sockets = new Set();
    this.activeRequest = false;
  }

  async start() {
    this.server = net.createServer((socket) => {
      this.sockets.add(socket);
      let recvBuf = Buffer.alloc(0);

      const send = (obj) => {
        if (!socket.destroyed) {
          socket.write(encodeFrame(obj));
        }
      };

      socket.on("data", (chunk) => {
        recvBuf = Buffer.concat([recvBuf, Buffer.isBuffer(chunk) ? chunk : Buffer.from(chunk)]);
        let decoded;
        try {
          decoded = decodeFrames(recvBuf, MAX_SEND_FRAME_BYTES);
        } catch {
          socket.destroy();
          return;
        }
        recvBuf = decoded.remaining;
        for (const msg of decoded.messages) {
          this.handleMessage(msg, send);
        }
      });

      socket.on("close", () => {
        this.sockets.delete(socket);
      });
      socket.on("error", () => {
        this.sockets.delete(socket);
      });
    });

    await new Promise((resolve, reject) => {
      this.server.once("error", reject);
      this.server.listen(this.pipePath, () => {
        this.server.off("error", reject);
        resolve();
      });
    });
    return this.pipePath;
  }

  async handleMessage(msg, send) {
    if (!msg || typeof msg !== "object" || msg.jsonrpc !== "2.0") return;
    const id = msg.id;
    const rpcMethod = msg.method;

    if (rpcMethod === "ping") {
      send({ jsonrpc: "2.0", id, result: "pong" });
      return;
    }

    if (rpcMethod === "close") {
      await this.helper.close();
      send({ jsonrpc: "2.0", id, result: null });
      return;
    }

    if (rpcMethod !== "request") {
      send({ jsonrpc: "2.0", id, error: { code: -32601, message: `Unsupported pipe method: ${rpcMethod}` } });
      return;
    }

    const req = msg.params || {};
    const helperMethod = req.method;
    const helperParams = req.params || {};
    const turnMeta = req.turnMetadata || {};
    const isPriority = helperMethod === "end_turn" || helperMethod === "close" || helperMethod === "desktop_close";

    if (this.activeRequest && !isPriority) {
      send({
        jsonrpc: "2.0",
        id,
        error: { code: -32000, message: "Computer Use helper already has an active request" },
      });
      return;
    }

    if (!isPriority) this.activeRequest = true;
    try {
      const result = await this.executeHelperRequest(helperMethod, helperParams, turnMeta);
      send({ jsonrpc: "2.0", id, result });
    } catch (err) {
      send({
        jsonrpc: "2.0",
        id,
        error: { code: -32000, message: err instanceof Error ? err.message : String(err) },
      });
    } finally {
      if (!isPriority) this.activeRequest = false;
    }
  }

  async executeHelperRequest(method, params, turnMeta) {
    if (method === "list_approvals") {
      return this.approvals.list();
    }
    if (method === "revoke_approval") {
      return { revoked: this.approvals.revoke(params.app) };
    }

    const scope =
      turnMeta && typeof turnMeta.session_id === "string" && typeof turnMeta.turn_id === "string"
        ? { sessionId: turnMeta.session_id, turnId: turnMeta.turn_id }
        : null;

    if (method !== "end_turn" && method !== "close" && method !== "desktop_close" && this.helper.isTurnInterrupted(scope)) {
      throw new Error(ESCAPE_STOP_MESSAGE);
    }

    let meta = { ...(turnMeta || {}) };

    // Pre-attach approval if the target window's app is already approved in persisted/session store
    const candidateApp = params?.window?.app || params?.app;
    if (typeof candidateApp === "string" && this.approvals.isApproved(candidateApp)) {
      meta["x-agy-cua-approved-app"] = candidateApp;
    }

    for (let attempt = 0; attempt < 2; attempt++) {
      const reply = await this.helper.rawRequest(method, params, meta);
      if (reply.kind === "result") {
        return reply.result;
      }

      const req = reply.approvalRequest;
      if (this.approvals.isApproved(req.app)) {
        meta = { ...meta, "x-agy-cua-approved-app": req.app };
        continue;
      }

      // Show native Antigravity WPF approval dialog
      const decisionReply = await this.helper.rawRequest("show_approval_dialog", req, {}, 300000);
      const decision = decisionReply.kind === "result" ? decisionReply.result : null;
      if (!decision || decision.action !== "accept") {
        throw new Error(`Computer Use was not approved to use ${req.displayName}`);
      }
      const persist = decision.persist === "always" && req.allowPersistentApproval ? "always" : "session";
      this.approvals.grant(req.app, req.displayName, req.publisher, persist);
      meta = { ...meta, "x-agy-cua-approved-app": req.app };
    }

    throw new Error("Computer Use approval retry limit exceeded");
  }

  async dispose() {
    for (const sock of this.sockets) {
      sock.destroy();
    }
    this.sockets.clear();
    await this.helper.close();
    if (this.server) {
      await new Promise((resolve) => this.server.close(() => resolve()));
      this.server = null;
    }
  }
}
