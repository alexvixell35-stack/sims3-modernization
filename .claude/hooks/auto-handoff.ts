// SessionEnd + SessionStart hook: mechanical handoff for the main session (Rodney 2026-12-17). Hooks cannot make the model write, so on
// SessionEnd (any reason, incl. "clear") this streams the transcript JSONL and overwrites memory/auto-handoff.md with: Agent launches and
// which have no finished task-notification yet, the last ~10 user messages (200 chars), git branch/HEAD, worktree count, branches
// committed in the last 6 h. On SessionStart source "clear" it prints a <=5 line additionalContext pointing at that file plus the
// newest READ-FIRST handoff memory. Never blocks or fails: every error is swallowed, exit 0.
//   Registered in .claude/settings.json (SessionEnd, SessionStart; timeout 20), resolved via the git common dir like the other hooks.
//   node .claude/hooks/auto-handoff.ts --self-check
// Only the main checkout's session writes (transcript dir == main project slug); agents in worktrees have other slugs and are skipped.
import { strict as assert } from 'node:assert';
import { createReadStream, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { basename, dirname, join } from 'node:path';
import { tmpdir } from 'node:os';
import { createInterface } from 'node:readline';

export const MAIN_SLUG = 'C--Users-<user>-IdeaProjects-sims-3-modernization';
const SECRET = /token|secret|passw(or)?d|api[_-]?key|bearer|ghp_|github_pat_|AKIA[0-9A-Z]{8}|-----BEGIN|\bsk-[A-Za-z0-9]/i;
const DONE = /^(completed|failed|killed|cancelled|stopped|error)$/i;

export type Launch = { id: string; desc: string; type: string; ts: string; agentId?: string; done: boolean };
export type Scan = { launches: Launch[]; users: string[] };

const clean = (s: string, n: number) => s.replace(/\s+/g, ' ').trim().slice(0, n);
export const safe = (s: string) => (SECRET.test(s) ? '[line skipped: secret-like]' : s);
export const pht = (d: Date) => new Date(d.getTime() + 8 * 3600e3).toISOString().replace('T', ' ').slice(0, 16) + ' PHT';

function userText(c: unknown): string | null {
  const t = typeof c === 'string' ? c : Array.isArray(c) && !c.some((b) => b?.type === 'tool_result')
    ? c.filter((b) => b?.type === 'text').map((b) => b.text).join(' ') : '';
  const s = t.trim();
  if (!s || /^<(task-notification|system-reminder|command-|local-command|user-prompt-submit-hook)/.test(s)) return null;
  return s;
}

export async function scan(path: string): Promise<Scan> {
  const byId = new Map<string, Launch>();
  const byAgent = new Map<string, Launch>();
  const users: string[] = [];
  const rl = createInterface({ input: createReadStream(path, { encoding: 'utf8' }), crlfDelay: Infinity });
  for await (const line of rl) {
    const isUser = line.includes('"type":"user"');
    if (!isUser && !line.includes('"name":"Agent"')) continue;
    let o: any;
    try { o = JSON.parse(line); } catch { continue; }
    const c = o.message?.content;
    if (o.type === 'assistant' && Array.isArray(c)) {
      for (const b of c) if (b?.type === 'tool_use' && b.name === 'Agent') {
        const l: Launch = { id: b.id, desc: clean(String(b.input?.description ?? ''), 80), type: String(b.input?.subagent_type ?? 'general-purpose'), ts: o.timestamp ?? '', done: false };
        byId.set(b.id, l);
      }
    } else if (o.type === 'user' && !o.isMeta) {
      if (Array.isArray(c)) for (const b of c) if (b?.type === 'tool_result' && byId.has(b.tool_use_id)) {
        const txt = JSON.stringify(b.content ?? '');
        const m = /agentId: (\w+)/.exec(txt);
        if (m) { byId.get(b.tool_use_id)!.agentId = m[1]; byAgent.set(m[1], byId.get(b.tool_use_id)!); }
      }
      const s = typeof c === 'string' ? c : '';
      if (s.includes('<task-notification>')) {
        const status = /<status>([^<]*)</.exec(s)?.[1] ?? '';
        const tu = /<tool-use-id>([^<]*)</.exec(s)?.[1];
        const ti = /<task-id>([^<]*)</.exec(s)?.[1];
        const l = (tu && byId.get(tu)) || (ti && byAgent.get(ti)) || null;
        if (l && DONE.test(status)) l.done = true;
        else if (l) l.done = false; // resumed agent notifies again; latest status wins
      } else {
        const u = userText(c);
        if (u) { users.push(clean(u, 200)); if (users.length > 10) users.shift(); }
      }
    }
  }
  return { launches: [...byId.values()], users };
}

function git(cwd: string, args: string[]): string {
  try { return execFileSync('git', args, { cwd, encoding: 'utf8', timeout: 4000, stdio: ['ignore', 'pipe', 'ignore'] }).trim(); } catch { return ''; }
}

export function render(s: Scan, g: { branch: string; head: string; worktrees: number; recent: string[] }, now = new Date()): string {
  const open = s.launches.filter((l) => !l.done);
  const running = open.filter((l) => !l.ts || now.getTime() - Date.parse(l.ts) < 24 * 3600e3); // older unfinished = missed notification, not running
  const done = s.launches.length - open.length;
  const L = [
    '---', 'name: auto-handoff', 'description: mechanical handoff written at the last session end (agents, last user messages, git); read after /clear', 'type: project', '---',
    `# Auto handoff (${pht(now)})`,
    'Mechanical, not verified: written by .claude/hooks/auto-handoff.ts from the transcript. Check git/queues before acting.',
    `## Git (main checkout)`, `- branch ${g.branch || '?'} @ ${g.head || '?'}; worktrees: ${g.worktrees}`,
    ...(g.recent.length ? ['- branches committed in last 6 h:', ...g.recent.map((r) => `  - ${r}`)] : ['- no branch committed in last 6 h']),
    `## Agents: ${s.launches.length} launched, ${done} finished, ${running.length} possibly still running (launched <24 h ago), ${open.length - running.length} older unfinished ignored`,
    ...running.slice(-15).map((l) => `- RUNNING? ${safe(l.desc)} [${l.type}] launched ${l.ts ? pht(new Date(l.ts)) : '?'}${l.agentId ? ' id ' + l.agentId : ''}`),
    '## Last user messages (oldest first)', ...s.users.map((u) => `- ${safe(u)}`),
  ];
  return L.slice(0, 80).join('\n') + '\n';
}

function gather(cwd: string) {
  const common = git(cwd, ['rev-parse', '--path-format=absolute', '--git-common-dir']);
  const root = common ? dirname(common) : cwd;
  const since = Date.now() / 1000 - 6 * 3600; // selftest-slow-ok: wall clock only picks the 6 h git window, never asserted
  const recent = git(root, ['for-each-ref', '--sort=-committerdate', '--format=%(refname:short) %(objectname:short) %(committerdate:unix)', 'refs/heads'])
    .split('\n').map((l) => l.split(' ')).filter((p) => p.length === 3 && Number(p[2]) > since).slice(0, 12).map((p) => `${p[0]} ${p[1]}`);
  return {
    branch: git(root, ['rev-parse', '--abbrev-ref', 'HEAD']), head: git(root, ['rev-parse', '--short', 'HEAD']),
    worktrees: git(root, ['worktree', 'list']).split('\n').filter(Boolean).length, recent,
  };
}

export function newestReadFirst(memDir: string): string {
  try {
    const m = /^- \[[^\]]*\]\(([^)]+)\)[^\n]*READ FIRST/m.exec(readFileSync(join(memDir, 'MEMORY.md'), 'utf8'));
    return m ? m[1] : '';
  } catch { return ''; }
}

export function startContext(memDir: string): string {
  const rf = newestReadFirst(memDir);
  return [
    'Session was cleared. Before anything else, read these memory files (do not dump them to the user):',
    `1. ${join(memDir, 'auto-handoff.md')} (mechanical: running agents, last user messages, git)`,
    rf ? `2. ${join(memDir, rf)} (newest READ-FIRST handoff)` : '2. the newest READ FIRST handoff listed in MEMORY.md',
    'Then read STATUS.md. Running agents listed there may have finished; verify before acting.',
  ].join('\n');
}

async function selfCheck() {
  const d = mkdtempSync(join(tmpdir(), 'ah-'));
  try {
    const A = (id: string, desc: string) => JSON.stringify({ type: 'assistant', timestamp: '2026-12-17T01:00:00Z', message: { content: [{ type: 'tool_use', id, name: 'Agent', input: { description: desc, subagent_type: 'general-purpose' } }] } });
    const R = (id: string, ag: string) => JSON.stringify({ type: 'user', message: { content: [{ type: 'tool_result', tool_use_id: id, content: [{ type: 'text', text: `Async agent launched\nagentId: ${ag} (x)` }] }] } });
    const N = (id: string, ag: string, st: string) => JSON.stringify({ type: 'user', message: { content: `<task-notification>\n<task-id>${ag}</task-id>\n<tool-use-id>${id}</tool-use-id>\n<status>${st}</status>\n</task-notification>` } });
    const U = (t: string) => JSON.stringify({ type: 'user', message: { content: t } });
    const lines = [U('first msg'), A('t1', 'finished one'), R('t1', 'aaa'), A('t2', 'still running'), R('t2', 'bbb'), N('t1', 'aaa', 'completed'),
      U('my token is ghp_abcdefghijklmnop'), U('<system-reminder>x</system-reminder>'), 'garbage{', ...Array.from({ length: 12 }, (_, i) => U('m' + i))];
    const f = join(d, 't.jsonl');
    writeFileSync(f, lines.join('\n'));
    const s = await scan(f);
    assert.equal(s.launches.length, 2);
    assert.deepEqual(s.launches.map((l) => l.done), [true, false]);
    assert.equal(s.users.length, 10);
    assert.equal(s.users[9], 'm11');
    const out = render({ ...s, users: ['my token is ghp_abc', 'ok'] }, { branch: 'master', head: 'abc', worktrees: 3, recent: ['b 123'] }, new Date('2026-12-17T00:00:00Z'));
    assert.match(out, /type: project/);
    assert.match(out, /2026-12-17 08:00 PHT/);
    assert.match(out, /RUNNING\? still running/);
    assert.doesNotMatch(out, /finished one \[/);
    assert.doesNotMatch(out, /ghp_/);
    assert.ok(out.split('\n').length <= 80);
    writeFileSync(join(d, 'MEMORY.md'), '## Start here\n- [a](a.md) — plain\n- [HANDOFF x](h-x.md) — READ FIRST: y\n');
    assert.equal(newestReadFirst(d), 'h-x.md');
    assert.ok(startContext(d).split('\n').length <= 5);
    console.log('auto-handoff self-check ok');
  } finally { rmSync(d, { recursive: true, force: true }); }
}

async function main() {
  if (process.argv.includes('--self-check')) return selfCheck();
  let inp: any = {};
  try { inp = JSON.parse(readFileSync(0, 'utf8')); } catch { return; }
  const ev = inp.hook_event_name;
  const tp: string = inp.transcript_path ?? '';
  const memDir = tp ? join(dirname(tp), 'memory') : '';
  if (ev === 'SessionStart') {
    if (inp.source !== 'clear' || !tp || basename(dirname(tp)) !== MAIN_SLUG) return;
    process.stdout.write(JSON.stringify({ hookSpecificOutput: { hookEventName: 'SessionStart', additionalContext: startContext(memDir) } }));
  } else if (ev === 'SessionEnd') {
    if (!tp || !existsSync(tp) || basename(dirname(tp)) !== MAIN_SLUG) return;
    const s = await scan(tp);
    mkdirSync(memDir, { recursive: true });
    writeFileSync(join(memDir, 'auto-handoff.md'), render(s, gather(inp.cwd || process.cwd())));
  }
}

// Hook-only entry: importing this file (tests) must not read stdin.
if (process.argv[1] && basename(process.argv[1]) === 'auto-handoff.ts') main().catch((e) => { if (process.env.AH_DEBUG) console.error(e); }).finally(() => process.exit(0));
