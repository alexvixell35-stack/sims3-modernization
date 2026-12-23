// Background shells of subagents: recorded at launch, cleaned up when the agent stops (docs/1026). Project hook (.claude/settings.json):
//   PreToolUse Bash|PowerShell   a subagent call with run_in_background gets a one-line prefix (updatedInput): the shell appends its own
//                                pid to probe-out/agent-pids/<agent_id>.jsonl in the main checkout. Main-session calls are never touched.
//   SubagentStop                 the agent's live, not kept shells: first stop is blocked once with the list; the agent then either runs
//                                `wait` (it still waits on them: nothing is killed) or stops again (their process trees are killed).
//                                Every stop also runs the sweep: a not kept tree older than MAX_H hours is killed, dead ledgers go.
// Why ask the agent: Claude Code itself cannot tell the two stops apart. A subagent that stops with a live background shell is always
// "waiting on its own background work" and is woken when the shell ends [verified by probe 2026-12-17], also when the shell is hung.
// Kept (never killed, listed for the orchestrator): a command with `# keep`, and by name the runners whose kill would hurt others
// (AUTO_KEEP: game runs restore Bin themselves, gate-check holds the shared per-branch claim).
//   node .claude/hooks/agent-procs.ts list [--json] | sweep | wait <agent> | kill <agent> | keep <agent> <pid> | --self-check
// Fails open: any error lets the tool call or the stop through unchanged. The only kill is killTree of tools/proctree.ts.
import assert from 'node:assert/strict';
import { execFileSync, spawn } from 'node:child_process';
import { appendFileSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { alive, killTree } from '../../tools/proctree.ts';

// mutant: ["main session recorded", "if (!okId(agent) || !/^(Bash|PowerShell)$/", "if (!/^(Bash|PowerShell)$/"]
// mutant: ["foreground call rewritten", "ti?.run_in_background !== true ||", ""]
// mutant: ["keep marker ignored", "KEEP.test(cmd) || AUTO_KEEP.test(cmd)", "AUTO_KEEP.test(cmd)"]
// mutant: ["runners not kept by name", "KEEP.test(cmd) || AUTO_KEEP.test(cmd)", "KEEP.test(cmd)"]
// mutant: ["dead pid counts as live", "!!r.pid && c.alive(r.pid) && same(r, c, strict)", "!!r.pid && same(r, c, strict)"]
// mutant: ["reused pid counts as ours", "return strict ? s <= (r.at + 2) * 1000 : !(s > (r.at + 2) * 1000);", "return true;"]
// mutant: ["kept shell killed at stop", "liveRows(agent, c, true).filter(r => !r.keep)", "liveRows(agent, c, true)"]
// mutant: ["awaited shell killed at stop", "mine.filter(r => !r.wait)", "mine"]
// mutant: ["killed without being told", "inp.stop_hook_active && open.every(r => r.told)", "open.every(r => r.told) || true"]
// mutant: ["first stop kills", "inp.stop_hook_active && open.every(r => r.told)", "true"]
// mutant: ["second stop kills nothing", "for (const r of open) if (kill(r.pid!, c)) killed.push(r.pid!);", ""]
// mutant: ["sweep kills kept", "!r.keep && c.now - (r.t ?? c.now) > MAX_H * 3600e3", "c.now - (r.t ?? c.now) > MAX_H * 3600e3"]
// mutant: ["sweep kills young", "!r.keep && c.now - (r.t ?? c.now) > MAX_H * 3600e3", "!r.keep"]
// mutant: ["sweep never kills", "if (kill(r.pid!, c)) n++;", ""]
// mutant: ["live ledger deleted", "if (!live.length && c.now - Math.max(", "if (c.now - Math.max("]
// mutant: ["kill command spares waited", "!r.keep && (!pid || r.pid === pid)).filter(r => kill", "!r.keep && !r.wait && (!pid || r.pid === pid)).filter(r => kill"]
// mutant: ["strict ignores missing at", "if (!r.at) return !strict;", "if (!r.at) return true;"]
// mutant: ["strict ignores missing start", "if (!st) return !strict;", "if (!st) return true;"]
// mutant: ["game tree killed", "if (ps.some(p => tree.has(p.pid) &&", "if (false && ps.some(p => tree.has(p.pid) &&"]
// mutant: ["runner basename not matched", "export const AUTO_KEEP = /(?<![\\w.-])(chain|", "export const AUTO_KEEP = /harness[\\\\/](chain|"]
const HOOK = fileURLToPath(import.meta.url);
const ROOT = resolve(dirname(HOOK), '..', '..');
export const MAX_H = 3;   // AGENTS.md: a background run gets --max-hours, default 3 h
export const KEEP = /#\s*keep\b/i;
// by script basename anywhere in the command (`cd tools/harness && node chain.ts`, `node tools/selftest-all.ts`); a wrapper .sh that arms a chain needs `# keep`
export const AUTO_KEEP = /(?<![\w.-])(chain|chain-resume|queue|night-run|apex-run|gate-check|turbo-compat|selftest-all|selftest-lock|publish-public|run-mutants|fold-queue|apply-queue|night-plan|cleanup|backup-docs|send-to-lenovo)\.ts\b/;

export type Row = { id: string; agent?: string; cmd?: string; keep?: boolean; t?: number; pid?: number; at?: number; told?: boolean; wait?: boolean };
type Proc = { pid: number; ppid?: number; name?: string; start?: string };
export type Ctx = { dir: string; now: number; alive: (pid: number) => boolean; kill: (pid: number) => boolean; procs: () => Proc[] };
type Input = { hook_event_name?: string; agent_id?: string; stop_hook_active?: boolean; tool_name?: string; tool_input?: Record<string, any> };

const okId = (s?: string): s is string => !!s && /^[\w-]{1,80}$/.test(s);
const file = (agent: string, c: Ctx) => join(c.dir, `${agent}.jsonl`);
const put = (agent: string, c: Ctx, row: Partial<Row>) => { mkdirSync(c.dir, { recursive: true }); appendFileSync(file(agent, c), JSON.stringify(row) + '\n'); };
// append-only: a later line with the same id adds or overrides fields (the shell adds pid and at, the hook adds told/wait/keep)
export function rows(agent: string, c: Ctx): Row[] {
  const m = new Map<string, Row>();
  let txt = ''; try { txt = readFileSync(file(agent, c), 'utf8'); } catch { return []; }
  for (const l of txt.split('\n')) { try { const r = JSON.parse(l); if (r?.id) m.set(r.id, { ...m.get(r.id), ...r }); } catch { /* partial line */ } }
  return [...m.values()];
}
// A recorded shell that ended frees its pid for an unrelated process. Ours started before it wrote `at`; a later start is another process.
// shortcut: no `at` (bash older than 4.2, macOS /bin/bash) means no check; record the start time another way if that shell is ever used.
// strict (every automatic kill: stop, sweep) fails closed: no `at`, no lister answer or no row for the pid means not ours. Lax (list, kill/wait/keep CLI): as before.
function same(r: Row, c: Ctx, strict = false): boolean {
  if (!r.at) return !strict;
  const st = c.procs().find(p => p.pid === r.pid)?.start;
  if (!st) return !strict;
  const s = Date.parse(st);
  return strict ? s <= (r.at + 2) * 1000 : !(s > (r.at + 2) * 1000);
}
export const liveRows = (agent: string, c: Ctx, strict = false) => rows(agent, c).filter(r => !!r.pid && c.alive(r.pid) && same(r, c, strict));
// never kill a tree that holds the game: skipped and reported
export function kill(pid: number, c: Ctx): boolean {
  const ps = c.procs(), tree = new Set([pid]);
  for (let grew = true; grew;) { grew = false; for (const p of ps) if (p.ppid !== undefined && tree.has(p.ppid) && !tree.has(p.pid)) { tree.add(p.pid); grew = true; } }
  if (ps.some(p => tree.has(p.pid) && /^TS3W\.exe$/i.test(p.name ?? ''))) { process.stderr.write(`agent-procs: pid ${pid} tree holds TS3W.exe: not killed\n`); return false; }
  return c.kill(pid);
}

// PreToolUse: the new tool input, or null when the call is left alone
export function wrap(inp: Input, c: Ctx): Record<string, any> | null {
  const ti = inp.tool_input, agent = inp.agent_id, tool = inp.tool_name ?? '', cmd = ti?.command;
  if (!okId(agent) || !/^(Bash|PowerShell)$/.test(tool) || ti?.run_in_background !== true || typeof cmd !== 'string' || !cmd.trim()) return null;
  const f = file(agent, c).replaceAll('\\', '/');
  if (/['\r\n]/.test(f)) return null;   // a path the one-line prefix cannot quote: not recorded
  const id = `${c.now.toString(36)}${Math.random().toString(36).slice(2, 8)}`;
  put(agent, c, { id, agent, t: c.now, keep: KEEP.test(cmd) || AUTO_KEEP.test(cmd), cmd: cmd.replace(/\s+/g, ' ').slice(0, 200) });
  // Git Bash: $$ is an MSYS pid, /proc/$$/winpid the Windows one; elsewhere $$ is the pid
  const pre = tool === 'Bash'
    ? `{ read -r _ap </proc/$$/winpid || _ap=$$; printf -v _at '%(%s)T' -1 || _at=0; echo "{\\"id\\":\\"${id}\\",\\"pid\\":$_ap,\\"at\\":\${_at:-0}}" >>'${f}'; } 2>/dev/null; `
    : `try { Add-Content -LiteralPath '${f}' -Value ('{"id":"${id}","pid":' + $PID + ',"at":' + [DateTimeOffset]::UtcNow.ToUnixTimeSeconds() + '}') } catch {}; `;
  return { ...ti, command: pre + cmd };
}

// every agent's ledger: an old not kept tree is killed, a ledger with nothing live and no recent launch is removed
export function sweep(c: Ctx): number {
  let n = 0, names: string[] = [];
  try { names = readdirSync(c.dir).filter(f => f.endsWith('.jsonl')); } catch { return 0; }
  for (const f of names) {
    const agent = f.slice(0, -6), all = rows(agent, c), live = liveRows(agent, c);
    for (const r of liveRows(agent, c, true)) if (!r.keep && c.now - (r.t ?? c.now) > MAX_H * 3600e3) { if (kill(r.pid!, c)) n++; }
    if (!live.length && c.now - Math.max(0, ...all.map(r => r.t ?? 0)) > 600e3) rmSync(join(c.dir, f), { force: true });
  }
  return n;
}

const age = (r: Row, c: Ctx) => `${Math.round((c.now - (r.t ?? c.now)) / 60000)} min`;
// SubagentStop: block = text for the agent (it keeps running), killed = trees ended
export function stop(inp: Input, c: Ctx): { block?: string; killed: number[] } {
  const killed: number[] = [], agent = inp.agent_id;
  sweep(c);
  if (!okId(agent)) return { killed };
  const mine = liveRows(agent, c, true).filter(r => !r.keep), open = mine.filter(r => !r.wait);
  if (!open.length) return { killed };
  if (inp.stop_hook_active && open.every(r => r.told)) {
    for (const r of open) if (kill(r.pid!, c)) killed.push(r.pid!);
    return { killed };
  }
  for (const r of open) put(agent, c, { id: r.id, told: true });
  const me = `node "${HOOK.replaceAll('\\', '/')}"`;
  return { killed, block: [`agent-procs: ${open.length} background shell(s) you started are still running:`,
    ...open.map(r => `  pid ${r.pid} (${age(r, c)}) ${r.cmd ?? ''}`),
    `Still waiting on them: run \`${me} wait ${agent}\`, then stop; they are left alone (killed ${MAX_H} h after launch).`,
    'Finished: stop again; their process trees are killed now.',
    `Meant to outlive you (a run for the orchestrator): \`${me} keep ${agent} <pid>\`; next time put \`# keep\` in the command.`].join('\n') };
}

// CLI verbs for the agent that was asked
export function mark(agent: string, c: Ctx, what: 'wait' | 'keep', pid?: number): number {
  const rs = liveRows(agent, c).filter(r => !r.keep && (!pid || r.pid === pid));
  for (const r of rs) put(agent, c, { id: r.id, [what]: true });
  return rs.length;
}
export function killAgent(agent: string, c: Ctx, pid?: number): number {
  return liveRows(agent, c).filter(r => !r.keep && (!pid || r.pid === pid)).filter(r => kill(r.pid!, c)).length;
}
export function list(c: Ctx): (Row & { state: string })[] {
  let names: string[] = []; try { names = readdirSync(c.dir).filter(f => f.endsWith('.jsonl')); } catch { /* none yet */ }
  return names.flatMap(f => liveRows(f.slice(0, -6), c).map(r => ({ ...r, agent: f.slice(0, -6), state: r.keep ? 'keep' : r.wait ? 'wait' : 'open' })));
}

function realCtx(): Ctx {
  let ps: Proc[] | null = null;
  return { dir: process.env.AGENT_PROCS_DIR || join(ROOT, 'probe-out', 'agent-pids'), now: Date.now(), alive, kill: killTree,
    procs: () => { if (!ps) { try { ps = lister(); } catch { ps = []; } } return ps; } };
}
// the one process lister of the repo (reap-watchers.ts); loaded only when a recorded pid is alive
let lister: () => Proc[] = () => [];

async function selfCheck() {
  const dir = mkdtempSync(join(tmpdir(), 'agent-procs-sc-'));
  const kids: number[] = [];
  const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));
  const gone = async (pids: number[], ms = 8000) => { for (let t = 0; t < ms; t += 100) { if (!pids.some(alive)) return true; await sleep(100); } return false; };
  // a real tree: child + grandchild; resolves with both pids
  const tree = () => new Promise<number[]>((res, rej) => {
    const p = spawn(process.execPath, ['-e', "const g=require('child_process').spawn(process.execPath,['-e','setInterval(()=>{},1000)'],{stdio:'ignore'});console.log('GC '+g.pid);setInterval(()=>{},1000)"], { windowsHide: true, stdio: ['ignore', 'pipe', 'ignore'] });
    const t = setTimeout(() => rej(new Error('tree did not start')), 15000);
    p.stdout.on('data', d => { const m = /GC (\d+)/.exec(String(d)); if (m) { clearTimeout(t); kids.push(p.pid!, +m[1]); res([p.pid!, +m[1]]); } });
  });
  try {
    const T0 = 1_800_000_000_000;
    const nowS = () => Math.floor(Date.now() / 1000);
    const c: Ctx = { dir, now: T0, alive, kill: killTree, procs: () => kids.map(pid => ({ pid, start: new Date(Date.now() - 60e3).toISOString() })) };   // the tree pids started a minute ago
    const bg = (command: string, agent: string | null = 'a1', tool = 'Bash', extra: any = { run_in_background: true }) => wrap({ agent_id: agent ?? undefined, tool_name: tool, tool_input: { command, ...extra } }, c);
    // record: only a subagent's background Bash/PowerShell call is rewritten; the command itself is kept whole
    assert.equal(bg('sleep 5', null), null, 'main session: not touched');
    assert.equal(bg('sleep 5', 'a1', 'Bash', {}), null, 'foreground: not touched');
    assert.equal(bg('sleep 5', 'a1', 'Read'), null, 'other tool: not touched');
    assert.equal(bg('sleep 5', '../x'), null, 'odd agent id: not touched');
    const w = bg('node x.js  # tail', 'a1', 'Bash', { run_in_background: true, timeout: 5 })!;
    assert.ok(w.command.endsWith('; node x.js  # tail') && w.timeout === 5 && w.run_in_background === true, 'prefix only, other fields kept');
    assert.ok(/winpid/.test(w.command) && /\$PID/.test(bg('x', 'a1', 'PowerShell')!.command), 'a prefix per shell');
    assert.equal(rows('a1', c).filter(r => r.keep).length, 0);
    bg('node tools/x.ts  # keep', 'k1'); bg('node tools/harness/queue.ts q.json', 'k1'); bg('node tools/harness/waitfor.ts x', 'k1');
    bg('cd tools/harness && node chain.ts a.json', 'k1'); bg('node tools/selftest-all.ts', 'k1'); bg('node tools/turbo-compat.ts state apex', 'k1'); bg('node tools/myqueue.ts', 'k1');
    assert.deepEqual(rows('k1', c).map(r => r.keep), [true, true, false, true, true, true, false], '# keep and the runners (by script name anywhere) are kept, waitfor and myqueue are not');
    rmSync(join(dir, 'a1.jsonl')); rmSync(join(dir, 'k1.jsonl'));

    // the Bash prefix in a real shell (when one is on PATH): the recorded pid is the shell's, its tree dies with killTree
    // Windows: Git's own bash (a bare `bash` on PATH may be WSL's)
    let bash = 'bash'; if (process.platform === 'win32') try { bash = resolve(execFileSync('git', ['--exec-path'], { encoding: 'utf8', windowsHide: true }).trim(), '..', '..', '..', 'usr', 'bin', 'bash.exe'); } catch { /* no git: skipped below */ }
    const pf = join(dir, 'node.pid'), node = `"${process.execPath.replaceAll('\\', '/')}" -e "require('fs').writeFileSync(process.env.AP_PIDFILE,''+process.pid);setInterval(()=>{},1000)"`;
    for (const [tool, sh, args] of [['Bash', bash, ['-c']], ['PowerShell', 'pwsh', ['-NoProfile', '-Command']]] as const) {
      const cmd = bg((tool === 'PowerShell' ? '& ' : '') + node, 's1', tool)!.command;
      const p = spawn(sh, [...args, cmd], { windowsHide: true, stdio: 'ignore', env: { ...process.env, AP_PIDFILE: pf } });
      const started = await new Promise<boolean>(r => { p.once('error', () => r(false)); p.once('spawn', () => r(true)); });
      if (!started) { console.log(`agent-procs: no ${sh} here, ${tool} prefix not run`); rmSync(join(dir, 's1.jsonl'), { force: true }); continue; }
      kids.push(p.pid!);
      let r: Row | undefined; for (let t = 0; t < 15000 && !r?.pid; t += 100) { await sleep(100); r = rows('s1', c)[0]; }
      assert.ok(r?.pid && alive(r.pid), `${tool}: the shell wrote a live pid: ${JSON.stringify(r)}`);
      assert.ok(Math.abs(r.at! - Date.now() / 1000) < 120, `${tool}: the shell wrote its start time: ${r.at}`);
      let np = 0; for (let t = 0; t < 15000 && !np; t += 100) { await sleep(100); try { np = +readFileSync(pf, 'utf8'); } catch { /* not yet */ } }
      kids.push(r.pid, np); assert.ok(np && alive(np), `${tool}: the command itself runs`);
      assert.equal(killAgent('s1', c), 1); assert.ok(await gone([r.pid, p.pid!, np]), `${tool}: the recorded tree is gone, the command with it`);
      rmSync(join(dir, 's1.jsonl')); rmSync(pf);
    }

    // stop: told first, nothing killed; then `wait` keeps it (interim stop), or a second stop kills the whole tree (final stop)
    const rec = (agent: string, pid: number, o: Partial<Row> = {}) => put(agent, c, { id: `r${pid}`, agent, t: c.now, cmd: 'x', pid, at: nowS(), ...o });
    const [w1, w1g] = await tree(), [f1, f1g] = await tree(), [k1, k1g] = await tree();
    rec('wa', w1); rec('fi', f1); rec('fi', k1, { keep: true });
    assert.deepEqual(stop({ agent_id: 'none' }, c), { killed: [] }, 'an agent without shells stops freely');
    const s1 = stop({ agent_id: 'fi', stop_hook_active: true }, c);   // another hook continued the turn: still told first
    assert.ok(s1.block?.includes(`pid ${f1} `) && !s1.block.includes(`pid ${k1} `) && !s1.killed.length && alive(f1) && alive(f1g), 'first stop: told, nothing killed, kept not listed');
    assert.ok(stop({ agent_id: 'fi', stop_hook_active: false }, c).block && alive(f1), 'a fresh stop asks again');
    assert.ok(stop({ agent_id: 'wa' }, c).block);
    assert.equal(mark('wa', c, 'wait'), 1);
    assert.deepEqual(stop({ agent_id: 'wa', stop_hook_active: true }, c), { killed: [] }); assert.ok(alive(w1) && alive(w1g), 'interim stop: the awaited tree lives');
    assert.deepEqual(stop({ agent_id: 'fi', stop_hook_active: true }, c).killed, [f1]);
    assert.ok(await gone([f1, f1g]), 'final stop: child and grandchild gone'); assert.ok(alive(k1) && alive(k1g) && alive(w1), '# keep and the other agent survive');
    assert.deepEqual(stop({ agent_id: 'fi', stop_hook_active: true }, c), { killed: [] }, 'dead pid: no-op');
    assert.deepEqual(list(c).map(r => `${r.agent} ${r.pid} ${r.state}`).sort(), [`fi ${k1} keep`, `wa ${w1} wait`].sort(), 'the ledger lists kept and awaited shells');

    // a pid reused after our shell ended is not ours: not listed, never killed
    const [u1] = await tree();
    rec('re', u1, { at: 1000 });
    const later: Ctx = { ...c, procs: () => [{ pid: u1, start: new Date(5_000_000).toISOString() }] };
    assert.equal(liveRows('re', later).length, 0); assert.equal(killAgent('re', later), 0); assert.ok(alive(u1), 'reused pid untouched');
    assert.equal(liveRows('re', { ...c, procs: () => [{ pid: u1, start: new Date(999_000).toISOString() }] }).length, 1, 'same process: ours');
    rmSync(join(dir, 're.jsonl'));

    // fail closed: a row without start time, or a lister that answers nothing, is never killed by the stop or the sweep; the explicit kill still works
    const [z1] = await tree();
    rec('fc', z1, { at: undefined, told: true });
    assert.ok(!stop({ agent_id: 'fc', stop_hook_active: true }, c).killed.length && alive(z1), 'no at: stop kills nothing');
    rmSync(join(dir, 'fc.jsonl')); rec('fc', z1, { told: true });
    const blind: Ctx = { ...c, procs: () => [] };
    assert.ok(!stop({ agent_id: 'fc', stop_hook_active: true }, blind).killed.length && alive(z1), 'lister empty: stop kills nothing');
    assert.equal(sweep({ ...blind, now: T0 + MAX_H * 3600e3 + 1000 }), 0); assert.ok(alive(z1), 'lister empty: sweep kills nothing');
    assert.equal(liveRows('fc', blind).length, 1, 'lax view still lists it');
    // never a tree with the game in it
    const game: Ctx = { ...c, procs: () => [...c.procs(), { pid: 999999, ppid: z1, name: 'TS3W.exe', start: new Date(Date.now() - 60e3).toISOString() }] };
    assert.equal(killAgent('fc', game), 0); assert.ok(alive(z1), 'tree with TS3W.exe not killed');
    assert.equal(killAgent('fc', c), 1, 'without the game it is'); assert.ok(await gone([z1]));
    rmSync(join(dir, 'fc.jsonl'));

    // sweep: a not kept tree past MAX_H is killed (also an awaited one), a kept one never; dead ledgers are removed
    assert.equal(sweep({ ...c, now: T0 + MAX_H * 3600e3 - 1000 }), 0); assert.ok(alive(w1) && existsSync(join(dir, 'fi.jsonl')));
    const kills: number[] = [];
    assert.equal(sweep({ ...c, now: T0 + MAX_H * 3600e3 + 1000, kill: p => { kills.push(p); return killTree(p); } }), 1);
    assert.deepEqual(kills, [w1]); assert.ok(await gone([w1, w1g]) && alive(k1), 'old awaited tree gone, kept alive');
    sweep({ ...c, now: T0 + 60e3 }); assert.ok(existsSync(join(dir, 'wa.jsonl')), 'a fresh ledger stays (its shell may not have written yet)');
    sweep({ ...c, now: T0 + 601e3 }); assert.ok(!existsSync(join(dir, 'wa.jsonl')) && existsSync(join(dir, 'fi.jsonl')), 'dead ledger removed, live one kept');
    // kill and keep by pid
    assert.equal(killAgent('fi', c), 0, 'kill never takes a kept shell');
    rec('fi', u1); assert.equal(mark('fi', c, 'keep', u1), 1); assert.equal(killAgent('fi', c), 0); assert.ok(alive(u1));
    rec('wk', u1, { wait: true }); assert.equal(killAgent('wk', c, 1), 0); assert.equal(killAgent('wk', c, u1), 1, 'kill takes an awaited shell');
    assert.ok(await gone([u1]));
  } finally { for (const p of kids) killTree(p); try { rmSync(dir, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 }); } catch { /* AV */ } }
  console.log('agent-procs self-check ok');
}

async function main() {
  const a = process.argv.slice(2);
  if (a.includes('--self-check')) return selfCheck();
  const c = realCtx();
  const inp: Input = a.length ? {} : JSON.parse(readFileSync(0, 'utf8'));
  if (inp.hook_event_name !== 'PreToolUse') lister = (await import('../../tools/harness/reap-watchers.ts')).listProcs;   // not on every Bash call
  if (a[0] === 'list') { const l = list(c); console.log(a.includes('--json') ? JSON.stringify(l) : l.map(r => `${r.state}\t${r.agent}\tpid ${r.pid}\t${age(r, c)}\t${r.cmd ?? ''}`).join('\n') || 'no live recorded shells'); return; }
  if (a[0] === 'sweep') { console.log(`agent-procs: ${sweep(c)} old tree(s) killed`); return; }
  if (a[0] === 'wait' || a[0] === 'keep' || a[0] === 'kill') {
    if (!okId(a[1])) { console.error(`usage: agent-procs.ts ${a[0]} <agent> [pid]`); process.exit(2); }
    const n = a[0] === 'kill' ? killAgent(a[1], c, +a[2] || undefined) : mark(a[1], c, a[0], +a[2] || undefined);
    console.log(`agent-procs: ${a[0]}: ${n} shell(s)`); return;
  }
  if (inp.hook_event_name === 'PreToolUse') {
    const u = wrap(inp, c);
    if (u) process.stdout.write(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PreToolUse', updatedInput: u } }));
  } else if (inp.hook_event_name === 'SubagentStop') {
    const r = stop(inp, c);
    if (r.killed.length) process.stderr.write(`agent-procs: killed ${r.killed.join(', ')} (agent ${inp.agent_id})\n`);
    if (r.block) process.stdout.write(JSON.stringify({ decision: 'block', reason: r.block }));
  }
}
if (process.argv[1] && resolve(process.argv[1]) === HOOK) main().catch(e => { process.stderr.write(`agent-procs: ${e?.message ?? e} (allowed)\n`); process.exit(process.argv.includes('--self-check') ? 1 : 0); });
