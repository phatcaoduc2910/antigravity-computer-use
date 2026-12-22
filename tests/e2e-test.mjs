import assert from "node:assert/strict";
import { execFileSync, spawn } from "node:child_process";
import { mkdtempSync, rmSync, writeFileSync } from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const projectRoot = path.resolve(__dirname, "..");
const pluginDir = path.join(os.homedir(), ".gemini", "config", "plugins", "antigravity-computer-use");
const mcpEntry = path.join(pluginDir, "server", "mcp-server.mjs");
const helperExe = path.join(pluginDir, "bin", "agy-computer-use.exe");
const stopHookScript = path.join(pluginDir, "server", "stop-hook.mjs");

class McpTestClient {
  constructor(serverPath, env) {
    this.child = spawn(process.execPath, [serverPath], {
      env: { ...process.env, ...env },
      stdio: ["pipe", "pipe", "pipe"],
      windowsHide: true,
    });
    this.nextId = 1;
    this.buf = "";
    this.stderr = "";
    this.pending = new Map();

    this.child.stdout.setEncoding("utf8");
    this.child.stderr.setEncoding("utf8");
    this.child.stdout.on("data", (chunk) => {
      this.buf += chunk;
      for (;;) {
        const nl = this.buf.indexOf("\n");
        if (nl === -1) break;
        const line = this.buf.slice(0, nl).trim();
        this.buf = this.buf.slice(nl + 1);
        if (!line) continue;
        const msg = JSON.parse(line);
        const p = this.pending.get(msg.id);
        if (p) {
          this.pending.delete(msg.id);
          if (msg.error) p.reject(new Error(msg.error.message));
          else p.resolve(msg.result);
        }
      }
    });
    this.child.stderr.on("data", (chunk) => {
      this.stderr += chunk;
    });
  }

  request(method, params = {}) {
    const id = this.nextId++;
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => {
        this.pending.delete(id);
        reject(new Error(`MCP request timed out: ${method}\nstderr: ${this.stderr}`));
      }, 20000);
      this.pending.set(id, {
        resolve: (v) => {
          clearTimeout(timer);
          resolve(v);
        },
        reject: (e) => {
          clearTimeout(timer);
          reject(e);
        },
      });
      this.child.stdin.write(`${JSON.stringify({ jsonrpc: "2.0", id, method, params })}\n`);
    });
  }

  notify(method, params = {}) {
    this.child.stdin.write(`${JSON.stringify({ jsonrpc: "2.0", method, params })}\n`);
  }

  async close() {
    this.child.stdin.end();
    await new Promise((resolve) => {
      this.child.once("exit", resolve);
      setTimeout(() => {
        this.child.kill();
        resolve();
      }, 3000);
    });
  }
}

function compileTestWindowApp(tmpDir) {
  const csPath = path.join(tmpDir, "TestTargetApp.cs");
  const exePath = path.join(tmpDir, "TestTargetApp.exe");
  const src = `
using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

public class TestTargetApp {
    [STAThread]
    public static void Main() {
        Application app = new Application();
        Window win = new Window();
        win.Title = "AgyCuaTestWindow";
        win.Width = 460;
        win.Height = 260;
        win.Left = 120;
        win.Top = 120;
        win.Background = new SolidColorBrush(Color.FromRgb(24, 28, 38));

        StackPanel panel = new StackPanel();
        panel.Margin = new Thickness(20);

        TextBox box = new TextBox();
        box.Name = "InputBox";
        box.Text = "InitialText";
        box.Height = 30;
        box.Margin = new Thickness(0, 0, 0, 12);
        AutomationProperties.SetName(box, "MessageInput");
        panel.Children.Add(box);

        TextBlock lbl = new TextBlock();
        lbl.Name = "StatusLabel";
        lbl.Text = "IDLE";
        lbl.Foreground = Brushes.White;
        lbl.FontSize = 15;
        lbl.Margin = new Thickness(0, 14, 0, 0);

        Button btn = new Button();
        btn.Name = "ApplyButton";
        btn.Content = "Apply Now";
        btn.Width = 140;
        btn.Height = 36;
        btn.HorizontalAlignment = HorizontalAlignment.Left;
        btn.Click += delegate {
            lbl.Text = "APPLIED: " + box.Text;
        };
        panel.Children.Add(btn);
        panel.Children.Add(lbl);

        win.Content = panel;
        app.Run(win);
    }
}
`;
  writeFileSync(csPath, src, "utf8");
  const csc = "C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319\\csc.exe";
  const fw = "C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319";
  const wpf = `${fw}\\WPF`;
  execFileSync(
    csc,
    [
      "/nologo",
      "/target:winexe",
      "/platform:x64",
      `/out:${exePath}`,
      `/reference:${fw}\\System.dll`,
      `/reference:${fw}\\System.Xaml.dll`,
      `/reference:${wpf}\\PresentationCore.dll`,
      `/reference:${wpf}\\PresentationFramework.dll`,
      `/reference:${wpf}\\WindowsBase.dll`,
      csPath,
    ],
    { stdio: "pipe", windowsHide: true },
  );
  return exePath;
}

async function run() {
  const tmpDir = mkdtempSync(path.join(os.tmpdir(), "agy-cua-test-"));
  const dataDir = path.join(tmpDir, "data");
  let testAppProc = null;
  let client = null;

  try {
    // 1. Test overlay + floating mini-dock visual self-tests
    execFileSync(helperExe, ["--test-overlay", "400"], {
      stdio: "pipe",
      timeout: 10000,
      windowsHide: true,
    });
    execFileSync(helperExe, ["--test-dock", "500"], {
      stdio: "pipe",
      timeout: 10000,
      windowsHide: true,
    });
    console.log("[PASS] Native WPF overlay + Material You floating mini-dock self-tests");

    // 2. Test Stop hook script JSON output
    const hookOut = execFileSync(process.execPath, [stopHookScript], {
      cwd: pluginDir,
      input: JSON.stringify({ hookEventName: "Stop", terminationReason: "NO_TOOL_CALL" }),
      encoding: "utf8",
      timeout: 5000,
      windowsHide: true,
    });
    assert.deepEqual(JSON.parse(hookOut.trim()), {});
    console.log("[PASS] Stop hook outputs valid protojson {}");

    // 3. Spawn MCP server pointing at installed plugin copy
    client = new McpTestClient(mcpEntry, {
      AGY_CUA_HELPER_PATH: helperExe,
      AGY_CUA_DATA_DIR: dataDir,
      AGY_CUA_SKIP_APPROVAL: "1",
    });

    const init = await client.request("initialize", {
      protocolVersion: "2024-11-05",
      capabilities: {},
      clientInfo: { name: "e2e-test", version: "1.0.0" },
    });
    assert.equal(init.serverInfo.name, "antigravity-computer-use");
    client.notify("notifications/initialized");

    const ping = await client.request("ping");
    assert.deepEqual(ping, {});

    const toolsRes = await client.request("tools/list");
    const toolNames = toolsRes.tools.map((t) => t.name).sort();
    assert.deepEqual(toolNames, ["js", "js_reset", "turn_ended"]);
    console.log("[PASS] MCP handshake, ping, and tools/list");

    // 4. Sandbox isolation tests
    const sandboxRes = await client.request("tools/call", {
      name: "js",
      arguments: {
        title: "Verify VM isolation",
        code: `
          let evalBlocked = false;
          try { eval("1+1"); } catch (e) { evalBlocked = true; }
          let fnBlocked = false;
          try { Function("return 1")(); } catch (e) { fnBlocked = true; }
          let skyFrozen = false;
          try { sky.hacked = true; } catch (e) { skyFrozen = true; }
          nodeRepl.write(JSON.stringify({
            hasProcess: typeof process !== "undefined",
            hasRequire: typeof require !== "undefined",
            evalBlocked,
            fnBlocked,
            skyFrozen,
            target: sky.target,
          }));
        `,
      },
    });
    assert.ok(!sandboxRes.isError, sandboxRes.content?.[0]?.text);
    const sandboxInfo = JSON.parse(sandboxRes.content[0].text);
    assert.equal(sandboxInfo.hasProcess, false);
    assert.equal(sandboxInfo.hasRequire, false);
    assert.equal(sandboxInfo.evalBlocked, true);
    assert.equal(sandboxInfo.fnBlocked, true);
    assert.equal(sandboxInfo.skyFrozen, true);
    assert.equal(sandboxInfo.target, "windows");
    console.log("[PASS] Sandboxed VM isolation (no process/require/eval/Function, frozen sky)");

    // 5. Native policy guardrail tests over Named Pipe -> native helper
    const policyRes = await client.request("tools/call", {
      name: "js",
      arguments: {
        title: "Verify native policy blocks",
        code: `
          const info = await sky.service_info();
          const diag = await sky.diagnostic_state();
          const blocks = {};
          for (const app of ["cmd.exe", "powershell.exe", "Antigravity"]) {
            try {
              await sky.launch_app({ app });
              blocks[app] = "UNEXPECTED_ALLOW";
            } catch (e) {
              blocks[app] = e.message;
            }
          }
          nodeRepl.write(JSON.stringify({ info, diag, blocks }));
        `,
      },
    });
    assert.ok(!policyRes.isError, policyRes.content?.[0]?.text);
    const policyData = JSON.parse(policyRes.content[0].text);
    assert.equal(policyData.info.name, "agy-computer-use");
    assert.equal(policyData.info.version, "1.1.0");
    assert.ok(policyData.info.capabilities.includes("floating_mini_dock"));
    assert.ok(policyData.info.capabilities.includes("dock_repin"));
    assert.ok(policyData.info.capabilities.includes("mouse_yield"));
    assert.equal(policyData.diag.mouseYieldEnabled, true);
    assert.match(policyData.blocks["cmd.exe"], /product policy blocks/i);
    assert.match(policyData.blocks["powershell.exe"], /product policy blocks/i);
    assert.match(policyData.blocks["Antigravity"], /product policy blocks/i);
    console.log("[PASS] Native helper RPC v1.1.0 + product policy blocks (cmd, powershell, Antigravity)");

    // 6. Live GUI test window E2E (list_windows, UIA tree, occluded capture, setValue, click_element, Win key block)
    const testExe = compileTestWindowApp(tmpDir);
    testAppProc = spawn(testExe, [], { stdio: "ignore" });

    const guiRes = await client.request("tools/call", {
      name: "js",
      arguments: {
        title: "Inspect and interact with test window",
        code: `
          let target = null;
          for (let i = 0; i < 20; i++) {
            const wins = await sky.list_windows();
            target = wins.find((w) => w.title === "AgyCuaTestWindow");
            if (target) break;
            await sleep(200);
          }
          if (!target) throw new Error("Test window not found after waiting");

          globalThis.app = await cua.getApp({ windowId: target.id });
          const obs = await app.getAXStateAndScreenshot({ emit: false });

          const lines = obs.state.split("\\n");
          const editLine = lines.find((l) => l.includes("MessageInput") || l.includes("InitialText"));
          const btnLine = lines.find((l) => l.includes("Apply Now"));
          const editIdx = Number(/^\\s*\\[(\\d+)\\]/.exec(editLine || "")?.[1]);
          const btnIdx = Number(/^\\s*\\[(\\d+)\\]/.exec(btnLine || "")?.[1]);
          if (!Number.isInteger(editIdx) || !Number.isInteger(btnIdx)) {
            throw new Error("Could not find controls in UIA tree:\\n" + obs.state);
          }

          await app.setValue(editIdx, "Hello Antigravity");
          await app.click(btnIdx);
          await sleep(150);
          const after = await app.getAXState({ emit: false });

          let winKeyError = "";
          try {
            await app.pressKey("Win+r");
          } catch (e) {
            winKeyError = e.message;
          }

          // Verify floating mini-dock controls, capture exclusion, repin, and mouse-yield toggle
          const expandedDiag = await cua.setDockMode("expanded");
          const repinRes = await cua.repinDock();
          const compactDiag = await cua.setDockMode("compact");
          const yieldOff = await cua.setMouseYield(false);
          const yieldOn = await cua.setMouseYield(true);
          const deskShot = await cua.desktop.getScreenshot();
          const finalDiag = await sky.diagnostic_state();

          nodeRepl.write(JSON.stringify({
            windowId: target.id,
            screenshotWidth: obs.screenshot?.width,
            screenshotHeight: obs.screenshot?.height,
            appliedOk: after.includes("APPLIED: Hello Antigravity"),
            winKeyError,
            expandedMode: expandedDiag.dockMode,
            compactMode: compactDiag.dockMode,
            repinExcluded: repinRes.excludedFromCapture,
            repinVisible: repinRes.dockVisible,
            yieldOff: yieldOff.mouseYieldEnabled,
            yieldOn: yieldOn.mouseYieldEnabled,
            deskShotOk: Boolean(deskShot && deskShot.width > 100 && deskShot.height > 100),
            finalDockExcluded: finalDiag.dockExcludedFromCapture,
            finalDockVisible: finalDiag.dockVisible,
          }));
        `,
      },
    });
    assert.ok(!guiRes.isError, guiRes.content?.[0]?.text);
    const textBlock = guiRes.content.find((c) => c.type === "text");
    const imgBlock = guiRes.content.find((c) => c.type === "image");
    assert.ok(imgBlock && imgBlock.mimeType === "image/jpeg" && imgBlock.data.length > 500, "Expected JPEG MCP image block");
    const lastLine = textBlock.text.trim().split("\n").pop();
    const guiData = JSON.parse(lastLine);
    assert.ok(guiData.screenshotWidth > 100 && guiData.screenshotHeight > 100);
    assert.equal(guiData.appliedOk, true, "Expected button click to update label with setValue text");
    assert.match(guiData.winKeyError, /product policy blocks/i);
    assert.equal(guiData.expandedMode, "expanded");
    assert.equal(guiData.compactMode, "compact");
    assert.equal(guiData.repinExcluded, true, "Expected floating mini-dock WDA_EXCLUDEFROMCAPTURE");
    assert.equal(guiData.repinVisible, true);
    assert.equal(guiData.yieldOff, false);
    assert.equal(guiData.yieldOn, true);
    assert.equal(guiData.deskShotOk, true);
    assert.equal(guiData.finalDockExcluded, true);
    assert.equal(guiData.finalDockVisible, true);
    console.log(
      `[PASS] Live GUI E2E + Floating Mini-Dock (WDA_EXCLUDEFROMCAPTURE, expand/compact, repin, mouse-yield, JPEG ${guiData.screenshotWidth}x${guiData.screenshotHeight})`,
    );

    // 7. Persistence across cells + js_reset + turn_ended
    const persistRes = await client.request("tools/call", {
      name: "js",
      arguments: { code: `nodeRepl.write(String(Boolean(globalThis.app)));` },
    });
    assert.equal(persistRes.content[0].text, "true");

    await client.request("tools/call", { name: "js_reset", arguments: {} });
    const afterReset = await client.request("tools/call", {
      name: "js",
      arguments: { code: `nodeRepl.write(String(Boolean(globalThis.app)));` },
    });
    assert.equal(afterReset.content[0].text, "false");

    const endRes = await client.request("tools/call", { name: "turn_ended", arguments: {} });
    assert.ok(!endRes.isError);
    console.log("[PASS] REPL persistence, js_reset, and turn_ended");
  } finally {
    if (client) await client.close();
    if (testAppProc) {
      try {
        testAppProc.kill();
      } catch {
        // Ignore
      }
    }
    try {
      rmSync(tmpDir, { recursive: true, force: true });
    } catch {
      // Ignore temp cleanup race
    }
  }
}

run().catch((err) => {
  console.error("[FAIL]", err);
  process.exit(1);
});
