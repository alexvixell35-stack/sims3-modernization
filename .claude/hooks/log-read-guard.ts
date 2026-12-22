// PreToolUse hook (AGENTS.md Token discipline (7), Rodney 2026-12-13): agents must not read game logs by hand (one triage cost ~120k tokens).
// Refuses Read / Grep content mode / Bash / PowerShell / ctx_* that read a raw game log (more than 50 lines or an unproven amount); allows the repo's scripts, count and
// files_with_matches greps, writing logs, and commands that only name a log path (git add, ls, mv). Patterns: tools/harness/log-guard.config.json.
// Short piece (Rodney 2026-12-14): up to 50 lines of ONE raw log, when the command itself proves the bound (Read limit, head/tail -n, sed -n 'a,bp', grep -m or | head, Grep head_limit,
// Get-Content -TotalCount/-Tail, Select-Object -First/-Last); max 6 pieces per agent and file (count in probe-out/log-requests/pieces/); not above the weekly usage cap.
// Needs a log line? `node tools/harness/log-request.ts ask ...`; only Rodney approves (typed with `!`, this hook refuses approve/deny for everyone).
// Decision is deny (not "ask"): a background agent has nobody to answer an ask prompt and bypass-permissions mode skips it [not verified here, so not relied on].
// Off per machine: file .claude/log-guard-off in the main checkout (gitignored; the Lenovo) or env LOG_GUARD_OFF=1.
// Fail open: a hook error allows with one stderr line.   node .claude/hooks/log-read-guard.ts --self-check
import { strict as assert } from 'node:assert';
import { appendFileSync, existsSync, mkdirSync, readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { execFileSync } from 'node:child_process';

type Input = { agent_id?: string; agent_type?: string; cwd?: string; tool_name?: string; tool_input?: Record<string, any> };
type Cfg = { dropPatterns?: string[]; logPatterns: string[]; allowPaths: string[]; guardedDirs: string[]; allowScripts: string[] };
type Grant = { file: string; lines: number; agent: string; expires: string };
type Pieces = { count: (agent: string, file: string) => number; note: (agent: string, file: string) => void };
type Ctx = { cfg: Cfg; grants: Grant[]; now: Date; mut?: Set<string>; capped?: boolean; pieces?: Pieces };
type Verdict = { allow: true; updatedInput?: Record<string, any>; note?: string } | { allow: false; reason: string };
export const SHORT_LINES = 50, MAX_BYTES = 20000, MAX_PIECES = 6;

export const REASON = 'log-guard: raw game logs only in short pieces (Rodney 2026-12-14). First option: ONE piece of one log up to 50 lines, bound inside the command: Read limit<=50; head/tail -n 50; sed -n "a,bp" (under 50 lines); grep -m 50 or | head -n 50; Grep head_limit<=50; Get-Content -TotalCount/-Tail 50; Select-Object -First/-Last 50. Cut long lines (cut -c1-300; a jsonl needs cut -c or head -c 20000); max 6 pieces per file; none above 95% weekly usage. Else use `node tools/harness/status.ts|verdict.ts|triage-diff.ts <queue>` or `log-lines.ts --job J --match RE` (max 40 lines). More: `node tools/harness/log-request.ts ask --file F --lines N --why "..." --tried "..."` (only Rodney approves), then take other work or leave it to the Lenovo (PR #3).';
export const CAPPED_REASON = 'log-guard: weekly usage is above 95%: no raw game logs at all, not even a short piece. Use the scripts (status.ts, verdict.ts, triage-diff.ts, log-lines.ts) or take other work.';
export const MAX_REASON = 'log-guard: 6 short pieces of this log are used up for you. Use `node tools/harness/log-lines.ts --job J --match RE` (max 40 lines) or ask: `node tools/harness/log-request.ts ask --file F --lines N --why "..." --tried "..."` (only Rodney approves).';
export const APPROVE_REASON = 'log-guard: approve/deny of log requests is for Rodney only; he types `!node tools/harness/log-request.ts approve <id>` himself. Agents: ask, then use other work.';
export const DROP_REASON = 'log-guard: the to-lenovo exchange folder is written only by `node tools/harness/send-to-lenovo.ts --job J --why "..."` (no permission needed) and is never read back here; listing it is fine.';
export const WRONG = ' Wrong refusal? Report it to the main agent; do not use another tool.';
export const STORE_REASON = 'log-guard: probe-out/log-requests is written only by log-request.ts (ask/wait/list).';

const norm = (p: string) => p.replace(/\\/g, '/');
const READERS = new Set('cat head tail sed awk gawk grep egrep fgrep rg ag less more type bat strings xxd od hexdump jq cut sort uniq tr nl tac diff comm zcat base64 get-content gc select-string sls import-csv perl ruby'.split(' '));
const RUNNERS = new Set('node python python3 py deno bun tsx ts-node npx powershell pwsh'.split(' '));
const COPIERS = new Set('cp mv copy move copy-item move-item cpi mi ren rename'.split(' '));
const LISTERS = new Set('ls dir stat wc du find test get-childitem gci test-path get-item cd pushd set-location file sha256sum sha1sum md5sum get-filehash'.split(' '));
const WRAPPERS = new Set(['timeout', 'rtk', 'proxy', 'sudo', 'command', 'nohup', 'time', 'env', 'exec']);
// A loop that names a guarded path and reads inside its body: the body segment alone carries no path (PowerShell foreach / ForEach-Object, shell for / while).
const LOOP_READ = /(ForEach-Object|\bforeach\b|%)\s*[({][\s\S]*\b(Get-Content|gc|cat|type|Select-String|sls|ReadAll\w*)\b|\b(for|while)\b[\s\S]*\bdo\b[\s\S]*\b(cat|head|tail|sed|awk|grep|rg|less|more)\b/i;
const CODE_READ = /readFile|createReadStream|\bopen\s*\(|read_text|readlines|ReadAll|ReadLines|Get-Content|\b(cat|grep|head|tail|sed|awk|rg)\b/;

export function loadCfg(file = process.env.LOG_GUARD_CONFIG || resolve(import.meta.dirname, '../../tools/harness/log-guard.config.json')): Cfg { return JSON.parse(readFileSync(file, 'utf8')); }
const rx = (l: string[]) => l.map(s => new RegExp(s, 'i'));

// Quote-aware split into segments (unquoted | || && ; newline) and words; pipe = the segment reads the previous one through a single |.
export type Seg = { s: string; pipe: boolean };
export function pipeSegs(cmd: string, naive = false): Seg[] {
  const out: Seg[] = [];
  if (naive) { const p = cmd.split(/(\|\||&&|[|;\n])/); for (let i = 0; i < p.length; i += 2) out.push({ s: p[i], pipe: i > 0 && p[i - 1] === '|' }); return out; }
  let cur = '', q = '', pipe = false;
  const push = (np: boolean) => { out.push({ s: cur, pipe }); cur = ''; pipe = np; };
  for (let i = 0; i < cmd.length; i++) {
    const c = cmd[i];
    if (q) { cur += c; if (c === q) q = ''; continue; }
    if (c === '"' || c === "'") { q = c; cur += c; continue; }
    if ((c === '|' && cmd[i + 1] === '|') || (c === '&' && cmd[i + 1] === '&')) { push(false); i++; continue; }
    if (c === '|') { push(true); continue; }
    if (c === ';' || c === '\n') { push(false); continue; }
    cur += c;
  }
  push(false); return out;
}
export const segments = (cmd: string, naive = false): string[] => pipeSegs(cmd, naive).map(x => x.s);

// What one segment prints at most (lines), and whether it cuts line width (cut -c, head -c N<=20000) or bytes (head/tail -c N<=20000). Infinity = unproven.
export type Bnd = { lines: number; width: boolean; bytes: boolean; follow?: boolean };
export function bound(verb: string, w: string[], seg: string): Bnd {
  const b: Bnd = { lines: Infinity, width: false, bytes: false }, s = ' ' + seg + ' ';
  const num = (re: RegExp) => { const m = re.exec(s); return m ? Number(m[1]) : NaN; };
  if (verb === 'head' || verb === 'tail') {
    if (/\s-[a-zA-Z]*[fF]\b|--follow/.test(s)) return { ...b, follow: true };
    const by = [num(/\s-c\s*(\d+)\b/), num(/--bytes[= ](\d+)/)].find(x => !Number.isNaN(x));
    if (by !== undefined) { if (by <= MAX_BYTES && !/\s-c\s*\+/.test(s)) { b.bytes = true; b.width = true; if (by <= 5000) b.lines = SHORT_LINES; } return b; }
    if (/\s-n\s*[+-]\d|\s--lines[= ][+-]\d/.test(s)) return b;
    b.lines = [num(/\s-n\s*(\d+)\b/), num(/\s--lines[= ](\d+)/), num(/\s-(\d+)\b/)].find(x => !Number.isNaN(x)) ?? 10;
  } else if (verb === 'cut') { if (/\s-c\s*\d|--characters/.test(s)) b.width = true; }
  else if (verb === 'sed') {
    const sc = w.filter(x => /^\d+(,\d+)?p$/.test(x));
    if (/\s-n\b/.test(s) && !/\s-[a-zA-Z]*i/.test(s) && sc.length === 1 && !/\s-e\b.*\s-e\b/.test(s)) { const [a, c] = sc[0].slice(0, -1).split(',').map(Number); if (c === undefined) b.lines = 1; else if (c >= a) b.lines = c - a + 1; }
  } else if (/^(grep|egrep|fgrep|rg)$/.test(verb)) { const m = num(/\s(?:-[a-zA-Z]*m\s*|--max-count[= ])(\d+)\b/); if (!Number.isNaN(m)) b.lines = m; }
  else if (verb === 'get-content' || verb === 'gc') { if (/\s-wait\b/i.test(s)) b.follow = true; else { const m = num(/\s-(?:totalcount|head|first|tail|last)[\s:=]+(\d+)/i); if (!Number.isNaN(m)) b.lines = m; } }
  else if (verb === 'select-object' || verb === 'select') { const m = num(/\s-(?:first|last)[\s:=]+(\d+)/i); if (!Number.isNaN(m)) b.lines = m; }
  return b;
}
export function expandBraces(g: string): string[] {
  const m = /\{([^{}]*)\}/.exec(g); if (!m) return g ? [g] : [];
  return m[1].split(',').flatMap(a => expandBraces(g.slice(0, m.index) + a + g.slice(m.index + m[0].length)));
}
export function words(seg: string): string[] { return (seg.match(/"[^"]*"|'[^']*'|\S+/g) ?? []).map(w => w.replace(/^["']|["']$/g, '')); }
const tokens = (t: string) => norm(t).split(/[\s"'`=,;()|<>&{}]+/).filter(Boolean);

export function decide(input: Input, ctx: Ctx): Verdict {
  const { cfg, mut } = ctx, logR = rx(cfg.logPatterns), allowR = rx(cfg.allowPaths), dirR = rx(cfg.guardedDirs), scrR = rx(cfg.allowScripts), dropR = rx(cfg.dropPatterns ?? []);
  const isDrop = (t: string) => dropR.some(r => r.test(norm(t)));
  const ti = input.tool_input ?? {}, tool = input.tool_name ?? '', me = input.agent_id ?? 'main';
  const isLog = (t: string) => { const n = norm(t).replace(/\*/g, 'x'); return (!mut?.has('dropfirst') && isDrop(t)) || !allowR.some(r => r.test(n)) && logR.some(r => r.test(n)); };
  const isDir = (t: string) => !allowR.some(r => r.test(norm(t))) && dirR.some(r => r.test(norm(t)));
  const abs = (t: string) => norm(resolve(input.cwd ?? process.cwd(), t)).toLowerCase();
  const grant = (t: string) => mut?.has('grant') ? undefined : ctx.grants.find(g => abs(g.file) === abs(t) && (g.agent === me || g.agent === 'any') && new Date(g.expires) > ctx.now);
  const deny = (reason = REASON): Verdict => ({ allow: false, reason: reason + WRONG });
  const ok: Verdict = { allow: true };
  // A short piece: the caller has proven the line bound. Capped weekly usage or 6 pieces used up refuse it; otherwise it is counted and allowed with a note.
  let note: string | undefined;
  const take = (file: string): Verdict | undefined => {
    if (ctx.capped && !mut?.has('cap')) return deny(CAPPED_REASON);
    const key = abs(file), n = ctx.pieces?.count(me, key) ?? 0;
    if (n >= MAX_PIECES && !mut?.has('max')) return deny(MAX_REASON);
    ctx.pieces?.note(me, key); note = `log-guard: short piece ${n + 1} of ${MAX_PIECES} of this log allowed. Cut long lines (cut -c1-300; a jsonl needs cut -c or head -c 20000).`;
    return undefined;
  };
  const toolPiece = (p: string, lines: number): Verdict | undefined => {
    if (mut?.has('piece') || !(lines > 0 && lines <= SHORT_LINES) || !/\.\w+$/.test(p) || /[*?[]/.test(p)) return undefined;
    return take(p) ?? { allow: true, note };
  };

  const lead = (w: string[]) => {
    let i = 0;
    while (i < w.length && (/^\w+=/.test(w[i]) || WRAPPERS.has(w[i].toLowerCase()) || /^\d+$/.test(w[i]) || (i > 0 && w[i].startsWith('-') && WRAPPERS.has(w[i - 1].toLowerCase())))) i++;
    return { i, verb: norm(w[i] ?? '').split('/').pop()!.toLowerCase().replace(/\.exe$/, '') };
  };
  // grep-family: the pattern word is not a path (grep -n "probe-out" src.ts reads src.ts)
  const noPattern = (w: string[], i: number) => {
    let skip = false, byOpt = false, drop = -1;
    for (let k = i + 1; k < w.length; k++) {
      const x = w[k]; if (skip) { skip = false; continue; }
      if (x.startsWith('-')) { if (/^-[a-zA-Z]*[efmABCdD]$|^--(regexp|file|max-count|include|exclude|after-context|before-context|context)$/.test(x)) { skip = true; if (/e$|f$|regexp|file/.test(x)) byOpt = true; } continue; }
      if (!byOpt) drop = k; break;
    }
    return w.filter((_, k) => k !== drop).join(' ');
  };
  const bash = (cmd: string): Verdict => {
    // X=path; node $X ...: resolve a variable the same command assigns, so own tools keep working through $T/log-lines.ts
    const vars: Record<string, string> = {}; for (const m of cmd.matchAll(/(?:^|[\s;&|(])(\w+)=("?)([^\s"';&|]+)\2/g)) vars[m[1]] = m[3];
    const rv = (x: string) => x.replace(/^\$\{?(\w+)\}?/, (_, n) => vars[n] ?? '$' + n);
    if (!mut?.has('approve') && /log-request(\.ts)?["']?\s+(approve|deny)\b/i.test(cmd)) return deny(APPROVE_REASON);
    if (input.agent_id && /log-request(\.ts)?["']?\s+usage\b/i.test(cmd)) return deny(APPROVE_REASON);
    if (/log-requests/i.test(cmd) && !/^\s*(timeout\s+\d+\s+)?node\s+\S*tools\/harness\/log-request\.ts\s+(ask|wait|list)\b/.test(norm(cmd))) return deny(STORE_REASON);
    if (!mut?.has('loop') && LOOP_READ.test(cmd) && tokens(cmd).some(t => isLog(t) || isDir(t))) return deny();
    const items = pipeSegs(cmd, mut?.has('quote'));
    for (let idx = 0; idx < items.length; idx++) {
      const seg = items[idx].s;
      const w = words(seg), { i, verb } = lead(w);
      const text = tokens(/^(grep|egrep|fgrep|rg)$/.test(verb) ? noPattern(w, i) : seg);
      if (!mut?.has('drop') && text.some(isDrop) && !(READERS.has(verb) && !/>\s*\S*to-lenovo/i.test(norm(seg)))) {
        const script = w.slice(i + 1).find(x => !x.startsWith('-') && x !== 'tsx');
        const sender = RUNNERS.has(verb) && !!script && scrR.some(r => r.test(norm(rv(script)))) && !/\s-(e|c|p|command)\b|--eval|--print/i.test(' ' + w.slice(i + 1, i + 3).join(' '));
        if (!sender && !LISTERS.has(verb)) return deny(DROP_REASON);
      }
      const logToks = text.filter(isLog), dirToks = text.filter(isDir);
      if (!logToks.length && !dirToks.length) continue;
      if (!mut?.has('script') && RUNNERS.has(verb)) {
        const script = w.slice(i + 1).find(x => !x.startsWith('-') && x !== 'tsx');
        if (script && scrR.some(r => r.test(norm(rv(script)))) && !/\s-(e|c|p|command)\b|--eval|--print/i.test(' ' + w.slice(i + 1, i + 3).join(' '))) continue;
        return deny();
      }
      if (COPIERS.has(verb)) continue; // cp/mv of any file is never blocked (Rodney 2026-12-14); writing into the Lenovo drop is refused above
      const nested = /\$\(|`|<\(|xargs|-exec|ForEach|%\s*\{|Get-Content|ReadAll|ReadLines/.test(seg);
      const reads = !mut?.has('reader') && (READERS.has(verb) || (nested && text.some(t => READERS.has(t.toLowerCase()))) || /ReadAll|ReadLines/.test(seg));
      if (!reads) continue;
      const files = logToks.filter(t => !/^-/.test(t));
      if (/^(grep|egrep|fgrep|rg|select-string|sls)$/.test(verb) && !logToks.length && /\s-[a-zA-Z]*[lcL][a-zA-Z]*\b|--count|--files-with/.test(' ' + seg)) continue; // dir-wide count / file list only
      const n = Number((seg.match(/\s-n\s*(\d+)/) ?? seg.match(/\s-(\d+)\b/) ?? [])[1]);
      if ((verb === 'head' || verb === 'tail') && files.length === 1 && n > 0 && !/-f\b/.test(seg)) { const g = grant(files[0]); if (g && n <= g.lines) continue; }
      // short piece: exactly one named guarded file (no glob, no directory), and the segment or a later one of its pipeline proves <= 50 lines (jsonl: also a width or byte cut)
      const named = text.filter(t => isLog(t) || isDir(t));
      if (!mut?.has('piece') && !/\$\(|`|<\(|xargs|-exec|ForEach|%\s*\{|ReadAll|ReadLines/.test(seg) && logToks.length === 1 && named.length === 1 && !/[*?[]/.test(logToks[0])) {
        const agg: Bnd = { lines: Infinity, width: false, bytes: false };
        for (let j = idx; j < items.length && (j === idx || items[j].pipe); j++) {
          const wj = words(items[j].s), bj = bound(lead(wj).verb, wj, items[j].s);
          agg.lines = Math.min(agg.lines, bj.lines); agg.width ||= bj.width; agg.bytes ||= bj.bytes; agg.follow ||= bj.follow;
        }
        const jsonl = /\.jsonl$/i.test(logToks[0]);
        if (agg.follow) return deny();
        if (jsonl ? agg.bytes || (agg.lines <= SHORT_LINES && agg.width) : agg.lines <= SHORT_LINES) { const d = take(logToks[0]); if (d) return d; continue; }
      }
      return deny();
    }
    return note ? { allow: true, note } : ok;
  };

  if (tool === 'Read') { const p = String(ti.file_path ?? ''); if (!isLog(p)) return ok; const g = grant(p); return g && ti.limit > 0 && ti.limit <= g.lines ? ok : toolPiece(p, Number(ti.limit)) ?? deny(); }
  if (tool === 'Grep') {
    if (mut?.has('grepmode') ? false : (ti.output_mode ?? 'files_with_matches') !== 'content') return ok;
    const p = String(ti.path ?? ''), gl = String(ti.glob ?? '');
    if (isLog(p) && !gl && !ti.type && !/\.jsonl$/i.test(p)) { const v = toolPiece(p, Number(ti.head_limit)); if (v) return v; }
    // Cause of the 12-13 false positive: the glob regex matched the DIRECTORY part (mods/ts3fixes/src/...). Now every brace alternative is tested as a file name.
    // A root path without a glob passes: ripgrep skips gitignored probe-out/ts3-runs; a path inside them is caught by isLog/isDir.
    const globLog = expandBraces(gl).some(g => isLog(g) || /\.(log|jsonl|dmp)$/i.test(g) || /[^/]*(ts3native|ts3fixes|ScriptError|crash|hang)[^/]*\.(log|txt|xml|jsonl)$/i.test(g));
    return isLog(p) || isDir(p) || globLog || ti.type === 'log' ? deny() : ok;
  }
  if (tool === 'Write' || tool === 'Edit' || tool === 'NotebookEdit') { const fp = String(ti.file_path ?? ''); return /log-requests/i.test(norm(fp)) ? deny(STORE_REASON) : !mut?.has('drop') && isDrop(fp) ? deny(DROP_REASON) : ok; }
  if (tool === 'Bash' || tool === 'PowerShell') {
    const cmd = String(ti.command ?? ''), v = bash(cmd);
    if (v.allow && input.agent_id && /^\s*node\s+\S*tools\/harness\/log-request\.ts\s+ask\s[^|;&<>`$]*$/.test(norm(cmd)) && !/--agent\b/.test(cmd))
      return { allow: true, updatedInput: { ...ti, command: `${cmd.trim()} --agent ${input.agent_id}` } };
    return v;
  }
  if (/ctx_execute_file$|ctx_index$/.test(tool)) { const p = String(ti.path ?? ''); return isLog(p) ? deny() : ok; }
  if (/ctx_batch_execute$/.test(tool)) { for (const c of ti.commands ?? []) { const v = bash(String(c?.command ?? '')); if (!v.allow) return v; } return ok; }
  if (/ctx_execute$/.test(tool)) { const code = String(ti.code ?? ''); const t = tokens(code); return (t.some(isLog) || t.some(isDir)) && CODE_READ.test(code) ? deny() : ok; }
  return ok;
}

function realCtx(): Ctx {
  const common = execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { encoding: 'utf8' }).trim();
  const main = resolve(dirname(common));
  return { cfg: loadCfg(), grants: [], now: new Date(), ...{ main } } as Ctx & { main: string };
}

const abs0 = (t: string) => norm(resolve('C:/r', t)).toLowerCase();
function selfCheck() {
  const cfg = loadCfg(), now = new Date('2026-12-13T05:00:00Z');
  const grants: Grant[] = [{ file: 'C:/r/probe-out/q/j-ts3native.log', lines: 200, agent: 'a1', expires: '2026-12-13T05:30:00Z' }];
  const L = 'C:/r/probe-out/queue/job1-ts3native.log';
  type T = [string, string, any, boolean, string?]; // name, tool, input, expect allow, agent
  const B = (name: string, command: string, allow: boolean, agent = 'a1'): T => [name, 'Bash', { command }, allow, agent];
  const P = (name: string, command: string, allow: boolean): T => [name, 'PowerShell', { command }, allow, 'a1'];
  const table: T[] = [
    ['read ts3native', 'Read', { file_path: L }, false, 'a1'], ['read ScriptError', 'Read', { file_path: 'C:/Users/<user>/Documents/Electronic Arts/The Sims 3/ScriptError_1.xml' }, false, 'a1'],
    ['read dmp', 'Read', { file_path: 'C:/d/game.dmp' }, false, 'a1'], ['read repro jsonl', 'Read', { file_path: 'C:/r/probe-out/x/repro-1.jsonl' }, false, 'a1'],
    ['read crash report', 'Read', { file_path: 'C:/r/crash-reports/c1.txt' }, false, 'a1'], ['read in worktree', 'Read', { file_path: 'C:/r/.claude/worktrees/w/probe-out/q/a.log' }, false, 'a1'],
    ['read backslash path', 'Read', { file_path: 'C:\\r\\probe-out\\queue\\a.log' }, false, 'main'],
    ['read source ok', 'Read', { file_path: 'C:/r/tools/harness/status.ts' }, true, 'a1'], ['read doc ok', 'Read', { file_path: 'C:/r/docs/index.md' }, true, 'a1'],
    ['read ci tick.log ok', 'Read', { file_path: 'C:/r/probe-out/ci/tick.log' }, true, 'a1'], ['read ci other log stays refused', 'Read', { file_path: 'C:/r/probe-out/ci/runs/x-ts3native.log' }, false, 'a1'], ['read own .claude log ok', 'Read', { file_path: 'C:/r/.claude/build-1213.log' }, true, 'a1'], ['read request store ok', 'Read', { file_path: 'C:/r/probe-out/log-requests/x.json' }, true, 'a1'],
    ['read granted with limit', 'Read', { file_path: 'C:/r/probe-out/q/j-ts3native.log', limit: 150 }, true, 'a1'],
    ['read granted no limit', 'Read', { file_path: 'C:/r/probe-out/q/j-ts3native.log' }, false, 'a1'], ['read granted over limit', 'Read', { file_path: 'C:/r/probe-out/q/j-ts3native.log', limit: 400 }, false, 'a1'],
    ['read granted other agent over 50', 'Read', { file_path: 'C:/r/probe-out/q/j-ts3native.log', limit: 80 }, false, 'a2'],
    ['grep content on log', 'Grep', { pattern: 'ERR', path: L, output_mode: 'content' }, false, 'a1'], ['grep content dir', 'Grep', { pattern: 'ERR', path: 'C:/r/probe-out/queue', output_mode: 'content' }, false, 'a1'],
    ['grep content glob log', 'Grep', { pattern: 'ERR', glob: '*.log', output_mode: 'content' }, false, 'a1'],
    ['grep count log', 'Grep', { pattern: 'ERR', path: L, output_mode: 'count' }, true, 'a1'], ['grep files log', 'Grep', { pattern: 'ERR', path: 'C:/r/probe-out' }, true, 'a1'],
    ['grep content source', 'Grep', { pattern: 'ERR', path: 'C:/r/tools', output_mode: 'content' }, true, 'a1'],
    B('cat log', `cat ${L}`, false), B('head log over 50', `head -51 ${L}`, false), B('tail -f', `tail -f ${L}`, false), B('sed log all', `sed -n '1,$p' ${L}`, false), B('awk log', `awk '{print}' ${L}`, false),
    B('grep log', `grep -n ERR ${L}`, false), B('rg log', `rg ERR ${L}`, false), B('rtk grep log', `rtk grep ERR ${L}`, false), B('timeout cat', `timeout 20 cat ${L}`, false),
    B('grep pattern with pipe char', `grep "a|b" ${L}`, false), B('cat pipe cat', `cat ${L} | cat`, false), B('glob cat', `cat probe-out/queue/*ts3native*.log`, false),
    B('cat crash glob', `cat ts3native*.log`, false), B('cat ScriptError', `cat ScriptError_1.xml`, false), B('node -e log', `node -e "console.log(require('fs').readFileSync('${L}','utf8'))"`, false),
    B('python -c log', `python -c "print(open('${L}').read())"`, false), B('node own script log', `node scratch/a.cjs ${L}`, false), B('subshell cat', `echo $(cat ${L})`, false),
    B('xargs cat', `ls ${L} | xargs cat`, true), B('xargs cat same seg', `xargs cat ${L}`, false), B('grep -r dir', `grep -rn ERR probe-out/queue`, false),
    B('cp log to odd name ok', `cp ${L} /tmp/x/copy.txt`, true), B('cp log keeps name ok', `cp ${L} /tmp/x/job1-ts3native.log`, true), B('cp log to dir ok', `cp ${L} /tmp/x/`, true),
    P('Get-Content log', `Get-Content ${L} -Tail 51`, false), P('gc log', `gc ${L}`, false), P('Select-String log', `Select-String -Path ${L} -Pattern ERR`, false),
    P('ReadAllText', `[IO.File]::ReadAllText('${L}')`, false), P('Get-ChildItem ok', `Get-ChildItem probe-out/queue`, true), P('Get-Content source ok', `Get-Content tools/harness/status.ts`, true),
    B('git add log ok', `git add -f ${L}`, true), B('ls log ok', `ls -la ${L}`, true), B('mv log ok', `mv ${L} ${L}.old`, true), B('wc log ok', `wc -l ${L}`, true), B('rm log ok', `rm ${L}`, true),
    B('git commit msg word head ok', `git commit -m "head of ts3native.log fix"`, true), B('stat log ok', `stat ${L}`, true),
    B('redirect build log ok', `mvn -B package > .claude/build.log 2>&1`, true), B('tail own log ok', `tail -n 20 .claude/build-1213.log`, true),
    B('tail scratch build log ok', `tail -n 20 /tmp/scratch/selftest.log`, true), B('grep source ok', `grep -rn foo tools/harness`, true),
    B('status.ts ok', `node tools/harness/status.ts`, true), B('verdict.ts ok', `node tools/harness/verdict.ts probe-out/queue/q1.jsonl`, true),
    B('triage-diff log arg ok', `node tools/harness/triage-diff.ts ${L}`, true), B('waitfor ok', `timeout 60 node tools/harness/waitfor.ts probe-out/queue/job.log`, true),
    B('log-lines ok', `node tools/harness/log-lines.ts --job job1 --match ERR`, true), B('ask ok', `node tools/harness/log-request.ts ask --file ${L} --lines 40 --why "x" --tried "y"`, true),
    B('script piped to grep ok', `node tools/harness/status.ts | grep -i fail`, true), B('allowed script then cat log', `node tools/harness/status.ts; cat ${L}`, false),
    B('approve agent', `node tools/harness/log-request.ts approve 123`, false), B('deny agent', `node tools/harness/log-request.ts deny 123`, false), B('approve main', `node tools/harness/log-request.ts approve 123`, false, ''),
    B('approve via timeout', `timeout 20 node tools/harness/log-request.ts approve 1`, false), B('approve in chain', `echo hi && node tools/harness/log-request.ts approve 1`, false),
    B('write grant by hand', `echo '{"status":"approved"}' > probe-out/log-requests/x.json`, false), B('node writes store', `node -e "require('fs').writeFileSync('probe-out/log-requests/x.json','{}')"`, false),
    B('usage agent', `node tools/harness/log-request.ts usage 0`, false), B('usage main ok', `node tools/harness/log-request.ts usage 86`, true, ''), B('wait ok', `node tools/harness/log-request.ts wait 123 --minutes 10`, true), B('list ok', `node tools/harness/log-request.ts list`, true),
    B('head granted', `head -n 150 C:/r/probe-out/q/j-ts3native.log`, true), B('head granted too many', `head -n 300 C:/r/probe-out/q/j-ts3native.log`, false), B('tail -f granted', `tail -f C:/r/probe-out/q/j-ts3native.log`, false),
    B('cat granted', `cat C:/r/probe-out/q/j-ts3native.log`, false),
    ['write store file', 'Write', { file_path: 'C:/r/probe-out/log-requests/a.json' }, false, 'a1'], ['write source ok', 'Write', { file_path: 'C:/r/tools/x.ts' }, true, 'a1'],
    ['write log ok', 'Write', { file_path: L }, true, 'a1'],
    ['ctx_execute_file log', 'mcp__plugin_context-mode_context-mode__ctx_execute_file', { path: L, code: 'x', language: 'javascript' }, false, 'a1'],
    ['ctx_execute reads log', 'mcp__plugin_context-mode_context-mode__ctx_execute', { language: 'javascript', code: `console.log(require('fs').readFileSync('${L}','utf8').length)` }, false, 'a1'],
    ['ctx_execute no log ok', 'mcp__plugin_context-mode_context-mode__ctx_execute', { language: 'javascript', code: `console.log(1+1)` }, true, 'a1'],
    ['ctx_batch cat log', 'mcp__plugin_context-mode_context-mode__ctx_batch_execute', { commands: [{ label: 'a', command: `cat ${L}` }], queries: ['q'] }, false, 'a1'],
    ['ctx_batch git ok', 'mcp__plugin_context-mode_context-mode__ctx_batch_execute', { commands: [{ label: 'a', command: 'git status' }] }, true, 'a1'],
    ['grep glob brace non-log (the reported case)', 'Grep', { pattern: 'x', path: 'C:/r/.claude/worktrees/w', output_mode: 'content', glob: '{CHANGELOG.md,mods/ts3fixes/src/Instantiator.cs}' }, true, 'a1'],
    ['grep glob CHANGELOG', 'Grep', { pattern: 'x', path: 'C:/r/.claude/worktrees/w', output_mode: 'content', glob: 'CHANGELOG.md' }, true, 'a1'],
    ['grep glob docs md', 'Grep', { pattern: 'x', path: 'C:/r/.claude/worktrees/w', output_mode: 'content', glob: 'docs/*.md' }, true, 'a1'],
    ['grep glob ts3fixes dir only', 'Grep', { pattern: 'x', path: 'C:/r/.claude/worktrees/w', output_mode: 'content', glob: 'mods/ts3fixes/src/*.cs' }, true, 'a1'],
    ['grep glob brace with a log', 'Grep', { pattern: 'x', path: 'C:/r/.claude/worktrees/w', output_mode: 'content', glob: '{CHANGELOG.md,*.log}' }, false, 'a1'],
    ['grep glob brace ScriptError', 'Grep', { pattern: 'x', path: 'C:/r/.claude/worktrees/w', output_mode: 'content', glob: '{a.cs,ScriptError*.xml}' }, false, 'a1'],
    ['grep glob glob ts3native txt', 'Grep', { pattern: 'x', path: 'C:/r/.claude/worktrees/w', output_mode: 'content', glob: '**/ts3native*.log' }, false, 'a1'],
    ['grep glob glob json csv', 'Grep', { pattern: 'x', path: 'C:/r/.claude/worktrees/w', output_mode: 'content', glob: '*.{json,csv}' }, true, 'a1'],
    ['grep type ts', 'Grep', { pattern: 'x', path: 'C:/r', output_mode: 'content', type: 'ts' }, true, 'a1'], ['grep type cs', 'Grep', { pattern: 'x', path: 'C:/r', output_mode: 'content', type: 'cs' }, true, 'a1'], ['grep type log', 'Grep', { pattern: 'x', path: 'C:/r', output_mode: 'content', type: 'log' }, false, 'a1'],
    ['grep root no glob ok (rg skips ignored logs)', 'Grep', { pattern: 'x', path: 'C:/r', output_mode: 'content' }, true, 'a1'], ['grep in probe-out stays refused', 'Grep', { pattern: 'x', path: 'C:/r/probe-out/q', output_mode: 'content' }, false, 'a1'],
    B('send-to-lenovo job ok', `node tools/harness/send-to-lenovo.ts --job job1 --why "triage by the Lenovo"`, true), B('send-to-lenovo file log ok', `node tools/harness/send-to-lenovo.ts --file ${L} --why "triage by the Lenovo"`, true),
    B('send-to-lenovo timeout ok', `timeout 60 node tools/harness/send-to-lenovo.ts --job job1 --root C:/r/.claude/worktrees/w --why "triage by the Lenovo"`, true),
    B('send-to-lenovo then cat log', `node tools/harness/send-to-lenovo.ts --file ${L} --why "triage by the Lenovo"; cat ${L}`, false), B('node -e copies into drop', `node -e "require('fs').copyFileSync('${L}','C:/ts3-exchange/to-lenovo/x/a.log')"`, false),
    B('cp log to drop', `cp ${L} C:/ts3-exchange/to-lenovo/x/job1-ts3native.log`, false), B('copy log to drop backslash', `copy ${L} C:\\ts3-exchange\\to-lenovo\\x\\job1-ts3native.log`, false), B('cp log to drop dir', `cp ${L} C:/ts3-exchange/to-lenovo/`, false),
    B('cp doc to drop', `cp docs/a.md C:/ts3-exchange/to-lenovo/x/a.md`, false), B('redirect into drop', `echo x > C:/ts3-exchange/to-lenovo/x/a.txt`, false), P('Copy-Item to drop', `Copy-Item ${L} C:/ts3-exchange/to-lenovo/x/`, false),
    B('cat from drop', `cat C:/ts3-exchange/to-lenovo/x/manifest-1.txt`, false), B('head from drop is a short piece', `head -5 C:/ts3-exchange/to-lenovo/x/a.md`, true), B('head 80 from drop', `head -80 C:/ts3-exchange/to-lenovo/x/a.md`, false), P('Get-Content drop', `Get-Content C:/ts3-exchange/to-lenovo/x/manifest-1.txt`, false),
    B('grep drop', `grep -r why C:/ts3-exchange/to-lenovo`, false), B('node reads drop', `node scratch/a.cjs C:/ts3-exchange/to-lenovo/x/a.txt`, false), B('ls drop ok', `ls -la C:/ts3-exchange/to-lenovo/`, true), P('Get-ChildItem drop ok', `Get-ChildItem C:/ts3-exchange/to-lenovo`, true),
    B('du drop ok', `du -sh C:/ts3-exchange/to-lenovo/x`, true), B('ls from-lenovo ok', `ls C:/ts3-exchange/from-lenovo`, true), B('cat from-lenovo ok', `cat C:/ts3-exchange/from-lenovo/note.txt`, true),
    ['read drop file', 'Read', { file_path: 'C:/ts3-exchange/to-lenovo/x/manifest-1.txt' }, false, 'a1'], ['read drop md', 'Read', { file_path: 'C:/ts3-exchange/to-lenovo/x/a.md' }, false, 'a1'],
    ['read from-lenovo ok', 'Read', { file_path: 'C:/ts3-exchange/from-lenovo/note.txt' }, true, 'a1'], ['grep content drop', 'Grep', { pattern: 'x', path: 'C:/ts3-exchange/to-lenovo', output_mode: 'content' }, false, 'a1'],
    ['write into drop', 'Write', { file_path: 'C:/ts3-exchange/to-lenovo/x/a.md' }, false, 'a1'], ['edit in drop backslash', 'Edit', { file_path: 'C:\\ts3-exchange\\to-lenovo\\x\\a.md' }, false, 'a1'],
    ['write from-lenovo ok', 'Write', { file_path: 'C:/ts3-exchange/from-lenovo/a.md' }, true, 'a1'],
    ['ctx_execute_file drop', 'mcp__plugin_context-mode_context-mode__ctx_execute_file', { path: 'C:/ts3-exchange/to-lenovo/x/a.md', code: 'x', language: 'javascript' }, false, 'a1'],
    ['gate summary ok', 'Read', { file_path: 'C:/r/probe-out/gate/gate-check.log' }, true, 'a1'], ['fm output in worktree ok', 'Read', { file_path: 'C:/r/.claude/worktrees/fold-mbx-1214-steam/probe-out/fm/summary.txt' }, true, 'a1'], ['selftest dir json ok', 'Read', { file_path: 'C:/r/probe-out/selftest/abc.json' }, true, 'a1'], ['.claude selftest log ok', 'Read', { file_path: 'C:/r/.claude/selftest-qc.log' }, true, 'a1'], ['.claude gate log ok', 'Read', { file_path: 'C:/r/.claude/gate-rh-1212b.log' }, true, 'a1'], ['.claude mutants log ok', 'Read', { file_path: 'C:/r/.claude/nahp-mutants.log' }, true, 'a1'], ['.claude selftest dir gate log ok', 'Read', { file_path: 'C:/r/.claude/x-selftest-1/gate-1.log' }, true, 'a1'], ['ts3native renamed into gate dir', 'Read', { file_path: 'C:/r/probe-out/gate/job-ts3native.log' }, false, 'a1'], ['ts3native renamed into fm dir', 'Read', { file_path: 'C:/r/probe-out/fm/job-1015-ts3native.log' }, false, 'a1'],
    ['ScriptError in gate dir', 'Read', { file_path: 'C:/r/probe-out/gate/ScriptError_1.xml' }, false, 'a1'], ['crash in selftest dir', 'Read', { file_path: 'C:/r/probe-out/selftest/crash-1.txt' }, false, 'a1'], ['probe log in fm dir', 'Read', { file_path: 'C:/r/probe-out/fm/job-probe.log' }, false, 'a1'], ['repro jsonl in fm dir', 'Read', { file_path: 'C:/r/probe-out/fm/repro-1.jsonl' }, false, 'a1'], ['ts3native named gate in .claude', 'Read', { file_path: 'C:/r/.claude/gate-ts3native.log' }, false, 'a1'], ['ts3native in .claude selftest dir', 'Read', { file_path: 'C:/r/.claude/x-selftest-1/ts3native.log' }, false, 'a1'], ['queue job log with gate in name stays refused', 'Read', { file_path: 'C:/r/probe-out/queue/q-gate-job.log' }, false, 'a1'], ['share folder gate name', 'Read', { file_path: 'C:/ts3-exchange/to-lenovo/x/gate-check.log' }, false, 'a1'], ['share folder probe-out gate', 'Read', { file_path: 'C:/ts3-exchange/to-lenovo/probe-out/gate/a.log' }, false, 'a1'], ['cat gate log ok', 'Bash', { command: 'cat probe-out/gate/gate-check.log' }, true, 'a1'],
    ['spec json ok', 'Read', { file_path: 'C:/r/probe-out/specs/q1.json' }, true, 'a1'], ['sm script ok', 'Read', { file_path: 'C:/r/probe-out/sm/run-1.sh' }, true, 'a1'], ['sm summary .o ok', 'Read', { file_path: 'C:/r/probe-out/sm/pipe-1.o' }, true, 'a1'], ['sm pipe output ok', 'Read', { file_path: 'C:/r/probe-out/sm/pipe-1.out' }, true, 'a1'], ['any lane sh ok', 'Read', { file_path: 'C:/r/probe-out/lane9/x.sh' }, true, 'a1'], ['worktree spec ok', 'Read', { file_path: 'C:/r/.claude/worktrees/w/probe-out/specs/q.json' }, true, 'a1'], B('ts3native json stays refused', `cat probe-out/specs/job-ts3native.json`, false), B('probe sh stays refused', `cat probe-out/sm/job-probe.sh`, false), ['repro in specs stays refused', 'Read', { file_path: 'C:/r/probe-out/specs/repro-1.jsonl' }, false, 'a1'],
    ['queue gate log stays refused', 'Read', { file_path: 'C:/r/probe-out/queue/q-pipe-job.log' }, false, 'a1'], ['sm job log stays refused', 'Read', { file_path: 'C:/r/probe-out/sm/job.log' }, false, 'a1'], ['sm crash stays refused', 'Read', { file_path: 'C:/r/probe-out/sm/crash-1.txt' }, false, 'a1'], B('cat spec ok', `cat probe-out/specs/q1.json`, true), B('grep sm script ok', `grep -n jobs probe-out/sm/run-1.sh`, true), B('head sm summary ok', `head -20 probe-out/sm/pipe-1.o`, true), B('bash sm script ok', `bash probe-out/sm/run-1.sh`, true), B('node queue with spec ok', `node tools/harness/queue.ts probe-out/specs/q1.json`, true), B('cat sm job log refused', `cat probe-out/sm/job.log`, false), B('cat ts3native json refused', `cat probe-out/specs/job-ts3native.json`, false),
    B('for loop cat logs', `for f in probe-out/queue/*.log; do cat "$f"; done`, false), B('while read loop head', `ls probe-out/queue | while read f; do head -5 probe-out/queue/$f; done`, false), B('PS foreach-object get-content', `Get-ChildItem probe-out/queue | ForEach-Object { Get-Content $_.FullName }`, false), B('PS foreach loop cat', `foreach ($f in Get-ChildItem probe-out/queue) { cat $f }`, false), B('for loop over source ok', `for f in tools/harness/*.ts; do head -3 "$f"; done`, true), B('PS foreach over source ok', `Get-ChildItem tools | ForEach-Object { Get-Content $_.FullName }`, true),
    // short pieces (Rodney 2026-12-14): the command proves <= 50 lines of ONE raw log
    B('piece head -n 50', `head -n 50 ${L}`, true), B('piece head -50', `head -50 ${L}`, true), B('piece head default 10', `head ${L}`, true), B('piece tail -n 20', `tail -n 20 ${L}`, true), B('piece timeout head', `timeout 20 head -n 5 ${L}`, true),
    B('piece sed 50 lines', `sed -n '10,59p' ${L}`, true), B('piece sed one line', `sed -n '5p' ${L}`, true), B('piece grep -m 50', `grep -m 50 ERR ${L}`, true), B('piece grep -m5', `grep -n -m5 ERR ${L}`, true), B('piece rg -m', `rg -m 10 ERR ${L}`, true),
    B('piece grep pipe head', `grep ERR ${L} | head -n 30`, true), B('piece grep pipe tail', `grep ERR ${L} | tail -20`, true), B('piece cat pipe head', `cat ${L} | head -5`, true), B('piece cut pipe head', `cut -c1-300 ${L} | head -n 40`, true), B('piece head then sort', `head -n 5 ${L} | sort`, true), B('piece head to file', `head -n 5 ${L} > .claude/x.txt`, true),
    B('tail -c small', `tail -c 400 ${L}`, true), B('tail -c 9000 on a log', `tail -c 9000 ${L}`, false), B('grep pattern names probe-out', `grep -n "probe-out" tools/harness/run-mutants.ts`, true), B('grep -e pattern then log refused', `grep -e probe-out ${L}`, false), B('grep -rl dir ok', `grep -rln '"repro"' probe-out/specs`, true),
    B('var own tool', `L=tools/harness/log-lines.ts; node $L --job j --dir probe-out --match x`, true), B('var dir own tool', `T=.claude/worktrees/w/tools/harness; node $T/log-lines.ts --job j --dir probe-out`, true), B('var scratch script refused', `T=scratch; node $T/a.cjs ${L}`, false),
    B('top-level probe-out txt', `cat probe-out/timer-1214.txt`, true), B('top-level probe-out log', `tail -n 300 probe-out/mut-v035-1214.log`, true), B('specs out', `tail -n 300 probe-out/specs/nickchk-1214.out`, true), B('queue backlog done', `head -n 99 probe-out/queue/backlog/05-rc.sh.done`, true), B('queue job log still refused', `cat probe-out/queue/job1-2026-12-14-sv-x-on.log`, false),
    B('piece cd then head', `cd C:/r && head -n 5 ${L}`, true),
    P('piece PS TotalCount', `Get-Content ${L} -TotalCount 5`, true), P('piece PS Tail 50', `Get-Content ${L} -Tail 50`, true), P('piece PS gc First', `gc ${L} | Select-Object -First 5`, true), P('piece PS sls First', `Select-String -Path ${L} -Pattern x | Select-Object -First 10`, true), P('piece PS Path TotalCount', `Get-Content -Path ${L} -TotalCount 5`, true),
    P('piece PS Wait refused', `Get-Content ${L} -Wait -Tail 5`, false), P('piece PS 60', `Get-Content ${L} -TotalCount 60`, false),
    ['piece Read limit 50', 'Read', { file_path: L, limit: 50, offset: 100 }, true, 'a1'], ['piece Read limit 51', 'Read', { file_path: L, limit: 51 }, false, 'a1'], ['piece Read limit 0', 'Read', { file_path: L, limit: 0 }, false, 'a1'],
    ['piece Grep head_limit 30', 'Grep', { pattern: 'ERR', path: L, output_mode: 'content', head_limit: 30 }, true, 'a1'], ['piece Grep head_limit 51', 'Grep', { pattern: 'ERR', path: L, output_mode: 'content', head_limit: 51 }, false, 'a1'],
    ['piece Grep no head_limit', 'Grep', { pattern: 'ERR', path: L, output_mode: 'content' }, false, 'a1'], ['piece Grep dir head_limit', 'Grep', { pattern: 'ERR', path: 'C:/r/probe-out/queue', output_mode: 'content', head_limit: 10 }, false, 'a1'],
    ['piece Grep jsonl refused', 'Grep', { pattern: 'ERR', path: 'C:/r/probe-out/queue/mmw-1-ip-mmw-1.jsonl', output_mode: 'content', head_limit: 5 }, false, 'a1'], ['piece Grep glob refused', 'Grep', { pattern: 'ERR', path: L, glob: '*.log', output_mode: 'content', head_limit: 5 }, false, 'a1'],
    B('piece jsonl with cut', `head -n 5 C:/r/probe-out/queue/mmw-1-ip-mmw-1.jsonl | cut -c1-300`, true), B('piece jsonl head -c', `head -c 20000 C:/r/probe-out/queue/mmw-1-ip-mmw-1.jsonl`, true), B('piece jsonl no cut', `head -n 5 C:/r/probe-out/queue/mmw-1-ip-mmw-1.jsonl`, false), B('piece jsonl head -c too big', `head -c 30000 C:/r/probe-out/queue/mmw-1-ip-mmw-1.jsonl`, false), B('piece jsonl grep m cut', `grep -m 3 ERR C:/r/probe-out/queue/mmw-1-ip-mmw-1.jsonl | cut -c1-200`, true),
    B('piece head 51', `head -n 51 ${L}`, false), B('piece sed 51 lines', `sed -n '1,51p' ${L}`, false), B('piece sed open end', `sed -n '3,$p' ${L}`, false), B('piece sed -i', `sed -n -i '1,5p' ${L}`, false), B('piece sed two scripts', `sed -n -e '1,5p' -e '9,9999p' ${L}`, false),
    B('piece grep -m 51', `grep -m 51 ERR ${L}`, false), B('piece grep pipe head 51', `grep ERR ${L} | head -n 51`, false), B('piece grep dir too', `grep -m 5 ERR ${L} probe-out/queue`, false), B('piece tail +N', `tail -n +5 ${L}`, false), B('piece tail -f pipe head', `tail -f ${L} | head -5`, false),
    B('piece head all but last', `head -n -5 ${L}`, false), B('piece glob', `head -n 5 probe-out/queue/*.log`, false), B('piece two files', `head -n 5 ${L} C:/r/probe-out/queue/job2-ts3native.log`, false), B('piece subshell', `echo $(head -5 ${L})`, false), B('piece cat alone', `cat ${L}`, false),
    B('piece second cmd unbounded', `head -n 5 ${L}; cat ${L}`, false), B('piece for loop', `for f in probe-out/queue/*.log; do head -n 5 "$f"; done`, false), B('piece node script', `node scratch/a.cjs ${L}`, false),
    // never blocked: own tool output and state
    ['chain log', 'Read', { file_path: 'C:/r/probe-out/queue/chain12.log' }, true, 'a1'], ['chain night log', 'Read', { file_path: 'C:/r/probe-out/queue/chain-int1d-night-3.log' }, true, 'a1'], ['chain out', 'Read', { file_path: 'C:/r/probe-out/queue/chain-rewind-rerun1.out' }, true, 'a1'], ['chain with ts3native in name stays', 'Read', { file_path: 'C:/r/probe-out/queue/chain-x-ts3native.log' }, false, 'a1'],
    ['waiter log', 'Read', { file_path: 'C:/r/probe-out/queue/q1-waiter.log' }, true, 'a1'], ['driver log', 'Read', { file_path: 'C:/r/probe-out/queue/q1-driver.log' }, true, 'a1'], ['mutants log', 'Read', { file_path: 'C:/r/probe-out/queue/job1-mutants.log' }, true, 'a1'], ['gate log', 'Read', { file_path: 'C:/r/probe-out/queue/gate-1.log' }, true, 'a1'],
    ['result file', 'Read', { file_path: 'C:/r/probe-out/queue/q1.result' }, true, 'a1'], ['queue state txt', 'Read', { file_path: 'C:/r/probe-out/queue/q1-state.txt' }, true, 'a1'], ['queue result txt', 'Read', { file_path: 'C:/r/probe-out/queue/q1-result.txt' }, true, 'a1'], ['job-running', 'Read', { file_path: 'C:/r/probe-out/queue/job-running.txt' }, true, 'a1'], ['ai-pause-pct', 'Read', { file_path: 'C:/r/probe-out/ai-pause-pct.txt' }, true, 'a1'],
    ['.claude log', 'Read', { file_path: 'C:/r/.claude/foo.log' }, true, 'a1'], ['.claude out', 'Read', { file_path: 'C:/r/.claude/foo.out' }, true, 'a1'], ['.claude sh', 'Read', { file_path: 'C:/r/.claude/foo.sh' }, true, 'a1'], ['task output', 'Read', { file_path: 'C:/Users/<user>/AppData/Local/Temp/claude/s/1/tasks/a1.output' }, true, 'a1'],
    ['source ts3native', 'Read', { file_path: 'C:/r/mods/ts3native/ts3native.cpp' }, true, 'a1'], ['source ts3fixes', 'Read', { file_path: 'C:/r/mods/ts3fixes/src/Fixes.cs' }, true, 'a1'], ['source script named ts3native', 'Read', { file_path: 'C:/r/tools/harness/ts3native-build.ts' }, true, 'a1'],
    B('cat chain log', `cat probe-out/queue/chain12.log`, true), B('tail chain log', `tail -n 300 probe-out/queue/chain-int1d-night-3.log`, true), B('grep waiter log', `grep -n ERR probe-out/queue/q1-waiter.log`, true), B('cat .claude out', `cat .claude/foo.out`, true),
    B('find logs ok', `find probe-out -name "*.log"`, true), B('sha256sum log ok', `sha256sum ${L}`, true), B('git show log ok', `git show HEAD:probe-out/queue/a.log`, true), P('Test-Path log ok', `Test-Path ${L}`, true), P('Get-FileHash log ok', `Get-FileHash ${L}`, true), B('sha256sum drop ok', `sha256sum C:/ts3-exchange/to-lenovo/x/a.md`, true), B('cp log in repo ok', `cp ${L} ${L}.bak`, true),
    B('own tool with log arg ok', `node tools/harness/queue.ts --check ${L}`, true), B('own tool in tools dir ok', `node tools/selftest-all.ts ${L}`, true), B('own tool pipe grep ok', `node tools/harness/anything.ts ${L} | grep -i fail`, true),
    ['unknown tool ok', 'Glob', { pattern: '**/*.log' }, true, 'a1'],
  ];
  const run = (mut?: string) => table.filter(([name, tool, ti, allow, agent]) => {
    const v = decide({ tool_name: tool, tool_input: ti, agent_id: agent || undefined, cwd: 'C:/r' }, { cfg, grants, now, mut: mut ? new Set([mut]) : undefined });
    return v.allow !== allow;
  }).map(r => r[0]);
  const bad = run(); assert.deepEqual(bad, [], 'table failures: ' + bad.join(', '));
  // Bash and PowerShell share one matcher: every Bash case must give the same answer as PowerShell (an agent once got past a Bash refusal with PowerShell)
  const pv = (tool: string, ti: any, agent?: string) => decide({ tool_name: tool, tool_input: ti, agent_id: agent || undefined, cwd: 'C:/r' }, { cfg, grants, now }).allow;
  const diff = table.filter(([, tool, ti, , agent]) => tool === 'Bash' && pv('Bash', ti, agent) !== pv('PowerShell', ti, agent)).map(r => r[0]); assert.deepEqual(diff, [], 'Bash/PowerShell differ: ' + diff.join(', '));
  // PowerShell spellings of each refused kind
  const PS = (c: string) => pv('PowerShell', { command: c }, 'a1');
  for (const c of [`Get-Content -Path ${L} -TotalCount 60`, `Get-Content -LiteralPath '${L}'`, `gc ${L} | Select-Object -First 60`, `type ${L}`, `cat ${L}`, `[IO.File]::ReadAllLines('${L}')`, `Select-String -Path ${L} -Pattern x`, `sls x ${L}`, `Get-Content probe-out\\queue\\a.log`, `Get-Content probe-out/sm/job.log`, `Get-Content C:/ts3-exchange/${'to-' + 'lenovo'}/x/a.md`, `Get-ChildItem probe-out/queue | ForEach-Object { Get-Content $_.FullName }`, `foreach ($f in Get-ChildItem probe-out/queue) { cat $f }`])
    assert.equal(PS(c), false, 'PowerShell allowed: ' + c);
  for (const c of ['Get-Content probe-out/specs/q1.json', 'Get-Content probe-out/sm/run-1.sh', 'Get-ChildItem probe-out/queue']) assert.equal(PS(c), true, 'PowerShell refused: ' + c);
  for (const m of ['approve', 'reader', 'grant', 'script', 'grepmode', 'quote', 'drop', 'dropfirst', 'loop', 'piece']) assert.ok(run(m).length > 0, `mutant ${m} survived`);
  // weekly cap and the 6-pieces ceiling (their own cases: they need ctx state)
  const mem = new Map<string, number>(), key = (a: string, f: string) => a + '|' + f;
  const pieces: Pieces = { count: (a, f) => mem.get(key(a, f)) ?? 0, note: (a, f) => mem.set(key(a, f), (mem.get(key(a, f)) ?? 0) + 1) };
  const dec = (cmd: string, agent: string, extra: Partial<Ctx>) => decide({ tool_name: 'Bash', tool_input: { command: cmd }, agent_id: agent, cwd: 'C:/r' }, { cfg, grants: [], now, ...extra }).allow;
  const piece = `head -n 5 ${L}`, other = 'head -n 5 C:/r/probe-out/queue/job9-ts3native.log';
  for (let k = 0; k < MAX_PIECES; k++) assert.equal(dec(piece, 'a1', { pieces }), true, 'piece ' + (k + 1));
  assert.equal(dec(piece, 'a1', { pieces }), false, 'seventh piece');
  assert.equal(dec(other, 'a1', { pieces }), true, 'other file of same agent');
  assert.equal(dec(piece, 'a2', { pieces }), true, 'other agent');
  assert.equal(dec(piece, 'a3', { capped: true }), false, 'capped: no piece');
  assert.equal(decide({ tool_name: 'Read', tool_input: { file_path: L, limit: 5 }, agent_id: 'a3' }, { cfg, grants: [], now, capped: true }).allow, false, 'capped Read piece');
  assert.equal(dec('node tools/harness/status.ts ' + L, 'a3', { capped: true }), true, 'capped: own tool still allowed');
  assert.equal(dec(`cat probe-out/queue/chain12.log`, 'a3', { capped: true }), true, 'capped: chain log still allowed');
  assert.equal(dec(piece, 'a3', { capped: true, mut: new Set(['cap']) }), true, 'mutant cap survived');
  for (let k = 0; k < MAX_PIECES; k++) mem.set(key('a4', abs0(L)), k + 1);
  assert.equal(dec(piece, 'a4', { pieces, mut: new Set(['max']) }), true, 'mutant max survived');
  // a piece note reaches the agent
  const nv = decide({ tool_name: 'Bash', tool_input: { command: piece }, agent_id: 'a9', cwd: 'C:/r' }, { cfg, grants: [], now, pieces: { count: () => 0, note: () => {} } }); assert.ok(nv.allow && /cut -c1-300/.test(nv.note ?? ''));
  // ask gets the agent id appended; main gets none
  const ask = decide({ tool_name: 'Bash', agent_id: 'a9', tool_input: { command: 'node tools/harness/log-request.ts ask --file x --lines 5 --why "w" --tried "t"' } }, { cfg, grants, now });
  assert.ok(ask.allow && ask.updatedInput?.command.endsWith('--agent a9'));
  const askMain = decide({ tool_name: 'Bash', tool_input: { command: 'node tools/harness/log-request.ts ask --file x' } }, { cfg, grants, now }); assert.ok(askMain.allow && !('updatedInput' in askMain));
  // every refusal explains itself
  const r = decide({ tool_name: 'Read', tool_input: { file_path: L } }, { cfg, grants: [], now }); assert.ok(!r.allow && r.reason.includes('log-request.ts ask'));
  console.log(`log-read-guard self-check ok (${table.length} cases, 11 table mutants + cap/max killed)`);
}

if (process.argv.includes('--self-check')) selfCheck();
else if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  try {
    const input: Input = JSON.parse(readFileSync(0, 'utf8'));
    const common = execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { encoding: 'utf8', cwd: input.cwd }).trim();
    if (process.env.LOG_GUARD_OFF === '1' || existsSync(resolve(dirname(common), '.claude', 'log-guard-off'))) process.exit(0);
    const { loadAll, readUsage, usageBlocked, loadLim } = await import('../../tools/harness/log-request.ts');
    const store = resolve(dirname(common), 'probe-out', 'log-requests'), now = new Date();
    const capped = usageBlocked(readUsage(store), now, loadLim()); // weekly usage above the cap: approvals stop counting
    const grants = capped ? [] : loadAll(store).filter(r => r.status === 'approved' && r.expires) as unknown as Grant[];
    const pdir = resolve(store, 'pieces'), pf = (a: string) => resolve(pdir, a.replace(/[^\w.-]/g, '_') + '.txt');
    const pieces: Pieces = {
      count: (a, f) => (existsSync(pf(a)) ? readFileSync(pf(a), 'utf8').split('\n').filter(l => l === f).length : 0),
      note: (a, f) => { mkdirSync(pdir, { recursive: true }); appendFileSync(pf(a), f + '\n'); },
    };
    const v = decide(input, { cfg: loadCfg(), grants, now, capped, pieces });
    const out = !v.allow ? { permissionDecision: 'deny', permissionDecisionReason: v.reason } : v.updatedInput ? { permissionDecision: 'allow', updatedInput: v.updatedInput } : v.note ? { additionalContext: v.note } : null;
    if (out) process.stdout.write(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PreToolUse', ...out } }));
  } catch (e) {
    process.stderr.write(`log-read-guard: hook error, allowing: ${(e as Error).message}\n`);
  }
}
