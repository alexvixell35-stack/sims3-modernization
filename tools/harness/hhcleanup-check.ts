// Repro steps of hhcleanup-keep (docs/handoff/hhcleanup-keep-1229.md):
//   hh_damage {}                     list the households, then agent damage_households
//   hh_check {record: known|unknown, no Sim leaves a normal household: the shared Sim stays listed in both, and the Sim
//             first?: true}          exists once (one description, one Sim object; count_sim). `record` is what the
//                                    cleanup's log line of this load must say; `first` (first load of the damage): one
//                                    log line per damaged household, else the damage did not survive save and load.
//                                    'unknown' = this load found no sidecar. The load then records the active household
//                                    before the cleanup runs, so the line may also say known n=1: only that household
//   hh_forget {name}                 delete the played-household sidecar of our own test save (first load with the mod)
// Self-check: node tools/harness/hhcleanup-check.ts --self-check
import assert from 'node:assert/strict';
import { readdirSync, rmSync } from 'node:fs';
import { join, resolve } from 'node:path';

export type Hh = { id: string; name: string; sims: string[]; strays: string[]; kinds: string[] };
export type Damage = Record<'played' | 'both' | 'shared_sim' | 'stray_sim' | 'dup' | 'null' | 'noproxy_old' | 'noproxy' | 'empty', string>;
type Res = { ok: boolean; result?: string; error?: string };

const normal = (h: Hh) => h.kinds.every(k => k === 'empty');

export function checkHouseholds(before: Hh[], now: Hh[], d: Damage): string[] {
  const fail: string[] = [];
  const byId = new Map(now.map(h => [h.id, h]));
  const listed = new Map<string, string[]>();
  for (const h of now) {
    if (new Set(h.sims).size !== h.sims.length || h.sims.includes('null')) fail.push(`household ${h.id} "${h.name}" has a duplicate or null entry`);
    for (const s of new Set(h.sims)) if (s !== 'null') listed.set(s, [...listed.get(s) ?? [], h.id]);
  }
  for (const h of before) {
    if (!h.sims.length || !normal(h)) continue;
    const id = h.id === d.noproxy_old ? d.noproxy : h.id;
    const got = byId.get(id);
    if (!got) { fail.push(`GONE household ${id} "${h.name}"`); continue; }
    const want = new Set(h.sims);
    if (id === d.both) want.add(d.shared_sim);
    const missing = [...want].filter(s => !got.sims.includes(s)), extra = got.sims.filter(s => !want.has(s));
    if (missing.length || extra.length) fail.push(`household ${id} "${h.name}" missing {${missing.join(' ')}} extra {${extra.join(' ')}}`);
    // the shared Sim can point to only one of its two households; every other stray pointer must be repaired
    const strays = got.strays.filter(s => s !== d.shared_sim);
    if (strays.length) fail.push(`household ${id} "${h.name}": Sims pointing elsewhere {${strays.join(' ')}}`);
  }
  for (const [s, at] of listed) {
    const want = s === d.shared_sim ? 2 : 1;
    if (at.length !== want) fail.push(`Sim ${s} is in ${at.length} households (${at.join(' ')}), want ${want}`);
  }
  if (byId.has(d.empty)) fail.push(`the empty control household ${d.empty} is still there`);
  return fail;
}

// The product line of each cleanup run (bugfix/hhcleanup-review-1229). Its one place here.
const AT_CLEANUP = /hhcleanup: at cleanup saveId=(yes|no) played=(known|unknown) n=(\d+)/g;

export function checkLog(log: string, seen: number, d: Damage, record: 'known' | 'unknown', first: boolean): string[] {
  const fail: string[] = [];
  const at = [...log.matchAll(AT_CLEANUP)];
  if (at.length <= seen) fail.push('no new "hhcleanup: at cleanup" line for this load');
  else {
    const [, id, played, n] = at.at(-1)!;
    const load = log.slice(seen ? at[seen - 1].index : 0, at.at(-1)!.index);
    const noFile = /played: Repro-hhcleanup-keep-[\w-]+\.sims3: no file yet, empty set/.test(load);
    const onlyActive = n === '1' && new RegExp(`played: added hh=${d.played} to Repro-hhcleanup-keep-`).test(load);
    const ok = record === 'known' ? played === 'known' && id === 'yes' : noFile && (played === 'unknown' || onlyActive);
    if (!ok) fail.push(`at cleanup saveId=${id} played=${played} n=${n} noFile=${noFile}, wrong for record ${record}`);
  }
  if (!first) return fail;
  const need: [string, string][] = [[d.null, 'removed null member entries'], [d.dup, 'removed a duplicate member entry'],
    [d.noproxy, 'made its missing link object again'], [d.noproxy, 'removed a duplicate member entry']];
  for (const [hh, what] of need)
    if (!new RegExp(`hhcleanup: hh=${hh} [^\r\n]*: ${what}`).test(log)) fail.push(`damage not there after save and load: hh=${hh} has no "${what}" line`);
  // wording of the new product line is not fixed yet: any line of either household that says "listed"
  if (!new RegExp(`hhcleanup: hh=(${d.both}|${d.played}) [^\r\n]*listed`).test(log)) fail.push('the Sim in two households was not logged');
  return fail;
}

// The Sim in two lists must still be one Sim: one description and one object in the world.
export function checkCount(c: { lists: number; descriptions: number; bodies: number }): string[] {
  return c.lists === 2 && c.descriptions === 1 && c.bodies === 1 ? []
    : [`shared Sim: lists=${c.lists} descriptions=${c.descriptions} objects=${c.bodies}, want 2/1/1`];
}

let before: Hh[] | undefined, damage: Damage | undefined, seen = 0;

export async function hhStep(cmd: string, args: any, ag: (c: string, a?: object) => Promise<any>, user: string, out: (l: string) => void, log: () => string): Promise<Res> {
  if (cmd === 'hh_forget') {
    if (!/^Repro-hhcleanup-keep-[\w-]+$/.test(args.name ?? '')) return { ok: false, error: 'hh_forget: only Repro-hhcleanup-keep- saves' };
    const dir = join(user, 'ts3native', 'played');
    const files = readdirSync(dir).filter(f => f.startsWith(args.name) && f.endsWith('.txt'));
    for (const f of files) rmSync(join(dir, f));
    return files.length ? { ok: true, result: `forgot ${files.join(' ')}` } : { ok: false, error: `hh_forget: no sidecar for ${args.name} in ${dir}` };
  }
  const l = await ag('list_households', { include_special: true });
  if (!l.ok) return l;
  if (!Array.isArray(l.result) || !l.result.length || !l.result.every((h: any) => Array.isArray(h?.sims) && Array.isArray(h?.strays)))
    return { ok: false, error: `${cmd}: list_households gave no households with sims and strays (old agent package?)` };
  if (cmd === 'hh_damage') {
    const r = await ag('damage_households');
    if (!r.ok) return r;
    before = l.result; damage = r.result; seen = [...log().matchAll(AT_CLEANUP)].length;
    return { ok: true, result: `damaged ${JSON.stringify(damage)}` };
  }
  if (!before || !damage) return { ok: false, error: 'hh_check: no hh_damage before it' };
  if (args.record !== 'known' && args.record !== 'unknown') return { ok: false, error: 'hh_check: record is known or unknown' };
  const n = await ag('count_sim', { sim: damage.shared_sim });
  if (!n.ok) return n;
  out(`  shared Sim count ${JSON.stringify(n.result)}`);
  const text = log();
  const fail = [...checkLog(text, seen, damage, args.record, args.first === true), ...checkHouseholds(before, l.result, damage), ...checkCount(n.result as any)];
  seen = [...text.matchAll(AT_CLEANUP)].length;
  for (const f of fail) out(`  ${f}`);
  return fail.length ? { ok: false, error: `hh_check FAIL (${fail.length}): ${fail.join(' | ').slice(0, 1500)}` }
    : { ok: true, result: `households ${l.result.length}, all repaired, nobody moved (record ${args.record})` };
}

// mutant: ["a lost household passes", "fail.push(`GONE household", "void (`GONE household"]
// mutant: ["a stale cleanup line passes", "at.length <= seen", "at.length < seen"]
// mutant: ["a record from a file passes", "noFile && (played", "(played"]
// mutant: ["damage that did not survive passes", "fail.push(`damage not there", "void (`damage not there"]
// mutant: ["a moved shared Sim passes", "s === d.shared_sim ? 2 : 1", "s === d.shared_sim ? 1 : 1"]
// mutant: ["a second Sim object passes", "c.bodies === 1 ?", "c.bodies >= 1 ?"]
if (process.argv[1] && resolve(process.argv[1]) === import.meta.filename && process.argv.includes('--self-check')) {
  const hh = (id: string, sims: string[], extra: Partial<Hh> = {}): Hh => ({ id, name: `n${id}`, sims, strays: [], kinds: sims.length ? [] : ['empty'], ...extra });
  const d: Damage = { played: 'p', both: 'b', shared_sim: 'p1', stray_sim: 'p2', dup: 'd', null: 'n', noproxy_old: 'o', noproxy: 'x', empty: 'e' };
  const base = [hh('p', ['p1', 'p2']), hh('b', ['b1']), hh('o', ['o1'])];
  const two = hh('b', ['b1', 'p1'], { strays: ['p1'] });
  const good = [hh('p', ['p1', 'p2']), two, hh('x', ['o1'])];
  assert.deepEqual(checkHouseholds(base, good, d), []);
  const bad = (now: Hh[], re: RegExp) => assert.match(checkHouseholds(base, now, d).join(' | '), re);
  bad(good.slice(0, 2), /GONE household x/);
  bad([good[0], hh('b', ['b1']), good[2]], /household b .*missing \{p1\}/);
  bad([hh('p', ['p2']), two, good[2]], /household p .*missing \{p1\}/);
  bad([hh('p', ['p1']), hh('b', ['b1', 'p1', 'p2']), good[2]], /household p .*missing \{p2\}/);
  bad([good[0], hh('b', ['b1', 'p1', 'b1']), good[2]], /duplicate or null/);
  bad([good[0], hh('b', ['b1', 'p1', 'null']), good[2]], /duplicate or null/);
  bad([hh('p', ['p1', 'p2'], { strays: ['p2'] }), two, good[2]], /pointing elsewhere \{p2\}/);
  bad([...good, hh('e', [])], /empty control/);
  const line = (p: string) => `hhcleanup: at cleanup saveId=yes played=${p} n=3\n`;
  const rep = (h: string, w: string) => `hhcleanup: hh=${h} "x" members=1: ${w}\n`;
  const all = line('known') + rep('n', 'removed null member entries') + rep('d', 'removed a duplicate member entry')
    + rep('x', 'made its missing link object again') + rep('x', 'removed a duplicate member entry')
    + rep('b', 'left a member listed here and in another household');
  assert.deepEqual(checkLog(all, 0, d, 'known', true), []);
  assert.match(checkLog(all, 1, d, 'known', false).join(), /no new/);
  assert.match(checkLog(line('unknown'), 0, d, 'known', false).join(), /wrong for record known/);
  assert.match(checkLog(line('known'), 0, d, 'unknown', false).join(), /wrong for record unknown/);
  const none = 'played: Repro-hhcleanup-keep-c.sims3: no file yet, empty set\n';
  const add = (h: string) => `played: added hh=${h} to Repro-hhcleanup-keep-c.sims3 (1 played)\n`;
  const one = 'hhcleanup: at cleanup saveId=yes played=known n=1\n';
  assert.deepEqual(checkLog(none + add('p') + one, 0, d, 'unknown', false), []);
  assert.deepEqual(checkLog(none + line('unknown'), 0, d, 'unknown', false), []);
  for (const log of [add('p') + one, none + one, none + add('b') + one, none + add('p') + line('known')])
    assert.match(checkLog(log, 0, d, 'unknown', false).join(), /wrong for record unknown/);
  assert.match(checkLog(none + add('p') + one + one, 1, d, 'unknown', false).join(), /wrong for record unknown/); // the file of an earlier load
  assert.equal(checkLog(line('known'), 0, d, 'known', true).length, 5);
  assert.match(checkLog(all.replace('hh=x "x" members=1: made', 'hh=xx "x" members=1: made'), 0, d, 'known', true).join(), /hh=x has no "made/);
  assert.deepEqual(checkCount({ lists: 2, descriptions: 1, bodies: 1 }), []);
  assert.ok(checkCount({ lists: 2, descriptions: 2, bodies: 1 }).length);
  assert.ok(checkCount({ lists: 2, descriptions: 1, bodies: 2 }).length);
  console.log('hhcleanup-check self-check ok');
}
