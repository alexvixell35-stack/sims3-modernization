#!/usr/bin/env node
// Runs Ghidra headless on a COPY of the fix8g project, below-normal priority, and prints only the script and error lines.
//   node tools/ghidra/names/run.ts <log name> <analyzeHeadless args...>
//   e.g. node tools/ghidra/names/run.ts facts -noanalysis -readOnly -postScript NameFacts.java <absolute path>/facts.tsv
//   node tools/ghidra/names/run.ts --self-check   (tests the checks and the log filter below; starts nothing)
// NAMES_DIR = folder with fix8g.gpr/.rep (default: game-copy/ghidra-names-a of the main checkout). GHIDRA_INSTALL_DIR, JAVA_HOME: optional.
// HEAP: 4G is enough without analysis; a full analysis needs 8G (docs/handoff/ghidra122-oom-1223.md).
import { execFileSync, spawnSync } from "node:child_process";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";

const [name, ...args] = process.argv.slice(2), win = process.platform === "win32", home = os.homedir();
const die = (s: string) => { console.error(s); process.exit(2); };
// mutant: ["path in log name","|| /[\\\\/]/.test(n)",""]
// mutant: ["original project accepted","/^ghidra(-122)?$/i","/^ghidra$/i"]
// mutant: ["warnings kept","&& !/WARN/.test(l)",""]
// mutant: ["script error exits 0","status || (out.some","status || (!out.some"]
const badArgs = (n?: string, a: string[] = []) => !n || !a.length || /[\\/]/.test(n);
const isOriginal = (d: string) => /^ghidra(-122)?$/i.test(path.basename(d));
const keep = (text: string) => text.split(/\r?\n/).filter((l) => /> |ERROR|Exception|REPORT: (Save|Post)/.test(l) && !/WARN/.test(l));
const exitCode = (status: number | null, out: string[]) => status || (out.some((l) => /ERROR|Exception/.test(l)) ? 1 : 0);
if (name === "--self-check") {
  assert.deepEqual([badArgs(), badArgs("facts"), badArgs("a/b", ["-x"]), badArgs("a\\b", ["-x"]), badArgs("facts", ["-x"])], [true, true, true, true, false]);
  assert.deepEqual(["x/ghidra", "x/Ghidra-122", "x/ghidra-names-a"].map(isOriginal), [true, true, false]);
  const ok = keep("INFO start\r\nINFO NameFacts.java> 5 rows\nWARN x> Exception\nINFO REPORT: Save succeeded"), bad = keep("ERROR REPORT SCRIPT ERROR");
  assert.deepEqual(ok, ["INFO NameFacts.java> 5 rows", "INFO REPORT: Save succeeded"]);
  assert.deepEqual([exitCode(0, ok), exitCode(0, bad), exitCode(3, ok)], [0, 1, 3]); // Ghidra exits 0 when a script fails
  console.log("run self-check ok");
  process.exit(0);
}
if (badArgs(name, args)) die("usage: node tools/ghidra/names/run.ts <log name> <analyzeHeadless args...>");
const common = execFileSync("git", ["-C", import.meta.dirname, "rev-parse", "--path-format=absolute", "--git-common-dir"], { encoding: "utf8", windowsHide: true }).trim();
const dir = path.resolve(process.env.NAMES_DIR ?? path.join(common, "..", "game-copy", "ghidra-names-a"));
if (isOriginal(dir)) die("refusing to touch an original project: " + dir);
if (!fs.existsSync(path.join(dir, "fix8g.gpr"))) die("no fix8g.gpr in " + dir);
if (/^\s*ts3w/im.test(execFileSync(win ? "tasklist" : "ps", win ? [] : ["-eo", "comm"], { encoding: "utf8", windowsHide: true }))) die("a game is running, try later");
if (os.freemem() < 8 * 2 ** 30) die("less than 8 GB RAM free, try later");
const ghidra = process.env.GHIDRA_INSTALL_DIR ?? path.join(home, "tools", "ghidra_12.2", "ghidra_12.2_PUBLIC"), jdk = path.join(home, "tools", "jdk-25-temurin", "jdk-25.0.5.1+2");
const env = { ...process.env, GHIDRA_INSTALL_DIR: ghidra, GHIDRA_HEADLESS_MAXMEM: process.env.HEAP ?? "4G", ...(fs.existsSync(jdk) ? { JAVA_HOME: jdk } : {}) };
fs.mkdirSync(path.join(dir, "work"), { recursive: true });
const log = path.join(dir, "work", name + ".log"), fd = fs.openSync(log, "w");
os.setPriority(os.constants.priority.PRIORITY_BELOW_NORMAL); // the child inherits it
const all = [dir, "fix8g", "-process", "TS3W.exe", "-scriptPath", path.dirname(import.meta.dirname), ...args];
const bat = path.join(ghidra, "support", win ? "analyzeHeadless.bat" : "analyzeHeadless");
const r = win ? spawnSync(`"${bat}" ${all.map((a) => `"${a}"`).join(" ")}`, { env, shell: true, stdio: ["ignore", fd, fd], windowsHide: true }) : spawnSync(bat, all, { env, stdio: ["ignore", fd, fd], windowsHide: true });
const out = keep(fs.readFileSync(log, "utf8"));
console.log(out.slice(-8).map((l) => l.slice(0, 220)).join("\n"));
process.exit(exitCode(r.status, out));
