// PreToolUse hook: enforces AGENTS.md "Main agent orchestrates, sub-agents do the work".
//   Registered in .claude/settings.json (Bash|PowerShell|Edit|Write|NotebookEdit|Read|Grep|Glob).
//   node .claude/hooks/orchestrator-guard.ts --self-check    regex + full-JSON cases, exit 1 on a failure
// Main vs subagent [verified by capture 2026-12-10, Claude Code PreToolUse input]: a subagent call carries `agent_id`
// and `agent_type`; a main-session call has neither. Fallback (no field): env ORCHESTRATOR_GUARD_SUBAGENT=1 (briefs may set it).
// Override: .claude/orchestrator-off (gitignored, only the user creates it) allows everything.
// Subagent context cap [verified by capture 2026-12-10]: subagent transcript = <transcript_path minus .jsonl>/subagents/agent-<agent_id>.jsonl;
//   context = last assistant usage (input + cache_read + cache_creation + output), read from the file tail only.
//   Cap 150k, warning at 110k (docs/1023 U1); model claude-fable* (message.model of the same entry) 400k / 360k (Rodney 2026-12-13); unknown model = 150k.
//   Main session (no agent_id): reads its own transcript_path; warning at 120k on every call, at 180k Agent and SendMessage are denied by day (start a new session from STATUS.md/PLAN.md); not from 21:00 to 08:00 PHT (Rodney 2026-12-19, window 21:00 by Rodney 2026-12-21): warning only, so agents keep working overnight.
//   >= warn: allow + warning; >= cap: deny all but git add/commit/push/status/diff/log/stash (bare, push, list, show), docs/handoff + memory handoff + scratchpad writes, handoff reads, TaskStop/SendMessage.
// STATUS.md (CLAUDE.md "Status"): the main session reads it by shell and edits it itself; it sits at a checkout's root, never under docs/ etc.
// Small jobs (Rodney 2026-12-20), main only: chains of 2-4 allowed commands joined by && or ; (chainOk; chain.ts start and GitHub posts alone), git diff capped by head/tail <= 200 or --stat/--name-only,
//   Edit (not Write) of doc files up to 4000 characters (docPathOk) and `git commit -F <scratchpad file> -- <doc paths>`. Sub-agent rules, delete guard, caps, budget, gh rules unchanged.
// STATUS.md guard (Rodney 2026-12-21; CLAUDE.md "Status"): the main session writes STATUS.md only at auto-clear or when Rodney asks, max 12 KB.
//   Allowed when the latest user prompt names handoff, status, auto-clear or /ac (userPrompt reads the transcript tail); unknown prompt = refused.
export const STATUS_MAX = 12 * 1024;
export const STATUS_ASK = /handoff|hand-off|\bstatus\b|auto-?clear|(^|\s)\/ac\b/i;
export const STATUS_REASON = `STATUS.md is written only at auto-clear or when Rodney asks (handoff/status/auto-clear in his prompt), max ${STATUS_MAX / 1024} KB. Ask Rodney or run /auto-clear.`;
export function statusVerdict(input: Input, ctx: Pick<Ctx, 'userPrompt'>): string | null {
  const ti = input.tool_input ?? {};
  if (!statusPathOk(String(ti.file_path ?? ''))) return null;
  const size = String(ti.content ?? ti.new_string ?? '').length;
  // mutant: ["STATUS size cap off", "size > STATUS_MAX", "false"]
  if (size > STATUS_MAX) return STATUS_REASON;
  // mutant: ["STATUS prompt check off", "!STATUS_ASK.test(ctx.userPrompt?.(input) ?? '')", "false"]
  return !STATUS_ASK.test(ctx.userPrompt?.(input) ?? '') ? STATUS_REASON : null;
}

// Delete guard (refuses unresolvable or night deletes, see DELETE_REASON below) runs first for main session and sub-agents.
// gh personal token (Rodney 2026-12-21): a gh call against this project's GitHub repos (owners of the origin/dev remote URLs of the project root and the cwd) needs GH_TOKEN="$PERSONAL_GITHUB_TOKEN"; only enforced when PERSONAL_GITHUB_TOKEN is set in the hook env (contributors' machines without it are not blocked). Command text only, no token value is read.
// Fail open: any hook error or unknown input allows, with a stderr note.
// Turn budget: main's Bash/PowerShell/Read calls per turn (input `prompt_id`), above BUDGET those three tools deny. A background-task or agent
//   notification and a scheduled wake-up start a new turn with a new prompt_id [verified by capture 2026-12-13, Claude Code 2.1.346].
import { appendFileSync, closeSync, existsSync, mkdirSync, openSync, readFileSync, readSync, realpathSync, statSync, writeFileSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { homedir, tmpdir } from 'node:os';
import { join, resolve, win32 } from 'node:path';
import { isNight } from './night-window.ts';
import { readUsageFile, usageCap } from '../../tools/usage-latest.ts';

const BUDGET = 8;
// The text names the next step: a bare "delegate" was retried in other words (session audit 12-29: 180 such refusals in 7 days, 70 in the first 20 requests after a clear).
const REASON = 'orchestrator: delegate to an agent (AGENTS.md: Main agent orchestrates). Next step: do not retry or reword this call; start an Agent with it in the brief (ts3-lean for a small job with known files). Main runs only read-only git and the harness status tools';
const BUDGET_REASON = `orchestrator: turn budget of ${BUDGET} Bash/PowerShell/Read calls reached; delegate to an agent (AGENTS.md: Main agent orchestrates)`;

// mutant: ["Fable cap for every model", "/^claude-fable\\b/.test(model)", "true"]
// mutant: ["no Fable cap", "/^claude-fable\\b/.test(model)", "false"]
const capOf = (model: string) => /^claude-fable\b/.test(model) ? 400_000 : 150_000;
const warnOf = (model: string) => /^claude-fable\b/.test(model) ? 360_000 : 110_000;
export const MAIN_WARN = 120_000, MAIN_DENY = 180_000;
const MAIN_REASON = 'main session context cap reached (180k): no more Agent/SendMessage; start a new session from STATUS.md and PLAN.md (docs/1023 U1)';
const CAP_REASON = 'context cap reached (150k, Fable 400k): commit WIP + write docs/handoff/<lane>.md, then report and stop (AGENTS.md token discipline)';

type Input = { transcript_path?: string; session_id?: string; prompt_id?: string; agent_id?: string; agent_type?: string; tool_name?: string; cwd?: string; tool_input?: Record<string, any> };
export type Sub = { n: number; model: string };
type Ctx = { subCtx: (input: Input) => Sub | null; off: boolean; home: string; tmp: string; env: Record<string, string | undefined>; lines: (file: string) => number | null; bump: (session: string, prompt: string) => number; override?: (line: string) => void; now?: () => Date; owners?: (cwd: string) => { cwd: string[]; proj: string[] }; userPrompt?: (input: Input) => string | null; st?: HState; questions?: (input: Input) => string | null };
type Verdict = { allow: true; note?: string } | { allow: false; reason: string };
const ALLOW: Verdict = { allow: true };
const deny = (reason = REASON): Verdict => ({ allow: false, reason });

const norm = (p: string) => p.replace(/\\/g, '/').replace(/^~(?=\/|$)/, '$HOME').replace(/^\$\{?HOME\}?/, '$HOME');

// Path regexes the main session may read through the shell (normalized, forward slashes, no '..').
export const READ_PATHS: RegExp[] = [
  /(^|\/)docs\/handoff[^\s]*$/i,
  /^([^\s]*\/)?STATUS\.md$/i,
  /(^|\/)docs\/data\/results(\/[^\s]*)?$/i,
  /(^|\/)probe-out\/queue\/[^\s/]*\.(out|md)$/i,
  /(^|\/)probe-out\/queue\/\*\.(out|md)$/i,
  /(^|\/)\.claude\/projects\/[^/\s]+\/memory(\/[^\s]*)?$/i,
  /(^|\/)\.claude\/usage-latest\.json$/i,
];
// Large files, only through tail / head / grep / cut: queue and chain logs, background task output.
// mutant: ["8.3 temp path", "realpathSync.native(tmpdir())", "'C:/Users/ABCDEF~1/AppData/Local/Temp'"]
// mutant: ["cat reads whole logs","pathOk(p, LOG_READERS.has(cmd))","pathOk(p, true)"]
export const LOG_PATHS: RegExp[] = [
  /(^|\/)probe-out\/queue\/[^\s/]*\.log$/i,
  /\/claude[^/]*\/[^\s]*\/tasks\/[^\s/]+\.output$/i,
];
export const pathOk = (p: string, logs = false) => !/(^|\/)\.\.(\/|$)/.test(norm(p)) && [...READ_PATHS, ...(logs ? LOG_PATHS : [])].some((r) => r.test(norm(p)));

// Quote-aware scan: split on unquoted '|', null when a forbidden shell construct is present (; & < > ` newline, $( anywhere but single quotes).
// mutant: ["escaped quote accepted","if (/\\\\[\"']/.test(cmd)) return null;",""]
export function splitPipeline(cmd: string): string[] | null {
  if (/\\["']/.test(cmd)) return null; // an escaped quote would desync this scan from the shell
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
  return (seg.match(/(?:"[^"]*"|'[^']*'|[^\s"'])+/g) ?? []).map((w) => w.replace(/"([^"]*)"|'([^']*)'/g, (_, a, b) => a ?? b));
}

const BAD_FLAGS = /^(--apply|--fix|--write|--delete|--force|-Recurse)$/i;
const GIT_SUB = /^((status|log|show|merge-base|rev-parse|ls-remote|for-each-ref|worktree list|diff)(\s|$)|branch( (-a|-r|-v|-vv|--list|--show-current|--all|--remotes))*$)/;
const HARNESS = /^node (\.\/)?tools\/(harness\/)?(triage-diff|run-verdict|verdict|status|open-items|cleanup)\.ts(\s|$)/;
const HARNESS_SUB = /^node (\.\/)?tools\/(harness\/)?(chain|track)\.ts (status|list)(\s|$)/;
// chain.ts start: the orchestrator's own job (queues run outside the session); never a queue from a temp folder
// mutant: ["chain start from temp","(?!.*[\\\\/](temp|tmp)[\\\\/])",""]
const CHAIN_START = /^node (\.\/)?tools\/harness\/chain\.ts start (?!.*[\\/](temp|tmp)[\\/])/i;
// SessionStart text (`--brief`): what main may run, read from the rules above, so a session after a clear does not learn it from refusals.
const alts = (re: RegExp) => (/\(\(?([a-z][a-z| -]+)\)/.exec(re.source)?.[1] ?? '').split('|').join(', ');
export const BRIEF_AGENTS = ['ts3-lean', 'ts3-fail-triage', 'ts3-lane-builder', 'ts3-merger'];
export const brief = () => [
  'Main session = orchestrator. Hooks refuse the rest; a refusal means "hand it to an agent", never "try another command".',
  `- Bash/PowerShell: git ${alts(GIT_SUB)}, branch (list only); node tools/harness/<${alts(HARNESS)}>.ts; chain.ts or track.ts status|list; chain.ts start. At most ${BUDGET} Bash/PowerShell/Read calls per turn.`,
  '- Also allowed: Edit of a doc file up to 4000 chars and its commit, STATUS.md (handoff only), scratchpad files, project gh calls with the personal token.',
  `- Everything else (other edits, searches, builds, other commands): Agent. ${BRIEF_AGENTS[0]} = small job with known files, ${BRIEF_AGENTS[1]} = FAIL or HOLLOW job, ${BRIEF_AGENTS[2]} = build, ${BRIEF_AGENTS[3]} = merge.`,
  // shortcut: the memory list is written by hand (memory-guard.ts ALLOWED), update both when that list changes
  '- memory/: only MEMORY.md, handoff-live.md, handoff-live-prev.md, auto-handoff.md, auto-handoff/ and inbox.md. Rules go to repo docs, AGENTS.md or a hook (through an agent); state goes to the handoff, written only at auto-clear or when Rodney asks.',
  `- Context: note from ${MAIN_WARN / 1000}k, no Agent or SendMessage from ${MAIN_DENY / 1000}k by day (warning only at night).`,
].join('\n');
const REPO_DIR = /^([^\s$]*\/)?(sims-?3-modernization[\w.-]*|\.claude\/worktrees\/[\w.-]+|ts3wt\/[\w.-]+)\/?$/i;
const ENV_VAL = `(?:"[^"$]*"|'[^']*'|[^\\s"'$;&|]*)`;
const TS3_ENV = new RegExp(`^(?:export\\s+(?:TS3_(?:LAUNCH|EXE|REF_DIR|REPO)=${ENV_VAL}\\s*)+(?:&&|;|\\n)\\s*|(?:TS3_(?:LAUNCH|EXE|REF_DIR|REPO)=${ENV_VAL}\\s+)+)`);
const GH_ENV = /^GH_TOKEN=("\$PERSONAL_GITHUB_TOKEN"|\$PERSONAL_GITHUB_TOKEN)\s+/;
const WATCHER = /^bash \S*\/claude\/\S*\/scratchpad\/watch-alienware\.sh( "\$\(date -u \+%Y-%m-%dT%H:%M:%SZ\)"| [\dTZ:-]+)?$/;

// `gh api` on this project's two repos: GET of issues/pulls, or one new comment (dev: PR #3 only; public: any issue/PR, with a note).
// The body is literal text or a scratchpad file; no shell variable outside single quotes (it could carry a secret into the post).
const GH_REPO = /^\/?repos\/rodneypantonial\/sims3-modernization(-dev)?\/(issues|pulls)(\/[\w/]*)?(\?[\w=&:.%-]*)?$/;
// mutant: ["gh: shell variable accepted","|| /\\$/.test(seg.replace(/'[^']*'/g, ''))",""]
// mutant: ["gh: any body file","!(/\\/claude[^/]*\\/.*\\/scratchpad\\//i.test(norm(v)) && !/\\.\\./.test(v))","false"]
// mutant: ["gh: any method","t[++i] !== 'POST' && t[i] !== 'GET'","t[++i] === ''"]
// mutant: ["gh: dev post on any issue","&& m[3] === '/3/comments' ? 'dev'","? 'dev'"]
// mutant: ["gh: public post without note","=== 'public' ? { allow: true, note:","=== 'never' ? { allow: true, note:"]
export function ghOk(seg: string): 'read' | 'dev' | 'public' | null {
  const t = tokens(seg);
  if (t[0] !== 'gh' || t[1] !== 'api' || /\$/.test(seg.replace(/'[^']*'/g, ''))) return null;
  let url = '', post = false, body = false;
  for (let i = 2; i < t.length; i++) {
    if (t[i] === '--jq' || t[i] === '-q') i++;
    else if (t[i] === '--paginate') continue;
    else if (t[i] === '-X' || t[i] === '--method') { if (t[++i] !== 'POST' && t[i] !== 'GET') return null; post ||= t[i] === 'POST'; }
    else if (/^(-f|--raw-field|-F|--field)$/.test(t[i])) {
      const file = /^-(F|-field)$/.test(t[i]), v = t[++i] ?? '';
      if (body || !v.startsWith('body=') || (file && v[5] === '@' && !(/\/claude[^/]*\/.*\/scratchpad\//i.test(norm(v)) && !/\.\./.test(v)))) return null;
      body = post = true;
    } else if (!url && !t[i].startsWith('-')) url = t[i];
    else return null;
  }
  const m = GH_REPO.exec(url);
  if (!m) return null;
  if (!post) return 'read';
  if (!body || m[4] || !/^\/\d+\/comments$/.test(m[3] ?? '')) return null;
  return m[1] ? (m[2] === 'issues' && m[3] === '/3/comments' ? 'dev' : null) : m[2] === 'issues' ? 'public' : null;
}
const scratch = (v: string) => /\/claude[^/]*\/.*\/scratchpad\//i.test(norm(v)) && !/\.\./.test(v);
// Comment-only GitHub posts (Rodney 2026-12-18): `gh pr|issue comment <n>` and `gh api` POST .../issues/<n>/comments or PATCH .../issues/comments/<id>
// on any rodneypantonial repo except the dev repo (its rule stays PR #3 only, ghOk). Body is literal text (no $ outside single quotes) or a scratchpad file; nothing else may ride along (splitPipeline refuses chains).
// mutant: ["gh comment: any body file","if (body || !scratch(v)) return false","if (body) return false"]
// mutant: ["gh comment: any repo","if (!repoOk(t[++i] ?? '')) return false","i++"]
// mutant: ["gh comment: any api url","return body && (m === 'POST' ?","return body && (true ? /^/.test(url) :"]
export function ghCommentOk(seg: string): boolean {
  const t = tokens(seg);
  if (t[0] !== 'gh' || /\$/.test(seg.replace(/'[^']*'/g, ''))) return false;
  const repoOk = (v: string) => /^rodneypantonial\/(?!sims3-modernization-dev$)[\w.-]+$/.test(v);
  let body = false;
  if ((t[1] === 'pr' || t[1] === 'issue') && t[2] === 'comment' && /^\d+$/.test(t[3] ?? '')) {
    for (let i = 4; i < t.length; i++) {
      if (t[i] === '--body-file' || t[i] === '-F') { const v = t[++i] ?? ''; if (body || !scratch(v)) return false; body = true; }
      else if (t[i] === '--body' || t[i] === '-b') { if (body || t[++i] === undefined) return false; body = true; }
      else if (t[i] === '--repo' || t[i] === '-R') { if (!repoOk(t[++i] ?? '')) return false; }
      else return false;
    }
    return body;
  }
  if (t[1] !== 'api') return false;
  let url = '', m = '';
  for (let i = 2; i < t.length; i++) {
    if (t[i] === '-X' || t[i] === '--method') { m = t[++i] ?? ''; if (m !== 'POST' && m !== 'PATCH') return false; }
    else if (/^(-f|--raw-field|-F|--field)$/.test(t[i])) {
      const file = /^-(F|-field)$/.test(t[i]), v = t[++i] ?? '';
      if (body || !v.startsWith('body=') || (file && v[5] === '@' && !scratch(v.slice(6)))) return false;
      body = true;
    } else if (t[i] === '--jq' || t[i] === '-q') i++;
    else if (!url && !t[i].startsWith('-')) url = t[i];
    else return false;
  }
  m ||= 'POST';
  return body && (m === 'POST' ? /^\/?repos\/rodneypantonial\/(?!sims3-modernization-dev\/)[\w.-]+\/issues\/\d+\/comments$/.test(url) : /^\/?repos\/rodneypantonial\/(?!sims3-modernization-dev\/)[\w.-]+\/issues\/comments\/\d+$/.test(url));
}
const CAT: Record<string, string> = { cat: 'cat', head: 'cat', tail: 'cat', 'get-content': 'cat', gc: 'cat', type: 'cat', grep: 'grep', 'select-string': 'grep', sls: 'grep', cut: 'cat' };
const LOG_READERS = new Set(['tail', 'head', 'grep', 'cut']);
const FILTERS = new Set(['head', 'tail', 'grep', 'wc', 'sort', 'uniq', 'cut', 'select-object', 'measure-object', 'select-string']);

// One pipeline head segment. Returns true when allowlisted.
export function headOk(seg: string): boolean {
  const t = tokens(seg);
  if (!t.length) return false;
  const cmd = t[0].toLowerCase();
  const flat = t.join(' ');
  if (cmd === 'git') {
    const rest = flat.replace(/^git( -C \S+)? /i, '');
    if (rest === flat || t.some((x) => /^--(output|ext|text)/.test(x))) return false;
    const r = tokens(rest);
    // git diff: no file-writing or external-program flags; the output cap is checked in shellOk (diffCapped)
    // mutant: ["diff --no-index accepted","|o|no-i)/.test(x)","|o)/.test(x)"]
    if (r[0] === 'diff') return !t.some((x) => /^--(o|no-i)/.test(x));
    // commit of doc files only: git commit -F <scratchpad file> -- <paths>, nothing else
    // mutant: ["commit: any path","r.slice(4).every(docPathOk)","true"]
    // mutant: ["commit: any message file","scratch(r[2])","true"]
    if (r[0] === 'commit') return r.length >= 5 && r[1] === '-F' && scratch(r[2]) && r[3] === '--' && r.slice(4).every(docPathOk);
    return GIT_SUB.test(rest);
  }
  if (cmd === 'node') {
    if (t.some((x) => /^--apply$/.test(x))) return false;
    return HARNESS.test(flat) || HARNESS_SUB.test(flat) || CHAIN_START.test(flat);
  }
  if (cmd === 'wc') return true;
  if (cmd === 'du') return t.length === 3 && /^-s[hm]$/.test(t[1]) && !/^-/.test(t[2]);
  if (['df', 'tasklist', 'date', 'get-date'].includes(cmd)) return !/[\\/]/.test(flat.slice(cmd.length));
  if (['ls', 'dir', 'get-childitem', 'gci'].includes(cmd)) return !t.slice(1).some((x) => /^(-R|-r|--recursive|-Recurse)$/i.test(x) || /^-[a-zA-Z]*R[a-zA-Z]*$/.test(x));
  if (cmd === 'gh') return ghOk(seg) !== null || ghCommentOk(seg);
  if (CAT[cmd]) {
    const args = t.slice(1);
    if (cmd === 'tail' && args.some((a) => /^(-\w*[fF]|--follow.*)$/.test(a))) return false; // never returns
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
    return paths.length > 0 && paths.every((p) => pathOk(p, LOG_READERS.has(cmd)));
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

// Prefixes of one allowed command: `cd <checkout or worktree of this repo> &&`, the TS3 launch variables (node only), GH_TOKEN from
// $PERSONAL_GITHUB_TOKEN (gh only), `timeout <n>`. null = a prefix in front of the wrong command.
// mutant: ["cd anywhere","cd && REPO_DIR.test(norm(tokens(cd[1])[0]))","cd"]
// mutant: ["env prefix on any command","env && !c.startsWith(env + ' ')","false"]
export function stripPrefix(cmd: string): string | null {
  let c = cmd.trim();
  const cd = /^cd\s+("[^"$]+"|'[^']+'|[^\s"'$;&|]+)\s*(?:&&|;|\n)\s*/.exec(c);
  if (cd && REPO_DIR.test(norm(tokens(cd[1])[0])) && !/\.\./.test(cd[1])) c = c.slice(cd[0].length);
  const ts3 = c.replace(TS3_ENV, ''), gh = c.replace(GH_ENV, ''), env = ts3 !== c ? 'node' : gh !== c ? 'gh' : '';
  c = (env === 'node' ? ts3 : gh).replace(/^timeout\s+\d+[smh]?\s+/, '');
  return env && !c.startsWith(env + ' ') ? null : c;
}

export function shellOk(raw: string): boolean {
  if (WATCHER.test(raw.trim())) return true;
  const cmd = stripPrefix(raw);
  if (cmd === null) return false;
  const segs = splitPipeline(cmd);
  if (!segs) return false;
  if (segs.some((s) => tokens(s).some((x) => BAD_FLAGS.test(x)))) return false;
  return headOk(segs[0]) && segs.slice(1).every(filterOk) && diffCapped(segs);
}

// git diff in main: --stat/--name-only/--name-status/--shortstat, or the pipeline ends in head/tail with a number <= 200.
// mutant: ["diff cap 500","(\\d+)$/i.exec(tokens(segs[segs.length - 1]).join(' '))?.[1] ?? 999) <= 200","(\\d+)$/i.exec(tokens(segs[segs.length - 1]).join(' '))?.[1] ?? 999) <= 500"]
function diffCapped(segs: string[]): boolean {
  const t = tokens(segs[0]);
  if (!/^git( -C \S+)? diff( |$)/i.test(t.join(' '))) return true;
  if (t.some((x) => /^--(stat|name-only|name-status|shortstat)(=|$)/.test(x))) return true;
  return +(/^(?:head|tail) -n? ?(\d+)$/i.exec(tokens(segs[segs.length - 1]).join(' '))?.[1] ?? 999) <= 200;
}

// Doc files the main session may edit and commit (CLAUDE/AGENTS/PLAN/CONTRIBUTING.md, docs/**/*.md except docs/data, skills, agents) in a checkout or worktree of this repo.
// mutant: ["docs/data editable","docs\\/(?!data\\/)","docs\\/"]
const DOC_RE = /(?:^|\/)(?:sims-?3-modernization[\w.-]*|\.claude\/worktrees\/[\w.-]+|ts3wt\/[\w.-]+)\/(?:(?:CLAUDE|AGENTS|PLAN|CONTRIBUTING)\.md|docs\/(?!data\/)(?:[^/]+\/)*[^/]+\.md|\.claude\/skills\/(?:[^/]+\/)*[^/]+\.md|\.claude\/agents\/[^/]+\.md)$/i;
// shortcut: relative paths count as inside the repo root (commit runs after cd); no pathspec magic or globs.
export function docPathOk(file: string): boolean {
  const p = norm(file);
  return !/(^|\/)\.\.(\/|$)|[*?[\]]|^:/.test(p) && DOC_RE.test(/^([a-z]:|\/|\$)/i.test(p) ? p : 'sims-3-modernization/' + p);
}

// Main session chains (Rodney 2026-12-20): 2 to 4 parts joined by unquoted && or ;, each allowed alone (shellOk), a leading cd into this repo is free.
// chain.ts start and GitHub posts must stay alone. Everything else shellOk refuses (single &, ||, redirects, backticks, $(, newlines) stays refused per part.
// mutant: ["chain: five parts","rest.length <= 4","rest.length <= 5"]
// mutant: ["chain: post inside a chain","rest.length === 1 || !alone(p)","true"]
export function chainOk(raw: string): boolean {
  if (shellOk(raw)) return true;
  if (/[\r\n]|\\["']/.test(raw)) return false; // newline or escaped quote: no chain
  const parts: string[] = [];
  let cur = '', q = '';
  for (let i = 0; i < raw.length; i++) {
    const ch = raw[i];
    if (q) { if (ch === q) q = ''; }
    else if (ch === '"' || ch === "'") q = ch;
    else if (ch === ';' || (ch === '&' && raw[i + 1] === '&')) { parts.push(cur.trim()); cur = ''; if (ch === '&') i++; continue; }
    cur += ch;
  }
  parts.push(cur.trim());
  if (q || parts.length < 2) return false;
  const rest = stripPrefix(parts[0] + ' && x') === 'x' ? parts.slice(1) : parts;
  const alone = (p: string) => { const g = splitPipeline(stripPrefix(p) ?? '')?.[0] ?? ''; return CHAIN_START.test(tokens(g).join(' ')) || (ghOk(g) ?? 'read') !== 'read' || ghCommentOk(g); };
  return rest.length <= 4 && rest.every((p) => shellOk(p) && (rest.length === 1 || !alone(p)));
}

// The orchestrator's own state file (CLAUDE.md "Status"): STATUS.md at a checkout's root, not a STATUS.md inside a source or docs folder.
// mutant: ["STATUS.md in any folder", "!/(^|\\/)(docs|tools|native|mods|release|\\.claude|\\.github)\\//i.test(p)", "true"]
export function statusPathOk(file: string): boolean {
  const p = norm(file);
  return /(^|\/)STATUS\.md$/i.test(p) && !/(^|\/)\.\.(\/|$)/.test(p) && !/(^|\/)(docs|tools|native|mods|release|\.claude|\.github)\//i.test(p);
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
const CAP_GIT = /^git(\s+-C\s+\S+|\s+-c\s+\S+)*\s+(add|commit|push|status|diff|log|stash(?=\s+(push|list|show)\b|\s*$))(\s|$)/;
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
const capPathOk = (f: string) => /(^|\/)(docs\/handoff(\/|-)|\.claude\/projects\/[^/\s]+\/memory\/[^/\s]*handoff[^/\s]*\.md$)[^\s]*$/i.test(norm(f)) && !/(^|\/)\.\.(\/|$)/.test(norm(f));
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
// Injected state for rows with a `when` predicate (rules-to-code L2). Every member may be missing or return null = unknown = the row does not fire (fail open).
export type HState = {
  toplevel?: (dir: string) => string | null; mainRoot?: () => string | null; jobRunning?: () => boolean | null; chainOrJob?: () => boolean | null;
  readFile?: (p: string, cwd: string) => string | null; remoteOwner?: (dir: string) => string | null; prInfo?: (n: string, cwd: string) => { draft: boolean; labels: string[] } | null;
  incomingHarness?: (cmd: string, dir: string) => boolean | null; holdText?: () => string | null; gateOk?: (dir: string) => boolean | null; exists?: (p: string) => boolean;
  usage?: () => number | null; laneBuilders?: () => number | null; timingJob?: () => boolean | null; agentModel?: (type: string) => string | null;
};
export type HCtx = { cwd: string; st: HState };
export type Hygiene = { id: string; rule: number; kind: 'refuse' | 'warn'; re: RegExp; msg: string; raw?: boolean; strip?: boolean; when?: (cmd: string, hc: HCtx) => boolean; note?: (hc: HCtx) => string };
const OWNER_HANDLE: Record<string, string> = { rodneypantonial: '@rodneypantonial', 'postnord-group': '@rodney-pantonial_postnord' };
// the directory a git command acts in: its -C <dir>, else the session cwd
const gitDir = (cmd: string, cwd: string) => { const m = /\bgit\s+(?:-\S+\s+\S+\s+)*?-C\s+("[^"]+"|'[^']+'|\S+)/.exec(cmd); return m ? m[1].replace(/^["']|["']$/g, '') : cwd; };
const sameDir = (a: string | null | undefined, b: string | null | undefined) => !!a && !!b && norm(a).toLowerCase().replace(/\/$/, '') === norm(b).toLowerCase().replace(/\/$/, '');
const inMain = (cmd: string, hc: HCtx) => { const d = gitDir(cmd, hc.cwd); return sameDir(hc.st.toplevel?.(d), hc.st.mainRoot?.()); };
const flagVal = (cmd: string, re: RegExp) => re.exec(cmd)?.[1]?.replace(/^["']|["']$/g, '') ?? null;
// A3: the file named by --body-file must end with the AI line for the repo owner; inline --body / no body on create is refused
export function prBodyBad(cmd: string, hc: HCtx): boolean {
  const create = /\bgh\s+pr\s+create\b/.test(cmd), file = flagVal(cmd, /(?:--body-file|\s-F)[=\s]+("[^"]+"|'[^']+'|[^\s;&|]+)/), inline = /(?:\s--body\b|\s-b\s)/.test(cmd);
  if (!create && !file && !inline) return false; // gh pr edit --add-label etc.
  if (!file) return true;
  const owner = hc.st.remoteOwner?.(hc.cwd), h = owner ? OWNER_HANDLE[owner.toLowerCase()] : null, txt = hc.st.readFile?.(file, hc.cwd);
  if (!h || txt == null) return false; // unknown owner or unreadable file: fail open
  return (txt.trimEnd().split(/\r?\n/).pop() ?? '') .trim() !== `🤖 Assisted with AI together with ${h}`;
}
// F3: the write target of cp/mv/copy/move/Copy-Item/Move-Item/redirect that is a TS3W.exe
export function ts3wTargets(cmd: string): string[] {
  const r: string[] = [];
  for (const seg of cmd.split(/[;&|\n]+/)) {
    const tk = (seg.match(/"[^"]*"|'[^']*'|\S+/g) ?? []).map((x) => x.replace(/^["']|["']$/g, ''));
    const i = tk.findIndex((x) => /^(?:cp|copy|mv|move|xcopy|robocopy|install|Copy-Item|Move-Item|cpi|mi|ni|New-Item|Set-Content|Out-File)$/i.test(x.replace(/\.exe$/i, '')));
    if (i >= 0) { const a = tk.slice(i + 1).filter((x) => !/^[-/]/.test(x)); const dst = flagVal(seg, /-(?:Destination|Path)[=\s]+("[^"]+"|'[^']+'|\S+)/i) ?? a[a.length - 1]; if (dst) r.push(dst); }
    for (const m of seg.matchAll(/>>?\s*("[^"]+"|'[^']+'|[^\s;&|]+)/g)) r.push(m[1].replace(/^["']|["']$/g, ''));
  }
  return r.filter((p) => /(?:^|[\\/])TS3W\.exe$/i.test(p));
}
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
  // cmd-style waits: `waitfor /t N sig` and `timeout /t N` (N over 60 or -1 = forever); tools/harness/waitfor.ts is not matched (needs whitespace after waitfor)
  { id: 'sleep-cmd', rule: 64, kind: 'refuse', re: /\bwaitfor(?:\.exe)?\s+(?:\S+\s+)*?\/t\s+(?:-1|6[1-9]|[7-9]\d|\d{3,})(?![\d.])|\btimeout(?:\.exe)?\s+(?:\/nobreak\s+)?\/t\s+(?:-1|6[1-9]|[7-9]\d|\d{3,})(?![\d.])/i,
    msg: 'hygiene 64: no waitfor /t or timeout /t over 60 s (the waiter outlives the agent). Allowed: <=60 s; to wait for something, ONE background `node tools/harness/waitfor.ts <kind> ... --timeout <T>`' },
  // a sleep inside a loop body: bash do ... done, PowerShell while/until/for/foreach/do { ... Start-Sleep }
  // mutant: ["loop body not required", "\\bdo\\b(?:(?!\\bdone\\b)[\\s\\S])*?", "[\\s\\S]*"]
  { id: 'sleep-loop', rule: 64, kind: 'refuse', re: /\b(?:while|until|for)\b[^\n]*?\bdo\b(?:(?!\bdone\b)[\s\S])*?\b(?:sleep|Start-Sleep)\b|\b(?:while|until|for|foreach|do)\b[^{\n]*\{(?:[^{}]|\{[^{}]*\})*\bStart-Sleep\b/i,
    msg: 'hygiene 64: no sleep/poll loops (orphan sleep shells). Allowed: one-off pause `sleep <=60` (`Start-Sleep -s <=60`); to wait for something, ONE background `node tools/harness/waitfor.ts <kind> ... --timeout <t> --label <x>`, e.g. `waitfor.ts file <path>`, `waitfor.ts pid-exit <pid>`, `waitfor.ts chain-end <name>`, `waitfor.ts log <file> <re> --timeout 30m`; or run the long command itself with run_in_background. Escape (logged to probe-out/hook-overrides.log): prefix TS3_HOOK_ALLOW=<id>:<reason>' },
  { id: 'selftest-timeout', rule: 0, kind: 'warn', re: /\btimeout\b[^|\n]*\bselftest-all\b|\bwait-process\b[^\n]*selftest-all/i,
    msg: 'hygiene: no external timeout around selftest-all (it kills the child checks, false FAILs); use --max-hours / --lock-timeout' },
  { id: 'name-kill', rule: 66, kind: 'warn', re: /\btaskkill\b[^\n]*\s\/IM\b|\bStop-Process\b[^\n]*\s-Name\b|\b(?:pkill|killall)\b/i,
    msg: 'hygiene 66: kill only your own PIDs (cmdline contains your worktree path), never by image name while a chain runs (track.ts status)' },
  { id: 'launcher-cmdline', rule: 73, kind: 'refuse', re: /\b(?:bash|sh)\s+-c\b[\s\S]*(?:chain-[\w.-]*\.sh|probe-out\/queue\/[\w.-]*\.sh|mono-loop[\w.-]*\.sh)/i,
    msg: 'hygiene 73: a launcher whose command line names chain-*.sh / probe-out/queue/*.sh counts as a live chain in track.ts and deadlocks idle(); start it without those names' },
  // rules-to-code L2 (Rodney 2026-12-21): A8 never take a side blindly, D10 worktrees go only through the cleanup tools, I4 never wait on Apex CI
  { id: 'merge-side', rule: 0, kind: 'refuse', re: /\bgit\b[^\n]*(?:\s-X\s*(?:ours|theirs)\b|\bcheckout\s+--(?:ours|theirs)\s*(?:$|[;&|])|\brerere\.enabled\s+(?:true|1)\b)/i,
    msg: 'hygiene: never merge with -X ours/theirs, checkout --ours/--theirs without a file path, or rerere (resolve each conflict by hand, or use tools/agent-merge.cjs)' },
  { id: 'worktree-delete', rule: 0, kind: 'refuse', re: /\bgit\s+worktree\s+remove\b|(?:\brm\s+-[a-zA-Z]*[rR]|\bRemove-Item\b[^\n]*-Recurse|\b(?:rd|rmdir)\s+\/s)[^\n]*(?:worktrees|[\\/]ts3wt[\\/])/i,
    msg: 'hygiene: do not delete a worktree by hand (game-copy is a junction: rm follows it). Use node tools/harness/cleanup.ts worktrees --apply --branch <b> or node tools/worktree-clean.ts <path> --yes' },
  { id: 'ci-watch', rule: 0, kind: 'refuse', re: /\bgh\s+run\s+watch\b|\bgh\s+pr\s+checks\b[^\n]*--watch\b/i,
    msg: 'hygiene: never wait on CI (gh run watch / gh pr checks --watch); post the PR comment and go on (Apex coordination is by PR comments)' },
  // A6: refused when the command really acts in the main checkout (git rev-parse --show-toplevel of -C dir or cwd == main root)
  { id: 'main-checkout-switch', rule: 77, kind: 'refuse', re: /\bgit\b(?![^\n]*\s-C\s+\S*worktrees)[^\n]*\b(?:(?:checkout|switch)\s+(?!--(?:\s|$))\S|reset\s+--hard)/i, when: inMain,
    msg: 'hygiene 77: the main checkout stays on master; run checkout/switch/reset --hard only inside your own worktree (git -C <worktree>)' },
  // git's repo variables override -C and cwd for every child: a self-test wrote into the shared .git that way (2026-12-22). Quoted text is stripped.
  // shortcut: an assignment inside bash -c '...' is not seen
  { id: 'git-env', rule: 0, kind: 'refuse', strip: true, re: /(?:^|[;&|({\n]|\b(?:do|then|else)\s)\s*(?:(?:export|declare\s+-x|env(?:\s+-\S+)*)\s+(?:\w+(?:=\S*)?\s+)*|(?:\w+=\S*\s+)*)GIT_(?:DIR|WORK_TREE)=|\$[Ee][Nn][Vv]:(?:GIT_DIR|GIT_WORK_TREE|git_dir|git_work_tree)\s*=(?!\s*\$null)/,
    msg: 'hygiene: do not set GIT_DIR / GIT_WORK_TREE (every child git, self-tests included, then writes into that repo); use git -C <path>' },
  // A7: a harness change must not land in the main checkout while a job runs (the running queue reads tools/harness/*)
  { id: 'harness-merge-live', rule: 0, kind: 'refuse', re: /\bgit\b[^\n]*\b(?:merge(?!-)|pull|cherry-pick|rebase)\b/i, when: (c, hc) => inMain(c, hc) && hc.st.jobRunning?.() === true && hc.st.incomingHarness?.(c, gitDir(c, hc.cwd)) === true,
    msg: 'hygiene: a job is running (probe-out/queue/job-running) and this merge/pull/cherry-pick/rebase brings changes to tools/harness/ into the main checkout; harness changes merge only between game runs (node tools/harness/track.ts status)' },
  // A9/A13: never merge a draft PR or one labelled handoff
  { id: 'pr-merge-gate', rule: 0, kind: 'refuse', re: /\bgh\s+pr\s+merge\b/i, when: (c, hc) => { const n = /\bmerge\s+(?:\S+\s+)*?#?(\d+)\b/.exec(c)?.[1]; const i = n ? hc.st.prInfo?.(n, hc.cwd) : null; return !!i && (i.draft || i.labels.some((l) => /^handoff$/i.test(l))); },
    msg: 'hygiene: this PR is a draft or labelled handoff; a sub-agent never merges it (Rodney merges, or the ts3-merger on a fold branch)' },
  // A3: PR text from a file whose last line is the AI line for the repo owner
  { id: 'pr-body', rule: 0, kind: 'refuse', raw: true, re: /\bgh\s+pr\s+(?:create|edit)\b/i, when: prBodyBad,
    msg: 'hygiene: gh pr create/edit takes the text from --body-file <file>, and that file ends with the line "🤖 Assisted with AI together with @<owner handle>" (rodneypantonial/* repos: @rodneypantonial)' },
  // D2: a name kill while a chain or job runs
  { id: 'name-kill-live', rule: 0, kind: 'refuse', re: /\btaskkill\b[^\n]*\s\/IM\b|\bStop-Process\b[^\n]*\s-Name\b|\b(?:pkill|killall)\b/i, when: (_c, hc) => hc.st.chainOrJob?.() === true,
    msg: 'hygiene 66: a chain or job runs: never kill by image name (it takes the game or the queue with it). Kill your own PIDs only' },
  // D14: hold.ts off on a hold Rodney set is his to lift; another hold is lifted with its reason echoed
  { id: 'hold-off-rodney', rule: 0, kind: 'refuse', re: /\bhold\.ts\s+off\b/i, when: (_c, hc) => /rodney/i.test(hc.st.holdText?.() ?? ''),
    msg: 'hygiene: this hold was set by Rodney (see probe-out/queue/hold); only he lifts it' },
  { id: 'hold-off', rule: 0, kind: 'warn', re: /\bhold\.ts\s+off\b/i, when: (_c, hc) => !!hc.st.holdText?.(), note: (hc) => `hold.ts off lifts the hold: ${(hc.st.holdText?.() ?? '').trim().slice(0, 200)}`,
    msg: 'hold.ts off lifts a queue hold' },
  // D15: a worktree needs the free-space gate first
  { id: 'worktree-add-gate', rule: 0, kind: 'refuse', re: /\bgit\b[^\n]*\bworktree\s+add\b/i, when: (c, hc) => hc.st.gateOk?.(gitDir(c, hc.cwd)) === false,
    msg: 'hygiene: the free-space gate fails (node tools/harness/cleanup.ts gate); free space (ts3-cleanup skill) before git worktree add' },
  // F3: no write onto TS3W.exe unless TS3W.exe.orig sits next to it
  { id: 'ts3w-no-orig', rule: 0, kind: 'refuse', raw: true, re: /TS3W\.exe/i, when: (c, hc) => ts3wTargets(c).some((t) => hc.st.exists?.(resolve(hc.cwd, t) + '.orig') === false),
    msg: 'hygiene: TS3W.exe.orig is missing next to this TS3W.exe: keep the original first (AGENTS.md: always keep TS3W.exe.orig), then patch' },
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
export function hygieneHits(cmd: string, hc?: HCtx): Hygiene[] {
  const stripped = isGitCommit(cmd) ? stripText(cmd) : cmd;
  // a row with `when` also needs it true when state is given (hc absent = regex only); a throwing predicate = row does not fire
  return HYGIENE.filter((h) => h.re.test(h.raw ? cmd : h.strip ? stripText(cmd) : stripped) && (!h.when || !hc || (() => { try { return h.when!(cmd, hc); } catch { return false; } })()));
}

// Delete guard (Rodney 2026-12-13): a sub-agent ran `cd <worktree> && ... > ../../x; rm -f ../../x`; Claude Code could not resolve the path,
// opened a permission question and at night nobody answered. Refused here before the question appears, for main session and sub-agents:
//   1. rm/rmdir/del/erase/rd/Remove-Item/ri/unlink (command position: after ; && || | newline ( { do then, inside sh/bash/pwsh/cmd -c) when the
//      command also has cd/pushd/Set-Location, or a target has a `..` component, $ / backtick / %VAR%, or a wildcard in its first path component.
//   2. 21:00-08:00 PHT: every delete except one whose targets are all literal absolute paths inside a scratchpad.
//   3. Quoted text, heredoc bodies, `git rm`, `docker run --rm` are never deletes (only the first word of a command counts).
//   Shortcut: xargs rm, find -delete/-exec rm and rm inside $(...) arguments of another command are not seen; the lines above `$(` do split commands.
export const DELETE_REASON = 'This delete would open a permission question that nobody may answer. Do not delete: write temporary files to the scratchpad with absolute paths and leave them there. If the delete is needed, report it.';
const DELETERS = new Set(['rm', 'rmdir', 'del', 'erase', 'rd', 'ri', 'remove-item', 'unlink']);
const CDS = new Set(['cd', 'chdir', 'pushd', 'set-location', 'sl']);
const SHELLS = new Set(['bash', 'sh', 'zsh', 'dash', 'pwsh', 'powershell', 'cmd']);
const LEAD = new Set(['sudo', 'command', 'builtin', 'env', 'nohup', 'time', 'exec', 'call', 'do', 'then', 'else', 'elif', 'if', 'while', 'until', '!']);
type Scan = { cd: boolean; dels: string[][] };
export function scanShell(cmd: string, depth = 0, acc: Scan = { cd: false, dels: [] }): Scan {
  const c = cmd.replace(/<<-?\s*(['"]?)(\w+)\1[\s\S]*?\n\s*\2\b/g, '').replace(/@(['"])\s*\n[\s\S]*?\n\1@/g, '');
  const segs: string[][] = [[]]; let tok = '', has = false, q = '';
  const end = () => { if (has) segs[segs.length - 1].push(tok); tok = ''; has = false; };
  const brk = () => { end(); if (segs[segs.length - 1].length) segs.push([]); };
  for (let i = 0; i < c.length; i++) {
    const ch = c[i];
    if (q) { if (q === '"' && ch === '\\' && c[i + 1] === '"') { tok += '"'; i++; } else if (ch === q) q = ''; else tok += ch; continue; }
    if (ch === '"' || ch === "'") { q = ch; has = true; continue; }
    if (ch === '\n' || ';&|(){}'.includes(ch)) { brk(); continue; }
    if (/\s/.test(ch)) { end(); continue; }
    tok += ch; has = true;
  }
  end();
  for (const seg of segs) {
    let k = 0;
    while (k < seg.length && (/^\w+=/.test(seg[k]) || LEAD.has(seg[k].toLowerCase()))) k++;
    if (k >= seg.length) continue;
    const name = seg[k].replace(/^.*[\\/]/, '').toLowerCase().replace(/\.exe$/, '');
    const args = seg.slice(k + 1);
    if (CDS.has(name)) acc.cd = true;
    else if (SHELLS.has(name)) { const j = args.findIndex((a) => /^(-c|-lc|-command|\/c|\/k)$/i.test(a)); if (j >= 0 && depth < 3) scanShell(args.slice(j + 1).join(' '), depth + 1, acc); }
    else if (DELETERS.has(name)) acc.dels.push(args);
  }
  return acc;
}
const deleteTargets = (args: string[]) => { const t: string[] = []; let skip = false; for (const a of args) { if (skip) { skip = false; continue; } if (/^\d*>>?$/.test(a)) { skip = true; continue; } if (/^\d*[<>]/.test(a) || a.startsWith('-')) continue; t.push(...a.split(',').filter(Boolean)); } return t; };
const unresolvable = (t: string) => /(^|[\\/])\.\.($|[\\/])/.test(t) || /[$`]|%[^%]+%/.test(t) || /^[^\\/]*[*?[]/.test(t);
const scratchLiteral = (t: string, ctx: Pick<Ctx, 'home' | 'tmp'>) => {
  if (/[*?[$`%]/.test(t) || /(^|[\\/])\.\.($|[\\/])/.test(t) || !/^([A-Za-z]:[\\/]|\/)/.test(t)) return false;
  const p = t.replace(/^\/([a-zA-Z])\//, '$1:/');
  return writePathOk(p, ctx) && /\/scratchpad\/./i.test(norm(p));
};
// night = 21:00-08:00 PHT, one shared definition (night-window.ts)
const isNightPht = isNight;
export function deleteVerdict(cmd: string, now: Date, ctx: Pick<Ctx, 'home' | 'tmp'>): string | null {
  const s = scanShell(cmd);
  const night = isNightPht(now);
  for (const a of s.dels) {
    const t = deleteTargets(a);
    if (s.cd || t.some(unresolvable)) return DELETE_REASON;
    if (night && (!t.length || !t.every((x) => scratchLiteral(x, ctx)))) return DELETE_REASON;
  }
  return null;
}

const GH_REASON = 'gh against this project\'s repos must use the personal token: prefix GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh ...';
const GH_TOKEN_SET = /GH_TOKEN\s*=\s*["']?\$(env:|\{)?PERSONAL_GITHUB_TOKEN/i;
const GH_REPO_CMD = /^(pr|issue|repo|release|run|workflow|label|secret|variable|cache|browse)$/;
const GH_WRAP = new Set(['timeout', 'env', 'sudo', 'time', 'nohup', 'rtk', 'command']);
// Pure: true when a segment of cmd runs gh against an owner in o.proj/o.cwd without the personal token set in or before that segment.
export function ghPersonalHit(cmd: string, o: { cwd: string[]; proj: string[] }): boolean {
  const proj = new Set(o.proj.map((x) => x.toLowerCase())), all = new Set([...o.cwd, ...o.proj].map((x) => x.toLowerCase())), here = new Set(o.cwd.map((x) => x.toLowerCase()));
  if (!all.size) return false;
  const masked = cmd.replace(/"[^"]*"|'[^']*'/g, (m) => ' '.repeat(m.length)); // split only on unquoted separators
  let pos = 0; const parts: string[] = [];
  for (const m of masked.matchAll(/&&|\|\||[;|&\r\n]/g)) { parts.push(cmd.slice(pos, m.index)); pos = m.index! + m[0].length; }
  parts.push(cmd.slice(pos));
  for (let i = 0; i < parts.length; i++) {
    const t = parts[i].trim().split(/\s+/).map((x) => x.replace(/^["']|["']$/g, ''));
    let k = 0; while (k < t.length && (/^\w+=/.test(t[k]) || GH_WRAP.has(t[k]) || /^-/.test(t[k]) || /^\d+$/.test(t[k]))) k++;
    if (!/^(.*[\\/])?gh(\.exe)?$/i.test(t[k] ?? '')) continue;
    if (GH_TOKEN_SET.test(parts.slice(0, i + 1).join(' '))) continue;
    const a = t.slice(k + 1); let explicit = false, hit = false;
    for (let j = 0; j < a.length; j++) {
      const m = /^(?:-R|--repo)(?:=(.*))?$/.exec(a[j]) ?? null, v = m ? (m[1] ?? a[j + 1] ?? '') : (/(?:^|\/)repos\/([^/{]+)\//.exec(a[j]) || /github\.com[/:]([^/]+)\//.exec(a[j]))?.[0] ?? '';
      if (!m && !v) continue;
      explicit = true;
      const ow = m ? v.split('/')[0] : (/repos\/([^/]+)\//.exec(v) || /github\.com[/:]([^/]+)\//.exec(v))?.[1] ?? '';
      if (all.has(ow.toLowerCase())) hit = true;
    }
    if (!explicit && (GH_REPO_CMD.test(a[0] ?? '') || a[0] === 'api' && a.some((x) => x.includes('{owner}')))) hit = [...here].some((x) => proj.has(x));
    if (hit) return true;
  }
  return false;
}

const sessionIsAgent = (i: Input) => !!(i.agent_id || i.agent_type);
// Agent tool (C4, C5, C10): the model never above the agent's frontmatter for the mechanical types; usage 95% refuses build and fix types, 90% warns;
// a fifth lane builder, or a build agent while a timing job runs, is refused. Unknown state (missing, null) = allowed.
const MECH_AGENTS = ['ts3-lean', 'ts3-poster', 'ts3-rule-reviewer', 'ts3-test-auditor'], BUILD_AGENTS = ['ts3-lane-builder', 'ts3-fail-triage', 'ts3-crash-triage', 'ts3-contributor-pr'];
const MODEL_RANK: Record<string, number> = { haiku: 0, sonnet: 1, opus: 2, fable: 3 };
export function agentVerdict(input: Input, ctx: Ctx): Verdict | null {
  const st = ctx.st; if (ctx.off || input.tool_name !== 'Agent' || !st) return null;
  const ti = input.tool_input ?? {}, type = String(ti.subagent_type ?? '');
  try {
    const want = MODEL_RANK[String(ti.model ?? '').toLowerCase()], fm = MODEL_RANK[String(st.agentModel?.(type) ?? '').toLowerCase()];
    if (MECH_AGENTS.includes(type) && want !== undefined && fm !== undefined && want > fm) return deny(`orchestrator: ${type} runs on ${st.agentModel!(type)} (its frontmatter); a model override above it is refused (Opus only for RE/root cause/design)`);
    if (!BUILD_AGENTS.includes(type)) return null;
    const u = st.usage?.(), t = (ctx.now?.() ?? new Date()).getTime(), stop = usageCap(95, t), warn = usageCap(90, t);
    if (typeof u === 'number' && u >= stop) return deny(`orchestrator: weekly usage ${Math.round(u)}% (>= ${stop}): no build or fix agents (${type}); scripts and reviews only`);
    if (type === 'ts3-lane-builder' && (st.laneBuilders?.() ?? 0) >= 4) return deny('orchestrator: four ts3-lane-builder agents already run (cap of 4 heavy lanes); wait for one to finish');
    if (st.timingJob?.() === true) return deny(`orchestrator: a timing job runs now: no build agents (${type}) until it ends (they disturb the measurement)`);
    if (typeof u === 'number' && u >= warn) return { allow: true, note: `weekly usage ${Math.round(u)}% (>= ${warn}): finish and report quickly; build agents stop at ${stop}%` };
  } catch (e) { process.stderr.write(`orchestrator-guard: agent check failed, allowing: ${(e as Error).message}\n`); }
  return null;
}
export function decide(input: Input, ctx: Ctx): Verdict {
  const r = agentVerdict(input, ctx); if (r && !r.allow) return r;
  const v = decideCore(input, ctx);
  return r?.note && v.allow ? { allow: true, note: [v.note, r.note].filter(Boolean).join(' | ') } : v;
}
function decideCore(input: Input, ctx: Ctx): Verdict {
  if (ctx.off) return ALLOW;
  // questions.ts guard(): null = not a questions file, '' = the main session writes its own one, else the refusal
  // mutant: ["any questions file", "if (qv) return deny(qv);", ""]
  const qv = ctx.questions?.(input) ?? null; if (qv) return deny(qv); if (qv === '') return ALLOW;
  if ((input.tool_name === 'Bash' || input.tool_name === 'PowerShell') && ctx.env.PERSONAL_GITHUB_TOKEN) { try { const c = String(input.tool_input?.command ?? ''); if (/\bgh\b/.test(c) && ctx.owners && ghPersonalHit(c, ctx.owners(input.cwd ?? process.cwd()))) return deny(GH_REASON); } catch (e) { process.stderr.write(`orchestrator-guard: gh token check failed, allowing: ${(e as Error).message}\n`); } }
  if (input.tool_name === 'Bash' || input.tool_name === 'PowerShell') { try { const r = deleteVerdict(String(input.tool_input?.command ?? ''), ctx.now?.() ?? new Date(), ctx); if (r) return deny(r); } catch (e) { process.stderr.write(`orchestrator-guard: delete check failed, allowing: ${(e as Error).message}\n`); } }
  if (input.agent_id || input.agent_type) {
    const sub = ctx.subCtx(input), n = sub?.n ?? 0, cap = capOf(sub?.model ?? '');
    if (n >= cap) return capVerdict(input, ctx);
    const hc: HCtx = { cwd: input.cwd ?? process.cwd(), st: ctx.st ?? {} }; // no state = every when-row unknown = quiet
    const hits = input.tool_name === 'Bash' || input.tool_name === 'PowerShell' ? hygieneHits(String(input.tool_input?.command ?? ''), hc) : [];
    const refused = hits.find((h) => h.kind === 'refuse');
    if (refused) {
      const esc = hookAllow(String(input.tool_input?.command ?? ''));
      // mutant: ["escape for any id", "esc?.id === refused.id && refused.rule", "esc && refused.rule"]
      if (!(esc?.id === refused.id && refused.rule > 0 && hits.every((h) => h.kind !== 'refuse' || h.id === refused.id))) return deny(refused.msg);
      ctx.override?.(`${new Date().toISOString()}\t${input.agent_id ?? input.agent_type ?? '?'}\t${refused.id}\t${esc.reason}\t${String(input.tool_input?.command ?? '').replace(/\s+/g, ' ').slice(0, 300)}`);
      hits.splice(hits.indexOf(refused), 1, { ...refused, msg: `hygiene ${refused.rule}: ${refused.id} let through by TS3_HOOK_ALLOW (${esc.reason}); logged to probe-out/hook-overrides.log` });
    }
    const notes = hits.map((h) => (h.note && hc ? h.note(hc) : h.msg));
    if (n >= warnOf(sub?.model ?? '')) notes.push(`context ~${Math.round(n / 1000)}k: finish now - commit WIP + handoff (docs/handoff/<lane>.md), then report and stop. Hard cap ${cap / 1000}k.`);
    return notes.length ? { allow: true, note: notes.join(' | ') } : ALLOW;
  }
  if (ctx.env.ORCHESTRATOR_GUARD_SUBAGENT === '1') return ALLOW;
  const tool = input.tool_name ?? '';
  const mainN = ctx.subCtx(input)?.n ?? 0;
    // mutant: ["main cap not lifted at night", "mainN >= MAIN_DENY && !mainNight", "mainN >= MAIN_DENY"]
  let mainNight = false; try { const nw = ctx.now?.() ?? new Date(); mainNight = isNightPht(nw); } catch { /* clock error: day rule */ }
  if (mainN >= MAIN_DENY && !mainNight && (tool === 'Agent' || tool === 'SendMessage')) return deny(MAIN_REASON);
  if ((tool === 'Edit' || tool === 'Write') && !sessionIsAgent(input)) { const sr = statusVerdict(input, ctx); if (sr) return deny(sr); }
  const v = decideMain(input, ctx, tool);
  if (v.allow && !v.note && mainN >= MAIN_DENY) return { allow: true, note: `main context ~${Math.round(mainN / 1000)}k: past ${MAIN_DENY / 1000}k, Agent/SendMessage still allowed at night (21:00-08:00 PHT). Keep STATUS.md current; the block returns at 08:00 PHT.` };
  return v.allow && !v.note && mainN >= MAIN_WARN ? { allow: true, note: `main context ~${Math.round(mainN / 1000)}k: finish the current step, then start a new session from STATUS.md/PLAN.md. Agent/SendMessage denied at ${MAIN_DENY / 1000}k.` } : v;
}

// Monitor (main session): exactly one anchored command shape; quotes only around --match, whose text may not hold $ ` \ " or a newline.
export const MONITOR_RE = /^node tools\/harness\/watch\.ts probe-out\/ci\/pr3-watch\.log(?: --match "[^"$`\\\n\r]*"| --timeout \d{1,5})*$/;
export const monitorOk = (c: string) => MONITOR_RE.test(c);

function decideMain(input: Input, ctx: Ctx, tool: string): Verdict {
  const ti = input.tool_input ?? {};
  const counted = tool === 'Bash' || tool === 'PowerShell' || tool === 'Read';
  const over = counted && ctx.bump(input.session_id ?? 'nosession', input.prompt_id ?? 'noprompt') > BUDGET;
  if (over) return deny(BUDGET_REASON);
  switch (tool) {
    case 'Bash': case 'PowerShell': {
      const c = String(ti.command ?? '');
      if (tool === "Bash" && ti.run_in_background === true && c.trim() === "node C:/ccbridge/wait.ts to-a") return ALLOW;
      if (!chainOk(c)) return deny();
      const g = splitPipeline(stripPrefix(c) ?? '')?.[0] ?? '';
      return ghOk(g) === 'public' || ghCommentOk(g) ? { allow: true, note: 'public post: only with the exact text Rodney approved (AGENTS.md)' } : ALLOW;
    }
    case 'Edit': case 'Write': case 'NotebookEdit':
      // mutant: ["Write may edit docs", "tool === 'Edit' && docPathOk(", "docPathOk("]
      // mutant: ["Edit size cap", "String(ti.new_string ?? '').length <= 4000", "true"]
      if (tool === 'Edit' && String(ti.new_string ?? '').length <= 4000 && docPathOk(String(ti.file_path ?? ''))) return ALLOW;
      // mutant: ["main may not edit STATUS.md", "|| tool !== 'NotebookEdit' && statusPathOk(String(ti.file_path ?? ''))", ""]
      return writePathOk(String(ti.file_path ?? ti.notebook_path ?? ''), ctx) || tool !== 'NotebookEdit' && statusPathOk(String(ti.file_path ?? '')) ? ALLOW : deny();
    case 'Read': {
      if (typeof ti.limit === 'number' && ti.limit <= 200) return ALLOW;
      const n = ctx.lines(String(ti.file_path ?? ''));
      return n === null || n < 200 ? ALLOW : deny();
    }
    case 'Grep': case 'Glob':
      return ALLOW;
    case 'Monitor':
      return monitorOk(String(ti.command ?? '')) ? ALLOW : deny('orchestrator: Monitor only runs `node tools/harness/watch.ts probe-out/ci/pr3-watch.log [--match "<regex>"] [--timeout <s>]` (Rodney 12-17); delegate the rest');
    default:
      return ALLOW;
  }
}

// Current context and model of the subagent: last assistant usage in the tail of its transcript. null = unknown (fail open).
export function tailContext(file: string): Sub | null {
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
          if (j?.message?.role === 'assistant' && u) return { n: (u.input_tokens ?? 0) + (u.cache_read_input_tokens ?? 0) + (u.cache_creation_input_tokens ?? 0) + (u.output_tokens ?? 0), model: String(j.message.model ?? '') };
        } catch { /* partial or odd line */ }
      }
      if (start === 0) return null;
    } finally { closeSync(fd); }
  }
  return null;
}
export function subCtxFromInput(i: Input): Sub | null {
  try {
    const f = i.agent_transcript_path || (i.transcript_path && i.agent_id ? join(i.transcript_path.replace(/\.jsonl$/, ''), 'subagents', `agent-${i.agent_id}.jsonl`) : i.agent_type ? '' : i.transcript_path ?? '');
    if (!f || !existsSync(f)) { process.stderr.write('orchestrator-guard: subagent transcript not found, allowing\n'); return null; }
    return tailContext(f);
  } catch (e) { process.stderr.write(`orchestrator-guard: context read failed, allowing: ${(e as Error).message}\n`); return null; }
}

const out = (v: Verdict) => {
  if (v.allow && v.note) process.stdout.write(JSON.stringify({ systemMessage: v.note, hookSpecificOutput: { hookEventName: 'PreToolUse', additionalContext: v.note } }));
  if (!v.allow) process.stdout.write(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PreToolUse', permissionDecision: 'deny', permissionDecisionReason: v.reason } }));
};

function realSt(root: string): HState {
  const git = (dir: string, ...a: string[]) => { try { return execFileSync('git', ['-C', dir, ...a], { encoding: 'utf8', timeout: 8000, windowsHide: true, stdio: ['ignore', 'pipe', 'ignore'] }).trim(); } catch { return null; } };
  const main = () => { const c = git(root, 'rev-parse', '--path-format=absolute', '--git-common-dir'); return c ? resolve(c, '..') : null; };
  const qdir = () => process.env.TS3_QUEUE_DIR ? resolve(process.env.TS3_QUEUE_DIR) : join(main() ?? root, 'probe-out', 'queue');
  return {
    toplevel: (d) => git(d, 'rev-parse', '--show-toplevel'), mainRoot: main,
    jobRunning: () => existsSync(join(qdir(), 'job-running')), chainOrJob: () => existsSync(join(qdir(), 'job-running')) || existsSync(join(qdir(), 'chain-run.lock')),
    readFile: (p, cwd) => { try { return readFileSync(resolve(cwd, p), 'utf8'); } catch { return null; } },
    remoteOwner: (d) => { const u = git(d, 'remote', 'get-url', 'origin'); return u ? /github\.com[:/]([^/]+)\//.exec(u)?.[1] ?? null : null; },
    prInfo: (n, cwd) => { try { const j = JSON.parse(execFileSync('gh', ['pr', 'view', n, '--json', 'isDraft,labels'], { cwd, encoding: 'utf8', timeout: 15000, windowsHide: true, stdio: ['ignore', 'pipe', 'ignore'] })); return { draft: !!j.isDraft, labels: (j.labels ?? []).map((l: { name: string }) => l.name) }; } catch { return null; } },
    incomingHarness: (c, d) => { const m = /\bgit\b[^\n]*\b(merge|pull|cherry-pick|rebase)\b((?:\s+[^\s;&|]+)*)/.exec(c); if (!m) return null; const ref = m[1] === 'pull' ? '@{u}' : (m[2].trim().split(/\s+/).filter((x) => x && !x.startsWith('-')).pop() ?? null); if (!ref) return null; const o = git(d, 'diff', '--name-only', `HEAD...${ref}`); return o === null ? null : /^tools\/harness\//m.test(o); },
    holdText: () => { try { return readFileSync(join(qdir(), 'hold'), 'utf8'); } catch { return null; } },
    gateOk: (d) => { try { execFileSync(process.execPath, [join(main() ?? d, 'tools', 'harness', 'cleanup.ts'), 'gate'], { timeout: 20000, windowsHide: true, stdio: 'ignore' }); return true; } catch (e) { return (e as { status?: number }).status === 3 ? false : null; } },
    exists: (p) => existsSync(p),
    usage: () => { const { u } = readUsageFile(); return u && Date.now() < u.resetsAt ? u.percent : null; },
    laneBuilders: () => null, timingJob: () => null, // shortcut: no hook-side source for running agents or the running job's timing flag yet; both fail open
    agentModel: (t) => { try { return /^model:\s*(\w+)/m.exec(readFileSync(join(root, '.claude', 'agents', `${t.replace(/[^\w-]/g, '')}.md`), 'utf8'))?.[1] ?? null; } catch { return null; } },
  };
}

function realCtx(): Ctx {
  const root = resolve(import.meta.dirname, '..', '..');
  const dir = join(tmpdir(), 'orchestrator-guard');
  return {
    off: existsSync(join(root, '.claude', 'orchestrator-off')) || (!!process.env.CLAUDE_PROJECT_DIR && existsSync(join(process.env.CLAUDE_PROJECT_DIR, '.claude', 'orchestrator-off'))),
    home: homedir(), tmp: realpathSync.native(tmpdir()), // Windows may give the 8.3 form (C:\Users\ABCDEF~1\...), tool paths use the long one
    env: process.env, subCtx: subCtxFromInput, st: realSt(root),
    owners: (cwd) => { const of = (d: string) => { const r = new Set<string>(); for (const n of ['origin', 'dev']) { try { const u = execFileSync('git', ['-C', d, 'remote', 'get-url', n], { encoding: 'utf8', timeout: 5000, windowsHide: true, stdio: ['ignore', 'pipe', 'ignore'] }); const m = /github\.com[:/]([^/]+)\//.exec(u); if (m) r.add(m[1]); } catch { /* no such remote */ } } return [...r]; }; return { cwd: of(cwd), proj: of(root) }; },
    override: (l) => { try { const d = join(process.env.CLAUDE_PROJECT_DIR || root, 'probe-out'); mkdirSync(d, { recursive: true }); appendFileSync(join(d, 'hook-overrides.log'), l + '\n'); } catch { /* best effort */ } },
    userPrompt: (i) => { try { if (!i.transcript_path) return null; const f = i.transcript_path, len = statSync(f).size, st = Math.max(0, len - 512 * 1024), fd = openSync(f, 'r'); try { const b = Buffer.alloc(len - st); readSync(fd, b, 0, b.length, st); const ls = b.toString('utf8').split('\n'); for (let k = ls.length - 1; k >= 0; k--) { if (!ls[k].includes('"user"')) continue; try { const e = JSON.parse(ls[k]); if (e.type !== 'user' || e.isSidechain) continue; const c = e.message?.content; const txt = typeof c === 'string' ? c : Array.isArray(c) ? c.filter((x: any) => x?.type === 'text').map((x: any) => x.text).join(' ') : ''; if (txt) return txt; } catch { /* partial line */ } } } finally { closeSync(fd); } return null; } catch { return null; } },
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
  const mk = (over: Partial<Ctx> = {}): Ctx => { let n = 0; return { subCtx: () => null, off: false, home: H, tmp: TMP, env: {}, now: () => new Date('2026-12-13T04:00:00Z'), lines: () => 50, bump: () => ++n, ...over }; };
  // allowlist: [command, expected]
  const sh: [string, boolean][] = [
    ['git status', true], ['git -C C:/x/y status', true], ['git log --oneline -5', true], ['git show abc123', true], ['git diff --stat', true],
    ['git diff', false], ['git branch', true], ['git branch -a', true], ['git branch newfeature', false], ['git branch -D x', false],
    ['git worktree list', true], ['git worktree add a b', false], ['git merge-base a b', true], ['git commit -m x', false], ['git push', false],
    ['git status && rm -rf x', false], ['git status; ls', false], ['git log | head -5', true], ['git log | tee x', false], ['git status > out.txt', false],
    ['git log $(rm x)', false], ['git log `id`', false],
    ['node tools/harness/triage-diff.ts a b', true], ['node tools/harness/verdict.ts q', true], ['node tools/harness/status.ts', true], ['node tools/harness/open-items.ts', true],
    ['node tools/harness/chain.ts status x', true], ['node tools/harness/chain.ts stop x', false], ['node tools/harness/chain.ts start x q', true],
    ['node tools/harness/track.ts status', true], ['node tools/harness/track.ts stop', false], ['node tools/harness/verdict.ts q --apply', false],
    ['node tools/harness/cleanup.ts worktrees --apply', false], ['node tools/selftest-all.ts', false], ['node x.ts', false],
    ['df', true], ['df -h', true], ['tasklist', true], ['date', true], ['ls', true], ['ls -la docs', true], ['ls -R /', false], ['ls -lR', false], ['dir -Recurse', false],
    ['msbuild x.sln', false], ['meson compile', false], ['ninja', false], ['dotnet build', false], ['cmake --build .', false],
    ['rm -rf x', false], ['Remove-Item -Recurse x', false], ['find / -name x', false],
    ['cat docs/handoff-1210.md', true], ['cat docs/handoff/a.md', true], ['head -n 20 docs/data/results/2026-12-05-x.md', true], ['tail -50 probe-out/queue/a.out', true],
    ['cat probe-out/queue/a.md', true], ['cat probe-out/queue/a.json', false], ['cat docs/index.md', false], ['cat src/a.cpp', false], ['cat docs/handoff/../../x.md', false],
    ['grep -n FAIL probe-out/queue/a.out', true], ['grep -rn foo docs/data/results', true], ['grep -n foo docs/index.md', false], ['grep foo', false],
    ['grep -e foo docs/handoff-1.md', true], ['cat C:\\x\\docs\\handoff-2.md', true], ['cat ~/.claude/projects/p/memory/MEMORY.md', true], ['cat $HOME/.claude/projects/p/memory/a.md', true],
    ['cat STATUS.md', true], ['cat C:/r/STATUS.md', true], ['head -n 40 STATUS.md', true], ['cat ../STATUS.md', false], ['cat docs/STATUS.md.bak', false],
    ['cat ~/.claude/settings.json', false], ['cat docs/handoff-1.md | grep x', true], ['cat docs/handoff-1.md | grep x y.txt', false], ['cat docs/handoff-1.md | xargs rm', false],
    ['grep "a;b" docs/handoff-1.md', true], ['grep "$(x)" docs/handoff-1.md', false], ["grep '$(x)' docs/handoff-1.md", true],
    ['Get-Content docs/handoff-1.md -Tail 20', true], ['Get-Content src/a.cpp', false], ['Select-String -Path docs/index.md -Pattern x', false], ['Get-Date', true],
    ['wc -l docs/index.md', true], ['wc', true], ['wc -l a | head', true], ['wc -l a; ls', false], ['du -sh docs', true], ['du -sm C:/x/y', true], ['du -sh a b', false], ['du -sh', false], ['du -a docs', false], ['du -sh a && ls', false],
    ['git rev-parse HEAD', true], ['git -C x rev-parse --show-toplevel', true], ['git ls-remote dev', true], ['git merge-base --is-ancestor a b', true], ['git for-each-ref refs/heads', true], ['git rev-parse HEAD && ls', false], ['git config x y', false],
    ['node tools/harness/cleanup.ts', true], ['node tools/harness/cleanup.ts worktrees', true], ['node tools/harness/cleanup.ts --apply', false], ['node tools/harness/cleanup.ts worktrees --apply', false], ['git status 2>&1', true], ['', false], ['git status |', false], ['echo "unterminated', false],
    // EA orchestrator (2026-12-13): chain start, logs, task output, usage, PR comments, watcher
    ["TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe TS3_REF_DIR='C:\\x y\\assemblies-ea169' node tools/harness/chain.ts start n .claude/worktrees/w:tools/harness/queues/q.json | tail -2", true],
    ["cd C:/r/sims-3-modernization; export TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe TS3_REF_DIR='C:\\r'; node tools/harness/chain.ts start n w:q.json 2>&1 | tail -1", true],
    ['cd "C:/r/sims-3-modernization/.claude/worktrees/w" && TS3_REPO=C:/r timeout 60 node tools/harness/verdict.ts q 2>&1 | cut -c1-900 | tail -20', true],
    ['cd .claude/worktrees/w && git status', true], ['cd C:/Temp/claude/s/1/scratchpad && node tools/harness/status.ts', false], ['cd C:/r/sims-3-modernization/../x && git status', false],
    ['cd C:/r/sims-3-modernization && msbuild x.sln', false], ['cd C:/r/sims-3-modernization && git status && rm x', false], ['cd C:/r/sims-3-modernization', false],
    ['TS3_LAUNCH=ea git status', false], ['TS3_LAUNCH=ea msbuild x.sln', false], ['PATH=C:/x node tools/harness/chain.ts start n q', false], ['NODE_OPTIONS=x node tools/harness/status.ts', false],
    ['node tools/harness/chain.ts start n C:/Users/x/AppData/Local/Temp/claude/s/1/scratchpad/w:q.json', false], ['node tools/harness/chain.ts resume n', false], ['node tools/harness/queue.ts q.json', false],
    ['timeout 60 node tools/harness/chain.ts status n', true], ['timeout 60 node tools/selftest-all.ts', false], ['timeout 60 cmake --build .', false],
    ['tail -n 14 probe-out/queue/chain-a.log', true], ['tail -2 C:/r/sims-3-modernization/.claude/worktrees/w/probe-out/queue/chain-a.log | cut -c1-260', true], ['grep -nE "FAIL|== " probe-out/queue/chain-a.log | tail -4', true],
    ['cat probe-out/queue/chain-a.log', false], ['tail -f probe-out/queue/chain-a.log', false], ['tail -5 crash-reports/a.log', false], ['grep -rn foo src', false], ['sed -n 1,9p probe-out/queue/a.log', false],
    ['cut -c1-260 C:/Users/Default/AppData/Local/Temp/claude/07c1/d581/tasks/bu4.output | tail -4', true], ['tail -20 /c/Users/Default/AppData/Local/Temp/claude/07c1/d581/tasks/bu4.output', true], ['cut -c1-9 src/a.cpp', false],
    ['cut -c1-110 ~/.claude/usage-latest.json', true], ['cat ~/.claude/usage-latest.json', true], ['cat ~/.claude/.credentials.json', false],
    ['bash C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/watch-alienware.sh "$(date -u +%Y-%m-%dT%H:%M:%SZ)"', true], ['bash C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/watch-alienware.sh 2026-12-13T12:00:00Z', true],
    ['bash C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/other.sh', false], ['bash C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/watch-alienware.sh "$(rm x)"', false],
    ['bash C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/watch-alienware.sh; rm x', false],
    [`GH_TOKEN="$PERSONAL_GITHUB_TOKEN" timeout 30 gh api "repos/rodneypantonial/sims3-modernization-dev/issues/3/comments?since=2026-12-13T12:34:55Z&per_page=50" --jq '.[] | select(.body|startswith("## EA")|not) | .id, .body'`, true],
    ['GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh api repos/rodneypantonial/sims3-modernization-dev/issues/comments/7662831122 --jq .body | head -40', true],
    ['GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh api repos/rodneypantonial/sims3-modernization-dev/issues/3/comments -F body=@C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/pr3.md --jq .html_url', true],
    [`GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh api -X POST repos/rodneypantonial/sims3-modernization-dev/issues/3/comments -f body='## EA: it costs $5; use \`x\`'`, true],
    ['GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh api repos/rodneypantonial/sims3-modernization/issues/1084/comments -f body="thanks"', true],
    ['gh api repos/rodneypantonial/sims3-modernization-dev/issues/3/comments -f body="$PERSONAL_GITHUB_TOKEN"', false], ['gh api repos/rodneypantonial/sims3-modernization-dev/issues/3/comments -F body=@C:/Users/Default/.claude/.credentials.json', false],
    ['gh api repos/rodneypantonial/sims3-modernization-dev/issues/3/comments -F body=@C:/T/claude/s/1/scratchpad/../../x', false], ['gh api repos/rodneypantonial/sims3-modernization-dev/issues/4/comments -f body=x', false],
    ['gh api -X DELETE repos/rodneypantonial/sims3-modernization-dev/issues/comments/1', false], ['gh api -X PATCH repos/rodneypantonial/sims3-modernization/pulls/1 -f state=closed', false], ['gh api -X POST repos/rodneypantonial/sims3-modernization/pulls/1/merge', false],
    ['gh api repos/rodneypantonial/sims3-modernization/issues -f body=x', false], ['gh api repos/other/repo/issues/3/comments', false], ['gh api graphql -f body=x', false], ['gh api user', false], ['gh pr merge 3', false],
    ['GH_TOKEN=abc gh api repos/rodneypantonial/sims3-modernization/issues/3', false], ['GH_TOKEN="$PERSONAL_GITHUB_TOKEN" git status', false], ['GH_TOKEN="$PERSONAL_GITHUB_TOKEN" env', false],
    // comment-only posts (Rodney 2026-12-18)
    ['GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh pr comment 12 --repo rodneypantonial/sims3-modernization --body-file C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/b.md', true],
    ['gh issue comment 5 --body-file C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/b.md', true], ['gh pr comment 5 --body "thanks, fixed"', true],
    ['GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh api -X PATCH repos/rodneypantonial/other-repo/issues/comments/99 -F body=@C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/b.md', true],
    ['GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh api repos/rodneypantonial/other-repo/issues/7/comments -f body=hi', true],
    ['gh pr comment 5 --body-file C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/b.md && rm x', false], ['gh pr comment 5 --body "x"; rm x', false],
    ['gh pr comment 5 --body "x" || rm x', false], ['gh pr comment 5 --body "x" | tee y', false], ['gh pr comment 5 --body "x" `id`', false], ['gh pr comment 5 --body "$(id)"', false],
    ['gh pr comment 5 --body "$PERSONAL_GITHUB_TOKEN"', false], ['gh pr comment 5 --body "x"\nrm y', false], ['gh pr comment 5 --body x > o.txt', false],
    ['gh pr comment 5 --body-file C:/Users/Default/.claude/.credentials.json', false], ['gh pr comment 5 --body-file C:/T/claude/s/1/scratchpad/../../x', false],
    ['gh pr comment 5 --repo other-org/x --body x', false], ['gh pr comment 5', false], ['gh pr comment x --body y', false], ['gh pr comment 5 --body x --web', false],
    ['gh pr merge 5 --body x', false], ['gh pr close 5 --comment x', false], ['gh issue comment 5 --body x --edit-last', false],
    ['gh api -X DELETE repos/rodneypantonial/other-repo/issues/comments/9 -f body=x', false], ['gh api -X PATCH repos/rodneypantonial/other-repo/issues/7/comments -f body=x', false],
    ['gh api -X POST repos/rodneypantonial/other-repo/issues/comments/9 -f body=x', false], ['gh api repos/other/repo/issues/7/comments -f body=x', false],
    ['gh api repos/rodneypantonial/other-repo/issues/7/comments -f body=x -f state=closed', false], ['gh api repos/rodneypantonial/other-repo/issues/7/comments', false],
    ['gh api repos/rodneypantonial/other-repo/issues/7/comments -F body=@C:/Users/Default/.claude/.credentials.json', false],
    ['gh pr comment 5 --repo rodneypantonial/sims3-modernization-dev --body x', false],
    ['git log \\" ; rm x ; \\"', false], ['ilspycmd x.dll', false], ['git grep -n foo', false], ['git commit -m x && git push', false],
  ];
  for (const [c, want] of sh) t(`shellOk(${JSON.stringify(c)}) = ${want}`, shellOk(c) === want);
  // write paths
  const wr: [string, boolean][] = [
    ['C:/Users/Default/.claude/projects/p/memory/a.md', true], ['C:\\Users\\Default\\.claude\\projects\\p\\memory\\x\\b.md', true], ['C:/Users/Default/.claude/projects/p/other/a.md', false],
    ['C:/Users/Default/.claude/settings.json', false], ['C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/a.txt', true], ['C:/Users/Default/AppData/Local/Temp/other/a.txt', false],
    ['C:/Users/Default/AppData/Local/Temp/claude/s/1/notscratch/a.txt', false], ['C:/Users/Default/repo/docs/a.md', false], ['C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/../../a.txt', false], ['', false],
  ];
  for (const [p, want] of wr) t(`writePathOk(${p}) = ${want}`, writePathOk(p, mk()) === want);
  const st: [string, boolean][] = [
    ['C:/r/STATUS.md', true], ['C:\\r\\STATUS.md', true], ['STATUS.md', true], ['C:/r/.claude/worktrees/w/STATUS.md', false], ['C:/r/docs/STATUS.md', false],
    ['C:/r/tools/STATUS.md', false], ['C:/r/STATUS.md.bak', false], ['C:/r/MYSTATUS.md', false], ['C:/r/../x/STATUS.md', false], ['', false],
  ];
  for (const [p, want] of st) t(`statusPathOk(${p}) = ${want}`, statusPathOk(p) === want);
  // main chains, git diff cap, doc commit (Rodney 2026-12-20): chainOk = shellOk or 2-4 allowed parts joined by unquoted && or ;
  const SPF = 'C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/m.txt', R = 'C:/r/sims-3-modernization';
  const ch: [string, boolean][] = [
    ['git status && git log --oneline -3', true], ['git status; ls', true], ['cd C:/r/sims-3-modernization && git status && git diff --stat', true], ['cd .claude/worktrees/w && git status; git log -1', true],
    ['cd C:/ts3wt/guard-small-jobs-1220 && git status && ls', true], ['git status && git status && git status && git status', true], ['git status && git status && git status && git status && git status', false],
    ['git status && rm -rf x', false], ['git status; node tools/x.ts', false], ['git status & ls', false], ['git status || ls', false], ['git status && ls > o.txt', false], ['git status && ls `id`', false],
    ['git status && ls $(id)', false], ['git status &&\nls', false], ['git status && ', false], ['cd C:/x && git status && ls', false], ['git status && cd C:/r/sims-3-modernization && ls', false],
    ['git status && grep "a&&b;c" docs/handoff-1.md', true], ['git status && grep "a&&b" docs/index.md', false], ['git status && echo "x', false], ['git status && git log \\" ; rm x', false],
    ['git status && node tools/harness/chain.ts start n w:q.json', false], ['node tools/harness/chain.ts start n w:q.json && git status', false], ['node tools/harness/chain.ts start n w:q.json', true],
    ['git status && gh api repos/rodneypantonial/sims3-modernization-dev/issues/3/comments -f body=x', false], ['git status && gh pr comment 5 --body x', false], ['git status && gh api repos/rodneypantonial/sims3-modernization-dev/issues/3', true],
    // git diff: capped by head/tail <= 200 or a stat-style flag
    ['git diff | head -200', true], ['git diff | head -n 50', true], ['git diff a..b -- docs | tail -20', true], ['git diff | head -500', false], ['git diff | head', false], ['git diff | tail -n +5', false], ['git diff', false],
    ['git diff | grep x', false], ['git diff --stat', true], ['git diff --name-only a..b', true], ['git diff --name-status', true], ['git diff HEAD --shortstat', true], ['git -C C:/r diff | head -50', true],
    ['git diff --output=x.txt --stat', false], ['git diff --output x | head -5', false], ['git diff --ext-diff | head -5', false], ['git diff --textconv | head -5', false], ['git log --ext-diff | head -5', false],
    ['git show --textconv HEAD | head -5', false], ['git diff --no-index a b | head -5', false], ['git diff | head -50 && git diff | head -500', false],
    // commit of doc files
    [`git commit -F ${SPF} -- ${R}/AGENTS.md CLAUDE.md docs/a/b.md .claude/skills/x/SKILL.md .claude/agents/ti.md`, true], [`cd ${R} && git commit -F ${SPF} -- docs/x.md && git status`, true], [`git -C C:/ts3wt/w commit -F ${SPF} -- PLAN.md`, true],
    [`git commit -F ${SPF} -- docs/x.ts`, false], [`git commit -F ${SPF} -- tools/a.md`, false], [`git commit -F ${SPF} -- docs/data/a.md`, false], [`git commit -F ${SPF} -- .claude/settings.json`, false], [`git commit -F ${SPF} -- .claude/hooks/a.md`, false],
    [`git commit -F ${SPF} -- docs/../x.md`, false], [`git commit -F ${SPF} -- docs/*.md`, false], [`git commit -F ${SPF}`, false], [`git commit -F ${SPF} --`, false], [`git commit -F ${SPF} docs/x.md`, false],
    [`git commit --amend -F ${SPF} -- docs/x.md`, false], [`git commit -a -F ${SPF} -- docs/x.md`, false], [`git commit -F ${SPF} --no-verify -- docs/x.md`, false], [`git commit -m x -- docs/x.md`, false],
    ['git commit -F C:/r/msg.txt -- docs/x.md', false], [`git commit -F C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/../../m.txt -- docs/x.md`, false], [`git commit -F ${SPF} -- :(glob)docs/x.md`, false],
  ];
  for (const [c, want] of ch) t(`chainOk(${JSON.stringify(c)}) = ${want}`, chainOk(c) === want);
  const ed: [string, boolean][] = [
    ['C:/r/sims-3-modernization/CLAUDE.md', true], ['C:\\ts3wt\\w\\AGENTS.md', true], ['C:/r/sims-3-modernization/.claude/worktrees/w/PLAN.md', true], ['C:/ts3wt/w/CONTRIBUTING.md', true], ['C:/ts3wt/w/docs/a/b.md', true],
    ['C:/ts3wt/w/.claude/skills/handoff/SKILL.md', true], ['C:/ts3wt/w/.claude/agents/ti-chain.md', true],
    ['C:/ts3wt/w/.claude/settings.local.json', false], ['C:/ts3wt/w/.claude/settings.json', false], ['C:/ts3wt/w/.claude/hooks/orchestrator-guard.ts', false], ['C:/ts3wt/w/docs/../x.ts', false],
    ['C:/ts3wt/w/docs/../CLAUDE.md', false], ['C:/ts3wt/w/docs/x.ts', false], ['C:/ts3wt/w/docs/data/a.md', false], ['C:/ts3wt/w/docs/DATA/a.md', false], ['C:/ts3wt/w/tools/a.md', false], ['C:/ts3wt/w/README.md', false],
    ['C:/ts3wt/w/.claude/skills/x/a.json', false], ['C:/ts3wt/w/.claude/agents/sub/a.md', false], ['C:/Users/Default/repo/docs/a.md', false], ['C:/r/other/CLAUDE.md', false], ['', false],
  ];
  for (const [p, want] of ed) t(`docPathOk(${p}) = ${want}`, docPathOk(p) === want);
  // full input cases
  const main = (tool_name: string, tool_input: any, extra: Partial<Input> = {}): Input => ({ session_id: 's', prompt_id: 'p1', tool_name, tool_input, ...extra });
  t('main build denied', !decide(main('Bash', { command: 'msbuild x.sln' }), mk()).allow);
  t('main PowerShell build denied', !decide(main('PowerShell', { command: 'dotnet build' }), mk()).allow);
  t('subagent build allowed', decide(main('Bash', { command: 'msbuild x.sln' }, { agent_id: 'a1', agent_type: 'general-purpose' }), mk()).allow);
  t('env fallback allowed', decide(main('Bash', { command: 'msbuild x.sln' }), mk({ env: { ORCHESTRATOR_GUARD_SUBAGENT: '1' } })).allow);
  t('main git status allowed', decide(main('Bash', { command: 'git status' }), mk()).allow);
  t('main memory write allowed', decide(main('Write', { file_path: 'C:/Users/Default/.claude/projects/p/memory/a.md' }), mk()).allow);
  t('main repo edit denied', !decide(main('Edit', { file_path: 'C:/Users/Default/repo/docs/a.md' }), mk()).allow);
  const ask = (p: string | null) => mk({ userPrompt: () => p });
  t('main STATUS.md write allowed when Rodney asks', decide(main('Write', { file_path: 'C:/Users/Default/repo/STATUS.md', content: 'x' }), ask('please write the handoff')).allow);
  t('main STATUS.md edit allowed on auto-clear / status / /ac', ['run /auto-clear now', 'update STATUS.md', '/ac', 'status please'].every((p) => decide(main('Edit', { file_path: 'C:\\Users\\Default\\repo\\STATUS.md', new_string: 'y' }), ask(p)).allow));
  t('main STATUS.md write refused on an unrelated prompt', (() => { const v = decide(main('Write', { file_path: 'C:/Users/Default/repo/STATUS.md', content: 'x' }), ask('fix the build')) as any; return !v.allow && /Ask Rodney/.test(v.reason); })());
  t('main STATUS.md refused when the prompt is unknown', !decide(main('Write', { file_path: 'C:/Users/Default/repo/STATUS.md', content: 'x' }), ask(null)).allow && !decide(main('Edit', { file_path: 'C:/Users/Default/repo/STATUS.md', new_string: 'x' }), mk()).allow);
  t('main STATUS.md: 12 KB ok, over 12 KB refused even when asked', decide(main('Write', { file_path: 'C:/r/STATUS.md', content: 'x'.repeat(STATUS_MAX) }), ask('handoff')).allow && !decide(main('Write', { file_path: 'C:/r/STATUS.md', content: 'x'.repeat(STATUS_MAX + 1) }), ask('handoff')).allow);
  t('STATUS guard: sub-agent edits and other files unaffected', statusVerdict({ tool_input: { file_path: 'C:/r/docs/a.md', content: 'x' } }, ask(null)) === null && decide(main('Write', { file_path: 'C:/Users/Default/.claude/projects/p/memory/a.md' }), ask(null)).allow);
  { // the questions file of a terminal: the verdicts themselves are tested in questions.ts
    const p = 'C:/r/.claude/questions/1-1.json', q = (v: string | null) => mk({ questions: () => v }), w = main('Write', { file_path: p, content: '[]' });
    t('own questions file: written', decide(w, q('')).allow);
    t('questions file refused with its reason', (() => { const v = decide(w, q('questions: x')) as any; return !v.allow && v.reason === 'questions: x'; })());
    t('a sub-agent is refused too', !decide({ ...w, agent_id: 'a' }, q('questions: x')).allow);
    t('without a verdict the old rules hold', !decide(w, q(null)).allow && !decide(w, mk()).allow && !decide(main('Write', { file_path: 'C:/r/.claude/settings.json', content: 'x' }), q(null)).allow);
  }
  t('main docs/STATUS.md edit denied', !decide(main('Edit', { file_path: 'C:/Users/Default/repo/docs/STATUS.md' }), mk()).allow);
  const edit = (tool: string, file_path: string, new_string = 'x') => main(tool, { file_path, new_string, old_string: 'y' });
  t('main Edit doc allowed', decide(edit('Edit', 'C:/ts3wt/w/docs/a.md'), mk()).allow);
  t('main Edit doc: 4000 chars allowed, 4001 denied', decide(edit('Edit', 'C:/ts3wt/w/docs/a.md', 'x'.repeat(4000)), mk()).allow && !decide(edit('Edit', 'C:/ts3wt/w/docs/a.md', 'x'.repeat(4001)), mk()).allow);
  t('main Write doc denied', !decide(edit('Write', 'C:/ts3wt/w/docs/a.md'), mk()).allow);
  t('main NotebookEdit doc denied', !decide(main('NotebookEdit', { notebook_path: 'C:/ts3wt/w/docs/a.md' }), mk()).allow);
  t('main Edit settings.local.json denied', !decide(edit('Edit', 'C:/ts3wt/w/.claude/settings.local.json'), mk()).allow);
  t('main Edit hook denied', !decide(edit('Edit', 'C:/ts3wt/w/.claude/hooks/orchestrator-guard.ts'), mk()).allow);
  t('main Edit docs/../x.ts denied', !decide(edit('Edit', 'C:/ts3wt/w/docs/../x.ts'), mk()).allow);
  t('main chain allowed, bad chain denied', decide(main('Bash', { command: 'git status && git log -1' }), mk()).allow && !decide(main('Bash', { command: 'git status && rm -rf x' }), mk()).allow);
  t('main chain: public post alone keeps its note', /approved/.test((decide(main('Bash', { command: 'GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh api repos/rodneypantonial/sims3-modernization/issues/9/comments -f body=x' }), mk()) as any).note ?? ''));
  t('subagent: chain and doc edit rules do not apply (same verdict as before)', decide(main('Bash', { command: 'git status && make x' }, { agent_id: 'a1', agent_type: 'general-purpose' }), mk()).allow && decide(main('Edit', { file_path: 'C:/ts3wt/w/x.ts', new_string: 'x'.repeat(9000) }, { agent_id: 'a1', agent_type: 'general-purpose' }), mk()).allow);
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
  const at = (n: number, model = 'claude-opus-5-5') => mk({ subCtx: () => ({ n, model }) });
  const D = (i: Input, n: number, model?: string) => decide(i, at(n, model));
  const fable = 'claude-fable-5-2', build = sub('Bash', { command: 'msbuild x' });
  t('cap: Fable 300k silent', (() => { const v = D(build, 300_000, fable); return v.allow && !(v as any).note; })());
  t('cap: Fable 360k warns with 400k', /360k.*Hard cap 400k/.test((D(build, 360_000, fable) as any).note ?? ''));
  t('cap: Fable 359k silent', !(D(build, 359_999, fable) as any).note);
  t('cap: Fable 400k denied, commit allowed', !D(build, 400_000, fable).allow && D(sub('Bash', { command: 'git commit -m x' }), 400_000, fable).allow);
  for (const m of ['claude-opus-5-5', 'claude-sonnet-5-5', 'claude-haiku-5-5', '', '<synthetic>', 'not-claude-fable']) t(`cap: ${m || 'unknown model'} 149k ok, 150k denied`, D(build, 149_999, m).allow && !D(build, 150_000, m).allow);
  t('main: public post carries the approval note, dev post none', (() => { const g = (repo: string, n: number) => decide(main('Bash', { command: `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh api repos/rodneypantonial/${repo}/issues/${n}/comments -f body=x` }), mk()) as any; const a = g('sims3-modernization', 9), b = g('sims3-modernization-dev', 3); return a.allow && /approved/.test(a.note) && b.allow && !b.note; })());
  // Monitor: one exact shape (Rodney 12-17)
  const W = 'node tools/harness/watch.ts probe-out/ci/pr3-watch.log';
  for (const [c, want] of [
    [W, true], [W + ' --timeout 1790', true], [W + ' --match "PR3 .*lenovo|PR3-ERROR" --timeout 1790', true], [W + ' --match "x"', true],
    [W.replace('pr3-watch', 'other') + ' --timeout 5', false], [W + '.bak', false],
    [W + ' && rm x', false], [W + '; rm x', false], [W + ' | cat', false], [W + ' > x', false],
    [W + ' `id`', false], [W + ' --match "$(id)"', false], [W + ' --match "`id`"', false], [W + ' --match "a" && rm x', false],
    [W + ' --timeout 5 --timeout', false], [W + ' --until x', false],
    [W.replace('watch.ts', 'other.ts'), false], [W + '\nrm x', false],
    ['node tools/harness/watch.ts ../x/probe-out/ci/pr3-watch.log', false], ['cat probe-out/ci/pr3-watch.log', false], ['', false],
  ] as [string, boolean][]) t(`monitorOk(${c.replace(/\n/g, '\\n')}) = ${want}`, monitorOk(c) === want);
  t('main: Monitor allowed only for the pr3 shape', decide(main('Monitor', { command: W + ' --timeout 1790' }), mk()).allow && !decide(main('Monitor', { command: 'cat x' }), mk()).allow && !decide(main('Monitor', {}), mk()).allow);
  t('main: Agent, SendMessage, TaskStop allowed', ['Agent', 'SendMessage', 'TaskStop'].every((x) => decide(main(x, {}), mk()).allow));
  t('cap: 109k silent', (() => { const v = D(sub('Bash', { command: 'msbuild x' }), 109_999); return v.allow && !(v as any).note; })());
  t('cap: 149k allowed, warns', (() => { const v = D(sub('Bash', { command: 'msbuild x' }), 149_000); return v.allow && /149k/.test((v as any).note); })());
  t('cap: 150k denied', !D(sub('Bash', { command: 'msbuild x' }), 150_000).allow);
  t('cap: Fable 399k allowed', D(build, 399_000, fable).allow);
  t('cap: 130k warns', (() => { const v = D(sub('Bash', { command: 'msbuild x' }), 130_000); return v.allow && /130k/.test((v as any).note); })());
  t('cap: 210k build denied', !D(sub('Bash', { command: 'msbuild x' }), 210_000).allow);
  t('cap: 210k reason', /context cap reached/.test((D(sub('Bash', { command: 'ls' }), 210_000) as any).reason));
  t('cap: unknown ctx allowed', decide(sub('Bash', { command: 'msbuild x' }), mk()).allow);
  t('cap: main unaffected', decide(main('Bash', { command: 'git status' }), at(250_000)).allow);
  t('cap: off allows', decide(sub('Bash', { command: 'msbuild x' }), mk({ off: true, subCtx: () => ({ n: 250_000, model: '' }) })).allow);
  const capSh: [string, boolean][] = [
    ['git commit -m "msg" 2>&1 | tail -3', true], ['git status | head -20', true], ['git log --oneline | cat', false],
    ['git add -A && git commit -F - <<\'EOF\'\nmsg\nEOF', true], ['git commit -F - <<\'EOF\'\nmsg\nEOF\nrm -rf x', false],
    ['cd "C:\\w\\x y" && git add -A && git commit -F -', true], ['git -C "C:\\w\\x y" commit -m a', true],
    ['Set-Location "C:\\w\\x"; git add -A; git commit -m a', true], ['Set-Location -LiteralPath C:\\w; git status', true],
    ["$m = @'\nmsg; &\n'@\ngit commit -m $m", false], ["git commit -m @'\nmsg\n'@", true],
    ['git commit -m "a" ; echo ok', false], ['git add -A && curl x', false], ['git status & sleep 9', false],
    ['git add -A', true], ['git commit -m "x; y"', true], ['git status', true], ['git stash', true], ['git stash push -m wip', true], ['git -C C:/w/x stash list', true], ['git stash drop', false], ['git stash clear', false], ['git stash pop', false], ['git diff', true], ['git log --oneline -3', true], ['git -C C:/x add .', true],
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
  t('cap: memory handoff write allowed', D(sub('Write', { file_path: 'C:/Users/Default/.claude/projects/p/memory/handoff-1217.md' }), 210_000).allow);
  t('cap: memory handoff traversal denied', !D(sub('Write', { file_path: 'C:/Users/Default/.claude/projects/p/memory/../x/handoff.md' }), 210_000).allow);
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
  // main session cap (no agent_id): warn 120k, Agent/SendMessage denied at 180k
  const MDAY = () => new Date('2026-12-13T04:00:00Z'); // 12:00 PHT, fixed so these cases never flip after 23:00
  const M = (tool: string, n: number, now: () => Date = MDAY) => decide(main(tool, {}), mk({ now, subCtx: () => ({ n, model: 'claude-opus-5-5' }) }));
  t('main cap: 119k Agent allowed quiet', (() => { const v = M('Agent', 119_999) as any; return v.allow && !v.note; })());
  t('main cap: 120k warns', (() => { const v = decide(main('Bash', { command: 'git status' }), mk({ subCtx: () => ({ n: 120_000, model: '' }) })) as any; return v.allow && /120k/.test(v.note); })());
  t('main cap: 179k Agent allowed', M('Agent', 179_999).allow);
  t('main cap: 180k Agent and SendMessage denied', !M('Agent', 180_000).allow && !M('SendMessage', 180_000).allow && /STATUS\.md/.test((M('Agent', 180_000) as any).reason));
  t('main cap: 180k TaskStop and git allowed', M('TaskStop', 180_000).allow && decide(main('Bash', { command: 'git status' }), mk({ now: MDAY, subCtx: () => ({ n: 180_000, model: '' }) })).allow);
  // night window 21:00-08:00 PHT (UTC+8) lifts the main cap; 20:59 and 08:00 are day
  const atZ = (utc: string) => () => new Date(`2026-12-13T${utc}Z`);
  t('main night: 180k Agent/SendMessage denied at 20:59 PHT', !M('Agent', 180_000, atZ('12:59:00')).allow && !M('SendMessage', 180_000, atZ('12:59:00')).allow);
  for (const u of ['13:00:00', '16:00:00', '23:59:00', '23:59:59']) t(`main night: 180k Agent/SendMessage allowed with note at ${u}Z`, ['Agent', 'SendMessage'].every((x) => { const v = M(x, 180_000, atZ(u)) as any; return v.allow && /STATUS\.md/.test(v.note) && /08:00 PHT/.test(v.note); }));
  t('main night: 07:59 PHT allowed, 08:00 PHT denied', M('Agent', 180_000, atZ('23:59:00')).allow && !M('Agent', 180_000, atZ('00:00:00')).allow);
  t('main night: 179k Agent quiet', (() => { const v = M('Agent', 179_999, atZ('16:00:00')) as any; return v.allow && /120k|180k/.test(v.note ?? '180k') && !/still allowed/.test(v.note ?? ''); })());
  t('main night: other main rules still deny', !decide(main('Bash', { command: 'msbuild x.sln' }), mk({ now: atZ('16:00:00'), subCtx: () => ({ n: 180_000, model: '' }) })).allow && !decide(main('Edit', { file_path: 'C:/Users/Default/repo/docs/a.md' }), mk({ now: atZ('16:00:00') })).allow);
  const atD = (iso: string) => () => new Date(iso);
  t('main night: clock error keeps the day rule', !decide(main('Agent', {}), mk({ now: () => { throw new Error('boom'); }, subCtx: () => ({ n: 180_000, model: '' }) })).allow);
  t('main night: sub-agent over cap stays denied', !decide(main('Bash', { command: 'msbuild x.sln' }, { agent_id: 'a1', agent_type: 'general-purpose' }), mk({ now: atZ('16:00:00'), subCtx: () => ({ n: 150_000, model: 'claude-opus-5-5' }) })).allow);
  // fake transcripts: tail parse, partial first line, big lines, missing file
  const td = join(tmpdir(), 'og-selfcheck-' + process.pid); mkdirSync(join(td, 'sess', 'subagents'), { recursive: true });
  const line = (u: any, role = 'assistant', model?: string) => JSON.stringify({ message: { role, model, usage: u } });
  const tr = (n: number, pad = 0, model?: string) => { // cache_read carries the bulk
    const f = join(td, 'sess', 'subagents', `agent-t${n}.jsonl`);
    writeFileSync(f, [line({ input_tokens: 1, cache_read_input_tokens: 5 }), 'x'.repeat(pad), line({ input_tokens: 2, cache_read_input_tokens: n - 3 - 100, cache_creation_input_tokens: 1, output_tokens: 100 }, 'assistant', model), JSON.stringify({ type: 'user', message: { role: 'user', content: 'r' } })].join('\n') + '\n');
    return { transcript_path: join(td, 'sess.jsonl'), agent_id: 't' + n };
  };
  for (const n of [109_000, 185_000, 210_000]) t(`transcript ${n} measured`, subCtxFromInput({ ...tr(n) })?.n === n);
  t('transcript model read; none = empty', subCtxFromInput(tr(300_000, 0, fable))?.model === fable && subCtxFromInput(tr(300_000))?.model === '');
  t('transcript big padding (>64k) measured', subCtxFromInput({ ...tr(185_001, 100_000) })?.n === 185_001);
  const j = (n: number, tool: string, ti: any) => decide({ ...tr(n), session_id: 's', agent_type: 'x', tool_name: tool, tool_input: ti }, { ...mk(), subCtx: subCtxFromInput });
  t('json 109k allowed quiet', (() => { const v = j(109_000, 'Bash', { command: 'msbuild' }); return v.allow && !(v as any).note; })());
  t('json 130k warns', (() => { const v = j(130_000, 'Bash', { command: 'msbuild' }); return v.allow && !!(v as any).note; })());
  t('json 210k denies build, allows commit', !j(210_000, 'Bash', { command: 'msbuild' }).allow && j(210_000, 'Bash', { command: 'git commit -m x' }).allow);
  t('missing transcript fails open', decide({ transcript_path: join(td, 'nope.jsonl'), agent_id: 'q', tool_name: 'Bash', tool_input: { command: 'msbuild' } }, { ...mk(), subCtx: subCtxFromInput }).allow);
  t('perf < 20 ms/call', (() => { const i = tr(185_000, 100_000); const a = performance.now(); for (let k = 0; k < 20; k++) subCtxFromInput(i); return (performance.now() - a) / 20 < 20; })());
  // real counter resets per prompt_id
  const rc = realCtx(); const sid = 'selfcheck-' + process.pid;
  t('realCtx tmp is the long path', process.platform !== 'win32' || (!/~\d/.test(rc.tmp) && writePathOk(join(rc.tmp, 'claude', 's', '1', 'scratchpad', 'a.txt'), rc)));
  t('bump counts', rc.bump(sid, 'a') === 1 && rc.bump(sid, 'a') === 2 && rc.bump(sid, 'b') === 1);
  // hygiene table: [command, expected id or null] (regexCases, one or more positives and negatives per row)
  const hy: [string, string | null][] = [
    ['export GIT_DIR=C:/r/.git GIT_WORK_TREE=C:/tmp/x; node tools/hh-lint.ts --self-test', 'git-env'], ['GIT_DIR=/r/.git git status', 'git-env'],
    ['cd x && GIT_WORK_TREE="C:/t" git add -A', 'git-env'], ['env GIT_DIR=x git log', 'git-env'], ['A=1 GIT_DIR=x git log', 'git-env'],
    ['$env:GIT_DIR = "C:/r/.git"; git status', 'git-env'], ["$env:GIT_WORK_TREE='x'", 'git-env'],
    ['grep -rn GIT_DIR= tools', null], ['rg "export GIT_DIR=" docs', null], ['git commit -m "do not export GIT_DIR=x; GIT_WORK_TREE=y"', null],
    ['echo $GIT_DIR; unset GIT_DIR GIT_WORK_TREE', null], ['$env:GIT_DIR = $null', null], ['GIT_INDEX_FILE=/tmp/i git write-tree', null], ['git -C x status', null],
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
    ['sleep 61', 'sleep-long'], ['waitfor /t 120 sig', 'sleep-cmd'], ['waitfor sig /t 300', 'sleep-cmd'], ['cmd /c timeout /t 120', 'sleep-cmd'], ['timeout /t -1', 'sleep-cmd'], ['timeout /nobreak /t 90', 'sleep-cmd'], ['timeout /t 30', null], ['waitfor /t 60 sig', null], ['node tools/harness/waitfor.ts file x --timeout 5m', null], ['sleep 300', 'sleep-long'], ['sleep 2m', 'sleep-long'], ['Start-Sleep -Seconds 120', 'sleep-long'], ['Start-Sleep 90', 'sleep-long'],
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
    ['bash -c "nohup bash probe-out/queue/chain-x.sh"', 'launcher-cmdline'],
    ['git merge -X theirs feat', 'merge-side'], ['git merge -Xours feat', 'merge-side'], ['git checkout --ours', 'merge-side'], ['git checkout --theirs && git add -A', 'merge-side'], ['git config rerere.enabled true', 'merge-side'], ['git -C C:/r/.claude/worktrees/x checkout --ours -- a.txt', null], ['git merge feat', 'harness-merge-live'], ['git config rerere.enabled false', null],
    ['git worktree remove C:/ts3wt/x', 'worktree-delete'], ['rm -rf C:/ts3wt/x', 'worktree-delete'], ['rm -rf .claude/worktrees/x', 'worktree-delete'], ['Remove-Item -Recurse -Force C:\\ts3wt\\x', 'worktree-delete'], ['git worktree add C:/ts3wt/x', 'worktree-add-gate'], ['gh pr merge 5', 'pr-merge-gate'], ['gh pr create --title x', 'pr-body'], ['pkill node', 'name-kill-live'], ['node tools/harness/hold.ts off', 'hold-off-rodney'], ['node tools/harness/hold.ts off', 'hold-off'], ['cp x TS3W.exe', 'ts3w-no-orig'], ['rm -rf build/out', null], ['node tools/worktree-clean.ts C:/ts3wt/x --yes', null],
    ['gh run watch 123', 'ci-watch'], ['gh pr checks 5 --watch', 'ci-watch'], ['gh pr checks 5', null], ['gh run view 123', null], ['bash -c "echo hi"', null], ['bash probe-out/queue/chain-x.sh', null],
    ['git checkout master', 'main-checkout-switch'], ['git switch -c x', 'main-checkout-switch'], ['git reset --hard HEAD~1', 'main-checkout-switch'],
    ['git checkout -- file.txt', null], ['git -C C:/r/.claude/worktrees/x checkout master', null], ['git status', null], ['git checkout -b y', 'main-checkout-switch'],
  ];
  for (const [c, want] of hy) { const ids = hygieneHits(c).map((h) => h.id); t(`hygiene(${JSON.stringify(c)}) = ${want}`, want === null ? ids.length === 0 : ids.includes(want)); }
  t('hygiene table: every id has a positive case', HYGIENE.every((h) => hy.some(([, w]) => w === h.id)));
  t('hygiene table: unique ids', new Set(HYGIENE.map((h) => h.id)).size === HYGIENE.length);
  const subB = (command: string, n: number | null = null) => decide({ session_id: 's', agent_id: 'a', agent_type: 'x', tool_name: 'Bash', tool_input: { command } }, mk({ subCtx: () => n === null ? null : { n, model: '' } }));
  t('hygiene: refuse row denies subagent', !subB('tail -f x.log').allow && /watch\.ts/.test((subB('tail -f x.log') as any).reason));
  t('hygiene: warn row allows with note', (() => { const v = subB('taskkill /F /IM x.exe') as any; return v.allow && /own PIDs/.test(v.note); })());
  t('hygiene: warn + context note joined', (() => { const v = subB('taskkill /F /IM x.exe', 130_000) as any; return v.allow && /own PIDs/.test(v.note) && /finish now/.test(v.note); })());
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
  // delete guard: [command, refused by day (12:00 PHT), refused by night (00:00 PHT)]
  const DAY = new Date('2026-12-13T04:00:00Z'), NIGHT = new Date('2026-12-13T16:00:00Z');
  const SP = 'C:/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad';
  const dl: [string, boolean, boolean][] = [
    // the exact incident command, and the verification command
    ['cd C:/r/.claude/worktrees/w && node tools/x.ts > ../../../../scratch_dry.txt; echo done; rm -f ../../../../scratch_dry.txt', true, true],
    ['cd . && rm -f ../does-not-exist-hooktest.txt', true, true],
    // 1: unresolvable
    ['cd w && rm -f x.txt', true, true], ['pushd w; rm x', true, true], ['Set-Location w; Remove-Item x', true, true], ['rm -f ../x', true, true], ['rm -f a/../x', true, true],
    ['rm -f $TMP/x', true, true], ['rm "$(pwd)/x"', true, true], ['rm `pwd`/x', true, true], ['rm -f *.tmp', true, true], ['rm -f */x', true, true], ['Remove-Item -LiteralPath $env:TEMP\\x', true, true],
    ['del %TEMP%\\x', true, true], ['rm -f foo.txt', false, true], ['rm -f sub/*.tmp', false, true], ['Remove-Item -Recurse -Force build-x', false, true],
    // every spelling and position
    ['rmdir d', false, true], ['del x.txt', false, true], ['del /q /f x.txt', false, true], ['erase x', false, true], ['unlink x', false, true], ['rd /s /q d', false, true], ['ri x', false, true],
    ['git status && rm x', false, true], ['git status || rm x', false, true], ['ls | rm x', false, true], ['ls; rm x', false, true], ['/bin/rm x', false, true], ['rm.exe x', false, true], ['FOO=1 rm x', false, true],
    ['sh -c "rm x"', false, true], ['bash -c \'cd w && rm x\'', true, true], ['pwsh -Command "Remove-Item ../x"', true, true], ['cmd /c del x', false, true], ['for f in a b; do rm $f; done', true, true], ['if (1) { Remove-Item x }', false, true],
    ['echo $(rm x)', false, true], ['sudo rm -rf x', false, true],
    // 2: night, scratchpad literal absolute paths only
    [`rm -f ${SP}/a.txt`, false, false], [`rm -f ${SP}/a.txt ${SP}/sub/b.txt`, false, false], [`Remove-Item -Force ${SP.replace(/\//g, '\\')}\\a.txt`, false, false],
    ['rm /c/Users/Default/AppData/Local/Temp/claude/s/1/scratchpad/a.txt', false, false], [`rm -f ${SP}/a.txt x.txt`, false, true], [`rm -f ${SP}/../a.txt`, true, true], [`rm -f ${SP}/*.txt`, false, true],
    [`rm -rf ${SP}`, false, true], ['rm -f C:/Users/Default/AppData/Local/Temp/other/a.txt', false, true], ['rm -f C:/Users/Default/repo/a.txt', false, true], ['rm', false, true],
    [`cd ${SP} && rm -f ${SP}/a.txt`, true, true], ['rm -f C:/Users/Default/.claude/projects/p/memory/a.md', false, true],
    // 3: text, git rm, docker --rm are not deletes
    ['git commit -m "rm -rf ../x; cd y; del *"', false, false], ["git commit -F - <<'EOF'\nrm -f ../x\ncd w && rm y\nEOF", false, false], ['grep "rm -rf ../x" notes.md', false, false], ["grep -n 'Remove-Item' a.ts", false, false],
    ['git rm ../x', false, false], ['git rm -r --cached x', false, false], ['docker run --rm -v x:/y img', false, false], ['docker run --rm img rm ../x', false, false], ['echo "rm x"', false, false], ['git stash && git rm x', false, false],
    ['cd w && git status', false, false], ['ls ..', false, false], ['npm run rm-cache', false, false], ['git log --format=rm', false, false], ['', false, false],
  ];
  for (const [c, d, n] of dl) { t(`delete day(${JSON.stringify(c)}) = ${d}`, (deleteVerdict(c, DAY, mk()) !== null) === d); t(`delete night(${JSON.stringify(c)}) = ${n}`, (deleteVerdict(c, NIGHT, mk()) !== null) === n); }
  // PHT edges: 20:59:59 day, 21:00 night, 07:59:59 night, 08:00 day
  for (const [utc, night] of [['12:59:59', false], ['13:00:00', true], ['23:59:59', true], ['00:00:00', false]] as [string, boolean][])
    t(`delete edge ${utc}Z night=${night}`, (deleteVerdict('rm x', new Date(`2026-12-13T${utc}Z`), mk()) !== null) === night);
  const delIn = (tool: string, command: string, agent: boolean, over: Partial<Ctx> = {}) => decide({ session_id: 's', tool_name: tool, tool_input: { command }, ...(agent ? { agent_id: 'a', agent_type: 'x' } : {}) }, mk({ now: () => DAY, ...over }));
  for (const tool of ['Bash', 'PowerShell']) for (const agent of [true, false])
    t(`delete decide ${tool} agent=${agent}: exact message`, (() => { const v = delIn(tool, 'cd w && rm -f ../../x.txt', agent) as any; return !v.allow && v.reason === DELETE_REASON; })());
  t('delete decide: night literal scratchpad allowed for sub-agent', delIn('Bash', `rm -f ${SP}/a.txt`, true, { now: () => NIGHT }).allow);
  t('delete decide: night relative refused for sub-agent', !delIn('Bash', 'rm -f a.txt', true, { now: () => NIGHT }).allow);
  t('delete decide: day plain delete allowed for sub-agent', delIn('Bash', 'rm -f a.txt', true).allow);
  t('delete decide: fail open when the clock throws', delIn('Bash', 'rm -f ../a.txt', true, { now: () => { throw new Error('boom'); } }).allow);
  t('delete decide: non-shell tool untouched', decide({ agent_id: 'a', tool_name: 'Read', tool_input: { command: 'rm ../x', file_path: 'x' } }, mk()).allow);
  t('delete decide: off allows', decide({ agent_id: 'a', tool_name: 'Bash', tool_input: { command: 'cd w && rm ../x' } }, mk({ off: true })).allow);
  t('delete decide: hygiene still works after', !delIn('Bash', 'tail -f x.log', true).allow);
  // gh personal token: [command, blocked]; owners "own" = this project's, cwd in the project (bare gh counts) or elsewhere
  const OW = { cwd: ['own'], proj: ['own'] }, OTHER = { cwd: ['team'], proj: ['own'] };
  const gp: [string, boolean, typeof OW?][] = [
    ['gh api repos/own/x/issues/3/comments', true], ['gh pr view -R own/x 3', true], ['gh pr view --repo=own/x 3', true], ['gh pr view -R OWN/x 3', true],
    ['timeout 30 gh issue list --repo own/x && echo ok', true], ['gh pr list', true], ['gh issue create --title x', true], ['gh api repos/{owner}/{repo}/pulls', true], ['gh api /repos/own/x/pulls', true],
    ['echo a; gh run list', true], ['GH_TOKEN=bad gh pr list', true], ['gh pr view https://github.com/own/x/pull/3', true], ['gh pr view -R own/x 3', true, OTHER],
    ['GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh pr view -R own/x 3', false], ['GH_TOKEN=$PERSONAL_GITHUB_TOKEN gh api repos/own/x/issues/3', false], ['GH_TOKEN="$PERSONAL_GITHUB_TOKEN" timeout 30 gh pr list', false],
    ['$env:GH_TOKEN = $env:PERSONAL_GITHUB_TOKEN; gh pr view -R own/x 3', false], ['export GH_TOKEN=$PERSONAL_GITHUB_TOKEN && gh pr list', false],
    ['gh pr list -R team/x', false], ['gh api repos/team/x/pulls', false], ['gh pr list', false, OTHER], ['gh auth status', false], ['echo own/gh', false], ['git commit -m "x; gh pr list"', false], ['git status', false], ['gh --version', false],
  ];
  for (const [c, want, o] of gp) { t(`gh token(${JSON.stringify(c)}) = ${want}`, ghPersonalHit(c, o ?? OW) === want); }
  const ghIn = (tool: string, c: string, env: Record<string, string>) => decide({ agent_id: 'a', agent_type: 'x', tool_name: tool, tool_input: { command: c } }, mk({ env, owners: () => OW }));
  for (const tool of ['Bash', 'PowerShell']) { const v = ghIn(tool, 'gh pr list', { PERSONAL_GITHUB_TOKEN: 'x' }) as any; t(`gh token decide ${tool}: exact message`, !v.allow && v.reason === GH_REASON); }
  t('gh token decide: allowed without PERSONAL_GITHUB_TOKEN in env', ghIn('Bash', 'gh pr list', {}).allow);
  t('gh token decide: prefixed allowed', ghIn('Bash', 'GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh pr list', { PERSONAL_GITHUB_TOKEN: 'x' }).allow);
  t('gh token decide: sub-agent also blocked', !decide({ agent_id: 'a', agent_type: 'x', tool_name: 'Bash', tool_input: { command: 'gh pr list' } }, mk({ env: { PERSONAL_GITHUB_TOKEN: 'x' }, owners: () => OW })).allow);
  t('gh token decide: off allows', decide({ agent_id: 'a', tool_name: 'Bash', tool_input: { command: 'gh pr list' } }, mk({ off: true, env: { PERSONAL_GITHUB_TOKEN: 'x' }, owners: () => OW })).allow);
  // rules-to-code L2 state rows: [command, state, expected refused row id or null]; cwd main = MN, worktree = WT
  const MN = 'C:/r/main', WT = 'C:/ts3wt/w1', OWNER = '🤖 Assisted with AI together with @rodneypantonial';
  const files: Record<string, string> = { 'good.md': 'text\n\n' + OWNER + '\n', 'bad.md': 'text\nAssisted with AI\n', 'wrong.md': 'x\n🤖 Assisted with AI together with @someone\n' };
  const base: HState = { toplevel: (d) => /ts3wt/.test(d) ? WT : MN, mainRoot: () => MN, jobRunning: () => false, chainOrJob: () => false, readFile: (p) => files[p] ?? null, remoteOwner: () => 'rodneypantonial', prInfo: () => ({ draft: false, labels: [] }), incomingHarness: () => false, holdText: () => null, gateOk: () => true, exists: () => true };
  const stRow = (cmd: string, st: Partial<HState>, cwd = MN) => { const v = decide({ agent_id: 'a', agent_type: 'x', tool_name: 'Bash', cwd, tool_input: { command: cmd } }, mk({ st: { ...base, ...st } })); return v.allow ? null : (HYGIENE.find((h) => h.msg === (v as { reason: string }).reason)?.id ?? 'other'); };
  const sr: [string, string, Partial<HState>, string | null, string?][] = [
    ['A6 main refused', 'git checkout master', {}, 'main-checkout-switch'], ['A6 reset hard main refused', 'git reset --hard HEAD~1', {}, 'main-checkout-switch'], ['A6 -C worktree allowed', 'git -C C:/ts3wt/w1 checkout x', {}, null],
    ['A6 cwd in worktree allowed', 'git checkout x', {}, null, WT], ['A6 -C main from worktree refused', 'git -C C:/r/main switch x', { toplevel: (d) => d === 'C:/r/main' ? MN : WT }, 'main-checkout-switch', WT], ['A6 unknown toplevel fails open', 'git checkout master', { toplevel: () => null }, null],
    ['A7 refused: job + harness', 'git merge feat', { jobRunning: () => true, incomingHarness: () => true }, 'harness-merge-live'], ['A7 pull refused', 'git pull', { jobRunning: () => true, incomingHarness: () => true }, 'harness-merge-live'], ['A7 no job allowed', 'git merge feat', { incomingHarness: () => true }, null],
    ['A7 no harness change allowed', 'git merge feat', { jobRunning: () => true }, null], ['A7 worktree allowed', 'git merge feat', { jobRunning: () => true, incomingHarness: () => true }, null, WT], ['A7 unknown diff fails open', 'git merge feat', { jobRunning: () => true, incomingHarness: () => null }, null], ['A7 merge-base is not a merge', 'git merge-base a b', { jobRunning: () => true, incomingHarness: () => true }, null],
    ['A9 draft refused', 'gh pr merge 7 --squash', { prInfo: () => ({ draft: true, labels: [] }) }, 'pr-merge-gate'], ['A13 handoff label refused', 'gh pr merge 7', { prInfo: () => ({ draft: false, labels: ['Handoff'] }) }, 'pr-merge-gate'], ['A9 ready PR allowed', 'gh pr merge 7', {}, null],
    ['A9 gh failure fails open', 'gh pr merge 7', { prInfo: () => null }, null], ['A9 no number fails open', 'gh pr merge', { prInfo: () => ({ draft: true, labels: [] }) }, null],
    ['A3 create without body-file refused', 'gh pr create --title x --body "hi"', {}, 'pr-body'], ['A3 good file allowed', 'gh pr create --title x --body-file good.md', {}, null], ['A3 no AI line refused', 'gh pr create --body-file bad.md', {}, 'pr-body'], ['A3 wrong handle refused', 'gh pr edit 3 --body-file wrong.md', {}, 'pr-body'],
    ['A3 edit inline body refused', 'gh pr edit 3 --body "x"', {}, 'pr-body'], ['A3 edit label allowed', 'gh pr edit 3 --add-label x', {}, null], ['A3 unreadable file fails open', 'gh pr create --body-file nope.md', {}, null], ['A3 unknown owner fails open', 'gh pr create --body-file bad.md', { remoteOwner: () => null }, null],
    ['A3 PostNord handle', 'gh pr create --body-file pn.md', { remoteOwner: () => 'postnord-group', readFile: () => 'x\n🤖 Assisted with AI together with @rodney-pantonial_postnord' }, null],
    ['D2 name kill with chain refused', 'taskkill /F /IM node.exe', { chainOrJob: () => true }, 'name-kill-live'], ['D2 pkill with job refused', 'pkill node', { chainOrJob: () => true }, 'name-kill-live'], ['D2 name kill idle only warns', 'taskkill /F /IM node.exe', {}, null], ['D2 own PID allowed', 'taskkill /T /F /PID 12', { chainOrJob: () => true }, null],
    ['D14 Rodney hold refused', 'node tools/harness/hold.ts off', { holdText: () => 'build window by Rodney @ 2026-12-21T01:00:00Z owner=C:/r/main' }, 'hold-off-rodney'], ['D14 other hold allowed', 'node tools/harness/hold.ts off', { holdText: () => 'crash build @ 2026-12-21T01:00:00Z' }, null], ['D14 no hold allowed', 'node tools/harness/hold.ts off', {}, null],
    ['D15 gate fails refused', 'git worktree add C:/ts3wt/n -b x', { gateOk: () => false }, 'worktree-add-gate'], ['D15 gate ok allowed', 'git worktree add C:/ts3wt/n -b x', {}, null], ['D15 gate unknown fails open', 'git worktree add C:/ts3wt/n', { gateOk: () => null }, null], ['D15 worktree list untouched', 'git worktree list', { gateOk: () => false }, null],
    ['F3 cp without orig refused', 'cp build/TS3W.exe C:/g/Bin/TS3W.exe', { exists: () => false }, 'ts3w-no-orig'], ['F3 redirect refused', 'echo x > C:/g/Bin/TS3W.exe', { exists: () => false }, 'ts3w-no-orig'], ['F3 Copy-Item refused', 'Copy-Item a.exe C:/g/Bin/TS3W.exe -Force', { exists: () => false }, 'ts3w-no-orig'],
    ['F3 orig present allowed', 'cp build/TS3W.exe C:/g/Bin/TS3W.exe', {}, null], ['F3 reading the exe allowed', 'cp C:/g/Bin/TS3W.exe C:/tmp/copy.exe', { exists: () => false }, null], ['F3 copying to .orig itself allowed', 'cp C:/g/Bin/TS3W.exe C:/g/Bin/TS3W.exe.orig', { exists: () => false }, null], ['F3 sha256 read allowed', 'sha256sum C:/g/Bin/TS3W.exe', { exists: () => false }, null],
  ];
  for (const [n, c, st, want, cwd] of sr) t('state row: ' + n, stRow(c, st, cwd) === want);
  t('state row: throwing state fails open', stRow('git checkout x', { toplevel: () => { throw new Error('x'); } }) === null);
  t('state row: no state = quiet', decide({ agent_id: 'a', agent_type: 'x', tool_name: 'Bash', tool_input: { command: 'git checkout master' } }, mk()).allow);
  t('state row: hold note echoes the reason', (() => { const v = decide({ agent_id: 'a', agent_type: 'x', tool_name: 'Bash', cwd: MN, tool_input: { command: 'node tools/harness/hold.ts off' } }, mk({ st: { ...base, holdText: () => 'crash build @ 2026-12-21Z' } })) as any; return v.allow && /crash build/.test(v.note); })());
  t('state row: ts3wTargets', JSON.stringify(ts3wTargets('cp a TS3W.exe; echo x > b.txt')) === '["TS3W.exe"]' && ts3wTargets('cp TS3W.exe b.exe').length === 0 && ts3wTargets('echo >> Bin/TS3W.exe').length === 1);
  // Agent tool: C4 model, C5 usage, C10 lane cap and timing job
  const ag = (type: string, st: Partial<HState>, model?: string, day = '2026-12-13T12:00:00+08:00') => decide({ session_id: 's', tool_name: 'Agent', tool_input: { subagent_type: type, ...(model ? { model } : {}) } }, mk({ now: () => new Date(day), st: { agentModel: (x) => ({ 'ts3-lean': 'sonnet', 'ts3-poster': 'haiku', 'ts3-test-auditor': 'sonnet', 'ts3-rule-reviewer': 'sonnet', 'ts3-lane-builder': 'sonnet' } as Record<string, string>)[x] ?? null, ...st } })) as any;
  t('agent C4: lean on opus refused', !ag('ts3-lean', {}, 'opus').allow); t('agent C4: poster on sonnet refused', !ag('ts3-poster', {}, 'sonnet').allow); t('agent C4: test-auditor on fable refused', !ag('ts3-test-auditor', {}, 'fable').allow);
  t('agent C4: lean on sonnet allowed', ag('ts3-lean', {}, 'sonnet').allow); t('agent C4: lean on haiku (below) allowed', ag('ts3-lean', {}, 'haiku').allow); t('agent C4: no override allowed', ag('ts3-lean', {}).allow); t('agent C4: builder on opus not this row', ag('ts3-lane-builder', {}, 'opus').allow);
  t('agent C4: unknown frontmatter fails open', ag('ts3-lean', { agentModel: () => null }, 'opus').allow);
  t('agent C5: 95 refuses lane builder', !ag('ts3-lane-builder', { usage: () => 95 }).allow); t('agent C5: 85 allowed, no usage note', ag('ts3-lane-builder', { usage: () => 85 }).allow && !/weekly usage/.test(ag('ts3-lane-builder', { usage: () => 85 }).note ?? ''));
  t('agent C5: 90 warns', (() => { const v = ag('ts3-lane-builder', { usage: () => 91 }); return v.allow && /91%/.test(v.note); })()); t('agent C5: 96 still allows a reviewer', ag('ts3-rule-reviewer', { usage: () => 96 }).allow); t('agent C5: unknown usage allowed', ag('ts3-lane-builder', { usage: () => null }).allow);
  const c5 = (u: number, day: string) => ag('ts3-lane-builder', { usage: () => u }, undefined, day);
  t('agent C5: dated 100% cap allows 99, no note', (() => { const v = c5(99, '2026-12-24T23:59:59+08:00'); return v.allow && !/weekly usage/.test(v.note ?? ''); })()); t('agent C5: dated cap refuses 100', !c5(100, '2026-12-24T23:59:59+08:00').allow); t('agent C5: 95 refuses again after the date', !c5(95, '2026-12-25T00:00:00+08:00').allow);
  t('agent C10: fifth lane builder refused', !ag('ts3-lane-builder', { laneBuilders: () => 4 }).allow); t('agent C10: fourth allowed', ag('ts3-lane-builder', { laneBuilders: () => 3 }).allow); t('agent C10: cap only for lane builders', ag('ts3-fail-triage', { laneBuilders: () => 9 }).allow);
  t('agent C10: timing job refuses build agent', !ag('ts3-lane-builder', { timingJob: () => true }).allow); t('agent C10: timing job lets a reviewer run', ag('ts3-rule-reviewer', { timingJob: () => true }).allow); t('agent C10: no timing job allowed', ag('ts3-lane-builder', { timingJob: () => false }).allow);
  t('agent: off allows', decide({ session_id: 's', tool_name: 'Agent', tool_input: { subagent_type: 'ts3-lean', model: 'opus' } }, mk({ off: true, st: { agentModel: () => 'sonnet' } })).allow);
  t('agent: frontmatter models real (test-auditor has one)', (() => { const m = realSt(resolve(import.meta.dirname, '..', '..')).agentModel!('ts3-test-auditor'); return m === 'sonnet'; })());
  // bridge listener (Rodney 2026-12-23): only the exact command, only in the background
  const bw = 'node C:/ccbridge/wait.ts to-a', bg = (command: string, run_in_background?: boolean) => decide(main('Bash', { command, run_in_background }), mk()).allow;
  t('bridge wait: exact background command allowed', bg(bw, true));
  t('bridge wait: foreground or appended refused', !bg(bw) && !bg(bw, false) && !bg(bw + ' && msbuild x.sln', true) && !bg(bw + '; rm x', true) && !bg(bw + ' extra', true));
  console.log(fail ? `orchestrator-guard self-check: ${fail} FAIL` : `orchestrator-guard self-check: ok (${sh.length + wr.length + st.length + capSh.length + hy.length + ch.length + ed.length + dl.length * 2 + 75 + sr.length + 33} cases)`);
  { // brief: built from the live rules, short, and every agent it names exists
    const b = brief(), root = resolve(import.meta.dirname, '..', '..');
    const bad = [!/git status, log, show/.test(b) && 'git list', !/<triage-diff, run-verdict, verdict, status/.test(b) && 'harness list', !b.includes(`At most ${BUDGET} `) && 'budget', b.length > 1200 && 'over 1200 chars',
      ...BRIEF_AGENTS.map(a => !existsSync(resolve(root, '.claude', 'agents', a + '.md')) && `agent ${a} missing`), !/Next step: do not retry/.test(REASON) && 'reason names no next step', !REASON.startsWith('orchestrator: delegate to an agent') && 'reason prefix'].filter(Boolean);
    if (bad.length) { fail++; console.log('FAIL brief: ' + bad.join(', ')); }
  }
  return fail ? 1 : 0;
}

if (process.argv.includes('--brief')) { try { process.stdout.write(brief() + '\n'); } catch { /* SessionStart: never blocks */ } }
else if (process.argv.includes('--self-check')) process.exit(selfCheck());
else if (process.argv.slice(2).some(x => x.startsWith('-'))) { process.stderr.write(`orchestrator-guard: unknown flag ${process.argv.slice(2).join(' ')} (only --self-check; the hook itself takes JSON on stdin)\n`); process.exit(2); }
else if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  try {
    const input = JSON.parse(readFileSync(0, 'utf8')), ti = input.tool_input ?? {};
    // loaded only for a path with "questions": this hook runs before every tool call
    const qp = String(ti.file_path ?? ti.notebook_path ?? ti.path ?? ''); let real = ''; // a link or 8.3 name of the folder
    if (qp) try { real = realpathSync.native(resolve(input.cwd ?? '.', qp, '..')); } catch { /* no such folder */ }
    const questions = /questions/i.test(qp + real) ? (await import('./questions.ts')).guard : undefined;
    out(decide(input, { ...realCtx(), questions }));
  } catch (e) {
    process.stderr.write(`orchestrator-guard: hook error, allowing: ${(e as Error).message}\n`);
  }
}
