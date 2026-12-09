import { execFileSync } from "node:child_process";
import { existsSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const helperPath =
  process.env.AGY_CUA_HELPER_PATH?.trim() ||
  path.resolve(__dirname, "..", "bin", "agy-computer-use.exe");

async function drainStdin() {
  if (process.stdin.isTTY) return;
  const chunks = [];
  for await (const chunk of process.stdin) {
    chunks.push(chunk);
  }
}

async function main() {
  await drainStdin();
  if (existsSync(helperPath)) {
    try {
      execFileSync(helperPath, ["turn-ended"], {
        stdio: "ignore",
        timeout: 3000,
        windowsHide: true,
      });
    } catch {
      // Ignore when no active helper process is listening on the named event
    }
  }
  process.stdout.write("{}\n");
}

main().catch(() => {
  process.stdout.write("{}\n");
  process.exit(0);
});
