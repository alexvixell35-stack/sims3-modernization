// Static order/name rules of repros.json steps, read from the agent handlers and npc-ledger.ts (docs/handoff/repro-faults-1213.md).
//   node tools/harness/repro-order-check.ts               scan every repro, print hits (exit 1 on a hit not in repro-order-known.json)
//   node tools/harness/repro-order-check.ts --self-check  fixtures + mutants (run-mutants.ts)
// Rules: scratch saves are named Repro-<letters, digits, dashes> (save_game, desim_save/npc_ledger save, delete_scratch, stage_save: the agent or
// scratch-files.ts refuses anything else); npc_ledger check/report/list/returns/homes-in/save needs an earlier mark or fade-save of the same ledger
// name; items-check needs an earlier items-base; load_save of a scratch save needs an earlier save_game of that name unless the repro never saves it.
import assert from 'node:assert/strict';
import { readFileSync, existsSync } from 'node:fs';

const SCRATCH = /^Repro-[A-Za-z0-9-]+$/, NEEDS_LEDGER = ['check', 'report', 'list', 'returns', 'homes-in', 'save'], MAKES_LEDGER = ['mark', 'fade-save'];
const flat = (steps: any[]): any[] => steps.flatMap(s => [s, ...(s.loop?.steps ? flat(s.loop.steps) : []), ...(s.steps ? flat(s.steps) : [])]);

// another: ledger names another repro makes (a check job that loads the save of an earlier job reads that job's ledger: fine, but not a name nobody makes)
export function checkRepro(r: { id: string; steps: any[] }, another: { ledger: Set<string>; items: Set<string> } = { ledger: new Set(), items: new Set() }): string[] {
  const out: string[] = [], marked = new Set<string>(), items = new Set<string>(), saved = new Set<string>();
  const bad = (n: unknown, i: number, cmd: string) => { if (typeof n === 'string' && !SCRATCH.test(n)) out.push(`${r.id} step ${i} ${cmd}: scratch name "${n}" is refused (must match Repro-[A-Za-z0-9-]+)`); };
  flat(r.steps ?? []).forEach((s, i) => {
    const a = s.args ?? {};
    if (s.cmd === 'save_game') saved.add(String(a.name)); // any name is saved; only delete_scratch, stage_save and desim_save refuse a non-Repro- name
    if (s.cmd === 'delete_scratch') (a.saves ?? []).forEach((n: string) => bad(n, i, s.cmd));
    if (s.cmd === 'stage_save' || s.cmd === 'desim_save') bad(a.save ?? a.name, i, s.cmd);
    if (s.cmd === 'load_save' && typeof a.file === 'string' && /^Repro-/.test(a.file)) {
      const n = a.file.replace(/\.sims3$/, '');
      if (!SCRATCH.test(n)) bad(n, i, s.cmd);
    }
    if (s.cmd !== 'npc_ledger') return;
    if (['fade-save', 'timed-save'].includes(a.action)) bad(a.save, i, `${s.cmd} ${a.action}`);
    if (MAKES_LEDGER.includes(a.action)) marked.add(a.name);
    else if (a.action === 'items-base') items.add(a.name);
    else if (a.action === 'items-check' && !items.has(a.name) && !(another.items.has(a.name) && !own(r, 'items-base', a.name))) out.push(`${r.id} step ${i} npc_ledger items-check ${a.name}: no earlier items-base`);
    else if (NEEDS_LEDGER.includes(a.action) && !a.who && !marked.has(a.name) && !(another.ledger.has(a.name) && !own(r, MAKES_LEDGER, a.name))) out.push(`${r.id} step ${i} npc_ledger ${a.action} ${a.name}: no earlier mark or fade-save`);
  });
  return out;
}

// the repro makes this ledger itself (then it must do so before it reads it)
const own = (r: { steps: any[] }, act: string | string[], name: string) => flat(r.steps ?? []).some(s => s.cmd === 'npc_ledger' && [act].flat().includes(s.args?.action) && s.args?.name === name);
const known = (): string[] => existsSync(new URL('./repro-order-known.json', import.meta.url)) ? JSON.parse(readFileSync(new URL('./repro-order-known.json', import.meta.url), 'utf8')) : [];
export function scan(repros: any[], ok: string[] = known()): { hits: string[]; fresh: string[] } {
  const made = (acts: string[]) => new Set(repros.flatMap(r => flat(r.steps ?? [])).filter(s => s.cmd === 'npc_ledger' && acts.includes(s.args?.action)).map(s => s.args.name));
  const another = { ledger: made(MAKES_LEDGER), items: made(['items-base']) };
  const hits = repros.flatMap(r => checkRepro(r, another));
  return { hits, fresh: hits.filter(h => !ok.some(k => h.startsWith(k))) };
}

export function selfCheck(): void {
  const st = (cmd: string, args: any = {}) => ({ cmd, args }), L = (action: string, o: any = {}) => st('npc_ledger', { action, name: 'n', ...o });
  const hit = (steps: any[], re: RegExp) => { const h = checkRepro({ id: 'x', steps }); assert.ok(h.some(x => re.test(x)), `want ${re}, got ${JSON.stringify(h)}`); };
  const clean = (steps: any[]) => assert.deepEqual(checkRepro({ id: 'x', steps }), []);
  hit([st('delete_scratch', { saves: ['FarSmokeCloud-bp'] })], /scratch name "FarSmokeCloud-bp"/);
  clean([st('save_game', { name: 'Baseline-BP' })]);
  hit([st('delete_scratch', { saves: ['Repro-ok', 'Bad_name'] })], /"Bad_name"/);
  hit([L('fade-save', { save: 'Mine' })], /"Mine"/);
  hit([L('returns')], /returns n: no earlier mark/);
  hit([L('check'), L('mark')], /check n: no earlier mark/);
  hit([st('x'), L('items-check')], /items-check n: no earlier items-base/);
  hit([{ cmd: 'loop', loop: { steps: [L('check')] } }], /check n/);
  clean([st('delete_scratch', { saves: ['Repro-a-1'] }), L('mark'), L('returns'), L('save'), L('check'), st('save_game', { name: 'Repro-a-1' }), L('items-base'), L('items-check')]);
  const other = { ledger: new Set(['n']), items: new Set(['n']) };
  assert.deepEqual(checkRepro({ id: 'x', steps: [st('load_save'), L('check'), L('items-check')] }, other), [], 'the ledger of an earlier job');
  assert.equal(checkRepro({ id: 'x', steps: [L('check'), L('mark')] }, other).length, 1, 'own mark comes after');
  clean([L('check', { who: ['Sam'] }), L('fade-save', { save: 'Repro-x' }), L('homes-in')]);
  assert.deepEqual(scan([{ id: 'x', steps: [L('returns')] }], ['x step 0']).fresh, [], 'a known hit is not fresh');
  assert.equal(scan([{ id: 'x', steps: [L('returns')] }], []).fresh.length, 1);
  const real = scan(JSON.parse(readFileSync(new URL('./repros.json', import.meta.url), 'utf8')));
  assert.deepEqual(real.fresh, [], `repros.json order/name faults:\n${real.fresh.join('\n')}`);
  console.log(`repro-order-check self-check ok (${real.hits.length} known hit(s) in repros.json)`);
}

if (process.argv[1]?.endsWith('repro-order-check.ts')) {
  if (process.argv.includes('--self-check')) selfCheck();
  else { const s = scan(JSON.parse(readFileSync(new URL('./repros.json', import.meta.url), 'utf8'))); console.log(`${s.hits.length} hit(s), ${s.fresh.length} not known`); s.hits.slice(0, 60).forEach(h => console.log(h.slice(0, 220))); process.exit(s.fresh.length ? 1 : 0); }
}
// mutant: ["scratch name not checked","if (typeof n === 'string' && !SCRATCH.test(n))","if (false)"]
// mutant: ["fade-save does not make a ledger","const SCRATCH = /^Repro-[A-Za-z0-9-]+$/, NEEDS_LEDGER = ['check', 'report', 'list', 'returns', 'homes-in', 'save'], MAKES_LEDGER = ['mark', 'fade-save']","const SCRATCH = /^Repro-[A-Za-z0-9-]+$/, NEEDS_LEDGER = ['check', 'report', 'list', 'returns', 'homes-in', 'save'], MAKES_LEDGER = ['mark']"]
// mutant: ["ledger of another repro always excused","!(another.ledger.has(a.name) && !own(r, MAKES_LEDGER, a.name))","!another.ledger.has(a.name)"]
// mutant: ["ledger order not checked","!a.who && !marked.has(a.name)","false"]
// mutant: ["items order not checked","a.action === 'items-check' && !items.has(a.name)","false"]
// mutant: ["loop steps skipped","...(s.loop?.steps ? flat(s.loop.steps) : [])","...[]"]
