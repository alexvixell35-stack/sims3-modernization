// PreToolUse hook: enforces AGENTS.md "Main agent orchestrates, sub-agents do the work".
//   Registered in .claude/settings.json (Bash|PowerShell|Edit|Write|NotebookEdit|Read|Grep|Glob).
//   node .claude/hooks/orchestrator-guard.ts --self-check    regex + full-JSON cases, exit 1 on a failure
// Main vs subagent [verified by capture 2026-12-10, Claude Code PreToolUse input]: a subagent call carries `agent_id`
// and `agent_type`; a main-session call has neither. Fallback (no field): env ORCHESTRATOR_GUARD_SUBAGENT=1 (briefs may set it).
// Override: .claude/orchestrator-off (gitignored, only the user creates it) allows everything.
// Subagent context cap [verified by capture 2026-12-10]: subagent transcript = <transcript_path minus .jsonl>/subagents/agent-<agent_id>.jsonl;
//   context = last assistant usage (input + cache_read + cache_creation + output), read from the file tail only.
//   >= WARN (180k) allow + warning; >= CAP (200k) deny all but git add/commit/push/status/diff/log, docs/handoff + scratchpad writes, handoff reads, TaskStop/SendMessage.
// Fail open: any hook error or unknown input allows, with a stderr note.
// Turn budget: main's Bash/PowerShell/Read calls per user turn (input `prompt_id`), above BUDGET all tools but memory writes deny.
import { appendFileSync, closeSync, existsSync, mkdirSync, openSync, readFileSync, readSync, statSync, writeFileSync } from 'node:fs';
import { homedir, tmpdir } from 'node:os';
import { join, resolve, win32 } from 'node:path';

const BUDGET = 8;
const REASON = 'orchestrator: delegate to an agent (AGENTS.md: Main agent orchestrates)';
const BUDGET_REASON = `orchestrator: turn budget of ${BUDGET} Bash/PowerShell/Read calls reached; delegate to an agent (AGENTS.md: Main agent orchestrates)`;

const WARN = 180_000, CAP = 200_000;
const CAP_REASON = 'context cap 200k: commit WIP + write docs/handoff/<lane>.md, then report and stop (AGENTS.md token discipline)';

type Input = { transcript_path?: string; session_id?: string; prompt_id?: string; agent_id?: string; agent_type?: string; tool_name?: string; tool_input?: Record<string, any> };
type Ctx = { subCtx: (input: Input) => number | null; off: boolean; home: string; tmp: string; env: Record<string, string | undefined>; lines: (file: string) => number | null; bump: (session: string, prompt: string) => number; override?: (line: string) => void };
type Verdict = { allow: true; note?: string } | { allow: false; reason: string };
const ALLOW: Verdict = { allow: true };
const deny = (reason = REASON): Verdict => ({ allow: false, reason });

const norm = (p: string) => p.replace(/\\/g, '/').replace(/^~(?=\/|$)/, '$HOME').replace(/^\$\{?HOME\}?/, '$HOME');

// Path regexes the main session may read through the shell (normalized, forward slashes, no '..').
export const READ_PATHS: RegExp[] = [
  /(^|\/)docs\/handoff[^\s]*$/i,
  /(^|\/)docs\/data\/results(\/[^\s]*)?$/i,
  /(^|\/)probe-out\/queue\/[^\s/]*\.(out|md)$/i,
  /(^|\/)probe-out\/queue\/\*\.(out|md)$/i,
  /(^|\/)\.claude\/projects\/[^/\s]+\/memory(\/[^\s]*)?$/i,
];
export const pathOk = (p: string) => !/(^|\/)\.\.(\/|$)/.test(norm(p)) && READ_PATHS.some((r) => r.test(norm(p)));

// Quote-aware scan: split on unquoted '|', null when a forbidden shell construct is present (; & < > ` newline, $( anywhere but single quotes).
export function splitPipeline(cmd: string): string[] | null {
  const c = cmd.trim().replace(/\s2>&1|\s2>\/dev\/null|\s2>\$null/g, '');
  const segs: string[] = [];
  let cur = '', q = '';
  for (let i = 0; i < c.length; i++) {
    const ch = c[i];
    if (q === "'") { cur += ch; if (ch === "'") q = ''; continue; }
    if (ch === '$' && c[i + 1] === '(') return null;
    if (ch === '`') return null;
    if (q === '"') { cur += ch; if (ch === '"') q = ''; continue; }
    if (ch === '"' || ch === "'") { q = ch; cur += ch; continue; }
    if (/[;&<>\n\r]/.test(ch)) return null;
    if (ch === '|') { segs.push(cur.trim()); cur = ''; continue; }
    cur += ch;
  }
  if (q) return null;
  segs.push(cur.trim());
  return segs.every((s) => s) ? segs : null;
}

export function tokens(seg: string): string[] {
  const out: string[] = [];
  const re = /"([^"]*)"|'([^']*)'|(\S+)/g;
  let m: RegExpExecArray | null;
  while ((m = re.exec(seg))) out.push(m[1] ?? m[2] ?? m[3]);
  return out;
}

const BAD_FLAGS = /^(--apply|--fix|--write|--delete|--force|-Recurse)$/i;
const GIT_SUB = /^((status|log|show|merge-base|rev-parse|ls-remote|for-each-ref|worktree list|diff --stat)(\s|$)|branch( (-a|-r|-v|-vv|--list|--show-current|--all|--remotes))*$)/;
const HARNESS = /^node (\.\/)?tools\/(harness\/)?(triage-diff|run-verdict|verdict|status|open-items|cleanup)\.ts(\s|$)/;
const HARNESS_SUB = /^node (\.\/)?tools\/(harness\/)?(chain|track)\.ts (status|list)(\s|$)/;
const CAT: Record<string, string> = { cat: 'cat', head: 'cat', tail: 'cat', 'get-content': 'cat', gc: 'cat', type: 'cat', grep: 'grep', 'select-string': 'grep', sls: 'grep' };
const FILTERS = new Set(['head', 'tail', 'grep', 'wc', 'sort', 'uniq', 'cut', 'select-object', 'measure-object', 'select-string']);

// One pipeline head segment. Returns true when allowlisted.
export function headOk(seg: string): boolean {
  const t = tokens(seg);
  if (!t.length) return false;
  const cmd = t[0].toLowerCase();
  const flat = t.join(' ');
  if (cmd === 'git') {
    const rest = flat.replace(/^git( -C \S+)? /i, '');
    return rest !== flat && !t.some((x) => /^--output/.test(x)) && GIT_SUB.test(rest);
  }
  if (cmd === 'node') {
    if (t.some((x) => /^--apply$/.test(x))) return false;
    return HARNESS.test(flat) || HARNESS_SUB.test(flat);
  }
  if (cmd === 'wc') return true;
  if (cmd === 'du') return t.length === 3 && /^-s[hm]$/.test(t[1]) && !/^-/.test(t[2]);
  if (['df', 'tasklist', 'date', 'get-date'].includes(cmd)) return !/[\\/]/.test(flat.slice(cmd.length));
  if (['ls', 'dir', 'get-childitem', 'gci'].includes(cmd)) return !t.slice(1).some((x) => /^(-R|-r|--recursive|-Recurse)$/i.test(x) || /^-[a-zA-Z]*R[a-zA-Z]*$/.test(x));
  if (CAT[cmd]) {
    const args = t.slice(1);
    const hasE = args.some((a) => /^-e$/.test(a));
    if (args.some((a) => /^(-f|--file|-Path|-LiteralPath)$/i.test(a) && cmd !== 'get-content' && cmd !== 'gc')) return false;
    const nonFlag: string[] = [];
    for (let i = 0; i < args.length; i++) {
      const a = args[i];
      if ((CAT[cmd] === 'grep' ? /^-(e|m|A|B|C|Pattern)$/i : /^-(n|c|TotalCount|Tail|Head)$/i).test(a)) { if (/^-(e|Pattern)$/i.test(a)) nonFlag.push('\0pat'); i++; continue; }
      if (/^-/.test(a)) continue;
      nonFlag.push(a);
    }
    let paths = nonFlag.filter((x) => x !== '\0pat');
    if (CAT[cmd] === 'grep' && !hasE && !nonFlag.includes('\0pat')) paths = paths.slice(1); // first positional = pattern
    return paths.length > 0 && paths.every(pathOk);
  }
  return false;
}

// Filter segment after a pipe: no file arguments.
export function filterOk(seg: string): boolean {
  const t = tokens(seg);
  const cmd = (t[0] ?? '').toLowerCase();
  if (!FILTERS.has(cmd)) return false;
  const rest = t.slice(1).filter((a) => !/^-/.test(a) && !/^\d+$/.test(a));
  return cmd === 'grep' || cmd === 'select-string' ? rest.length <= 1 : rest.length === 0;
}

export function shellOk(cmd: string): boolean {
  const segs = splitPipeline(cmd);
  if (!segs) return false;
  if (segs.some((s) => tokens(s).some((x) => BAD_FLAGS.test(x)))) return false;
  return headOk(segs[0]) && segs.slice(1).every(filterOk);
}

export function writePathOk(file: string, ctx: Pick<Ctx, 'home' | 'tmp'>): boolean {
  if (!file) return false;
  const p = norm(win32.resolve(file));  // Windows paths on any host (public CI runs on Linux)
  const home = norm(ctx.home);
  const tmp = norm(ctx.tmp);
  if (new RegExp('^' + home.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '/\\.claude/projects/[^/]+/memory/', 'i').test(p)) return true;
  return p.toLowerCase().startsWith(tmp.toLowerCase() + '/') && /\/claude[^/]*\//i.test(p.slice(tmp.length)) && /\/scratchpad\//i.test(p);
}

// Past the cap: git add|commit|push|status|diff|log only (leading -C/-c options ok), no chaining outside quotes/heredoc.
const CAP_GIT = /^git(\s+-C\s+\S+|\s+-c\s+\S+)*\s+(add|commit|push|status|diff|log)(\s|$)/;
export function capShellOk(cmd: string): boolean {
  // heredoc / PowerShell here-string bodies (commit messages) are data; only up to the terminator line, later lines stay checked
  let c = cmd.trim().replace(/<<-?\s*['"]?(\w+)['"]?[^\n]*\n[\s\S]*?\n\s*\1\b/g, '').replace(/@(['"])\s*\n[\s\S]*?\n\1@/g, "''");
  c = c.replace(/\|\s*(tail|head|wc)(\s+-?\w+)*\s*$/gm, ''); // output trimming of an allowed git command
  c = c.replace(/"[^"]*"|'[^']*'/g, "''").replace(/\s2>&1|\s2>\/dev\/null|\s2>\$null/g, '').replace(/\$\(\s*cat\s*$/, '');
  if (/[|`<>]/.test(c)) return false;
  // chains of allowed git commands and cd <path> only; a lone & (background) stays denied
  const segs = c.split(/&&|;|\n|\r/).map((x) => x.trim()).filter(Boolean);
  if (!segs.length || segs.some((x) => /&/.test(x))) return false;
  return segs.every((x) => CAP_GIT.test(x) || /^(cd|set-location)\s+(-(literalpath|path)\s+)?\S+$/i.test(x));
}
// Past the cap, reads (Read limit <= 200, Grep with a path) of: scratchpad, docs/handoff, probe-out/**/*.log
const capReadOk = (f: string, ctx: Pick<Ctx, 'tmp'>) => { const p = norm(f); return !/(^|\/)\.\.(\/|$)/.test(p) && (capPathOk(f) || /(^|\/)probe-out\/.*\.log$/i.test(p) || (p.toLowerCase().startsWith(norm(ctx.tmp).toLowerCase() + '/') && /\/claude[^/]*\//i.test(p) && /\/scratchpad\//i.test(p))); };
const capPathOk = (f: string) => /(^|\/)docs\/handoff(\/|-)[^\s]*$/i.test(norm(f)) && !/(^|\/)\.\.(\/|$)/.test(norm(f));
export function capVerdict(input: Input, ctx: Ctx): Verdict {
  const tool = input.tool_name ?? '', ti = input.tool_input ?? {};
  if (tool === 'TaskStop' || tool === 'SendMessage') return ALLOW;
  if (tool === 'Bash' || tool === 'PowerShell') return capShellOk(String(ti.command ?? '')) ? ALLOW : deny(CAP_REASON);
  if (tool === 'Edit' || tool === 'Write') { const f = String(ti.file_path ?? ''); return capPathOk(f) || writePathOk(f, { home: ctx.home, tmp: ctx.tmp }) && /\/scratchpad\//i.test(norm(f)) ? ALLOW : deny(CAP_REASON); }
  if (tool === 'Read') { const f = String(ti.file_path ?? ''); return capPathOk(f) || capReadOk(f, ctx) && typeof ti.limit === 'number' && ti.limit <= 200 ? ALLOW : deny(CAP_REASON); }
  if (tool === 'Grep') return ti.path && capReadOk(String(ti.path), ctx) ? ALLOW : deny(CAP_REASON);
  return deny(CAP_REASON);
}

// Hygiene table (docs/1011 rules 63, 64, 66, 71, 77), subagent Bash/PowerShell only. One row per pattern:
//   kind 'refuse' = deny with the message (rule already approved: AGENTS.md "Watch logs with watch.ts", Waiting rule, global no --no-verify,
//   queues run through chain.ts). kind 'warn' = allow plus a note (not yet approved as a refusal, or the hook cannot see the state).
// Commands that run git commit are matched with quoted strings and heredoc bodies removed (a message may mention the pattern); raw rows ignore that.
export type Hygiene = { id: string; rule: number; kind: 'refuse' | 'warn'; re: RegExp; msg: string; raw?: boolean };
export const HYGIENE: Hygiene[] = [
  { id: 'tail-follow', rule: 63, kind: 'refuse', re: /\btail\b[^|;&\n]*\s(?:-[a-zA-Z0-9]*[fF]\b|--follow\b)|\bGet-Content\b[^|\n]*\s-Wait\b/i,
    msg: 'hygiene 63: no tail -f/-F or Get-Content -Wait (orphan watchers). Use: node tools/harness/watch.ts <log> --match "<regex>" --until "<end line>" --timeout 1800' },
  { id: 'sleep-background', rule: 64, kind: 'refuse', re: /(?:\bnohup\s+sleep\b|\bsleep\s+\d[\w.]*\s*&(?![&>]))/i,
    msg: 'hygiene 64: no background sleep shells (leaked 24 on 12-09). Run the long command itself with run_in_background, or one tools/harness/waitfor.ts' },
  { id: 'no-verify', rule: 0, kind: 'refuse', re: /\bgit\b[^\n]*\s(?:--no-verify|--no-gpg-sign)\b/i,
    msg: 'hygiene: never --no-verify / --no-gpg-sign; fix the failing hook' },
  { id: 'hooks-path', rule: 0, kind: 'refuse', raw: true, re: /\bgit\b[^\n]*(?:-c\s+["']?core\.hooksPath|\bconfig\b[^\n]*core\.hooksPath)/i,
    msg: 'hygiene: do not change core.hooksPath (it bypasses the repo hooks)' },
  // only node running queue.ts itself (file name queue.ts, not fold-queue.ts / queue-merge.ts) with a queue file; grep / git / cat naming it pass
  // mutant: ["queue-live matches fold-queue.ts", "(?:\\S*[\\\\/])?queue\\.ts", "\\S*queue\\.ts"]
  // mutant: ["queue-live without node", "\\bnode(?:\\s+--?[\\w-]+(?:=\\S+)?)*\\s+", "\\b"]
  // mutant: ["queue-live refuses dry-run", "(?![^\\n]*--(?:dry-run|self-check))/i", "/i"]
  { id: 'queue-live', rule: 71, kind: 'refuse', re: /\bnode(?:\s+--?[\w-]+(?:=\S+)?)*\s+(?:\S*[\\/])?queue\.ts\s+(?!--)\S+(?![^\n]*--(?:dry-run|self-check))/i,
    msg: 'hygiene 71: queues run outside the session through chain.ts (docs/283); a sub-agent may only run queue.ts <file> --dry-run or --self-check' },
  // rule 64 REFUSE since 2026-12-12 (Rodney: "Do as the doc says. Manage the risks.", docs/1011 pre-mortem "Hook denials block a legitimate
  // command"): only the agent's own command text is matched, so a script FILE run by bash (chain/queue/backlog/build .sh) is never refused.
  // mutant: ["sleep-long back to warn", "id: 'sleep-long', rule: 64, kind: 'refuse'", "id: 'sleep-long', rule: 64, kind: 'warn'"]
  // mutant: ["sleep-loop back to warn", "id: 'sleep-loop', rule: 64, kind: 'refuse'", "id: 'sleep-loop', rule: 64, kind: 'warn'"]
  { id: 'sleep-long', rule: 64, kind: 'refuse', re: /\b(?:sleep\s+|Start-Sleep(?:\s+-(?:s\w*|Seconds))?\s+)(?:6[1-9]|[7-9]\d|\d{3,})(?![\d.])|\bsleep\s+\d+[mhd]\b/i,
    msg: 'hygiene 64: no sleep over 60 s (its sleep.exe outlives the agent). Allowed: one-off pause `sleep <=60` (`Start-Sleep -s <=60`); to wait for something, ONE background `node tools/harness/waitfor.ts <kind> ... --timeout <t> --label <x>`, e.g. `waitfor.ts file <path>`, `waitfor.ts pid-exit <pid>`, `waitfor.ts chain-end <name>`, `waitfor.ts log <file> <re> --timeout 30m`; or run the long command itself with run_in_background. Escape (logged to probe-out/hook-overrides.log): prefix TS3_HOOK_ALLOW=<id>:<reason>' },
  // a sleep inside a loop body: bash do ... done, PowerShell while/until/for/foreach/do { ... Start-Sleep }
  // mutant: ["loop body not required", "\\bdo\\b(?:(?!\\bdone\\b)[\\s\\S])*?", "[\\s\\S]*"]
  { id: 'sleep-loop', rule: 64, kind: 'refuse', re: /\b(?:while|until|for)\b[^\n]*?\bdo\b(?:(?!\bdone\b)[\s\S])*?\b(?:sleep|Start-Sleep)\b|\b(?:while|until|for|foreach|do)\b[^{\n]*\{(?:[^{}]|\{[^{}]*\})*\bStart-Sleep\b/i,
    msg: 'hygiene 64: no sleep/poll loops (orphan sleep shells). Allowed: one-off pause `sleep <=60` (`Start-Sleep -s <=60`); to wait for something, ONE background `node tools/harness/waitfor.ts <kind> ... --timeout <t> --label <x>`, e.g. `waitfor.ts file <path>`, `waitfor.ts pid-exit <pid>`, `waitfor.ts chain-end <name>`, `waitfor.ts log <file> <re> --timeout 30m`; or run the long command itself with run_in_background. Escape (logged to probe-out/hook-overrides.log): prefix TS3_HOOK_ALLOW=<id>:<reason>' },
  { id: 'selftest-timeout', rule: 0, kind: 'warn', re: /\btimeout\b[^|\n]*\bselftest-all\b|\bwait-process\b[^\n]*selftest-all/i,
    msg: 'hygiene: no external timeout around selftest-all (it kills the child checks, false FAILs); use --max-hours / --lock-timeout' },
  { id: 'name-kill', rule: 66, kind: 'warn', re: /\btaskkill\b[^\n]*\s\/IM\b|\bStop-Process\b[^\n]*\s-Name\b|\b(?:pkill|killall)\b/i,
    msg: 'hygiene 66: kill only your own PIDs (cmdline contains your worktree path), never by image name while a chain runs (track.ts status)' },
  { id: 'launcher-cmdline', rule: 73, kind: 'warn', re: /\b(?:bash|sh)\s+-c\b[\s\S]*(?:chain-[\w.-]*\.sh|probe-out\/queue\/[\w.-]*\.sh|mono-loop[\w.-]*\.sh)/i,
    msg: 'hygiene 73: a launcher whose command line names chain-*.sh / probe-out/queue/*.sh counts as a live chain in track.ts and deadlocks idle(); start it without those names' },
  { id: 'main-checkout-switch', rule: 77, kind: 'warn', re: /\bgit\b(?![^\n]*\s-C\s+\S*worktrees)[^\n]*\b(?:(?:checkout|switch)\s+(?!--(?:\s|$))\S|reset\s+--hard)/i,
    msg: 'hygiene 77: the main checkout stays on master; run checkout/switch/reset --hard only inside your own worktree (git -C <worktree>)' },
];
// Logged escape for a refused rule row (not the rule-0 global safety rows): `TS3_HOOK_ALLOW=<id>:<reason> <command>` (bash) or
// `$env:TS3_HOOK_ALLOW='<id>:<reason>'; ...` (PowerShell). Every use is appended to probe-out/hook-overrides.log for the auditor.
// mutant: ["empty reason accepted", "([\\w-]+):([^\\s'\";&|]+))", "([\\w-]+):([^'\";&|]*))"]
export function hookAllow(cmd: string): { id: string; reason: string } | null {
  const m = /\bTS3_HOOK_ALLOW\s*=\s*(?:(['"])([\w-]+):([^'"\n]*\S[^'"\n]*)\1|([\w-]+):([^\s'";&|]+))/.exec(cmd);
  return m ? { id: m[2] ?? m[4], reason: (m[3] ?? m[5]).trim() } : null;
}
const isGitCommit = (c: string) => /\bgit\b[^\n]*\bcommit\b/.test(c);
const stripText = (c: string) => c.replace(/<<-?\s*(['"]?)(\w+)\1[\s\S]*?\n\s*\2\b/g, '').replace(/"[^"]*"|'[^']*'/g, '""');
export function hygieneHits(cmd: string): Hygiene[] {
  const stripped = isGitCommit(cmd) ? stripText(cmd) : cmd;
  return HYGIENE.filter((h) => h.re.test(h.raw ? cmd : stripped));
}

export function decide(input: Input, ctx: Ctx): Verdict {
  if (ctx.off) return ALLOW;
  if (input.agent_id || input.agent_type) {
    const n = ctx.subCtx(input);
    if (n !== null && n >= CAP) return capVerdict(input, ctx);
    const hits = input.tool_name === 'Bash' || input.tool_name === 'PowerShell' ? hygieneHits(String(input.tool_input?.command ?? '')) : [];
    const refused = hits.find((h) => h.kind === 'refuse');
    if (refused) {
      const esc = hookAllow(String(input.tool_input?.command ?? ''));
      // mutant: ["escape for any id", "esc?.id === refused.id && refused.rule", "esc && refused.rule"]
      if (!(esc?.id === refused.id && refused.rule > 0 && hits.every((h) => h.kind !== 'refuse' || h.id === refused.id))) return deny(refused.msg);
      ctx.override?.(`${new Date().toISOString()}\t${input.agent_id ?? input.agent_type ?? '?'}\t${refused.id}\t${esc.reason}\t${String(input.tool_input?.command ?? '').replace(/\s+/g, ' ').slice(0, 300)}`);
      hits.splice(hits.indexOf(refused), 1, { ...refused, msg: `hygiene ${refused.rule}: ${refused.id} let through by TS3_HOOK_ALLOW (${esc.reason}); logged to probe-out/hook-overrides.log` });
    }
    const notes = hits.map((h) => h.msg);
    if (n !== null && n >= WARN) notes.push(`context ~${Math.round(n / 1000)}k: finish now - commit WIP + handoff (docs/handoff/<lane>.md), then report and stop. Hard cap 200k.`);
    return notes.length ? { allow: true, note: notes.join(' | ') } : ALLOW;
  }
  if (ctx.env.ORCHESTRATOR_GUARD_SUBAGENT === '1') return ALLOW;
  const tool = input.tool_name ?? '';
  const ti = input.tool_input ?? {};
  const counted = tool === 'Bash' || tool === 'PowerShell' || tool === 'Read';
  const over = counted && ctx.bump(input.session_id ?? 'nosession', input.prompt_id ?? 'noprompt') > BUDGET;
  if (over) return deny(BUDGET_REASON);
  switch (tool) {
    case 'Bash': case 'PowerShell':
      return shellOk(String(ti.command ?? '')) ? ALLOW : deny();
    case 'Edit': case 'Write': case 'NotebookEdit':
      return writePathOk(String(ti.file_path ?? ti.notebook_path ?? ''), ctx) ? ALLOW : deny();
    case 'Read': {
      if (typeof ti.limit === 'number' && ti.limit <= 200) return ALLOW;
      const n = ctx.lines(String(ti.file_path ?? ''));
      return n === null || n < 200 ? ALLOW : deny();
    }
    case 'Grep': case 'Glob':
      return ALLOW;
    default:
      return ALLOW;
  }
}

// Current context of the subagent: last assistant usage in the tail of its transcript. null = unknown (fail open).
export function tailContext(file: string): number | null {
  for (const size of [64 * 1024, 512 * 1024]) {
    const fd = openSync(file, 'r');
    try {
      const len = statSync(file).size, start = Math.max(0, len - size), buf = Buffer.alloc(len - start);
      readSync(fd, buf, 0, buf.length, start);
      const ls = buf.toString('utf8').split('\n');
      if (start > 0) ls.shift(); // partial first line
      for (let i = ls.length - 1; i >= 0; i--) {
        if (!ls[i].includes('"usage"')) continue;
        try {
          const j = JSON.parse(ls[i]), u = j?.message?.usage;
          if (j?.message?.role === 'assistant' && u) return (u.input_tokens ?? 0) + (u.cache_read_input_tokens ?? 0) + (u.cache_creation_input_tokens ?? 0) + (u.output_tokens ?? 0);
        } catch { /* partial or odd line */ }
      }
      if (start === 0) return null;
    } finally { closeSync(fd); }
  }
  return null;
}
export function subCtxFromInput(i: Input): number | null {
  try {
    const f = i.agent_transcript_path || (i.transcript_path && i.agent_id ? join(i.transcript_path.replace(/\.jsonl$/, ''), 'subagents', `agent-${i.agent_id}.jsonl`) : '');
    if (!f || !existsSync(f)) { process.stderr.write('orchestrator-guard: subagent transcript not found, allowing\n'); return null; }
    return tailContext(f);
  } catch (e) { process.stderr.write(`orchestrator-guard: context read failed, allowing: ${(e as Error).message}\n`); return null; }
}

const out = (v: Verdict) => {
  if (v.allow && v.note) process.stdout.write(JSON.stringify({ systemMessage: v.note, hookSpecificOutput: { hookEventName: 'PreToolUse', additionalContext: v.note } }));
  if (!v.allow) process.stdout.write(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PreToolUse', permissionDecision: 'deny', permissionDecisionReason: v.reason } }));
};

function realCtx(): Ctx {
  const root = resolve(import.meta.dirname, '..', '..');
  const dir = join(tmpdir(), 'orchestrator-guard');
  return {
    off: existsSync(join(root, '.claude', 'orchestrator-off')) || (!!process.env.CLAUDE_PROJECT_DIR && existsSync(join(process.env.CLAUDE_PROJECT_DIR, '.claude', 'orchestrator-off'))),
    home: homedir(), tmp: tmpdir(), env: process.env, subCtx: subCtxFromInput,
    override: (l) => { try { const d = join(process.env.CLAUDE_PROJECT_DIR || root, 'probe-out'); mkdirSync(d, { recursive: true }); appendFileSync(join(d, 'hook-overrides.log'), l + '\n'); } catch { /* best effort */ } },
    lines: (f) => { try { if (statSync(f).size > 4_000_000) return 1e9; return readFileSync(f, 'utf8').split('\n').length; } catch { return null; } },
    bump: (s, p) => {
      mkdirSync(dir, { recursive: true });
      const f = join(dir, s.replace(/[^\w-]/g, '_') + '.json');
      let st = { prompt: '', n: 0 };
      try { st = JSON.parse(readFileSync(f, 'utf8')); } catch { /* new */ }
      if (st.prompt !== p) st = { prompt: p, n: 0 };
      st.n++;
      writeFileSync(f, JSON.stringify(st));
      return st.n;
    },
  };
}

function selfCheck(): number {
  let fail = 0;
  const t = (name: string, ok: boolean) => { if (!ok) { fail++; console.error('FAIL ' + name); } };
  const H = 'C:/Users/Default', TMP = 'C:/Users/Default/AppData/Local/Temp';
  const mk = (over: Partial<Ctx> = {}): Ctx => { let n = 0; return { subCtx: () => null, off: false, home: H, tmp: TMP, env: {}, lines: () => 50, bump: () => ++n, ...over }; };
  // allowlist: [command, expected]
  const sh: [string, boolean][] = [
    ['git status', true], ['git -C C:/x/y status', true], ['git log --oneline -5', true], ['git show abc123', true], ['git diff --stat', true],
    ['git diff', false], ['git branch', true], ['git branch -a', true], ['git branch newfeature', false], ['git branch -D x', false],
    ['git worktree list', true], ['git worktree add a b', false], ['git merge-base a b', true], ['git commit -m x', false], ['git push', false],
    ['git status && rm -rf x', false], ['git status; ls', false], ['git log | head -5', true], ['git log | tee x', false], ['git status > out.txt', false],
    ['git log $(rm x)', false], ['git log `id`', false],
    ['node tools/harness/triage-diff.ts a b', true], ['node tools/harness/verdict.ts q', true], ['node tools/harness/status.ts', true], ['node tools/harness/open-items.ts', true],
    ['node tools/harness/chain.ts status x', true], ['node tools/harness/chain.ts stop x', false], ['node tools/harness/chain.ts start x q', false],
    ['node tools/harness/track.ts status', true], ['node tools/harness/track.ts stop', false], ['node tools/harness/verdict.ts q --apply', false],
    ['node tools/harness/cleanup.ts worktrees --apply', false], ['node tools/selftest-all.ts', false], ['node x.ts', false],
    ['df', true], ['df -h', true], ['tasklist', true], ['date', true], ['ls', true], ['ls -la docs', true], ['ls -R /', false], ['ls -lR', false], ['dir -Recurse', false],
    ['msbuild x.sln', false], ['meson compile', false], ['ninja', false], ['dotnet build', false], ['cmake --build .', false],
    ['rm -rf x', false], ['Remove-Item -Recurse x', false], ['find / -name x', false],
    ['cat docs/handoff-1210.md', true], ['cat docs/handoff/a.md', true], ['head -n 20 docs/data/results/2026-12-05-x.md', true], ['tail -50 probe-out/queue/a.out', true],
    ['cat probe-out/queue/a.md', true], ['cat probe-out/queue/a.json', false], ['cat docs/index.md', false], ['cat src/a.cpp', false], ['cat docs/handoff/../../x.md', false],
    ['grep -n FAIL probe-out/queue/a.out', true], ['grep -rn foo docs/data/results', true], ['grep -n foo docs/index.md', false], ['grep foo', false],
    ['grep -e foo docs/handoff-1.md', true], ['cat C:\\x\\docs\\handoff-2.md', true], ['cat ~/.claude/projects/p/memory/MEMORY.md', true], ['cat $HOME/.claude/projects/p/memory/a.md', true],
    ['cat ~/.claude/settings.json', false], ['cat docs/handoff-1.md | grep x', true], ['cat docs/handoff-1.md | grep x y.txt', false], ['cat docs/handoff-1.md | xargs rm', false],
    ['grep "a;b" docs/handoff-1.md', true], ['grep "$(x)" docs/handoff-1.md', false], ["grep '$(x)' docs/handoff-1.md", true],
    ['Get-Content docs/handoff-1.md -Tail 20', true], ['Get-Content src/a.cpp', false], ['Select-String -Path docs/index.md -Pattern x', false], ['Get-Date', true],
    ['wc -l docs/index.md', true], ['wc', true], ['wc -l a | head', true], ['wc -l a; ls', false], ['du -sh docs', true], ['du -sm C:/x/y', true], ['du -sh a b', false], ['du -sh', false], ['du -a docs', false], ['du -sh a && ls', false],
    ['git rev-parse HEAD', true], ['git -C x rev-parse --show-toplevel', true], ['git ls-remote dev', true], ['git merge-base --is-ancestor a b', true], ['git for-each-ref refs/heads', true], ['git rev-parse HEAD && ls', false], ['git config x y', false],
    ['node tools/harness/cleanup.ts', true], ['node tools/harness/cleanup.ts worktrees', true], ['node tools/harness/cleanup.ts --apply', false], ['node tools/harness/cleanup.ts worktrees --apply', false], ['git status 2>&1', true], ['', false], ['git status |', false], ['echo "unterminated', false],
  ];
  for (const [c, want] of sh) t(`shellOk(${JSON.stringify(c)}) = ${want}`, shellOk(c) === want);
  // write paths
  const wr: [string, boolean][] = [
    ['C:/Users/Default/.claude/projects/p/memory/a.md', true], ['C:\\Users\\Default\\.claude\\projects\\p\\memory\\x\\b.md', true], ['C:/Users/Default/.claude/projects/p/other/a.md', false],
    ['C:/Users/Default/.claude/settings.json', false], ['C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/a.txt', true], ['C:/Users/Default/AppData/Local/Temp/other/a.txt', false],
    ['C:/Users/Default/AppData/Local/Temp/claude/s/1/notscratch/a.txt', false], ['C:/Users/Default/repo/docs/a.md', false], ['C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/../../a.txt', false], ['', false],
  ];
  for (const [p, want] of wr) t(`writePathOk(${p}) = ${want}`, writePathOk(p, mk()) === want);
  // full input cases
  const main = (tool_name: string, tool_input: any, extra: Partial<Input> = {}): Input => ({ session_id: 's', prompt_id: 'p1', tool_name, tool_input, ...extra });
  t('main build denied', !decide(main('Bash', { command: 'msbuild x.sln' }), mk()).allow);
  t('main PowerShell build denied', !decide(main('PowerShell', { command: 'dotnet build' }), mk()).allow);
  t('subagent build allowed', decide(main('Bash', { command: 'msbuild x.sln' }, { agent_id: 'a1', agent_type: 'general-purpose' }), mk()).allow);
  t('env fallback allowed', decide(main('Bash', { command: 'msbuild x.sln' }), mk({ env: { ORCHESTRATOR_GUARD_SUBAGENT: '1' } })).allow);
  t('main git status allowed', decide(main('Bash', { command: 'git status' }), mk()).allow);
  t('main memory write allowed', decide(main('Write', { file_path: 'C:/Users/Default/.claude/projects/p/memory/a.md' }), mk()).allow);
  t('main repo edit denied', !decide(main('Edit', { file_path: 'C:/Users/Default/repo/docs/a.md' }), mk()).allow);
  t('main notebook edit denied', !decide(main('NotebookEdit', { notebook_path: 'C:/Users/Default/repo/a.ipynb' }), mk()).allow);
  t('off file allows', decide(main('Bash', { command: 'msbuild x.sln' }), mk({ off: true })).allow);
  t('read limit 200 allowed', decide(main('Read', { file_path: 'x', limit: 200 }), mk({ lines: () => 5000 })).allow);
  t('read limit 201 big denied', !decide(main('Read', { file_path: 'x', limit: 201 }), mk({ lines: () => 5000 })).allow);
  t('read no limit big denied', !decide(main('Read', { file_path: 'x' }), mk({ lines: () => 5000 })).allow);
  t('read no limit small allowed', decide(main('Read', { file_path: 'x' }), mk({ lines: () => 199 })).allow);
  t('read missing file allowed', decide(main('Read', { file_path: 'x' }), mk({ lines: () => null })).allow);
  t('grep/glob allowed', decide(main('Grep', { pattern: 'x' }), mk()).allow && decide(main('Glob', { pattern: '*' }), mk()).allow);
  const c = mk();
  const rs = Array.from({ length: BUDGET + 1 }, () => decide(main('Bash', { command: 'git status' }), c));
  t('budget: first 8 allowed', rs.slice(0, BUDGET).every((r) => r.allow));
  t('budget: 9th denied', !rs[BUDGET].allow && /budget/.test((rs[BUDGET] as any).reason));
  t('budget: memory write still allowed', decide(main('Write', { file_path: 'C:/Users/Default/.claude/projects/p/memory/a.md' }), c).allow);
  t('budget: subagent unaffected', decide(main('Bash', { command: 'git status' }, { agent_id: 'a' }), c).allow);
  // subagent context cap
  const sub = (tool_name: string, tool_input: any): Input => main(tool_name, tool_input, { agent_id: 'a', agent_type: 'general-purpose' });
  const at = (n: number) => mk({ subCtx: () => n });
  const D = (i: Input, n: number) => decide(i, at(n));
  t('cap: 150k silent', (() => { const v = D(sub('Bash', { command: 'msbuild x' }), 150_000); return v.allow && !(v as any).note; })());
  t('cap: 185k warns', (() => { const v = D(sub('Bash', { command: 'msbuild x' }), 185_000); return v.allow && /185k/.test((v as any).note); })());
  t('cap: 210k build denied', !D(sub('Bash', { command: 'msbuild x' }), 210_000).allow);
  t('cap: 210k reason', /context cap 200k/.test((D(sub('Bash', { command: 'ls' }), 210_000) as any).reason));
  t('cap: unknown ctx allowed', decide(sub('Bash', { command: 'msbuild x' }), mk()).allow);
  t('cap: main unaffected', decide(main('Bash', { command: 'git status' }), at(250_000)).allow);
  t('cap: off allows', decide(sub('Bash', { command: 'msbuild x' }), mk({ off: true, subCtx: () => 250_000 })).allow);
  const capSh: [string, boolean][] = [
    ['git commit -m "msg" 2>&1 | tail -3', true], ['git status | head -20', true], ['git log --oneline | cat', false],
    ['git add -A && git commit -F - <<\'EOF\'\nmsg\nEOF', true], ['git commit -F - <<\'EOF\'\nmsg\nEOF\nrm -rf x', false],
    ['cd "C:\\w\\x y" && git add -A && git commit -F -', true], ['git -C "C:\\w\\x y" commit -m a', true],
    ['Set-Location "C:\\w\\x"; git add -A; git commit -m a', true], ['Set-Location -LiteralPath C:\\w; git status', true],
    ["$m = @'\nmsg; &\n'@\ngit commit -m $m", false], ["git commit -m @'\nmsg\n'@", true],
    ['git commit -m "a" ; echo ok', false], ['git add -A && curl x', false], ['git status & sleep 9', false],
    ['git add -A', true], ['git commit -m "x; y"', true], ['git status', true], ['git diff', true], ['git log --oneline -3', true], ['git -C C:/x add .', true],
    ['git commit -m "$(cat <<\'EOF\'\nmsg; with & stuff\n\nAssisted with AI\nEOF\n)"', true],
    ["git -c credential.helper= -c credential.helper='!f() { echo username=x-access-token; echo \"password=$PERSONAL_GITHUB_TOKEN\"; }; f' push dev feature/x", true],
    ['git push dev feature/x', true], ['git -C C:/w/x add -A', true], ['git -C C:/w/x commit -F C:/t/m.txt', true], ['cd C:/w/x && git add -A && git commit -F m.txt', true], ['cd "C:/w/x y" && git add . ; git commit -m x', true], ['git add -A; git commit -m x', true], ['Set-Location C:/w/x; git add -A; git commit -m x', true], ['cd C:/w/x && git push dev feature/x', true], ['cd C:/w/x && msbuild x.sln', false], ['git add -A && rm -rf x', false], ['git add -A &', false], ['git add -A | tee x', false], ['cd C:/w/x && git add -A && git commit -m x > o.txt', false], ['git reset --hard; git add .', false], ['git reset --hard', false], ['git checkout x', false], ['git status && rm -rf x', false], ['git status; ls', false], ['git log | head', true],
    ['msbuild x.sln', false], ['node tools/selftest-all.ts', false], ['rm -rf x', false], ['', false],
  ];
  for (const [c, want] of capSh) t(`capShellOk(${JSON.stringify(c)}) = ${want}`, capShellOk(c) === want);
  const sp = 'C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/a.txt';
  t('cap: PowerShell git commit allowed', D(sub('PowerShell', { command: 'git commit -m x' }), 210_000).allow);
  t('cap: handoff write allowed', D(sub('Write', { file_path: 'C:/r/docs/handoff/lane.md' }), 210_000).allow);
  t('cap: scratchpad write allowed', D(sub('Write', { file_path: sp }), 210_000).allow);
  t('cap: src edit denied', !D(sub('Edit', { file_path: 'C:/r/src/a.cpp' }), 210_000).allow);
  t('cap: memory write denied', !D(sub('Write', { file_path: 'C:/Users/Default/.claude/projects/p/memory/a.md' }), 210_000).allow);
  t('cap: handoff read allowed', D(sub('Read', { file_path: 'C:/r/docs/handoff/lane.md' }), 210_000).allow);
  t('cap: other read denied', !D(sub('Read', { file_path: 'C:/r/src/a.cpp' }), 210_000).allow);
  t('cap: Grep no path denied', !D(sub('Grep', { pattern: 'x' }), 210_000).allow);
  t('cap: Grep src denied', !D(sub('Grep', { pattern: 'x', path: 'C:/r/src' }), 210_000).allow);
  t('cap: Grep scratchpad allowed', D(sub('Grep', { pattern: 'x', path: sp }), 210_000).allow);
  t('cap: Grep handoff allowed', D(sub('Grep', { pattern: 'x', path: 'C:/r/docs/handoff/a.md' }), 210_000).allow);
  t('cap: Read scratchpad log limit 200 allowed', D(sub('Read', { file_path: sp.replace('a.txt', 'sta.log'), limit: 200 }), 210_000).allow);
  t('cap: Read scratchpad log backslashes allowed', D(sub('Read', { file_path: sp.replace(/\//g, '\\'), limit: 50 }), 210_000).allow);
  t('cap: Read scratchpad no limit denied', !D(sub('Read', { file_path: sp }), 210_000).allow);
  t('cap: Read scratchpad limit 201 denied', !D(sub('Read', { file_path: sp, limit: 201 }), 210_000).allow);
  t('cap: Read probe-out log allowed', D(sub('Read', { file_path: 'C:/r/probe-out/x/run.log', limit: 100 }), 210_000).allow);
  t('cap: Read probe-out json denied', !D(sub('Read', { file_path: 'C:/r/probe-out/x/run.json', limit: 100 }), 210_000).allow);
  t('cap: Read scratchpad .. denied', !D(sub('Read', { file_path: sp.replace('scratchpad/a.txt', 'scratchpad/../../x.log'), limit: 10 }), 210_000).allow);
  t('cap: Grep probe-out log allowed', D(sub('Grep', { pattern: 'x', path: 'C:/r/probe-out/x/run.log' }), 210_000).allow);
  t('cap: Agent denied', !D(sub('Agent', {}), 210_000).allow);
  t('cap: TaskStop/SendMessage allowed', D(sub('TaskStop', {}), 210_000).allow && D(sub('SendMessage', {}), 210_000).allow);
  // fake transcripts: tail parse, partial first line, big lines, missing file
  const td = join(tmpdir(), 'og-selfcheck-' + process.pid); mkdirSync(join(td, 'sess', 'subagents'), { recursive: true });
  const line = (u: any, role = 'assistant') => JSON.stringify({ message: { role, usage: u } });
  const tr = (n: number, pad = 0) => { // cache_read carries the bulk
    const f = join(td, 'sess', 'subagents', `agent-t${n}.jsonl`);
    writeFileSync(f, [line({ input_tokens: 1, cache_read_input_tokens: 5 }), 'x'.repeat(pad), line({ input_tokens: 2, cache_read_input_tokens: n - 3 - 100, cache_creation_input_tokens: 1, output_tokens: 100 }), JSON.stringify({ type: 'user', message: { role: 'user', content: 'r' } })].join('\n') + '\n');
    return { transcript_path: join(td, 'sess.jsonl'), agent_id: 't' + n };
  };
  for (const n of [150_000, 185_000, 210_000]) t(`transcript ${n} measured`, subCtxFromInput({ ...tr(n) }) === n);
  t('transcript big padding (>64k) measured', subCtxFromInput({ ...tr(185_001, 100_000) }) === 185_001);
  const j = (n: number, tool: string, ti: any) => decide({ ...tr(n), session_id: 's', agent_type: 'x', tool_name: tool, tool_input: ti }, { ...mk(), subCtx: subCtxFromInput });
  t('json 150k allowed quiet', (() => { const v = j(150_000, 'Bash', { command: 'msbuild' }); return v.allow && !(v as any).note; })());
  t('json 185k warns', (() => { const v = j(185_000, 'Bash', { command: 'msbuild' }); return v.allow && !!(v as any).note; })());
  t('json 210k denies build, allows commit', !j(210_000, 'Bash', { command: 'msbuild' }).allow && j(210_000, 'Bash', { command: 'git commit -m x' }).allow);
  t('missing transcript fails open', decide({ transcript_path: join(td, 'nope.jsonl'), agent_id: 'q', tool_name: 'Bash', tool_input: { command: 'msbuild' } }, { ...mk(), subCtx: subCtxFromInput }).allow);
  t('perf < 20 ms/call', (() => { const i = tr(185_000, 100_000); const a = performance.now(); for (let k = 0; k < 20; k++) subCtxFromInput(i); return (performance.now() - a) / 20 < 20; })());
  // real counter resets per prompt_id
  const rc = realCtx(); const sid = 'selfcheck-' + process.pid;
  t('bump counts', rc.bump(sid, 'a') === 1 && rc.bump(sid, 'a') === 2 && rc.bump(sid, 'b') === 1);
  // hygiene table: [command, expected id or null] (regexCases, one or more positives and negatives per row)
  const hy: [string, string | null][] = [
    ['tail -f probe-out/queue/x.log', 'tail-follow'], ['tail -F x.log | grep PASS', 'tail-follow'], ['tail -n 5 -f x.log', 'tail-follow'], ['tail --follow x.log', 'tail-follow'],
    ['Get-Content x.log -Wait', 'tail-follow'], ['tail -n 20 x.log', null], ['tail -5 x.log | grep a', null], ['cat tailf.txt', null],
    ['sleep 100 &', 'sleep-background'], ['nohup sleep 299 > /dev/null', 'sleep-background'], ['sleep 5 && echo a', null], ['sleep 5 &> o', null],
    ['git commit --no-verify -m x', 'no-verify'], ['git -C C:/w commit -n --no-verify', 'no-verify'], ['git push --no-gpg-sign', 'no-verify'],
    ['git commit -m "text with --no-verify in it"', null], ["git commit -F - <<'EOF'\nnever --no-verify\nEOF", null], ['echo --no-verify', null],
    ['git -c core.hooksPath=/dev/null commit -m x', 'hooks-path'], ['git config core.hooksPath x', 'hooks-path'], ['git config user.name x', null],
    ['node tools/harness/queue.ts probe-out/queue/a.json', 'queue-live'], ['node tools/harness/queue.ts a.json --dry-run', null], ['node tools/harness/queue.ts --self-check', null],
    ['node tools/harness/queue.ts a.json --self-check', null], ['node tools/harness/chain.ts start x', null],
    ['node --no-warnings tools/harness/queue.ts q.json', 'queue-live'], ['cd w && node tools/harness/queue.ts a.json', 'queue-live'], ['node .\\tools\\harness\\queue.ts a.json', 'queue-live'],
    ['node tools/harness/queue.ts a.json --dry-run; node tools/harness/queue.ts b.json', 'queue-live'], ['node tools/harness/queue.ts a.json | tail -3', 'queue-live'],
    ['node tools/harness/fold-queue.ts tools/harness/queues/a.json --out b.json', null], ['node tools/harness/queue-merge.ts a.json b.json', null],
    ['grep -n budget tools/harness/queue.ts | head', null], ['sed -n 1,20p tools/harness/queue.ts | cut -c1-80', null], ['wc -l queue.ts chain.ts', null],
    ['git diff -- tools/harness/queue.ts tools/harness/chain.ts', null], ['git add tools/harness/queue.ts docs/x.md', null], ['cat tools/harness/queue.ts', null],
    ['sleep 61', 'sleep-long'], ['sleep 300', 'sleep-long'], ['sleep 2m', 'sleep-long'], ['Start-Sleep -Seconds 120', 'sleep-long'], ['Start-Sleep 90', 'sleep-long'],
    ['sleep 60', null], ['sleep 30', null], ['sleep 5', null], ['sleep 1.5', null], ['Start-Sleep -Seconds 30', null], ['Start-Sleep -s 45', null], ['Start-Sleep -Milliseconds 500', null],
    ['bash probe-out/queue/chain-x.sh', null], ['bash tools/build-all.sh', null], ['node tools/harness/waitfor.ts chain-end x --timeout 3h --label c', null],
    ['node tools/harness/waitfor.ts file C:/x/done.txt --timeout 30m', null], ['node tools/harness/waitfor.ts pid-exit 123 --timeout 1h', null],
    ['for f in a b; do node tools/harness/waitfor.ts file $f --timeout 5m; done', null], ['for f in *.log; do grep x $f; done; sleep 5', null],
    ['while read l; do echo $l; done < f; sleep 30', null], ['foreach ($f in $x) { Write-Host $f }; Start-Sleep 5', null],
    ['while true; do sleep 5; done', 'sleep-loop'], ['until [ -f x ]; do sleep 2; done', 'sleep-loop'], ['for i in 1 2 3; do sleep 1; done', 'sleep-loop'],
    ['while ($true) { Start-Sleep 2 }', 'sleep-loop'], ['while ! test -f x; do\n  sleep 30\ndone', 'sleep-loop'], ['do { Start-Sleep -s 10 } until (Test-Path x)', 'sleep-loop'],
    ['foreach ($i in 1..9) { if (Test-Path x) { break }; Start-Sleep 5 }', 'sleep-loop'], ['until grep -q done x.log; do sleep 60; done', 'sleep-loop'], ['git log | grep while', null], ['sleep 5; echo until', null],
    ['timeout 600 node tools/selftest-all.ts', 'selftest-timeout'], ['timeout 900 node tools/selftest-all.ts --only a', 'selftest-timeout'], ['node tools/selftest-all.ts --max-hours 3', null], ['timeout 30 git status', null],
    ['taskkill /F /IM node.exe', 'name-kill'], ['taskkill /T /F /PID 123', null], ['Stop-Process -Name node', 'name-kill'], ['Stop-Process -Id 4', null], ['pkill node', 'name-kill'], ['killall x', 'name-kill'],
    ['bash -c "nohup bash probe-out/queue/chain-x.sh"', 'launcher-cmdline'], ['bash -c "echo hi"', null], ['bash probe-out/queue/chain-x.sh', null],
    ['git checkout master', 'main-checkout-switch'], ['git switch -c x', 'main-checkout-switch'], ['git reset --hard HEAD~1', 'main-checkout-switch'],
    ['git checkout -- file.txt', null], ['git -C C:/r/.claude/worktrees/x checkout master', null], ['git status', null], ['git checkout -b y', 'main-checkout-switch'],
  ];
  for (const [c, want] of hy) { const ids = hygieneHits(c).map((h) => h.id); t(`hygiene(${JSON.stringify(c)}) = ${want}`, want === null ? ids.length === 0 : ids.includes(want)); }
  t('hygiene table: every id has a positive case', HYGIENE.every((h) => hy.some(([, w]) => w === h.id)));
  t('hygiene table: unique ids', new Set(HYGIENE.map((h) => h.id)).size === HYGIENE.length);
  const subB = (command: string, n: number | null = null) => decide({ session_id: 's', agent_id: 'a', agent_type: 'x', tool_name: 'Bash', tool_input: { command } }, mk({ subCtx: () => n }));
  t('hygiene: refuse row denies subagent', !subB('tail -f x.log').allow && /watch\.ts/.test((subB('tail -f x.log') as any).reason));
  t('hygiene: warn row allows with note', (() => { const v = subB('taskkill /F /IM x.exe') as any; return v.allow && /own PIDs/.test(v.note); })());
  t('hygiene: warn + context note joined', (() => { const v = subB('taskkill /F /IM x.exe', 185_000) as any; return v.allow && /own PIDs/.test(v.note) && /finish now/.test(v.note); })());
  // rule 64 refusals name the allowed forms; main session untouched; escape: matching id + reason only, logged
  t('hygiene 64: sleep 120 refused, names waitfor + sleep <=60', (() => { const v = subB('sleep 120') as any; return !v.allow && /waitfor\.ts file/.test(v.reason) && /pid-exit/.test(v.reason) && /chain-end/.test(v.reason) && /sleep <=60/.test(v.reason) && /TS3_HOOK_ALLOW/.test(v.reason); })());
  t('hygiene 64: loop refused', !subB('until [ -f x ]; do sleep 2; done').allow);
  const ovr: string[] = []; const subO = (command: string) => decide({ session_id: 's', agent_id: 'a', agent_type: 'x', tool_name: 'Bash', tool_input: { command } }, mk({ subCtx: () => null, override: (l) => ovr.push(l) }));
  t('escape: matching id + reason allowed and logged', (() => { const v = subO('TS3_HOOK_ALLOW=sleep-long:bisect-needs-90s sleep 90') as any; return v.allow && /let through/.test(v.note) && ovr.length === 1 && /\tsleep-long\tbisect-needs-90s\t/.test(ovr[0]); })());
  t('escape: PowerShell form', subO("$env:TS3_HOOK_ALLOW='sleep-loop:vendor wait'; while ($true) { Start-Sleep 2 }").allow && ovr.length === 2);
  t('escape: other id refused', !subO('TS3_HOOK_ALLOW=sleep-loop:x sleep 90').allow && ovr.length === 2);
  t('escape: empty reason refused', !subO('TS3_HOOK_ALLOW=sleep-long: sleep 90').allow && !subO('TS3_HOOK_ALLOW=sleep-long sleep 90').allow);
  t('escape: never for rule-0 rows', !subO('TS3_HOOK_ALLOW=no-verify:x git commit --no-verify -m y').allow && ovr.length === 2);
  t('escape: a second refused row stays refused', !subO('TS3_HOOK_ALLOW=sleep-long:x sleep 90; tail -f y.log').allow);
  t('hygiene: clean command quiet', (() => { const v = subB('msbuild x') as any; return v.allow && !v.note; })());
  t('hygiene: PowerShell checked', !decide({ agent_id: 'a', tool_name: 'PowerShell', tool_input: { command: 'tail -f x' } }, mk()).allow);
  t('hygiene: Read tool not checked', decide({ agent_id: 'a', tool_name: 'Read', tool_input: { command: 'tail -f x', file_path: 'x' } }, mk()).allow);
  t('hygiene: main session unaffected by table', decide({ session_id: 's', tool_name: 'Bash', tool_input: { command: 'git status' } }, mk()).allow);
  t('hygiene: off allows', subB('tail -f x').allow === false && decide({ agent_id: 'a', tool_name: 'Bash', tool_input: { command: 'tail -f x' } }, mk({ off: true })).allow);
  console.log(fail ? `orchestrator-guard self-check: ${fail} FAIL` : `orchestrator-guard self-check: ok (${sh.length + wr.length + capSh.length + hy.length + 58} cases)`);
  return fail ? 1 : 0;
}

if (process.argv.includes('--self-check')) process.exit(selfCheck());
else if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  try {
    out(decide(JSON.parse(readFileSync(0, 'utf8')), realCtx()));
  } catch (e) {
    process.stderr.write(`orchestrator-guard: hook error, allowing: ${(e as Error).message}\n`);
  }
}
