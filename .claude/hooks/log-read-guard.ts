// PreToolUse hook (AGENTS.md Token discipline (7), Rodney 2026-12-13): agents must not read game logs by hand (one triage cost ~120k tokens).
// Refuses Read / Grep content mode / Bash / PowerShell / ctx_* that read a raw game log (more than 50 lines or an unproven amount); allows the repo's scripts, count and
// files_with_matches greps, writing logs, and commands that only name a log path (git add, ls, mv). Patterns: tools/harness/log-guard.config.json.
// Short piece (Rodney 2026-12-14): up to 50 lines of ONE raw log, when the command itself proves the bound (Read limit, head/tail -n, sed -n 'a,bp', grep -m or | head, Grep head_limit,
// Get-Content -TotalCount/-Tail, Select-Object -First/-Last); max 6 pieces per agent and file (count in probe-out/log-requests/pieces/); not above the weekly usage cap.
// Needs a log line? `node tools/harness/log-request.ts ask ...`; only Rodney approves (typed with `!`, this hook refuses approve/deny for everyone).
// Decision is deny (not "ask"): a background agent has nobody to answer an ask prompt and bypass-permissions mode skips it [not verified here, so not relied on].
// No off switch (Rodney 2026-12-21): the same static rule on every machine; the old .claude/log-guard-off file and LOG_GUARD_OFF env are ignored.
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
// (12-30) not a loop or reader: git's %(format) and HEAD, the word for-each-ref, and a reader after the last done (cat > list.txt)
const LOOP_READ = /(ForEach-Object|\bforeach\b|(?<![\w"'=:])%(?=\s*\{))\s*[({][\s\S]*\b(Get-Content|gc|cat|type|Select-String|sls|ReadAll\w*)\b|(?<![-\w])(for|while)(?![-\w])[\s\S]*\bdo\b[\s\S]*\b(cat|head|tail|sed|awk|grep|rg|less|more)\b[\s\S]*\bdone\b|(?<![-\w])(for|while)(?![-\w])[\s\S]*\bdo\b[\s\S]*\bdone\b[\s\S]*\b(xargs|read|mapfile|readarray)\b[\s\S]*\b(cat|head|tail|sed|awk|grep|rg|less|more)\b/i;
// A work folder of the cleanup lists (never probe-out/cleanup itself, where the cleanup logs are): a script may name it
const WORK_DIR = /(^|\/)probe-out\/cleanup(\/[\w-]+)+\/?$/i;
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
// Empties the message of a git commit: text, not a path. Only where bash and PowerShell agree on the quotes: nothing quoted or expanded before it,
// no backslash, $ or backtick (\x60) in a "message"; a heredoc needs a quoted delimiter and ends at the first delimiter line; no PowerShell --% (raw arguments).
const PLAIN = String.raw`(?:""|[^"'\x60$\\#<>();|&\n\u2018-\u201f])*`;
const COMMIT = String.raw`^(?![\s\S]*--%)((?:[^"'\x60$\\#<>()\u2018-\u201f]*(?:&&|;|\n))?\s*git\s${PLAIN}\bcommit\b${PLAIN}`;
const BODY = String.raw`<<'(\w+)'\n(?:(?!\2\r?(?:\n|$))[^\n]*\n)*\2`;
const MSG = new RegExp(COMMIT + String.raw`\s(?:-[a-z]*m|--message)[ =])(?:'[^'\u2018-\u201f]+'|"[^"\\$\x60\u2018-\u201f]+"|"\$\(cat ${BODY}\n\)")(?=[\s;&]|$)`);
const MSG_DOC = new RegExp(COMMIT + String.raw`\s)${BODY}(?=\n|$)`);
export function noMessage(cmd: string): string { let c = cmd.replace(MSG_DOC, '$1'); while (MSG.test(c)) c = c.replace(MSG, '$1""'); return c; }
// Heredoc bodies: text fed to cat/tee/git/gh is data, not commands (dropped, the opener line stays). Anything unsure stays scanned:
// opener inside quotes or after a comment, a pipe after it, another receiver, or an unquoted body that expands. run = bodies fed to an interpreter.
const DOC = /<<-?[ \t]*(["']?)(\w+)\1([^\n]*)\n((?:(?![ \t]*\2\r?(?:\n|$))[^\n]*\n)*)[ \t]*\2\r?(?=\n|$)/g;
const SINK = /(?:^|[\n;]|&&)[ \t]*(?:cat|tee|git|gh)(?![\w-])[^\n"'\x60$|;&()<#]*$/;
export function heredocs(cmd: string): { cmd: string; run: string[] } {
  const run: string[] = []; let out = '', last = 0;
  for (const m of cmd.matchAll(DOC)) {
    const [all, q, word, rest, body] = m; out += cmd.slice(last, m.index); last = m.index + all.length;
    const open = out.slice(out.lastIndexOf('\n') + 1) + rest;
    if (/(^|[\s|;&\/])(node|python3?|py|deno|bun|tsx|ruby|perl|pwsh|powershell)(\.exe)?(\s|$)/.test(open)) run.push(body);
    const data = SINK.test(out.replace(/"[^"\n]*"|'[^'\n]*'/g, 'Q')) && !/[|(]/.test(rest) && (q !== '' || !/\$\(|\x60/.test(body)) && !/\\["']|(^|\s)#/.test(out) && !/["']/.test(out.replace(/"[^"]*"|'[^']*'/g, ''));
    out += data ? '<<' + word + rest : all;
  }
  return { cmd: out + cmd.slice(last), run };
}
// An output redirect target is written, not read.
const noOutput = (seg: string) => seg.replace(/"[^"]*"|'[^']*'|(?:\d|&)?>>?[ \t]*("[^"]*"|'[^']*'|[^\s"'<>|;&()]+)/g, (m, target) => target === undefined ? m : ' ');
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
  const noPattern = (w: string[], i: number, verb: string) => {
    let skip = false, byOpt = false;
    const drop = new Set<number>(), flags = verb === 'rg' ? '[nilwcFHsovqxazPINS]*' : '[nilwcFHshovqxazPIrRE]*'; // flags without a value
    const noValue = new RegExp(`^-${flags}$`), eOpt = new RegExp(`^-${flags}e$|^--regexp$`), rgOpt = new RegExp(`^-${flags}[gt]$|^--(i?glob|type)$`);
    const plain = (v = '') => !/[<`]|^@?\(|\$\(/.test(v); // a pattern that reads nothing itself
    for (let k = i + 1; k < w.length; k++) {
      const x = w[k]; if (skip) { skip = false; continue; }
      if (x === '--') { if (!byOpt) drop.add(k + 1); break; }
      if (x.startsWith('--regexp=')) { byOpt = true; if (plain(x)) drop.add(k); continue; }
      // only after flags without a value (else this -e can be the value of an option), and nothing the shell can expand to file names
      if (eOpt.test(x) && w.slice(i + 1, k).every(y => noValue.test(y)) && plain(w[k + 1]) && !/[{*?[]/.test(w[k + 1] ?? '')) drop.add(k + 1);
      if (verb === 'rg' && rgOpt.test(x)) { skip = true; continue; }
      if (x.startsWith('-')) { if (/^-[a-zA-Z]*[efmABCdD]$|^--(regexp|file|max-count|include|exclude|after-context|before-context|context)$/.test(x)) { skip = true; if (/^-\w*[ef]$|^--(regexp|file)$/.test(x)) byOpt = true; } continue; }
      if (!byOpt) drop.add(k); break;
    }
    return w.filter((_, k) => !drop.has(k)).join(' ');
  };
  const bash = (cmd: string): Verdict => {
    // X=path; node $X ...: resolve a variable the same command assigns, so own tools keep working through $T/log-lines.ts
    const vars: Record<string, string> = {}; for (const m of cmd.matchAll(/(?:^|[\s;&|(])(\w+)=("?)([^\s"';&|]+)\2/g)) vars[m[1]] = m[3];
    const rv = (x: string) => x.replace(/^\$\{?(\w+)\}?/, (_, n) => vars[n] ?? '$' + n);
    if (!mut?.has('approve') && /log-request(\.ts)?["']?\s+(approve|deny)\b/i.test(cmd)) return deny(APPROVE_REASON);
    if (input.agent_id && /log-request(\.ts)?["']?\s+usage\b/i.test(cmd)) return deny(APPROVE_REASON);
    if (/log-requests/i.test(cmd) && !/^\s*(timeout\s+\d+\s+)?node\s+\S*tools\/harness\/log-request\.ts\s+(ask|wait|list)\b/.test(norm(cmd))) return deny(STORE_REASON);
    const doc = heredocs(noMessage(cmd)), code = mut?.has('heredoc') ? noMessage(cmd) : doc.cmd;
    if (!mut?.has('run') && doc.run.some(b => CODE_READ.test(b) && tokens(b).some(t => isLog(t) || isDir(t)))) return deny();
    // the loop rule looks for a reader of files: a pipe stage without a file operand (| head -5) and a commit message are not one
    const loopText = pipeSegs(code).flatMap(({ s, pipe }) => {
      const w = words(s), { i, verb } = lead(w);
      if (verb === 'git' && w.includes('commit')) return [s.replace(/(\s(?:-[a-z]*m|--message)[ =])(?:"[^"\\$\x60]*"|'[^']*')/g, '$1""')];
      if (mut?.has('filter') || !pipe || !READERS.has(verb)) return [s];
      const args = words(noOutput(/^(grep|egrep|fgrep|rg)$/.test(verb) ? noPattern(w, i, verb) : s));
      const operands = args.slice(lead(args).i + 1).filter(x => !/^-|^\d+$/.test(x)).slice(/^(sed|awk|gawk|jq)$/.test(verb) ? 1 : 0);
      return verb === 'tr' || !operands.length ? [] : [s];
    }).join('\n');
    const items = pipeSegs(code, mut?.has('quote'));
    // the paths a loop could read: not a grep pattern, not what ls or grep -l/-c only names (unless that goes on into a pipe, a file or $( ))
    // names can leave a compound (done | while, $( ), $_): then every operand counts
    const escapes = !mut?.has('escape') && /\\\r?\n\s*\||\$_|\$\(\s*(for|while|if)\b|(\bdone|\bfi|\besac|\})\s*(>|[^;\n]*\|\s*(while|xargs|read|mapfile|readarray|foreach|%|\{))/i.test(code.replace(/2>(&1|\/dev\/null)/g, ''));
    const loopPaths = items.flatMap(({ s }, k) => {
      const body = s.replace(/^\s*(do|then|else)\s+/, ''), w = words(body), { i, verb } = lead(w), grep = /^(grep|egrep|fgrep|rg)$/.test(verb);
      const names = !mut?.has('names') && !escapes && !items[k + 1]?.pipe && !/\$\(|\x60|<\(|>/.test(body.replace(/2>(&1|\/dev\/null)/g, ''))
        && (LISTERS.has(verb) && !/^(cd|pushd|set-location)$/.test(verb) || grep && /\s-[a-zA-Z]*[lcL][a-zA-Z]*\b|--count|--files-with/.test(' ' + body));
      return names ? [] : tokens(grep ? noPattern(w, i, verb) : s);
    });
    if (!mut?.has('loop') && LOOP_READ.test(loopText.replace(/\bHEAD\b(?![ \t]+-[n\d])/g, '')) && loopPaths.some(t => isLog(t) || isDir(t))) return deny();
    for (let idx = 0; idx < items.length; idx++) {
      const seg = items[idx].s;
      const w = words(seg), { i, verb } = lead(w);
      const text = tokens(/^(grep|egrep|fgrep|rg)$/.test(verb) ? noPattern(w, i, verb) : seg);
      if (!mut?.has('drop') && text.some(isDrop) && !(READERS.has(verb) && !/>\s*\S*to-lenovo/i.test(norm(seg)))) {
        const script = w.slice(i + 1).find(x => !x.startsWith('-') && x !== 'tsx');
        const sender = RUNNERS.has(verb) && !!script && scrR.some(r => r.test(norm(rv(script)))) && !/\s-(e|c|p|command)\b|--eval|--print/i.test(' ' + w.slice(i + 1, i + 3).join(' '));
        if (!sender && !LISTERS.has(verb)) return deny(DROP_REASON);
      }
      const read = mut?.has('output') ? text : tokens(noOutput(/^(grep|egrep|fgrep|rg)$/.test(verb) ? noPattern(w, i, verb) : seg));
      const inner = /^(sh|bash|zsh)$/.test(verb) ? w.findIndex((x, k) => k > i && /^-[a-z]*c$/.test(x)) : -1;
      if (inner > 0) { const v = bash(w[inner + 1] ?? ''); if (!v.allow) return v; }
      const logToks = read.filter(isLog), dirToks = read.filter(isDir);
      if (!logToks.length && !dirToks.length) continue;
      // git commit -F <log> copies the log into the message
      if (verb === 'git' && w.includes('commit') && w.some((x, k) => tokens(/^(-[a-z]*F|--file)$/.test(x) ? w[k + 1] ?? '' : /^(?:-[a-z]*F|--file=)(.+)/.exec(x)?.[1] ?? '').some(isLog))) return deny();
      if (!mut?.has('script') && RUNNERS.has(verb)) {
        const script = w.slice(i + 1).find(x => !x.startsWith('-') && x !== 'tsx');
        if (script && scrR.some(r => r.test(norm(rv(script)))) && !/\s-(e|c|p|command)\b|--eval|--print/i.test(' ' + w.slice(i + 1, i + 3).join(' '))) continue;
        if (!mut?.has('workdir') && !logToks.length && dirToks.every(t => WORK_DIR.test(norm(t))) && !CODE_READ.test(seg)) continue;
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
      const named = read.filter(t => isLog(t) || isDir(t));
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
  if (/ctx_batch(_execute)?$/.test(tool)) { for (const c of ti.commands ?? []) { const v = bash(String((typeof c === 'string' ? c : c?.command) ?? '')); if (!v.allow) return v; } return ok; }
  if (/ctx_execute$/.test(tool) && isLog(String(ti.file ?? ''))) return deny();
  if (/ctx_execute$/.test(tool)) { const code = String(ti.code ?? ''); const t = tokens(code); return (t.some(isLog) || t.some(isDir)) && CODE_READ.test(code) ? deny() : ok; }
  return ok;
}

function realCtx(): Ctx {
  const common = execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { windowsHide: true, encoding: 'utf8' }).trim();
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
    ['read ts3native', 'Read', { file_path: L }, false, 'a1'], ['read ScriptError', 'Read', { file_path: 'C:/Users/x/Documents/Electronic Arts/The Sims 3/ScriptError_1.xml' }, false, 'a1'],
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
    P('git --% commit then log', `git --% commit --allow-empty -m "x\nGet-Content ${L}\n#"`, false),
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
    ['ctx_batch 2.x string cat log', 'mcp__plugin_context-mode_context-mode__ctx_batch', { commands: ['git status', `cat ${L}`] }, false, 'a1'],
    ['ctx_batch 2.x object cat log', 'mcp__plugin_context-mode_context-mode__ctx_batch', { commands: [{ label: 'a', command: `cat ${L}` }] }, false, 'a1'],
    ['ctx_batch 2.x string git ok', 'mcp__plugin_context-mode_context-mode__ctx_batch', { commands: ['git status'] }, true, 'a1'],
    ['ctx_execute 2.x file log', 'mcp__plugin_context-mode_context-mode__ctx_execute', { file: L, code: 'x', language: 'javascript' }, false, 'a1'],
    ['ctx_execute 2.x file drop', 'mcp__plugin_context-mode_context-mode__ctx_execute', { file: 'C:/ts3-exchange/to-lenovo/x/a.md', code: 'x', language: 'javascript' }, false, 'a1'],
    ['ctx_execute 2.x file source ok', 'mcp__plugin_context-mode_context-mode__ctx_execute', { file: 'C:/r/tools/x.ts', code: 'x', language: 'javascript' }, true, 'a1'],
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
    ['.claude log', 'Read', { file_path: 'C:/r/.claude/foo.log' }, true, 'a1'], ['.claude out', 'Read', { file_path: 'C:/r/.claude/foo.out' }, true, 'a1'], ['.claude sh', 'Read', { file_path: 'C:/r/.claude/foo.sh' }, true, 'a1'], ['task output', 'Read', { file_path: 'C:/Users/x/AppData/Local/Temp/claude/s/1/tasks/a1.output' }, true, 'a1'],
    ['source ts3native', 'Read', { file_path: 'C:/r/mods/ts3native/ts3native.cpp' }, true, 'a1'], ['source ts3fixes', 'Read', { file_path: 'C:/r/mods/ts3fixes/src/Fixes.cs' }, true, 'a1'], ['source script named ts3native', 'Read', { file_path: 'C:/r/tools/harness/ts3native-build.ts' }, true, 'a1'],
    B('cat chain log', `cat probe-out/queue/chain12.log`, true), B('tail chain log', `tail -n 300 probe-out/queue/chain-int1d-night-3.log`, true), B('grep waiter log', `grep -n ERR probe-out/queue/q1-waiter.log`, true), B('cat .claude out', `cat .claude/foo.out`, true),
    B('find logs ok', `find probe-out -name "*.log"`, true), B('sha256sum log ok', `sha256sum ${L}`, true), B('git show log ok', `git show HEAD:probe-out/queue/a.log`, true), P('Test-Path log ok', `Test-Path ${L}`, true), P('Get-FileHash log ok', `Get-FileHash ${L}`, true), B('sha256sum drop ok', `sha256sum C:/ts3-exchange/to-lenovo/x/a.md`, true), B('cp log in repo ok', `cp ${L} ${L}.bak`, true),
    B('own tool with log arg ok', `node tools/harness/queue.ts --check ${L}`, true), B('own tool in tools dir ok', `node tools/selftest-all.ts ${L}`, true), B('own tool pipe grep ok', `node tools/harness/anything.ts ${L} | grep -i fail`, true),
    ['unknown tool ok', 'Glob', { pattern: '**/*.log' }, true, 'a1'],
    // commands that only name a log path
    B('commit -m names log', `git commit -m "fix probe-out/queue/a.log guard"`, true), B('commit -m multi-line', `git commit -m "Fix guard\n\ncat probe-out/queue/a.log is refused"`, true),
    B('commit -m backticks in single quotes', "git commit -m 'stop cat of `probe-out/queue/a.log`'", true), B('commit -m loop words', `git commit -m "wait for the job, do not cat probe-out/queue/a.log"`, true),
    B('commit -m cat heredoc', `git add x && git commit -m "$(cat <<'EOF'\nstop cat of probe-out/queue/a.log\nEOF\n)"`, true),
    B('commit heredoc', `git commit -F - <<'EOF'\nFix guard\n\ncat probe-out/queue/a.log stays refused\nEOF`, true),
    B('grep -e pattern', `grep -n -e "probe-out/queue" tools/a.ts`, true), B('grep --regexp= pattern', `grep -n --regexp="probe-out/queue" tools/a.ts`, true),
    B('grep -A 3 pattern', `grep -A 3 "probe-out/queue" tools/a.ts`, true), B('grep --include pattern', `grep -rn --include "*.ts" "probe-out/queue" tools`, true), B('grep -rnE pattern', `grep -rnE "probe-out/queue|x" tools/harness`, true),
    B('rg -g pattern', `rg -n -g "*.ts" "probe-out/queue" tools`, true), B('git grep pattern', `git grep -n "probe-out/queue" tools`, true), B('pipe grep pattern', `git log --oneline | grep "probe-out/queue"`, true),
    // ... and commands next to them that do read one
    B('commit then cat', `git commit -m "x"; cat probe-out/queue/a.log`, false), B('commit -F log', `git commit -F probe-out/queue/a-ts3native.log`, false), B('commit --file= log', `git commit --file=probe-out/queue/a.log`, false),
    B('commit message runs cat', `git commit -m "$(cat probe-out/queue/a.log)"`, false), B('commit message backtick cat', 'git commit -m "`cat probe-out/queue/a.log`"', false),
    B('commit backslash before quote', 'git commit -m "a\\\\"; cat probe-out/queue/a.log; echo "b"', false), B('quoted commit before cat', `echo "git commit -m '"; cat probe-out/queue/a.log; echo "'"`, false),
    B('heredoc ends at its first delimiter', `git commit --allow-empty -F - <<'EOF'\nEOF\ncat ${L}\nEOF`, false), B('message heredoc ends at its first delimiter', `git commit -m "$(cat <<'EOF'\nx\nEOF\ncat ${L} >&2\ncat <<'EOF'\ny\nEOF\n)"`, false),
    B('heredoc ends at a CRLF delimiter', `git commit --allow-empty -F - <<'EOF'\nx\r\nEOF\r\ncat ${L}\nEOF`, false), B('grep -e glob', `grep -v -e ${L}*`, false), B('grep -e nested braces', `grep -e {{a},${L}} -e x`, false),
    B('rg -r takes the first -e', `rg -r -e ${L} -e x`, false), B('grep --label takes the first -e', `grep --label -e ${L} -e x`, false),
    B('grep -e brace list', `grep -e {x,${L}}`, false), B('grep second -e is a label', `grep -e x --label -e ${L}`, false), B('rg -r takes -e', `rg -e x -r -e ${L}`, false),
    B('heredoc then cat', `git commit -F - <<'EOF'\nx\nEOF\ncat probe-out/queue/a.log`, false), B('commit then loop', `git commit -m "x"; for f in probe-out/queue/*.log; do cat "$f"; done`, false),
    B('grep -e on log', `grep -e "probe-out/queue" ${L}`, false), B('grep -- on log', `grep -- -e ${L}`, false), B('grep -e runs cat', `grep -e "$(cat ${L})" tools/a.ts`, false), B('grep -e stdin log', `grep -e x<${L}`, false),
    // heredoc bodies and write targets are not reads (Rodney 2026-12-23)
    B('heredoc writes a script', `cat > gen.ts <<'E'\nfor (const f of x) do cat probe-out/queue/a.log\ncat ${L}\nE\nbash render.sh`, true),
    B('cd then heredoc file', `mkdir -p d && cd d\ncat > r.sh <<'EOF'\ngrep x probe-out/queue/a.log\nEOF`, true),
    B('git -F heredoc with path', `git -C "$W" commit -F - <<'EOF'\nx\n\ncat probe-out/queue/a.log\nEOF`, true),
    B('git -C commit -m loop words', `git -C "$W" commit -m "wait for it, do not cat probe-out/queue/a.log"`, true),
    B('loop list, head on pipe', `for d in game probe-out/bin-backup; do find "$d" -name '*.ico' | head -60; done`, true),
    B('loop ls log, tail on pipe', `for f in a b; do ls -l probe-out/queue/$f.log | tail -n 3; done`, true),
    B('runner writes into probe-out', `timeout 280 node render.ts > probe-out/hhb/b1.txt 2>&1`, true),
    B('sort into probe-out', `sort -u names > probe-out/q/res.txt`, true),
    // ... and the reads that stay refused
    B('unbounded grep', `grep ERR ${L}`, false), B('cat into tool', `cat ${L} | node tools/x.ts`, false), B('cat redirected', `cat ${L} > x.txt`, false),
    B('bash heredoc', `bash <<'EOF'\ncat ${L}\nEOF`, false), B('node heredoc', `node - <<'EOF'\nrequire('fs').readFileSync('${L}')\nEOF`, false),
    B('cat heredoc into node', `cat <<'EOF' | node\nrequire('fs').readFileSync('${L}')\nEOF`, false), B('cat heredoc into bash', `cat <<'EOF' | bash\ncat ${L}\nEOF`, false),
    B('sh -c', `sh -c "cat ${L}"`, false), B('bash -c', `bash -c 'cat ${L}'`, false),
    B('quoted heredoc opener is text', `echo "\ncat <<'X'\n"; cat ${L}\nX`, false), B('unquoted heredoc expands', `cat > x <<EOF\n$(cat ${L})\nEOF`, false),
    B('after heredoc', `cat > x <<'EOF'\ny\nEOF\ncat ${L}`, false),
    B('loop cat in pipe', `for f in probe-out/queue/*.log; do cat "$f" | head -5; done`, false), B('loop grep on file in pipe', `for f in probe-out/queue/*.log; do true | grep x "$f"; done`, false),
    B('grep -f log', `grep -f ${L} tools/a.ts`, false), B('grep --include on dir', `grep -rn --include "*.log" x probe-out/queue`, false), B('rg -g on dir', `rg -n -g "*.log" x probe-out/queue`, false), B('rg -tlog on log', `rg -tlog ERR ${L}`, false),
    // wrong refusals of 12-30: they print names, sizes and counts, or write lists
    B('loop names only', 'for id in 1 2; do ls probe-out/dumps/*-$id-* 2>/dev/null; git grep -l "ts3w-$id" $(git for-each-ref) -- docs | head -4; grep -lE "ts3w-$id" docs/*.md docs/data/*.jsonl probe-out/chain/attention.json | head -5; done 2>&1 | cut -c1-200', true),
    B('loop grep pattern names a dump', 'for w in a b; do cd /c/ts3wt/$w; grep -rniE "crash|dump" docs/handoff/* | cut -c1-400; done; grep -rniE "13640|\\.dmp" docs/handoff/* | head', true),
    B('format percent then list write', 'git for-each-ref --format=\'%(objectname)\' > probe-out/cleanup/h/tips.txt\ncat > probe-out/cleanup/h/s.sh <<\'E\'\ngit grep -o x -- docs\nE', true),
    B('loop then list write', 'for w in $(git worktree list); do git -C $w rev-parse HEAD; done >> probe-out/cleanup/h/tips.txt; cat > probe-out/cleanup/h/scan.mjs <<\'E\'\nx\nE', true),
    B('search saved result, pattern of words', 'grep -nE "for|do|cat|probe-out" C:/u/tool-results/a.txt', true),
    B('grep cleanup tsv', 'grep -E " out-" probe-out/cleanup/h/main-tokens.tsv | head', true), B('cat keep list', 'cat probe-out/cleanup/h/keep-saves.txt', true),
    B('cat queue hold', 'cat probe-out/queue/hold', true), B('cat queue state files', 'cat C:/r/probe-out/queue/hold C:/r/probe-out/queue/job-running probe-out/queue/publish-failed probe-out/queue/saveslim-next', true),
    B('node writes cleanup lists', 'node -e \'const O="probe-out/cleanup/h/";require("fs").writeFileSync(O+"delete.txt","")\'', true),
    // ... and what hides a read behind them stays refused
    B('loop ls then cat', 'for f in a b; do ls probe-out/queue; cat probe-out/queue/$f.log; done', false),
    B('ls into pipe loop', 'ls probe-out/queue/*.log | while read f; do cat "$f"; done', false),
    B('ls into list then loop', 'ls probe-out/queue/* > l.txt; for f in $(cat l.txt); do cat "$f"; done', false),
    B('ls in subst then loop', 'x=$(ls probe-out/queue/*); for f in $x; do cat $f; done', false),
    B('grep -l into pipe loop', 'grep -l x probe-out/queue/* | while read f; do cat $f; done', false),
    B('cd then loop cat', 'cd probe-out/queue; for f in *; do cat $f; done', false),
    B('loop stacks', 'for s in w/probe-out/dumps/*-stacks.txt; do head -n 12 $s; done', false),
    B('nested loop read after inner done', 'for a in probe-out/queue/*; do for b in 1; do :; done; cat $a; done', false),
    B('names loop then cat log', `for i in 1; do ls probe-out/dumps; done; cat ${L}`, false),
    P('PS percent loop', 'ls probe-out/queue | %{ gc $_ }', false),
    B('ls in loop piped to while', 'for i in 1; do ls probe-out/queue/*.log; done | while read f; do cat "$f"; done', false), B('ls in if piped to while', 'if true; then ls probe-out/queue/*.log; fi | while read f; do cat "$f"; done', false),
    B('loop names to xargs', 'for f in probe-out/queue/*.log; do echo $f; done | xargs cat', false), B('ls then $_', 'ls probe-out/queue/x.log; for i in 1; do cat $_; done', false),
    B('node builds log name', 'node -e \'process.stdout.write(require("fs").readFileSync("probe-out/cleanup/h/"+"x.log","utf8"))\'', false), B('cleanup parent escape', 'cat probe-out/cleanup/../queue/delete-x.txt', false),
    B('ls continued to while', 'ls probe-out/queue/*.log \\\n| while read f; do cat "$f"; done', false),
    B('hold plus log', 'cat probe-out/queue/hold probe-out/queue/x.log', false), B('hold then jsonl', 'cat probe-out/queue/hold; cat probe-out/queue/x.jsonl', false), B('hold plus stacks', 'cat probe-out/queue/hold probe-out/queue/x-stacks.txt', false),
    B('hold plus dump', 'cat probe-out/queue/hold probe-out/queue/x.dmp', false), B('hold glob', 'cat probe-out/queue/hold*', false), B('nested hold', 'cat probe-out/queue/x/hold', false),
    B('cat cleanup log', 'cat probe-out/cleanup/2026-12-30.log', false), B('cat cleanup txt', 'cat probe-out/cleanup/h/out.txt', false), B('cat crash tsv in cleanup', 'cat probe-out/cleanup/crash-1.tsv', false),
    B('tsv outside cleanup', 'grep x probe-out/queue/a.tsv', false),
    B('node reads cleanup top', 'node -e \'r("probe-out/cleanup/")\'', false), B('node work dir and log', 'node -e \'r("probe-out/cleanup/h/","probe-out/cleanup/2026-12-30.log")\'', false),
    B('node work dir and queue', 'node -e \'r("probe-out/cleanup/h/","probe-out/queue")\'', false), B('node parent escape', 'node -e \'r("probe-out/cleanup/h/../../queue")\'', false),
    B('grep -r work dir', 'grep -r x probe-out/cleanup/h', false),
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
  for (const m of ['approve', 'reader', 'grant', 'script', 'grepmode', 'quote', 'drop', 'dropfirst', 'loop', 'piece', 'heredoc', 'run', 'filter', 'output', 'names', 'workdir']) assert.ok(run(m).length > 0, `mutant ${m} survived`);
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
  // no per-machine off switch (Rodney 2026-12-21): neither the env nor the file may gate the hook again
  assert.ok(!/process\.env\.LOG_GUARD_OFF|existsSync\([^)]*log-guard-off/.test(readFileSync(import.meta.filename, "utf8")), "log guard must have no off path");
  console.log(`log-read-guard self-check ok (${table.length} cases, 16 table mutants + cap/max killed)`);
}

if (process.argv.includes('--self-check')) selfCheck();
else if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  try {
    const input: Input = JSON.parse(readFileSync(0, 'utf8'));
    const common = execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { windowsHide: true, encoding: 'utf8', cwd: input.cwd }).trim();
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
