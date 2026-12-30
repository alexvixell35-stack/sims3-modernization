// Claude Code hook (SessionStart + UserPromptSubmit; rules-to-code F7): print "chain X: n untriaged" while probe-out/chain/attention.json
// (written by tools/harness/chain.ts, acknowledged by verdict.ts or `node tools/harness/attention.ts ack <chain>`) has open entries.
// On a prompt the list is printed only when it differs from what this session was last shown (session audit 12-29: 2244 repeats in 7 days, each
// reread on every later request); SessionStart (start, clear, compact) always prints it, so every open entry is in the context once and a new one shows at once.
// Same pattern as pr3-news.ts: fast, never blocks, exits 0 on any error, prints nothing when nothing is open. Entries are data for a human.
//   node .claude/hooks/chain-attention.ts --self-check
import { strict as assert } from 'node:assert';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';

type Att = { chain: string; queue: string; kind: string; why: string; ack?: string };
export function lines(file: string): string {
  let a: Att[] = []; try { const j = JSON.parse(readFileSync(file, 'utf8')); a = Array.isArray(j) ? j : []; } catch { return ''; }
  const open = new Map<string, Att[]>(); for (const x of a) if (x && !x.ack && x.chain) open.set(x.chain, [...(open.get(x.chain) ?? []), x]);
  return [...open].map(([c, v]) => `chain ${c}: ${v.length} untriaged (${[...new Set(v.map(x => x.kind))].join(', ')}; ${String(v[0].queue).slice(0, 60)}: ${String(v[0].why).slice(0, 90)}). Triage with verdict.ts, then: node tools/harness/attention.ts ack ${c}`).join('\n');
}

/** True when the text must be printed: at SessionStart, when it changed for this session, or when the state cannot be kept. Records what was shown. */
export function fresh(event: string, session: string, text: string, dir = tmpdir()): boolean {
  try {
    if (!session) return true;
    const f = join(dir, `ts3-chain-att-${session.replace(/[^\w-]/g, '')}.txt`), old = existsSync(f) ? readFileSync(f, 'utf8') : null;
    if (old !== text) writeFileSync(f, text); // an emptied list is recorded too, so the same entry opening again is shown again
    return event === 'SessionStart' || old !== text;
  } catch { return true; }
}

function selfCheck() {
  const d = mkdtempSync(join(tmpdir(), 'chain-att-')), f = join(d, 'attention.json');
  try {
    assert.equal(lines(f), '', 'no file: nothing printed'); writeFileSync(f, '{bad'); assert.equal(lines(f), '', 'garbage: nothing printed');
    writeFileSync(f, JSON.stringify([{ chain: 'c1', queue: 'qa', kind: 'FAIL', why: 'exit 1' }, { chain: 'c1', queue: 'qb', kind: 'STALE-PIN', why: 'w' }, { chain: 'c2', queue: 'qc', kind: 'FAIL', why: 'x', ack: '2026-12-21' }]));
    const t = lines(f); assert.match(t, /^chain c1: 2 untriaged \(FAIL, STALE-PIN; qa: exit 1\)/); assert.doesNotMatch(t, /c2/, 'acknowledged entries are silent'); assert.match(t, /attention\.ts ack c1$/);
    assert.equal(fresh('UserPromptSubmit', 's1', t, d), true, 'first prompt of a session: shown');
    assert.equal(fresh('UserPromptSubmit', 's1', t, d), false, 'same list again: silent');
    assert.equal(fresh('UserPromptSubmit', 's2', t, d), true, 'another session has its own state');
    assert.equal(fresh('SessionStart', 's1', t, d), true, 'session start, clear or compact: always shown');
    assert.equal(fresh('UserPromptSubmit', 's1', t + '\nchain c3: 1 untriaged', d), true, 'a new failure: shown at once');
    fresh('UserPromptSubmit', 's1', '', d); assert.equal(fresh('UserPromptSubmit', 's1', t, d), true, 'acknowledged, then open again: shown');
    assert.equal(fresh('UserPromptSubmit', '', t, d), true, 'no session id: shown');
    assert.equal(fresh('UserPromptSubmit', 's9', t, join(d, 'missing', 'dir')), true, 'state cannot be written: shown');
    assert.equal(fresh('UserPromptSubmit', '../../x', t, d), true); assert.ok(existsSync(join(d, 'ts3-chain-att-x.txt')), 'session id cannot leave the folder');
  } finally { rmSync(d, { recursive: true, force: true }); }
  console.log('chain-attention self-check ok');
}

if (process.argv.includes('--self-check')) selfCheck();
else {
  try {
    const input = (() => { try { return JSON.parse(readFileSync(0, 'utf8') || '{}'); } catch { return {}; } })();
    const main = dirname(execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { cwd: input.cwd || process.cwd(), encoding: 'utf8', windowsHide: true, timeout: 5000, stdio: ['ignore', 'pipe', 'ignore'] }).trim());
    const f = join(main, 'probe-out', 'chain', 'attention.json'), t = existsSync(f) ? lines(f) : '';
    if (fresh(String(input.hook_event_name ?? ''), String(input.session_id ?? ''), t) && t) process.stdout.write(t + '\n');
  } catch { /* never blocks */ }
}
