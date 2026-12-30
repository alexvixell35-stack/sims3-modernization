// Claude Code hook (SubagentStop for ts3-fail-triage and ts3-lane-builder; rules-to-code L4, hole 1 of F6): a bugfix/* branch with a fix commit
// that touches repro, harness, fix or native code must have a fix-ledger row (docs/data/fix-ledger.jsonl) with a real sha at or after that commit,
// or propagate.ts never carries the fix into the queued tests of a live chain. No row: the stop is blocked once with the exact command.
//   Passes: not a bugfix/* branch; no code commit (docs only); a row names the branch with a sha that contains the newest code commit;
//           a second stop (stop_hook_active); any hook error (fail open).
//   Registered in .claude/settings.json (SubagentStop), resolved via the git common dir like the other hooks.
//   node .claude/hooks/ledger-row-stop.ts --self-check
import { strict as assert } from 'node:assert';
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';

export type Input = { hook_event_name?: string; agent_type?: string; stop_hook_active?: boolean; cwd?: string };
export type Row = { branch?: string; commit?: string };
export type Probe = { branch: string; codeCommits: string[]; files: string[]; ledger: Row[]; isAncestor: (a: string, b: string) => boolean };
const AGENTS = /^(ts3-fail-triage|ts3-lane-builder)$/;
export const CODE = ['tools', 'mods', 'native', '.claude/hooks'];
const isSha = (c: unknown) => typeof c === 'string' && /^[0-9a-f]{7,40}$/i.test(c);

export function decide(i: Input, p: Probe): { decision: 'block'; reason: string } | null {
  if (i.hook_event_name === 'SubagentStop' && !AGENTS.test(i.agent_type ?? '')) return null;
  if (!p.branch.startsWith('bugfix/') || !p.codeCommits.length) return null;
  const newest = p.codeCommits[0]; // git log order: newest first
  if (p.ledger.some(r => r.branch === p.branch && isSha(r.commit) && (r.commit === newest || p.isAncestor(newest, r.commit!)))) return null;
  if (i.stop_hook_active) return null; // asked once
  const kind = p.files.length && p.files.every(f => /^(tools\/|\.claude\/hooks\/)/.test(f)) ? 'harness' : 'game';
  return { decision: 'block', reason: `Fix ledger row missing for ${p.branch}: it has code commits (${p.files.slice(0, 3).join(', ')}) and no row with a real sha at or after ${newest.slice(0, 9)}. Without the row the fix never reaches the queued tests of a live chain. Run from the main checkout: node tools/harness/propagate.ts add ${p.branch} --kind ${kind} --scope all  (scope: "all" or comma tokens of queue names; "pending" is refused). Then stop again.` };
}

const git = (cwd: string, ...a: string[]) => execFileSync('git', a, { cwd, encoding: 'utf8', windowsHide: true, timeout: 20000, stdio: ['ignore', 'pipe', 'ignore'] }).trim();
function probe(cwd: string): Probe {
  const branch = git(cwd, 'rev-parse', '--abbrev-ref', 'HEAD'), main = dirname(git(cwd, 'rev-parse', '--path-format=absolute', '--git-common-dir'));
  const base = ['master', 'main'].find(b => { try { git(cwd, 'rev-parse', '--verify', b); return true; } catch { return false; } }) ?? 'master';
  const codeCommits = git(cwd, 'log', '--format=%H', `${base}..HEAD`, '--', ...CODE).split('\n').filter(Boolean);
  const files = codeCommits.length ? git(cwd, 'diff', '--name-only', `${base}...HEAD`, '--', ...CODE).split('\n').filter(Boolean) : [];
  const f = join(main, 'docs', 'data', 'fix-ledger.jsonl');
  const ledger: Row[] = existsSync(f) ? readFileSync(f, 'utf8').split('\n').flatMap(l => { try { return l.trim() ? [JSON.parse(l)] : []; } catch { return []; } }) : [];
  return { branch, codeCommits, files, ledger, isAncestor: (a, b) => { try { execFileSync('git', ['merge-base', '--is-ancestor', a, b], { cwd, windowsHide: true, timeout: 20000, stdio: 'ignore' }); return true; } catch { return false; } } };
}

function selfCheck() {
  const P = (x: Partial<Probe> = {}): Probe => ({ branch: 'bugfix/x', codeCommits: ['ccc1111', 'bbb2222'], files: ['tools/harness/a.ts'], ledger: [], isAncestor: () => false, ...x });
  const I = (x: Input = {}): Input => ({ hook_event_name: 'SubagentStop', agent_type: 'ts3-fail-triage', ...x });
  const r = decide(I(), P())!; assert.equal(r.decision, 'block'); assert.match(r.reason, /propagate\.ts add bugfix\/x --kind harness --scope all/);
  assert.match(decide(I(), P({ files: ['native/ts3native/a.cpp'] }))!.reason, /--kind game/, 'native code = game fix');
  assert.equal(decide(I(), P({ branch: 'feature/x' })), null, 'only bugfix branches');
  assert.equal(decide(I(), P({ codeCommits: [], files: [] })), null, 'docs-only branch');
  assert.equal(decide(I({ agent_type: 'ts3-lean' }), P()), null, 'other agents are not asked');
  assert.equal(decide(I({ agent_type: 'ts3-lane-builder' }), P())?.decision, 'block');
  assert.equal(decide(I({ hook_event_name: 'Stop', agent_type: undefined }), P())?.decision, 'block', 'a main-session Stop on a bugfix branch is asked too');
  assert.equal(decide(I(), P({ ledger: [{ branch: 'bugfix/x', commit: 'ccc1111' }] })), null, 'row at the newest code commit');
  assert.equal(decide(I(), P({ ledger: [{ branch: 'bugfix/x', commit: 'ddd3333' }], isAncestor: (a, b) => a === 'ccc1111' && b === 'ddd3333' })), null, 'row after the newest code commit');
  assert.equal(decide(I(), P({ ledger: [{ branch: 'bugfix/x', commit: 'bbb2222' }] }))?.decision, 'block', 'row older than the newest code commit: a later fix is not carried');
  assert.equal(decide(I(), P({ ledger: [{ branch: 'bugfix/x', commit: 'pending' }] }))?.decision, 'block', 'pending is no row');
  assert.equal(decide(I(), P({ ledger: [{ branch: 'bugfix/y', commit: 'ccc1111' }] }))?.decision, 'block', 'another branch\'s row');
  assert.equal(decide(I({ stop_hook_active: true }), P()), null, 'asked once');
  console.log('ledger-row-stop self-check ok');
}

if (process.argv.includes('--self-check')) selfCheck();
else if (process.argv[1]?.replace(/\\/g, '/').endsWith('ledger-row-stop.ts')) {
  try {
    const i: Input = JSON.parse(readFileSync(0, 'utf8') || '{}'), out = decide(i, probe(i.cwd || process.cwd()));
    if (out) process.stdout.write(JSON.stringify(out));
  } catch { /* fail open */ }
}
