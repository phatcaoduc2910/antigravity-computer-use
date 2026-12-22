import { fileURLToPath } from "node:url";
import path from "node:path";
import { ComputerUsePipeBroker } from "./pipe-broker.mjs";
import { TrustedSkyService } from "./trusted-service.mjs";
import { SandboxedReplVm } from "./untrusted-vm.mjs";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const DEFAULT_HELPER_PATH = path.resolve(__dirname, "..", "bin", "agy-computer-use.exe");
const HELPER_PATH = process.env.AGY_CUA_HELPER_PATH?.trim() || DEFAULT_HELPER_PATH;

const PROTOCOL_VERSION = "2024-11-05";

const JS_TOOL_DESCRIPTION = [
  "Control Windows desktop applications inside a persistent, sandboxed JavaScript REPL (Antigravity Computer Use).",
  "Both `sky` (window2 API) and `cua` (TinySky Alt API) are preloaded globally. Store cross-cell state on `globalThis`.",
  "Use `nodeRepl.write(...)` for text output. Screenshots returned by `sky.get_window_state(...)`, `app.getScreenshot()`, or `cua.desktop.getScreenshot()` are emitted automatically as images.",
  "Safety: Terminals, password managers, antivirus/security apps, UAC/Lock screen, elevated windows, Win/Meta keys, and Antigravity itself are blocked in native policy. Physical Esc, the floating dock Stop button, or physical user mouse movement (mouse yield) pauses/stops actions immediately.",
  "Start by listing apps/windows: `globalThis.apps = await sky.list_apps(); nodeRepl.write(JSON.stringify(apps, null, 2));` or `await cua.getState();`.",
].join("\n");

const TOOLS = [
  {
    name: "js",
    description: JS_TOOL_DESCRIPTION,
    inputSchema: {
      type: "object",
      properties: {
        code: {
          type: "string",
          description: "JavaScript cell to run in the persistent Computer Use REPL (top-level await supported).",
        },
        title: {
          type: "string",
          description: "Short human-readable summary of what this cell does.",
        },
      },
      required: ["code"],
    },
  },
  {
    name: "js_reset",
    description: "Reset the persistent Computer Use JavaScript REPL context and clear globalThis state.",
    inputSchema: {
      type: "object",
      properties: {},
    },
  },
  {
    name: "turn_ended",
    description: "Signal turn completion to dismiss the Antigravity Computer Use overlay, release input hooks, and clear active turn state.",
    inputSchema: {
      type: "object",
      properties: {
        reason: {
          type: "string",
          description: "Optional reason for ending the turn.",
        },
      },
    },
  },
];

let pendingImages = [];
const broker = new ComputerUsePipeBroker({ helperPath: HELPER_PATH });
let trustedService = null;
let replVm = null;
let useContentLengthFraming = false;

function writeMessage(obj) {
  const json = JSON.stringify(obj);
  if (useContentLengthFraming) {
    const len = Buffer.byteLength(json, "utf8");
    process.stdout.write(`Content-Length: ${len}\r\n\r\n${json}`);
  } else {
    process.stdout.write(`${json}\n`);
  }
}

function sendResult(id, result) {
  writeMessage({ jsonrpc: "2.0", id, result });
}

function sendError(id, code, message) {
  writeMessage({ jsonrpc: "2.0", id, error: { code, message } });
}

function dataUrlToMcpImage(dataUrl) {
  const comma = dataUrl.indexOf(",");
  if (comma === -1) return null;
  const header = dataUrl.slice(5, comma);
  const mimeType = header.split(";")[0] || "image/jpeg";
  const data = dataUrl.slice(comma + 1);
  return { type: "image", data, mimeType };
}

async function ensureRuntime() {
  if (replVm) return;
  const pipePath = await broker.start();
  trustedService = new TrustedSkyService({
    pipePath,
    onEmitImage: (dataUrl) => {
      pendingImages.push(dataUrl);
    },
  });
  replVm = new SandboxedReplVm({ trustedService });
}

async function handleToolCall(name, args) {
  await ensureRuntime();

  if (name === "js_reset") {
    replVm.reset();
    return { content: [{ type: "text", text: "Computer Use JavaScript REPL reset." }] };
  }

  if (name === "turn_ended") {
    await trustedService.endTurn();
    return { content: [{ type: "text", text: "Turn ended; overlay dismissed and input monitor released." }] };
  }

  if (name === "js") {
    const code = typeof args?.code === "string" ? args.code : "";
    if (!code.trim()) {
      return { isError: true, content: [{ type: "text", text: "code is required" }] };
    }
    pendingImages = [];
    try {
      const output = await replVm.runCell(code);
      const content = [];
      if (output) {
        content.push({ type: "text", text: output });
      }
      for (const dataUrl of pendingImages) {
        const img = dataUrlToMcpImage(dataUrl);
        if (img) content.push(img);
      }
      if (content.length === 0) {
        content.push({ type: "text", text: "OK" });
      }
      return { content };
    } catch (err) {
      const message = err instanceof Error ? err.message : String(err);
      return { isError: true, content: [{ type: "text", text: message }] };
    } finally {
      pendingImages = [];
    }
  }

  throw new Error(`Unknown tool: ${name}`);
}

async function handleRpc(msg) {
  if (!msg || typeof msg !== "object") return;
  const { id, method, params } = msg;
  const isNotification = id === undefined || id === null;

  try {
    switch (method) {
      case "initialize": {
        const clientVersion = params?.protocolVersion || PROTOCOL_VERSION;
        sendResult(id, {
          protocolVersion: clientVersion,
          capabilities: { tools: {} },
          serverInfo: {
            name: "antigravity-computer-use",
            version: "1.1.0",
          },
          instructions:
            "Antigravity Computer Use provides a persistent sandboxed JavaScript REPL (`js`, `js_reset`, `turn_ended`) backed by native Windows UI Automation, occluded window capture, interactive floating mini-dock (excluded from capture with auto-repin), user-first mouse yield, and physical Escape kill-switch.",
        });
        return;
      }

      case "notifications/initialized":
      case "notifications/cancelled":
        return;

      case "ping":
        if (!isNotification) sendResult(id, {});
        return;

      case "tools/list":
        sendResult(id, { tools: TOOLS });
        return;

      case "tools/call": {
        const toolName = params?.name;
        const toolArgs = params?.arguments || {};
        const result = await handleToolCall(toolName, toolArgs);
        sendResult(id, result);
        return;
      }

      default:
        if (!isNotification) {
          sendError(id, -32601, `Method not found: ${method}`);
        }
    }
  } catch (err) {
    if (!isNotification) {
      sendError(id, -32000, err instanceof Error ? err.message : String(err));
    }
  }
}

// Stdio parser supporting both LSP Content-Length framing and NDJSON lines
let stdinBuf = Buffer.alloc(0);
let processing = Promise.resolve();

function enqueue(msg) {
  processing = processing.then(() => handleRpc(msg)).catch(() => {});
}

function drainStdin() {
  for (;;) {
    if (stdinBuf.length === 0) return;

    // Trim leading blank lines
    let skip = 0;
    while (skip < stdinBuf.length && (stdinBuf[skip] === 0x0d || stdinBuf[skip] === 0x0a)) {
      skip++;
    }
    if (skip > 0) stdinBuf = stdinBuf.subarray(skip);
    if (stdinBuf.length === 0) return;

    const head = stdinBuf.subarray(0, Math.min(stdinBuf.length, 32)).toString("ascii");
    if (head.toLowerCase().startsWith("content-length:")) {
      useContentLengthFraming = true;
      const sepIdx = stdinBuf.indexOf("\r\n\r\n");
      if (sepIdx === -1) return;
      const headerStr = stdinBuf.subarray(0, sepIdx).toString("ascii");
      const m = /content-length:\s*(\d+)/i.exec(headerStr);
      if (!m) {
        stdinBuf = stdinBuf.subarray(sepIdx + 4);
        continue;
      }
      const len = Number(m[1]);
      const total = sepIdx + 4 + len;
      if (stdinBuf.length < total) return;
      const body = stdinBuf.subarray(sepIdx + 4, total).toString("utf8");
      stdinBuf = stdinBuf.subarray(total);
      try {
        enqueue(JSON.parse(body));
      } catch {
        // Ignore malformed frame
      }
    } else {
      const nl = stdinBuf.indexOf(0x0a);
      if (nl === -1) return;
      const line = stdinBuf.subarray(0, nl).toString("utf8").trim();
      stdinBuf = stdinBuf.subarray(nl + 1);
      if (!line) continue;
      try {
        enqueue(JSON.parse(line));
      } catch {
        // Ignore malformed line
      }
    }
  }
}

process.stdin.on("data", (chunk) => {
  stdinBuf = Buffer.concat([stdinBuf, Buffer.isBuffer(chunk) ? chunk : Buffer.from(chunk)]);
  drainStdin();
});

async function shutdown() {
  try {
    if (trustedService) {
      await trustedService.endTurn().catch(() => {});
      trustedService.close();
    }
  } finally {
    await broker.dispose().catch(() => {});
  }
}

process.stdin.on("end", () => {
  processing.finally(() => shutdown().finally(() => process.exit(0)));
});
process.on("SIGINT", () => {
  shutdown().finally(() => process.exit(0));
});
process.on("SIGTERM", () => {
  shutdown().finally(() => process.exit(0));
});
