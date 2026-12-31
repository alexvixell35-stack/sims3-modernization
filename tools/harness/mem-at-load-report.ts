// Memory at world load, grouped by queue / build / world, clouding ON vs OFF where both exist (memAtLoad queue key, mem-at-load.ts).
// Reads probe-out/memload/*.json (one per memAtLoad job). Numbers are MB at the first world load, before any timing window.
//   node tools/harness/mem-at-load-report.ts [--dir <memload dir>] [--queue <substr>]
//   node tools/harness/mem-at-load-report.ts --self-check
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { parseArgs } from 'node:util';
import assert from 'node:assert/strict';
import { MEMLOAD_DIR, parseMemAtLoad } from './mem-at-load.ts';

type Row = { queue: string; job: string; asi?: string; save?: string; date?: string; commit: number | null; priv: number | null; big: number | null;
  cats: Record<string, number | null>; cloud: { on: boolean; lots: number | null; heldObjects: number } };
const n = (x: number | null | undefined) => (typeof x === 'number' ? String(Math.round(x)) : '?');
const d = (a: number | null | undefined, b: number | null | undefined) => (typeof a === 'number' && typeof b === 'number' ? `${Math.round(a - b) > 0 ? '+' : ''}${Math.round(a - b)}` : '?');
const build = (a?: string) => (a ?? '?').replace(/^.*[\\/]/, '');
const CATS = ['images', 'boehm', 'eaHeapCom', 'resourceCache', 'stacks', 'mapped', 'mimalloc', 'other'];

export function report(rows: Row[]): string {
  const out: string[] = [];
  const groups = new Map<string, Row[]>();
  for (const r of rows) { const k = `${r.queue} | ${build(r.asi)} | ${r.save ?? '?'}`; (groups.get(k) ?? groups.set(k, []).get(k)!).push(r); }
  for (const [k, g] of [...groups].sort()) {
    out.push(`### ${k}`, '', `| job | clouding | commit | private | largest free | ${CATS.join(' | ')} | clouded lots | held objs |`, `|${'---|'.repeat(8 + CATS.length)}`);
    for (const r of g) out.push(`| ${r.job} | ${r.cloud.on ? 'ON' : 'OFF'} | ${n(r.commit)} | ${n(r.priv)} | ${n(r.big)} | ${CATS.map(c => n(r.cats[c])).join(' | ')} | ${r.cloud.lots ?? '-'} | ${r.cloud.heldObjects || '-'} |`);
    const on = g.filter(r => r.cloud.on).at(-1), off = g.filter(r => !r.cloud.on).at(-1);
    out.push('', on && off ? `clouding gain (OFF -> ON, MB; negative = ON uses less): commit ${d(on.commit, off.commit)}, private ${d(on.priv, off.priv)}, largest free ${d(on.big, off.big)} (positive = more room), ${CATS.map(c => `${c} ${d(on.cats[c], off.cats[c])}`).join(', ')}`
      : `no ON/OFF pair for this group yet (${on ? 'OFF' : 'ON'} arm missing)`, '');
  }
  return out.length ? out.join('\n') : 'no memAtLoad rows (probe-out/memload is empty)';
}

// queue.ts job log copies: <queue>-<date>-<job>-<HHMM>-ts3native.log
export const LOG_NAME = /^(.+?)-(\d{4}-\d{2}-\d{2})-(.*memload.*?)-\d{4}-ts3native\.log$/;
// Fallback for queues run by a queue.ts without the memAtLoad key (a chain pinned to an older worktree): jobs whose id contains
// "memload" are read from their log copies; the build is unknown there, so one group per queue.
export function logRows(qdir: string, have: Set<string>): Row[] {
  if (!existsSync(qdir)) return [];
  const rows: Row[] = [];
  for (const f of readdirSync(qdir)) {
    const m = LOG_NAME.exec(f);
    if (!m || have.has(`${m[1]}__${m[3]}`)) continue;
    const ml = parseMemAtLoad(readFileSync(join(qdir, f), 'utf8'));
    if (ml) rows.push({ queue: m[1], job: m[3], date: m[2], commit: ml.commit, priv: ml.priv, big: ml.big, cats: ml.cats, cloud: ml.cloud });
  }
  return rows;
}

export function loadRows(dir = MEMLOAD_DIR, queue = ''): Row[] {
  const rows = existsSync(dir) ? readdirSync(dir).filter(f => f.endsWith('.json')).map(f => JSON.parse(readFileSync(join(dir, f), 'utf8')) as Row) : [];
  rows.push(...logRows(join(dir, '..', 'queue'), new Set(rows.map(r => `${r.queue}__${r.job}`))));
  return rows.filter(r => r.queue.includes(queue));
}

if (process.argv[2] === '--self-check') {
  const mk = (job: string, on: boolean, commit: number, big: number): Row => ({ queue: 'q', job, asi: 'game-copy/a.asi', save: 'Baseline-BP', commit, priv: commit - 300, big,
    cats: { images: 160, boehm: 350, eaHeapCom: on ? 500 : 560, resourceCache: 200, stacks: 77, mapped: 214, mimalloc: 192, other: 100 }, cloud: { on, lots: on ? 30 : 0, heldObjects: on ? 2500 : 0 } });
  const t = report([mk('bp-on', true, 1400, 1900), mk('bp-off', false, 1550, 1800)]);
  assert.match(t, /### q \| a\.asi \| Baseline-BP/);
  assert.match(t, /commit -150, private -150, largest free \+100/);
  assert.match(t, /eaHeapCom -60/);
  assert.match(report([mk('bp-on', true, 1, 1)]), /OFF arm missing/);
  assert.ok(LOG_NAME.test('mem-q-2026-12-12-bp-memload-off-0714-ts3native.log') && !LOG_NAME.test('mem-q-2026-12-12-bp-fargate-closed-0714-ts3native.log'));
  assert.deepEqual(LOG_NAME.exec('far-gate-1208y-2026-12-12-bp-memload-on-0714-ts3native.log')!.slice(1), ['far-gate-1208y', '2026-12-12', 'bp-memload-on']);
  assert.equal(report([]), 'no memAtLoad rows (probe-out/memload is empty)');
  console.log('mem-at-load-report self-check PASS');
} else {
  const { values } = parseArgs({ options: { dir: { type: 'string' }, queue: { type: 'string' } } });
  console.log(report(loadRows(values.dir, values.queue ?? '')));
}
