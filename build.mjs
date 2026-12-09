import { spawnSync } from "node:child_process";
import path from "node:path";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ps1 = path.join(__dirname, "build.ps1");
const args = ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", ps1, ...process.argv.slice(2)];
const res = spawnSync("powershell.exe", args, { stdio: "inherit" });
process.exit(res.status ?? 1);
