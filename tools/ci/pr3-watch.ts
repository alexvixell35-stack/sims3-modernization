// Watch PR #3 of the private dev repo for comments aimed at one laptop (--host <name>), and install itself as a scheduled task.
// Usage: node tools/ci/pr3-watch.ts --host <name> [--once] [--interval-min 30] [--since <ISO>] [--state f] [--log f] [--toast]
//        node tools/ci/pr3-watch.ts --install --host <name> | --uninstall | --status | --self-check
// Host: --host, else "host" in probe-out/ci/config.json (next to the state file), else required. Relevance = mentions of the host name
// and its aliases (HOST_ALIASES); the host's own automated posts (ts3ci claim/release host=<name>, "From <name> build") are skipped.
// State: probe-out/ci/pr3-watch-state.json. First run without state seeds to the newest comment, prints nothing.
// --since <ISO> prints matches from that time on and leaves the state file alone.
// --install is Windows only (Task Scheduler): copies this file to C:\ts3ci\pr3-watch, task ts3-pr3-watch at logon + every 30 min, hidden, user level.
// mutant: ["own post not excluded", "return !isOwnPost(body, host) && relevantRe(host).test(body);", "return relevantRe(host).test(body);"]
// mutant: ["host name not escaped", "[esc(h), ...(HOST_ALIASES[h] ?? [])]", "[h, ...(HOST_ALIASES[h] ?? [])]"]
// mutant: ["host check allows spaces", "/^[a-z0-9][a-z0-9-]{0,30}$/i", "/^.*$/i"]
// mutant: ["alias list ignored", "...(HOST_ALIASES[h] ?? [])", "...[]"]
// mutant: ["text not cut to 160", ".slice(0, 160)", ".slice(0, 1600)"]
import { execFileSync } from "node:child_process";
import { ghDev } from "../harness/gh-dev.ts";
import { appendFileSync, copyFileSync, existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import assert from "node:assert/strict";

const REPO = "rodneypantonial/sims3-modernization-dev";
const PR = 3;
const HERE = dirname(fileURLToPath(import.meta.url));
const TASK = "ts3-pr3-watch";
const DEST = "C:\\ts3ci\\pr3-watch";
let STATE = join(HERE, "..", "..", "probe-out", "ci", "pr3-watch-state.json");

// Regex sources per host, besides the host name itself. Unknown host = just the name.
export const HOST_ALIASES: Record<string, string[]> = {
  lenovo: ["\\bEA\\b", "ea169", "-ea\\b", "to-lenovo", "rc1219"],
  alienware: ["steam167", "to-alienware", "from-lenovo"],
};
const HOST_OK = /^[a-z0-9][a-z0-9-]{0,30}$/i;
const esc = (s: string) => s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

export function relevantRe(host: string): RegExp {
  const h = host.toLowerCase();
  return new RegExp([esc(h), ...(HOST_ALIASES[h] ?? [])].join("|"), "i");
}
export function isOwnPost(body: string, host: string): boolean {
  const b = body.trimStart(), h = esc(host.toLowerCase());
  if (/^<!-- ts3ci-(claim|release)\b/.test(b) && new RegExp(`host=${h}\\b`, "i").test(b.split("-->")[0])) return true;
  return new RegExp(`^From ${h} build`, "i").test(b);
}
export function isRelevant(body: string, host: string): boolean {
  return !isOwnPost(body, host) && relevantRe(host).test(body);
}
export function formatLine(c: { created_at: string; user?: { login?: string }; html_url: string; body: string }): string {
  const text = c.body.replace(/\s+/g, " ").trim().slice(0, 160);
  return `PR3 ${c.created_at} ${c.user?.login ?? "?"} ${c.html_url} :: ${text}`;
}

// ---- Windows install (no real registration in the self-check: only these builders run there)
const psq = (s: string) => `'${s.replace(/'/g, "''")}'`;
// The scheduled command: conhost --headless (no console flash) running the stable copy once.
export function taskArgs(node: string, dest: string, host: string, state: string, log: string): string {
  return `--headless "${node}" "${dest}\\pr3-watch.ts" --once --toast --host ${host} --state "${state}" --log "${log}"`;
}
export function installScript(o: { node: string; dest: string; host: string; state: string; log: string; sysRoot: string }): string {
  const arg = taskArgs(o.node, o.dest, o.host, o.state, o.log);
  return [
    "$ErrorActionPreference='Stop'",
    `$a=New-ScheduledTaskAction -Execute ${psq(o.sysRoot + "\\System32\\conhost.exe")} -Argument ${psq(arg)} -WorkingDirectory ${psq(o.dest)}`,
    `$u=$env:USERDOMAIN+'\\'+$env:USERNAME`,
    `$t=New-ScheduledTaskTrigger -AtLogOn -User $u`,
    `$t.Repetition=(New-ScheduledTaskTrigger -Once -At (Get-Date) -RepetitionInterval (New-TimeSpan -Minutes 30)).Repetition`,
    `$s=New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 5)`,
    `$p=New-ScheduledTaskPrincipal -UserId $u -LogonType Interactive`,
    `Register-ScheduledTask -TaskName ${psq(TASK)} -Action $a -Trigger $t -Settings $s -Principal $p -Force | Out-Null`,
    `Start-ScheduledTask -TaskName ${psq(TASK)}`,
    `for($i=0;$i -lt 60;$i++){Start-Sleep 1;if((Get-ScheduledTask -TaskName ${psq(TASK)}).State -ne 'Running'){break}}`,
    `$r=(Get-ScheduledTaskInfo -TaskName ${psq(TASK)}).LastTaskResult`,
    `"test run result: $r"`,
    `if($r -ne 0){exit 1}`,
  ].join("\n");
}
const ps = (script: string, timeout = 120000) =>
  execFileSync("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", script], { windowsHide: true, encoding: "utf8", timeout, stdio: ["ignore", "pipe", "pipe"] }).trim();

function repoRoot(): string {
  return dirname(execFileSync("git", ["-C", HERE, "rev-parse", "--path-format=absolute", "--git-common-dir"], { windowsHide: true, encoding: "utf8", timeout: 20000 }).trim());
}
function needWindows(): void {
  if (process.platform !== "win32") { console.error("pr3-watch --install/--uninstall/--status: Windows only for now (Task Scheduler)."); process.exit(1); }
}
function install(host: string): void {
  needWindows();
  const tok = ps("if([Environment]::GetEnvironmentVariable('PERSONAL_GITHUB_TOKEN','User')){'set'}else{'unset'}");
  if (tok !== "set") { console.error("PERSONAL_GITHUB_TOKEN is not a user environment variable (set it first; the value is never printed)."); process.exit(1); }
  const root = repoRoot();
  mkdirSync(DEST, { recursive: true });
  copyFileSync(fileURLToPath(import.meta.url), join(DEST, "pr3-watch.ts"));
  const state = join(root, "probe-out", "ci", "pr3-watch-state.json"), log = join(root, "probe-out", "ci", "pr3-watch.log");
  try {
    console.log(ps(installScript({ node: process.execPath, dest: DEST, host, state, log, sysRoot: process.env.SystemRoot ?? "C:\\Windows" })));
  } catch (e) { console.error(`install failed: ${((e as { stdout?: string }).stdout ?? "") + (e as Error).message}`.slice(0, 600)); process.exit(1); }
  console.log(`installed task ${TASK} (host ${host}); log ${log}`);
}
function uninstall(): void {
  needWindows();
  ps(`Unregister-ScheduledTask -TaskName ${psq(TASK)} -Confirm:$false -ErrorAction SilentlyContinue`);
  rmSync(DEST, { recursive: true, force: true });
  console.log(`removed task ${TASK} and ${DEST} (state and log in probe-out/ci are kept)`);
}
function status(): void {
  needWindows();
  console.log(ps(`$t=Get-ScheduledTask -TaskName ${psq(TASK)} -ErrorAction SilentlyContinue;if(-not $t){'task ${TASK}: not installed'}else{$i=Get-ScheduledTaskInfo -TaskName ${psq(TASK)};"task ${TASK}: $($t.State), last run $($i.LastRunTime), last result $($i.LastTaskResult), next run $($i.NextRunTime)";($t.Actions|Select-Object -First 1).Arguments}`));
  const log = join(repoRoot(), "probe-out", "ci", "pr3-watch.log");
  console.log(existsSync(log) ? "last log line: " + (readFileSync(log, "utf8").trimEnd().split("\n").at(-1) ?? "") : "no log yet");
}

function selfCheck(): void {
  const L = "lenovo", A = "alienware";
  assert.ok(isRelevant("Lenovo please rerun", L));
  assert.ok(isRelevant("the EA laptop is free", L));
  assert.ok(isRelevant("build ea169 ready", L));
  assert.ok(isRelevant("kit v0.3.3-ea done", L));
  assert.ok(isRelevant("rc1219 lane kit gate reply", L));
  assert.ok(isRelevant("to-lenovo: take lane 2", L));
  assert.ok(!isRelevant("clean build, great", L));      // "ea" inside words must not match
  assert.ok(!isRelevant("please read the area map", L));
  assert.ok(!isRelevant("-eagle", L));
  assert.ok(!isRelevant("<!-- ts3ci-claim lane=3 host=lenovo -->\nlenovo claims lane 3", L));
  assert.ok(!isRelevant("<!-- ts3ci-release lane=3 host=lenovo -->\nEA", L));
  assert.ok(isRelevant("<!-- ts3ci-claim lane=3 host=alienware -->\nlenovo should skip", L));
  assert.ok(!isRelevant("From lenovo build 123 done", L));
  // second host: its aliases, its own posts, and no cross-talk
  assert.ok(isRelevant("Alienware: steam167 kit is up", A));
  assert.ok(isRelevant("to-alienware: take lane 2", A));
  assert.ok(isRelevant("from-lenovo: results posted", A));
  assert.ok(!isRelevant("the EA laptop is free", A));
  assert.ok(!isRelevant("Lenovo please rerun", A));
  assert.ok(!isRelevant("<!-- ts3ci-claim lane=3 host=alienware -->\nalienware claims lane 3", A));
  assert.ok(isRelevant("<!-- ts3ci-claim lane=3 host=lenovo -->\nalienware should skip", A));
  assert.ok(!isRelevant("From alienware build 9 done", A));
  assert.ok(isRelevant("From lenovo build 9 done, alienware please check", A));
  assert.ok(isRelevant("hello steamdeck", "steamdeck") && !isRelevant("hello lenovo", "steamdeck"));  // unknown host = name only
  assert.ok(isRelevant("hello a.b", "a.b") && !isRelevant("hello axb", "a.b"));                    // name is escaped
  assert.ok(HOST_OK.test("lenovo") && HOST_OK.test("m15-r6") && !HOST_OK.test("a b") && !HOST_OK.test("x;rm") && !HOST_OK.test("") && !HOST_OK.test('a"b'));
  assert.equal(
    formatLine({ created_at: "2026-12-17T01:02:03Z", user: { login: "x" }, html_url: "u", body: "a\n\nb  " + "z".repeat(300) }).split(" :: ")[1].length,
    160,
  );
  // install builders (no registration here)
  const args = taskArgs("C:\\n\\node.exe", DEST, "alienware", "C:\\r\\s.json", "C:\\r\\l.log");
  assert.equal(args, `--headless "C:\\n\\node.exe" "C:\\ts3ci\\pr3-watch\\pr3-watch.ts" --once --toast --host alienware --state "C:\\r\\s.json" --log "C:\\r\\l.log"`);
  const sc = installScript({ node: "C:\\n\\node.exe", dest: DEST, host: "lenovo", state: "C:\\r\\s.json", log: "C:\\r\\l.log", sysRoot: "C:\\Windows" });
  assert.ok(sc.includes("-Argument '--headless \"C:\\n\\node.exe\" \"C:\\ts3ci\\pr3-watch\\pr3-watch.ts\" --once --toast --host lenovo"));
  assert.ok(sc.includes("-Execute 'C:\\Windows\\System32\\conhost.exe'") && sc.includes("-TaskName 'ts3-pr3-watch'"));
  assert.ok(sc.includes("-AtLogOn") && sc.includes("-Minutes 30") && sc.includes("LastTaskResult") && sc.includes("exit 1"));
  assert.ok(!sc.includes("PERSONAL_GITHUB_TOKEN"));
  assert.equal(psq("a'b"), "'a''b'");
  console.log("self-check ok");
}

type Comment = { id: number; created_at: string; user?: { login?: string }; html_url: string; body: string };

function fetchComments(): Comment[] {
  const out = ghDev(["api", `repos/${REPO}/issues/${PR}/comments`, "--paginate", "--slurp"], {
    timeout: 60000, maxBuffer: 64 * 1024 * 1024, stdio: ["ignore", "pipe", "pipe"],
  });
  return (JSON.parse(out) as Comment[][]).flat();
}

let LOG = "";
let TOAST = false;
let HOST = "";

// Print a result line; with --log also append it with a timestamp, with --toast show a Windows toast.
function emit(line: string): void {
  console.log(line);
  if (LOG) { mkdirSync(dirname(LOG), { recursive: true }); appendFileSync(LOG, `${new Date().toISOString()} ${line}\n`); }
  if (TOAST && line.startsWith("PR3 ")) {
    const msg = line.split(" :: ")[1] ?? "";
    const ps = `$t=[Windows.UI.Notifications.ToastNotificationManager,Windows.UI.Notifications,ContentType=WindowsRuntime]::GetTemplateContent(1);$n=$t.GetElementsByTagName("text");$n.Item(0).AppendChild($t.CreateTextNode($env:PR3_MSG))|Out-Null;[Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier("PR3 watch").Show([Windows.UI.Notifications.ToastNotification]::new($t))`;
    try { execFileSync("powershell.exe", ["-NoProfile", "-WindowStyle", "Hidden", "-Command", ps], { windowsHide: true, env: { ...process.env, PR3_MSG: "PR3: " + msg }, timeout: 20000, stdio: "ignore" }); } catch { /* toast is best effort */ }
  }
}

// Inbox for the Claude Code hook (.claude/hooks/pr3-news.ts): one JSON line per relevant comment, next to the log.
function inbox(c: Comment): void {
  if (!LOG) return;
  appendFileSync(join(dirname(LOG), "pr3-inbox.jsonl"), JSON.stringify({ id: c.id, created_at: c.created_at, author: c.user?.login ?? "?", url: c.html_url, snippet: c.body.replace(/\s+/g, " ").trim().slice(0, 160) }) + "\n");
}

function check(since?: string): void {
  let all: Comment[];
  try {
    all = fetchComments();
  } catch (e) {
    const err = e as { stderr?: string; message?: string };
    emit(`PR3-ERROR ${(err.stderr || err.message || "gh failed").toString().replace(/\s+/g, " ").trim().slice(0, 200)}`);
    return;
  }
  all.sort((a, b) => a.id - b.id);
  const newest = all.at(-1);
  if (since) {
    const t = Date.parse(since);
    for (const c of all) if (Date.parse(c.created_at) >= t && isRelevant(c.body, HOST)) emit(formatLine(c));
    return;
  }
  const state: { id: number; created_at: string } | null = existsSync(STATE) ? JSON.parse(readFileSync(STATE, "utf8")) : null;
  const save = (c: Comment) => {
    mkdirSync(dirname(STATE), { recursive: true });
    writeFileSync(STATE, JSON.stringify({ id: c.id, created_at: c.created_at }) + "\n");
  };
  if (!state) { if (newest) save(newest); return; }
  const fresh = all.filter((c) => c.id > state.id);
  for (const c of fresh) if (isRelevant(c.body, HOST)) { emit(formatLine(c)); inbox(c); }
  if (fresh.length) save(fresh.at(-1)!);
}

const args = process.argv.slice(2);
const opt = (n: string) => { const i = args.indexOf(n); return i >= 0 ? args[i + 1] : undefined; };
function resolveHost(): string {
  let h = opt("--host");
  if (!h) {
    try { h = JSON.parse(readFileSync(join(dirname(STATE), "config.json"), "utf8")).host; } catch { /* no config */ }
  }
  if (!h || !HOST_OK.test(h)) { console.error("pr3-watch: --host <name> required (or \"host\" in probe-out/ci/config.json); letters, digits, dash."); process.exit(2); }
  return h.toLowerCase();
}
STATE = opt("--state") ?? STATE;
LOG = opt("--log") ?? "";
TOAST = args.includes("--toast");
if (args.includes("--self-check")) selfCheck();
else if (args.includes("--uninstall")) uninstall();
else if (args.includes("--status")) status();
else if (args.includes("--install")) install(resolveHost());
else {
  HOST = resolveHost();
  if (args.includes("--once")) check(opt("--since"));
  else {
    const ms = Number(opt("--interval-min") ?? 30) * 60000;
    const loop = () => { check(opt("--since")); setTimeout(loop, ms); };
    loop();
  }
}
