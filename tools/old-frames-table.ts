// Every released frame that drops on load in the working tree and is not proven sleep-free: which releases, whether it already
// dropped at an earlier ref, and the shortest call path to a sleep. The path is the call graph's answer (it over-approximates
// virtual calls), so a row says "may be in a save", not "is". `unknown`: an unresolved call, no path. Helpers and lambdas count
// too: tools/selftest/hookbodies compares hook methods only, but any dropped frame ends the task's action.
//   node tools/old-frames-table.ts <earlier ref> > docs/data/old-frames-drops.tsv      (needs game-copy/assemblies)
//   node tools/old-frames-table.ts --self-check
import { readFileSync } from 'node:fs';
import { loadStandalone, type Index } from './managed-callgraph.ts';
import { buildRef, compareFrames, INDEX, landing, methodsOf } from './old-frames.ts';
import { stableType } from './waiting-hook-locals.ts';
import { analyze } from './waiting-hook-sleep.ts';

type Row = { key: string; hook: boolean; drops: string[]; fresh: string[]; sleep: string; why: string };

// one row per frame; a second release that drops it adds to the row
// mutant: ["second release replaces the row", "rows.get(d.id) ?? ", ""]
function addDrop(rows: Map<string, Row>, d: { id: string; key: string; type: string }, base: string, fresh: boolean, sleep: string, why: string): void {
  const r = rows.get(d.id) ?? { key: d.key, hook: /Hooks?$/.test(d.type), drops: [], fresh: [], sleep, why };
  r.drops.push(base);
  if (fresh) r.fresh.push(base);
  rows.set(d.id, r);
}

const lines = (rows: Map<string, Row>): string[] => [...rows.values()].sort((x, y) => x.key < y.key ? -1 : x.key > y.key ? 1 : 0)
  .map(r => [r.key, r.hook ? 'hook' : 'helper', r.drops.join('+'), r.fresh.join('+') || '-', r.sleep, r.why].join('\t'));

function selfCheck(): void {
  const rows = new Map<string, Row>();
  const g = { id: '1', key: 'A.g', type: 'XHooks' };
  addDrop(rows, { id: '2', key: 'B.f', type: 'Helper' }, 'v1', false, 'no', '-');
  addDrop(rows, g, 'v1', true, 'yes', 'p');
  addDrop(rows, g, 'v2', false, 'yes', 'p');
  const got = lines(rows).join('|'), want = 'A.g\thook\tv1+v2\tv1\tyes\tp|B.f\thelper\tv1\t-\tno\t-';
  if (got !== want) { console.error(`self-check FAILED: ${JSON.stringify(got)}`); process.exit(1); }
  console.log('old-frames-table self-check ok');
}

function table(earlierRef: string): void {
  const ix = JSON.parse(readFileSync(INDEX, 'utf8')) as Index;
  const head = methodsOf(buildRef(null), ix), earlier = methodsOf(buildRef(earlierRef), ix);
  const rows = new Map<string, Row>();
  for (const base of ['v0.3.5', 'v0.3.6']) {
    const dll = buildRef(base), a = loadStandalone(dll, 'Ts3Fixes'), { ownCls } = analyze(a, ix);
    const byId = new Map(a.methods.map(m => [stableType(m.id), m]));
    for (const d of compareFrames(methodsOf(dll, ix), head).dropped) {
      const c = ownCls(byId.get(d.id)!);
      addDrop(rows, d, base, !!landing(d, earlier), c.cls, c.why);
    }
  }
  console.log(['method', 'hook class', 'drops frames of', `new since ${earlierRef}`, 'can sleep', 'shortest path'].join('\t'));
  for (const line of lines(rows)) console.log(line);
}

const arg = process.argv[2];
if (arg === '--self-check') selfCheck();
else if (arg) table(arg);
else { console.error('usage: old-frames-table.ts <earlier ref> | --self-check'); process.exit(2); }
