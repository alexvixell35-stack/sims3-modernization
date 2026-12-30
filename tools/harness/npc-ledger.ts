// repro.ts step "npc_ledger" (desimsave-1211): residents before a save against residents after a load, over a fresh game start.
//   {action:"clear", name}            delete the ledger file (first step of the job that makes the save)
//   {action:"mark", name}             remember each resident's last row with a Sim (before and after each hold)
//   {action:"save", name, minHeld}    just before the save: held = NPCs without a Sim now; fewer than minHeld fails (hollow)
//   {action:"list", name}             list the held NPCs' homes
//   {action:"homes-in", name}         after the load: page in the clouded home of every resident who had a Sim before and has none now
//                                     (args.who: the homes of these named residents instead, no ledger needed)
//   {action:"who", who, job, sim}     a kept save without a ledger: each named resident exists, job matches, sim: has a Sim
//   {action:"report", name}           the differences, never a failure
//   {action:"check", name}            after the load and page-ins: every held NPC has a Sim, every resident reads back the same
//                                     (args.skip: fields not compared, e.g. age_days over a trip; sim = an NPC may still have no Sim, clouding holds it;
//                                     args.placeholder: an NPC with no Sim but its own Sim.Placeholder on its home lot (far-Sim T4) passes, noted)
//   {action:"fade-save", name, fade, doom, save}   the agent's desim_save: doom NPCs destroyed but not disposed, fade NPCs fading out, then the
//                                     save in the same step; both kinds go in the ledger as held; none of either = FAIL
//   {action:"timed-save", save} / {action:"fade", fade}   one half of it: save_ms, or NPCs faded out (the cost job);
//                                     timed-save also reads the address space every 200 ms: mem = before / lowest during / after the save
//   {action:"items-base", name, min}  items per NPC household by type (agent npc_items), only households with no Sim in the world now:
//                                     the items of a Sim that is there come and go with its starter set. Fewer than min (default 5) with items = FAIL
//   {action:"items-check", name}      the same count later (after a load and a fade): any type lower = lost, higher = doubled or a starter set
//                                     gained, household gone = lost; under half of the base households comparable = FAIL (hollow)
//   {action:"items-live", name, min}  at least min NPCs are in the world now, with items on them (the save that can show the starter-set growth)
//   {action:"returns", min, all, minGone, minKept}   the unload stub's own count ("cloudedborn desimreturn"): removed = back + other + gone,
//                                     nobody given up, no resident with two bodies; min removed (default 1, fewer = hollow), all: gone must be 0,
//                                     minGone: at least that many still gone (the control), minKept: homes the keep switch held loaded
//   {action:"belong-seed", name, key}   agent belong_seed in the active household (or household: "opp" = the named NPC's): all six kinds made or FAIL
//   {action:"belong-base", name, key}   items per Sim and in the family inventory (agent belong_items) of that household, kept under key
//   {action:"belong-home", name, key, waitS}   the Sims of that household (or household: "opp") stand outside on their home lot, autonomy off (agent
//                                     belong_home until all are ready, waitS default 60): a Sim in a bed refuses the re-cloud; not ready = FAIL (hollow)
//   {action:"belong-out", name, key, waitS}   re-cloud that household's home and wait (waitS, default 180) for the answer: it must go out; a refusal = FAIL (hollow) with its reason
//   {action:"belong-away", name, key, min, retakeS}   the same household with at least min (default 1; 0 = only the sum, after a load) Sims without a body: the seeded kinds add up to
//                                     the same numbers, nothing gone. retakeS: wait this long for them to be gone
//   {action:"belong-check", name, key, waitS, homeIn}   every Sim has a body again (waits waitS) and each Sim and the family inventory hold what they held.
//                                     homeIn: page the home in first
//   {action:"opp-start", name}        a household Sim accepts an opportunity that names an NPC (agent belong_opp); none = FAIL (hollow)
//   {action:"opp-cloud", name}        ask the re-cloud for the NPC's home: it must refuse and name the NPC as the Sim it keeps; out or another reason = FAIL
//   {action:"opp-check", name}        the NPC still has one body and the opportunity still names it
//   save, args.minHomeM               hollow unless a held NPC's home is that far from every household Sim (logged)
// Needs are only reported (a held Sim's needs move as it lives on).
// mutant: ["household Sim counted as held","r => !r.active && !r.sim && l.marked[key(r)]","r => !r.sim && l.marked[key(r)]"]
// mutant: ["hollow hold passes","return l.held.length < Math.max(1, minHeld) ?","return false ?"]
// mutant: ["T4 placeholder accepted without evidence","placeholder && a.sim_placeholder === true) notes.push","placeholder) notes.push"]
// mutant: ["T4 placeholder accepted without the allowance","placeholder && a.sim_placeholder === true) notes.push","a.sim_placeholder === true) notes.push"]
// mutant: ["lost record passes","if (!a) { out.push(`${who}: record lost`); continue; }","if (!a) continue;"]
// mutant: ["held NPC without a Sim passes","const mustBeIn = held.has(key(b)) || b.sim;","const mustBeIn = b.sim;"]
// mutant: ["relationship drift passes","if (!w || s !== s2 || Math.abs(+n - +n2) > 5)","if (!w || s !== s2)"]
// mutant: ["lost non-zero relationship passes","if (!w && v === 'Stranger 0') continue;","if (!w) continue;"]
// mutant: ["unmade doomed Sim passes","r.remade < r.doomed ?","false ?"]
// mutant: ["household with a Sim judged","const base = rows.filter(r => r.live === 0)","const base = rows"]
// mutant: ["lost item passes","if (n < n0) fails.push","if (false) fails.push"]
// mutant: ["gained item passes","if (n > n0) { fails.push","if (false) { fails.push"]
// mutant: ["hollow item check passes","if (!base.length || compared * 2 < base.length)","if (!base.length)"]
// mutant: ["second body passes","r => (r.bodies ?? 0) > 1","r => false"]
// mutant: ["agent without a bodies count passes","rows.some(r => r.bodies !== undefined) ? []","true ? []"]
// mutant: ["uncounted loss passes","n('removed') !== n('back') + n('other') + n('gone')","false"]
// mutant: ["run without a removal passes","n('removed') < (a.min ?? 1)","false"]
// mutant: ["homeskeep with a waiting Sim passes","a.all && n('gone') > 0","false"]
// mutant: ["placeholder not noted, passes as a body","a.child_placeholder) notes.push","true) notes.push"]
// mutant: ["near home passes","(r.home_m ?? -1) >= minHomeM","true"]
// mutant: ["item that moved to another Sim passes","const fails = [...sameItems(b.name, b.items, a.items)]","const fails: string[] = []"]
// mutant: ["item left in the family inventory passes","out.push(...sameItems('family inventory', base.family, now.family));",""]
// mutant: ["away with every Sim present passes","if (gone.length < min)","if (false)"]
// mutant: ["seeded item lost while away passes","if (n0 !== n) out.push","if (false) out.push"]
// mutant: ["household Sim without a body passes","if (!a.body) { out.push(`${b.name}: no Sim`); continue; }",""]
// mutant: ["kind not seeded passes","KINDS.filter(k => !(r.made?.[k] > 0))","KINDS.filter(k => false)"]
// mutant: ["household not at home passes","r.sims > 0 && r.ready === r.sims ?","r.sims > 0 ?"]
// mutant: ["household without a Sim at home passes","r.sims > 0 && r.ready === r.sims ?","r.ready === r.sims ?"]
// mutant: ["refused re-cloud passes","recloud out lot=0x${home}`)","recloud`)"]
// mutant: ["refusal for another reason passes","answer.includes(`keep ${name};`)","true"]
// mutant: ["failed re-cloud passes","&& !answer.includes('FAIL')",""]
// mutant: ["named NPC without a body passes","r.bodies !== 1","false"]
// mutant: ["dropped opportunity passes","!(r.named > 0)","false"]
import assert from 'node:assert/strict';
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';

export type Row = { id: string | number; name: string; active: boolean; household: string | number; home: string; job: string; age: string; age_days: number; rel: Record<string, string>; sim: boolean; child_placeholder?: boolean; sim_placeholder?: boolean; hold?: string; bodies?: number; home_m?: number; needs?: Record<string, number> };
export type Ledger = { marked: Record<string, Row>; saved?: Row[]; held?: string[] };
const key = (r: Row) => String(r.id);

export function mark(l: Ledger, rows: Row[]): void { for (const r of rows) if (r.sim) l.marked[key(r)] = r; }
// '' or why the save cannot be judged
export function hold(l: Ledger, rows: Row[], minHeld: number): string {
  mark(l, rows);
  l.saved = rows;
  l.held = rows.filter(r => !r.active && !r.sim && l.marked[key(r)]).map(key);
  return l.held.length < Math.max(1, minHeld) ? `FAIL: hollow: ${l.held.length} NPC(s) held at the save, want ${Math.max(1, minHeld)}` : '';
}
export const twins = (rows: Row[]): string[] => rows.filter(r => (r.bodies ?? 0) > 1).map(r => `${r.name}: ${r.bodies} bodies`);
// an agent package from before npc_records sent bodies (ec7dd712c): "nobody twice" would pass without looking
export const noBodies = (rows: Row[]): string[] => rows.some(r => r.bodies !== undefined) ? [] : ['hollow: the agent sends no bodies count (build ts3agent from this tree)'];
export const liveLine = (rows: Row[]): string => `live ${rows.filter(r => r.sim).length} of ${rows.length}`;
// '' or why no held NPC counts: every home is too near a household Sim, where the NPC would not be gone in normal play
export function homeFar(l: Ledger, rows: Row[], minHomeM: number): string {
  return rows.some(r => l.held?.includes(key(r)) && (r.home_m ?? -1) >= minHomeM) ? '' : `FAIL: hollow: no held NPC with a home ${minHomeM} m or more from every household Sim`;
}
export function returnsFails(line: string, a: { min?: number; all?: boolean; minGone?: number; minKept?: number }): string[] {
  const n = (k: string) => +(new RegExp(`(?:^| )${k}=(\\d+)`).exec(line)?.[1] ?? NaN), out: string[] = [];
  if (['removed', 'back', 'other', 'gone', 'waiting', 'failed', 'homes-kept'].some(k => Number.isNaN(n(k)))) return [`unreadable: ${line}`];
  if (n('removed') < (a.min ?? 1)) out.push(`hollow: removed ${n('removed')}, want ${a.min ?? 1}`);
  if (n('removed') !== n('back') + n('other') + n('gone')) out.push('removed is not back + other + gone');
  if (n('failed') > 0) out.push(`${n('failed')} given up`);
  if (a.all && n('gone') > 0) out.push(`${n('gone')} not back`);
  if (n('gone') < (a.minGone ?? 0)) out.push(`gone ${n('gone')}, want ${a.minGone} (nothing lost: the control shows nothing)`);
  if (n('homes-kept') < (a.minKept ?? 0)) out.push(`hollow: homes-kept ${n('homes-kept')}, want ${a.minKept}`);
  return out;
}
// placeholder: a held NPC with an EA Sim.Placeholder for its own id on its home lot (agent sim_placeholder: far-Sim T4 hold) counts as present, noted;
// only with that positive evidence, never a blanket pass. A later check without it (after a save, whose flush rebuilds T4 holds) proves they come back.
export function check(l: Ledger, rows: Row[], notes: string[] = [], skip: string[] = [], placeholder = false): string[] {
  if (!l.saved?.length || !l.held?.length) return ['hollow: no held NPC in the ledger'];
  if (!rows.length) return ['hollow: no resident read back'];
  if (noBodies(rows).length) return noBodies(rows);
  const out: string[] = twins(rows), now = new Map(rows.map(r => [key(r), r])), held = new Set(l.held);
  if (rows.length !== l.saved.length) out.push(`residents ${l.saved.length} before, ${rows.length} after`);
  for (const b of l.saved) {
    const a = now.get(key(b)), who = `${b.name} (${b.active ? 'household' : held.has(key(b)) ? 'held' : 'npc'})`;
    if (!a) { out.push(`${who}: record lost`); continue; }
    const mustBeIn = held.has(key(b)) || b.sim;
    if (mustBeIn && !a.sim && a.child_placeholder) notes.push(`${who}: no body, EA's ChildPlaceholder stands in (a baby or toddler whose family is out)`);
    else if (mustBeIn && !a.sim && placeholder && a.sim_placeholder === true) notes.push(`${who}: no body, a Sim.Placeholder on its home lot holds it (far-Sim T4)`);
    else if (mustBeIn && !a.sim && !skip.includes('sim')) out.push(`${who}: record but no Sim, home ${a.home}${a.hold ? ` [${a.sim_placeholder ? '' : 'no '}placeholder, ${a.hold}]` : ''}`);
    for (const f of ['active', 'household', 'home', 'job', 'age', 'age_days'] as const) if (!skip.includes(f) && a[f] !== b[f]) out.push(`${who}: ${f} ${b[f]} -> ${a[f]}`);
    if ((!held.has(key(b)) && !b.active) || skip.includes('rel')) continue;
    for (const [o, v] of Object.entries(b.rel)) {
      const w = a.rel[o], [s, n] = v.split(' '), [s2, n2] = (w ?? '').split(' ');
      if (!w && v === 'Stranger 0') continue; // EA reads a missing relationship as Stranger 0: nothing lost
      if (!w || s !== s2 || Math.abs(+n - +n2) > 5) out.push(`${who}: relationship ${o} ${v} -> ${w ?? 'none'}`);
    }
    const n0 = l.marked[key(b)]?.needs;
    if (a.sim && n0) for (const [k, v] of Object.entries(n0)) if (!(Math.abs((a.needs?.[k] ?? NaN) - v) <= 1)) notes.push(`${who}: need ${k} ${v} -> ${a.needs?.[k] ?? 'none'}`);
  }
  return out;
}

export function whoFails(rows: Row[], args: { who: string[]; job?: string; sim?: boolean }): string[] {
  return args.who.flatMap(n => {
    const r = rows.find(x => x.name === n);
    return !r ? [`${n}: record lost`] : [...(args.sim && !r.sim ? [`${n}: record but no Sim, home ${r.home}`] : []), ...(args.job && r.job !== args.job ? [`${n}: job ${r.job}, want ${args.job}`] : [])];
  });
}
// homes to page in: every resident with a Sim before (marked or saved) and none now
export const homesToPageIn = (l: Ledger, rows: Row[]): string[] => {
  const had = new Set([...Object.keys(l.marked), ...(l.saved ?? []).filter(r => r.sim).map(key)]);
  return [...new Set(rows.filter(r => !r.active && !r.sim && had.has(key(r))).map(r => r.home))];
};

// '' or why the desim_save answer is no evidence
export function fadeFails(r: any, a: { fade?: number; doom?: number; save?: string }): string {
  return r.error ? r.error : a.fade && !(r.mid > 0) ? 'hollow: no Sim mid-fade' : a.doom && !(r.doomed > 0) ? 'hollow: no Sim destroyed and not disposed'
    : r.remade < r.doomed ? `${r.doomed - r.remade} destroyed Sim(s) not remade` : a.save && r.saved !== true ? 'the game did not save' : '';
}

export type Mem = { freeMB: number; largestFreeMB: number };
// before / lowest during / after the save; '' = no sample (reported, never a failure)
export function memLine(m: Mem[]): string {
  if (!m.length) return 'no memory sample';
  const f = (x: Mem) => `${x.freeMB}/${x.largestFreeMB}`, low = { freeMB: Math.min(...m.map(x => x.freeMB)), largestFreeMB: Math.min(...m.map(x => x.largestFreeMB)) };
  return `free/largest MB before ${f(m[0])} lowest ${f(low)} after ${f(m[m.length - 1])} (${m.length} samples)`;
}
const readMem = async (): Promise<Mem | null> => fetch('http://127.0.0.1:47891/memory', { signal: AbortSignal.timeout(8000) }).then(r => r.json() as Promise<any>).then(m => ({ freeMB: m.freeMB, largestFreeMB: m.largestFreeMB })).catch(() => null);

export type Items = { id: string | number; name: string; live: number; sim_items: number; in_use: number; items: Record<string, number> };
const total = (r: Items) => Object.values(r.items).reduce((a, b) => a + b, 0);
// the households a count can be judged on: none of their Sims in the world
export function itemsBase(rows: Items[], min: number): { base: Items[]; why: string } {
  const base = rows.filter(r => r.live === 0), n = base.filter(r => total(r) > 0).length;
  return { base, why: n < Math.max(1, min) ? `FAIL: hollow: ${n} household(s) with items and no Sim in the world, want ${Math.max(1, min)}` : '' };
}
export function itemsCheck(base: Items[], rows: Items[]): { fails: string[]; compared: number } {
  const now = new Map(rows.map(r => [String(r.id), r])), fails: string[] = [], gained: Record<string, number> = {};
  let compared = 0;
  for (const b of base) {
    const a = now.get(String(b.id));
    if (!a) { if (total(b) > 0) fails.push(`${b.name}: household gone with ${total(b)} item(s)`); continue; }
    if (a.live) continue;
    compared++;
    for (const t of new Set([...Object.keys(b.items), ...Object.keys(a.items)])) {
      const n0 = b.items[t] ?? 0, n = a.items[t] ?? 0, short = t.split('.').pop()!;
      if (n < n0) fails.push(`${b.name}: lost ${n0 - n} ${short} (${n0} -> ${n})`);
      if (n > n0) { fails.push(`${b.name}: ${n - n0} more ${short} (${n0} -> ${n})`); gained[short] = (gained[short] ?? 0) + n - n0; }
    }
  }
  if (Object.keys(gained).length) fails.unshift(`gained: ${Object.entries(gained).map(([t, n]) => `${t} +${n}`).join(', ')}`);
  if (!base.length || compared * 2 < base.length) fails.unshift(`hollow: ${compared} of ${base.length} household(s) without a Sim to compare`);
  return { fails, compared };
}

type Ag = (cmd: string, args?: any) => Promise<any>;
type Counts = Record<string, number>;
export type Belong = { household: string | number; name: string; home: string; sims: { id: string | number; name: string; body: boolean; items: Counts }[]; family: Counts };
export const KINDS = ['harvest', 'fish', 'gem', 'potion', 'book', 'phone'];
export function sameItems(who: string, b: Counts, a: Counts): string[] {
  return [...new Set([...Object.keys(b), ...Object.keys(a)])].filter(t => (b[t] ?? 0) !== (a[t] ?? 0)).map(t => `${who}: ${t.split('.').pop()} ${b[t] ?? 0} -> ${a[t] ?? 0}`);
}
export const seedFails = (r: any): string[] => KINDS.filter(k => !(r.made?.[k] > 0)).map(k => `hollow: no ${k} seeded`);
export function belongCheck(base: Belong, now: Belong): string[] {
  const out: string[] = [];
  if (!base.sims.length) return ['hollow: no Sim in the base count'];
  for (const b of base.sims) {
    const a = now.sims.find(x => String(x.id) === String(b.id));
    if (!a) { out.push(`${b.name}: not in the household`); continue; }
    if (!b.body) continue;   // nothing was counted on it
    if (!a.body) { out.push(`${b.name}: no Sim`); continue; }
    const fails = [...sameItems(b.name, b.items, a.items)];
    out.push(...fails);
  }
  out.push(...sameItems('family inventory', base.family, now.family));
  return out;
}
// the seeded types only: EA's own starter items are dropped and granted again while a Sim is away
export function belongAway(base: Belong, now: Belong, types: string[], min: number): string[] {
  const gone = now.sims.filter(s => !s.body && base.sims.some(b => b.body && String(b.id) === String(s.id))), out: string[] = [];
  if (gone.length < min) return [`hollow: ${gone.length} Sim(s) of ${base.name} without a body, want ${min}`];
  if (!types.length) return ['hollow: no seeded types'];
  const all = (h: Belong, t: string) => [h.family, ...h.sims.map(s => s.items)].reduce((n, i) => n + (i[t] ?? 0), 0);
  for (const t of types) { const n0 = all(base, t), n = all(now, t); if (n0 !== n) out.push(`${base.name}: ${t.split('.').pop()} ${n0} -> ${n} in all`); }
  return out;
}
export const oppFails = (r: any): string[] => [...(r.bodies !== 1 ? [`the named NPC has ${r.bodies ?? 0} bodies, want 1`] : []), ...(!(r.named > 0) ? ['no opportunity names the NPC any more'] : [])];
export const homeFails = (r: any): string[] => r.sims > 0 && r.ready === r.sims ? [] : [`hollow: ${r.ready} of ${r.sims} Sim(s) of ${r.name} stand on the home lot`];
// the re-cloud's answer (CloudedRecloud.cs, as CloudedSaveAll.cs reads it): out, or why not
export const outFails = (answer: string, home: string): string[] => answer.includes(`recloud out lot=0x${home}`) && !answer.includes('FAIL') ? [] : [`hollow: lot 0x${home} did not cloud: ${answer}`];
// the lot stays because ClearArea keeps the named NPC; another reason (250 m, a route) proves nothing
export const keptFails = (answer: string, name: string): string[] => answer.includes('recloud refused') && answer.includes(`keep ${name};`) ? [] : [`hollow: the re-cloud was not refused for ${name}: ${answer}`];
async function belong(args: any, ag: Ag, file: string, everyMs = 5000): Promise<string> {
  const kept: { base: Record<string, Belong>; types: string[]; opp?: any } = existsSync(file) ? JSON.parse(readFileSync(file, 'utf8')) : { base: {}, types: [] };
  const keep = () => { mkdirSync(dirname(file), { recursive: true }); writeFileSync(file, JSON.stringify(kept)); };
  const call = async (cmd: string, a: any = {}) => { const r = await ag(cmd, a); if (!r?.ok) throw new Error(`${cmd}: ${r?.error}`); return r.result; };
  const bad = (f: string[]) => { if (f.length) throw new Error(`FAIL: ${f.join('; ')}`.slice(0, 3000)); };
  const of = (h: Belong) => `${h.name}: ${h.sims.filter(s => s.body).length} of ${h.sims.length} in the world, on them ${h.sims.reduce((n, s) => n + Object.values(s.items).reduce((x, y) => x + y, 0), 0)}, family ${Object.values(h.family).reduce((x, y) => x + y, 0)}`;
  if (args.action === 'opp-start') {
    let r = await call('belong_opp');
    for (const t0 = Date.now(); r.phase === 'running'; r = await call('belong_opp_state')) { if (Date.now() - t0 > 120_000) throw new Error('belong_opp still runs after 120 s'); await new Promise(x => setTimeout(x, everyMs)); }
    if (r.phase !== 'accepted') throw new Error(`hollow: no opportunity that names an NPC: ${r.phase} ${r.error}`);
    bad(oppFails(r)); kept.opp = r; keep();
    return `opp-start: ${r.opportunity} names ${r.name} (${r.npc})`;
  }
  const opp = args.action.startsWith('opp-') || args.household === 'opp' ? kept.opp ?? (() => { throw new Error('hollow: no opp-start'); })() : null;
  const household = args.household === 'opp' ? { household: String(opp.household) } : {};
  // asks the re-cloud for one home and waits for its answer (one op at a time; the op waits while the game is paused)
  const recloud = async (home: string): Promise<string> => {
    const op = async (x: string) => String(await call('reflect_call', { path: 'Ts3Fixes.Fixes.CloudedBornCheck', args: [x] }));
    let answer = await op(`recloud:0x${home}`);
    if (answer !== `recloud: begun recloud:0x${home}`) throw new Error(`hollow: the re-cloud did not start: ${answer}`);
    answer = await op('recloud-poll');
    for (const t0 = Date.now(); /^recloud: running/.test(answer); answer = await op('recloud-poll')) {
      if (Date.now() - t0 > (args.waitS ?? 180) * 1000) throw new Error(`hollow: no re-cloud answer for lot 0x${home}: ${answer}`);
      await new Promise(x => setTimeout(x, everyMs));
    }
    return answer;
  };
  if (args.action === 'opp-cloud') {
    const answer = await recloud((await call('belong_items', { household: String(opp.household) })).home);
    const now = await call('belong_opp_state', { npc: String(opp.npc) });
    bad([...oppFails(now), ...keptFails(answer, opp.name)]);
    return `opp-cloud: ${answer}`;
  }
  if (args.action === 'opp-check') { const r = await call('belong_opp_state', { npc: String(opp.npc) }); bad(oppFails(r)); return `opp-check: ${r.name} has one body, named by ${r.named}`; }
  if (args.action === 'belong-seed') { const r = await call('belong_seed', household); bad(seedFails(r)); kept.types = [...new Set([...kept.types, ...Object.values(r.types as Record<string, string>)])]; keep(); return `belong-seed: ${JSON.stringify(r.made)} on ${r.sims} Sim(s)`; }
  if (args.action === 'belong-base') { const r = await call('belong_items', household); if (!r.sims.some((s: any) => s.body)) throw new Error('hollow: no Sim of the household in the world'); kept.base[args.key] = r; keep(); return `belong-base ${args.key}: ${of(r)}`; }
  const base = args.household === 'opp' && args.action === 'belong-home' ? { household: opp.household } as Belong : kept.base[args.key];
  if (!base) throw new Error(`hollow: no belong-base ${args.key}`);
  if (args.action === 'belong-home') {
    const step = () => call('belong_home', { household: String(base.household) });
    let r = await step();
    for (const t0 = Date.now(); r.ready < r.sims && Date.now() - t0 < (args.waitS ?? 60) * 1000; r = await step()) await new Promise(x => setTimeout(x, everyMs));
    bad(homeFails(r));
    return `belong-home: ${r.name}, ${r.ready} of ${r.sims} Sim(s) stand on the home lot`;
  }
  if (args.action === 'belong-out') { const answer = await recloud(base.home); bad(outFails(answer, base.home)); return `belong-out ${args.key}: ${answer}`; }
  if (args.homeIn) await pageIn(ag, [base.home]);
  const read = (): Promise<Belong> => call('belong_items', { household: String(base.household) });
  const judge = (r: Belong) => args.action === 'belong-away' ? belongAway(base, r, kept.types, args.min ?? 1) : belongCheck(base, r);
  let r = await read();
  for (const t0 = Date.now(); judge(r).some(x => /: no Sim$|without a body/.test(x)) && Date.now() - t0 < (args.waitS ?? 0) * 1000; r = await read()) await new Promise(x => setTimeout(x, everyMs));
  bad(judge(r));
  return `${args.action} ${args.key}: same, ${of(r)}`;
}
async function desimSave(ag: Ag, a: any, everyMs = 2000): Promise<any> {
  let r = await ag('desim_save', { fade: a.fade ?? 0, doom: a.doom ?? 0, ...(a.save ? { name: a.save } : {}) });
  if (!r?.ok) throw new Error(`desim_save: ${r?.error}`);
  for (const t0 = Date.now(); !r?.result?.done; r = await ag('desim_save').catch(() => null)) { // no answer while the game writes
    if (Date.now() - t0 > 300_000) throw new Error('desim_save: not done after 300 s');
    await new Promise(x => setTimeout(x, everyMs));
  }
  return r.result;
}
async function readRows<T = Row>(ag: Ag, cmd = 'npc_records'): Promise<T[]> {
  const rows: T[] = [];
  for (;;) {
    const a = await ag(cmd, { from: rows.length, count: 25 });
    if (!a?.ok) throw new Error(`${cmd}: ${a?.error}`);
    rows.push(...a.result.rows);
    if (!a.result.rows.length || rows.length >= a.result.total) return rows;
  }
}
async function pageIn(ag: Ag, homes: string[], maxS = 240): Promise<string> {
  const call = (path: string, arg: string) => ag('reflect_call', { path: `Ts3Fixes.Fixes.${path}`, args: [arg] });
  // CbIndex < 0: the lot is not clouded (any more)
  const clouded = async (h: string) => { const a = await call('CbIndex', BigInt('0x' + h).toString()); if (!a?.ok) throw new Error(`CbIndex ${h}: ${a?.error}`); return Number(a.result) >= 0; };
  let left: string[] = [];
  for (const h of homes) if (await clouded(h)) left.push(h);
  const asked = left.length, t0 = Date.now();
  while (left.length) {
    for (const h of left) await call('CloudedBornCheck', `recloud-in:${h}`); // asked again each round: a page-in right after a flush is deferred
    await new Promise(r => setTimeout(r, 5000));
    const still: string[] = [];
    for (const h of left) if (await clouded(h)) still.push(h);
    left = still;
    if (left.length && Date.now() - t0 > maxS * 1000) throw new Error(`home(s) still clouded after ${maxS} s: ${left.join(', ')}`);
  }
  return `${homes.length} home(s) of missing Sims, ${asked} were clouded, 0 now`;
}
export async function npcLedger(args: any, ag: Ag, dir: string): Promise<{ ok: boolean; result?: any; error?: string }> {
  try {
    if (!/^[\w-]+$/.test(args?.name ?? '')) throw new Error('npc_ledger needs a name');
    const f = join(dir, `${args.name}.json`);
    const fi = join(dir, `${args.name}-items.json`);
    if (args.action === 'clear') { for (const x of [f, fi, join(dir, `${args.name}-belong.json`)]) rmSync(x, { force: true }); return { ok: true, result: 'cleared' }; }
    if (/^(belong|opp)-/.test(args.action)) return { ok: true, result: await belong(args, ag, join(dir, `${args.name}-belong.json`)) };
    if (['items-base', 'items-check', 'items-live'].includes(args.action)) {
      const rows = await readRows<Items>(ag, 'npc_items'), live = rows.reduce((a, r) => a + r.live, 0), of = (x: Items[]) => `${x.length} household(s), ${x.reduce((a, r) => a + total(r), 0)} item(s)`;
      if (args.action === 'items-live') {
        const n = rows.reduce((a, r) => a + r.sim_items, 0), min = Math.max(1, args.min ?? 1);
        return live < min || !n ? { ok: false, error: `FAIL: hollow: ${live} NPC(s) in the world with ${n} item(s) on them, want ${min}` } : { ok: true, result: `items-live: ${live} NPCs in the world, ${n} items on them` };
      }
      if (args.action === 'items-base') {
        const { base, why } = itemsBase(rows, args.min ?? 5);
        if (why) return { ok: false, error: why };
        mkdirSync(dirname(fi), { recursive: true });
        writeFileSync(fi, JSON.stringify(base));
        return { ok: true, result: `items-base: ${of(base)}, ${rows.length - base.length} household(s) with a Sim in the world left out` };
      }
      if (!existsSync(fi)) throw new Error(`hollow: no item count ${args.name} (the job that makes the save did not get that far)`);
      const base: Items[] = JSON.parse(readFileSync(fi, 'utf8')), { fails, compared } = itemsCheck(base, rows);
      return fails.length ? { ok: false, error: `FAIL: ${fails.length} item difference(s): ${fails.join('; ')}`.slice(0, 3000) } : { ok: true, result: `items-check: same, ${compared} of ${base.length} household(s) compared; base ${of(base)}` };
    }
    if (args.who) {
      const rows = await readRows(ag), e = whoFails(rows, args.action === 'who' ? args : { who: args.who });
      if (e.length || !args.who.length) return { ok: false, error: e.join('; ') || 'hollow: nobody named' };
      const mine = rows.filter(r => args.who.includes(r.name));
      return { ok: true, result: args.action === 'homes-in' ? `homes-in: ${await pageIn(ag, mine.map(r => r.home))}` : mine.map(r => `${r.name}: ${r.job}, ${r.age}, home ${r.home}, household ${r.household}, Sim ${r.sim}`).join('; ') };
    }
    if (['fade-save', 'timed-save', 'fade'].includes(args.action)) {
      const mem: Mem[] = [];
      let sampling = args.action === 'timed-save';
      const sampler = (async () => { while (sampling) { const m = await readMem(); if (m) mem.push(m); await new Promise(x => setTimeout(x, 200)); } })();
      if (sampling) await new Promise(x => setTimeout(x, 1000)); // the first sample is before the save
      const before = args.action === 'fade-save' ? await readRows(ag) : [], r = await desimSave(ag, args).finally(async () => { if (sampling) await new Promise(x => setTimeout(x, 1000)); sampling = false; await sampler; }), e = fadeFails(r, args);
      if (args.action === 'timed-save') { r.mem = memLine(mem); console.log(`memory ${args.save}: ${r.mem}`); }
      if (e) return { ok: false, error: `FAIL: ${e}: ${JSON.stringify(r)}`.slice(0, 1000) };
      if (before.length) {
        const l: Ledger = { marked: {} };
        hold(l, before, 1);
        l.held = before.filter(x => r.ids.includes(key(x))).map(key);
        if (!l.held.length) return { ok: false, error: 'FAIL: hollow: no resident among the faded NPCs' };
        mkdirSync(dirname(f), { recursive: true });
        writeFileSync(f, JSON.stringify(l));
      }
      return { ok: true, result: JSON.stringify({ ...r, ids: undefined }).slice(0, 2000) };
    }
    if (args.action !== 'mark' && !existsSync(f)) throw new Error(`hollow: no ledger ${args.name} (the job that makes the save did not get that far)`);
    const l: Ledger = existsSync(f) ? JSON.parse(readFileSync(f, 'utf8')) : { marked: {} };
    if (args.action === 'list') return { ok: true, result: (l.saved ?? []).filter(r => l.held?.includes(key(r))).map(r => `${r.name} ${r.home}`) };
    const rows = await readRows(ag);
    if (args.action === 'returns') {
      const r = await ag('reflect_call', { path: 'Ts3Fixes.Fixes.CloudedBornCheck', args: ['desimreturn'] }), line = `${String(r.result)} ${liveLine(rows)}`;
      const e = [...returnsFails(line, args), ...twins(rows), ...noBodies(rows)];
      console.log(`npc_ledger returns: ${line}`);
      return e.length ? { ok: false, error: `${e.join('; ')}: ${line}` } : { ok: true, result: line };
    }
    if (args.action === 'check') { const notes: string[] = [], e = check(l, rows, notes, args.skip, args.placeholder === true), need = notes.length ? `; needs moved (report only): ${notes.join('; ')}`.slice(0, 1000) : ''; return e.length ? { ok: false, error: `${e.length} difference(s): ${e.join('; ')}`.slice(0, 3000) + need } : { ok: true, result: `same: ${rows.length} residents, held ${l.held!.length}, missing 0, ${liveLine(rows)}${need}` }; }
    if (args.action === 'report') { const e = check(l, rows); return { ok: true, result: `report: ${e.length} difference(s): ${e.join('; ')}`.slice(0, 3000) }; }
    if (args.action === 'homes-in') return { ok: true, result: `homes-in: ${await pageIn(ag, homesToPageIn(l, rows))}` };
    const why = args.action === 'save' ? hold(l, rows, args.minHeld ?? 1) || (args.minHomeM ? homeFar(l, rows, args.minHomeM) : '') : args.action === 'mark' ? (mark(l, rows), '') : `unknown action ${args.action}`;
    mkdirSync(dirname(f), { recursive: true });
    writeFileSync(f, JSON.stringify(l));
    return why ? { ok: false, error: why } : { ok: true, result: `${args.action}: ${rows.length} residents, held ${l.held?.length ?? 0}: ${rows.filter(r => l.held?.includes(key(r))).map(r => r.name + (args.minHomeM ? ` home ${r.home_m} m` : '')).join(', ')}${args.minHomeM || args.live ? `; ${liveLine(rows)}` : ''}` };
  } catch (e) { return { ok: false, error: String(e) }; }
}

if (import.meta.main && process.argv[2] === '--self-check') {
  const R = (id: string, x: Partial<Row> = {}): Row => ({ id, name: id, active: false, household: 'h', home: 'L', job: 'Cook L2', age: 'Adult', age_days: 3, rel: { z: 'Friend 40' }, sim: true, bodies: 1, needs: { Hunger: 50 }, ...x });
  const led = (): Ledger => { const l: Ledger = { marked: {} }; mark(l, [R('a'), R('b'), R('hh', { active: true })]); assert.equal(hold(l, [R('a', { sim: false, needs: undefined }), R('b'), R('hh', { active: true })], 1), ''); return l; };
  const ok = [R('a'), R('b'), R('hh', { active: true })], sw = (x: Partial<Row>) => [R('a', x), ...ok.slice(1)];
  assert.deepEqual(led().held, ['a']);
  assert.deepEqual(check(led(), ok), []);
  assert.match(hold({ marked: {} }, ok, 0), /hollow: 0/);
  assert.match(hold({ marked: {} }, [R('a', { sim: false })], 1), /hollow: 0/, 'never seen with a Sim is not held');
  assert.match(check({ marked: {} }, ok)[0], /hollow/);
  for (const [x, re] of [[{ sim: false, needs: undefined }, /a \(held\): record but no Sim/], [{ home: 'M' }, /home L -> M/], [{ job: '' }, /job Cook/], [{ age: 'Elder' }, /age Adult/], [{ age_days: 4 }, /age_days/], [{ household: 'x' }, /household h/],
    [{ rel: {} }, /relationship z Friend 40 -> none/], [{ rel: { z: 'Friend 46' } }, /relationship/], [{ rel: { z: 'Enemy 40' } }, /relationship/], ] as [Partial<Row>, RegExp][])
    { const e = check(led(), sw(x)); assert.equal(e.length, 1, JSON.stringify([x, e])); assert.match(e[0], re); }
  { const lz = (v: string): Ledger => { const l: Ledger = { marked: {} }; mark(l, [R('a', { rel: { z: v } }), R('b'), R('hh', { active: true })]); assert.equal(hold(l, [R('a', { sim: false, needs: undefined, rel: { z: v } }), R('b'), R('hh', { active: true })], 1), ''); return l; };
    assert.deepEqual(check(lz('Stranger 0'), sw({ rel: {} })), [], 'a lost Stranger 0 relationship reads as Stranger 0');
    for (const v of ['Stranger 9', 'Stranger 3', 'Friend 0']) assert.match(check(lz(v), sw({ rel: {} })).join(), new RegExp(`relationship z ${v} -> none`), v); }
  { const n: string[] = []; assert.deepEqual(check(led(), sw({ needs: { Hunger: 9 } }), n), [], 'needs never fail'); assert.match(n.join(), /need Hunger 50 -> 9/); }
  assert.match(check(led(), [])[0], /hollow/, 'nothing read back');
  assert.match(check({ ...led(), held: [] }, ok)[0], /hollow/, 'nobody held');
  assert.deepEqual(homesToPageIn(led(), [R('a', { sim: false }), R('b', { sim: false, home: 'M' }), R('new', { sim: false, home: 'N' }), R('hh', { active: true, sim: false, home: 'H' })]), ['L', 'M']);
  assert.match(check(led(), [R('a'), R('b', { sim: false }), R('hh', { active: true })])[0], /b \(npc\): record but no Sim/, 'an NPC who had a Sim at the save');
  { const nt: string[] = [], rows = [R('a'), R('b', { sim: false, child_placeholder: true }), R('hh', { active: true })];
    assert.deepEqual(check(led(), rows, nt), [], 'a placeholder stands in for the body'); assert.match(nt.join(), /b \(npc\): no body, EA's ChildPlaceholder/);
    assert.match(check(led(), [R('a'), R('b', { sim: false, child_placeholder: false }), R('hh', { active: true })])[0], /b \(npc\): record but no Sim/, 'no body and no placeholder stays a FAIL'); }
  { // far-Sim T4 hold (gapb2-homeskeep 2026-12-19, real line "Leighton Sekemoto (npc): record but no Sim, home 6C11001B58EF05C0"): pass only with placeholder: true and the Sim's own Sim.Placeholder
    const t4 = (x: Partial<Row>) => [R('a'), R('b'), R('Leighton Sekemoto', { sim: false, home: '6C11001B58EF05C0', ...x }), R('hh', { active: true })];
    const l = (): Ledger => { const z = led(); const L = R('Leighton Sekemoto', { home: '6C11001B58EF05C0' }); mark(z, [L]); z.saved!.push(L); return z; }, nt: string[] = [];
    assert.deepEqual(check(l(), t4({ sim_placeholder: true }), nt, [], true), [], 'a T4 placeholder for this Sim stands in, with the allowance');
    assert.match(nt.join(), /Leighton Sekemoto \(npc\): no body, a Sim\.Placeholder on its home lot holds it/);
    assert.deepEqual(check(l(), t4({ sim_placeholder: true })), ['Leighton Sekemoto (npc): record but no Sim, home 6C11001B58EF05C0'], 'no allowance: the second check still fails a held Sim');
    assert.deepEqual(check(l(), t4({ sim_placeholder: false }), [], [], true), ['Leighton Sekemoto (npc): record but no Sim, home 6C11001B58EF05C0'], 'no placeholder for this Sim: never a blanket pass');
    assert.deepEqual(check(l(), t4({}), [], [], true), ['Leighton Sekemoto (npc): record but no Sim, home 6C11001B58EF05C0'], 'an agent without sim_placeholder: FAIL');
    assert.match(check(l(), t4({ sim_placeholder: false, hold: 'held why=take age-min=3 home-out=0 noph=1' }))[0], /home 6C11001B58EF05C0 \[no placeholder, held why=take age-min=3 home-out=0 noph=1\]$/, 'the hold state is text only: still a FAIL'); }
  { // the step itself: a fake agent, one clouded home that pages in at the second ask
    const { mkdtempSync } = await import('node:fs'), { tmpdir } = await import('node:os'), dir = mkdtempSync(join(tmpdir(), 'npcl-'));
    let rows = [R('a', { home: 'F' }), R('b', { home: 'A' })], clouded = 1;
    const asked: string[] = [], ag: Ag = async (c, a) => c === 'npc_records' ? { ok: true, result: { total: rows.length, rows: rows.slice(a.from, a.from + 1) } }
      : a.path.endsWith('CbIndex') ? { ok: true, result: a.args[0] === '15' && clouded ? 3 : -1 } : (asked.push(a.args[0]), clouded = 0, { ok: true, result: '' });
    const st = (action: string, x = {}) => npcLedger({ action, name: 't', ...x }, ag, dir);
    assert.match((await st('check')).error!, /hollow: no ledger/);
    assert.ok((await st('mark')).ok);
    assert.match((await st('save', { minHeld: 1 })).error!, /hollow: 0/);
    rows = [R('a', { home: 'F', sim: false }), R('b', { home: 'A' })];
    assert.match((await st('save', { minHeld: 1 })).result, /^save: 2 residents, held 1: a$/);
    assert.match((await st('check')).error!, /^1 difference\(s\): a \(held\): record but no Sim, home F$/);
    assert.match((await st('who', { who: ['a', 'zz'], sim: true, job: 'Chef L1' })).error!, /^a: record but no Sim, home F; a: job Cook L2, want Chef L1; zz: record lost$/);
    assert.match((await st('who', { who: ['b'], sim: true, job: 'Cook L2' })).result, /^b: Cook L2, Adult, home A/);
    assert.match((await st('who', { who: [] })).error!, /hollow/);
    assert.deepEqual(check(led(), sw({ age_days: 9 }), [], ['age_days']), []);
    assert.deepEqual(check(led(), sw({ rel: {} }), [], ['rel']), []);
    assert.deepEqual(check(led(), sw({ bodies: 2 })), ['a: 2 bodies']);
    assert.deepEqual(check(led(), sw({ bodies: 1 })), []);
    { const old = ok.map(r => ({ ...r, bodies: undefined }));   // an old agent: no bodies in any row
      assert.match(check(led(), old).join(), /^hollow: the agent sends no bodies count/); assert.match(noBodies([]).join(), /hollow/); assert.deepEqual(noBodies(sw({ bodies: 0 })), []);
      assert.deepEqual(noBodies([...old.slice(1), R('a', { bodies: 0 })]), [], 'one row with a count is enough: the agent is new'); }
    { const l: Ledger = { marked: {}, held: ['a'] };
      assert.equal(homeFar(l, [R('a', { home_m: 250 })], 250), '');
      assert.match(homeFar(l, [R('a', { home_m: 249 }), R('b', { home_m: 900 })], 250), /hollow/, 'a far home of an NPC that is not held does not count'); }
    const S = (removed: number, back: number, other: number, gone: number, failed = 0, kept = 0) => `desimreturn: state on=1 keep=0 removed=${removed} back=${back} other=${other} gone=${gone} waiting=${gone} failed=${failed} load-made=0 home-pageins=0 homes-kept=${kept}`;
    assert.deepEqual(returnsFails(S(3, 1, 1, 1), {}), []);
    assert.match(returnsFails(S(0, 0, 0, 0), {}).join(), /hollow: removed 0/);
    assert.match(returnsFails(S(3, 1, 0, 1), {}).join(), /is not back/);
    assert.match(returnsFails(S(3, 1, 1, 1), { all: true }).join(), /^1 not back$/);
    assert.match(returnsFails(S(3, 2, 1, 0), { minGone: 1 }).join(), /shows nothing/);
    assert.match(returnsFails(S(3, 2, 1, 0), { minKept: 1 }).join(), /homes-kept 0/);
    assert.match(returnsFails(S(3, 2, 1, 0, 1), {}).join(), /1 given up/);
    assert.match(returnsFails('threw', {}).join(), /unreadable/);
    assert.deepEqual(check(led(), sw({ sim: false }), [], ['sim']), [], 'held by the clouding'); assert.notDeepEqual(check(led(), sw({ sim: false, home: 'x' }), [], ['sim']), []);
    assert.equal(memLine([{ freeMB: 9, largestFreeMB: 5 }, { freeMB: 4, largestFreeMB: 3 }, { freeMB: 8, largestFreeMB: 2 }]), 'free/largest MB before 9/5 lowest 4/2 after 8/2 (3 samples)'); assert.equal(memLine([]), 'no memory sample');
    assert.match((await st('report')).result, /^report: 1 difference/);
    assert.match((await st('homes-in')).result, /1 home\(s\) of missing Sims, 1 were clouded, 0 now/); assert.deepEqual(asked, ['recloud-in:F']);
    rows[0] = R('a', { home: 'F' });
    assert.match((await st('check')).result, /^same: 2 residents, held 1, missing 0, live 2 of 2$/);
    const ok1 = { done: true, ids: ['a'], mid: 1, doomed: 1, remade: 1, saved: true, save_ms: 9 };
    let polls = 0;
    const fs = (o: any) => npcLedger({ action: 'fade-save', name: 'u', fade: 1, doom: 1, save: 'Repro-x' }, async (c, a) => c === 'desim_save' ? { ok: true, result: polls++ ? { ...ok1, ...o } : { done: false } } : ag(c, a), dir);
    assert.match((await fs({})).result, /"save_ms":9/); assert.ok(polls > 1);
    assert.deepEqual(JSON.parse(readFileSync(join(dir, 'u.json'), 'utf8')).held, ['a'], 'a faded NPC still has a Sim at the save and is judged as held');
    for (const [o, re] of [[{ mid: 0 }, /no Sim mid-fade/], [{ doomed: 0, remade: 0 }, /no Sim destroyed/], [{ remade: 0 }, /1 destroyed Sim\(s\) not remade/], [{ saved: false }, /did not save/], [{ error: 'X' }, /FAIL: X/], [{ ids: ['q'] }, /no resident/]] as [any, RegExp][]) assert.match((await fs(o)).error!, re);
    assert.equal(fadeFails({ doomed: 0, remade: 0, mid: 0, saved: true }, { fade: 0, doom: 0, save: 'x' }), '');
    rmSync(dir, { recursive: true, force: true });
  }
  { // items: the round job's count
    const I = (id: string, items: Record<string, number>, x: Partial<Items> = {}): Items => ({ id, name: id, live: 0, sim_items: 0, in_use: 0, items, ...x });
    const base = [I('a', { 'S.Phone': 1, 'S.Book': 2 }), I('b', { 'S.Phone': 1 })], f = (rows: Items[], b = base) => itemsCheck(b, rows).fails;
    assert.deepEqual(itemsCheck(base, base), { fails: [], compared: 2 });
    assert.deepEqual(f([I('a', { 'S.Phone': 1, 'S.Book': 1 }), base[1]]), ['a: lost 1 Book (2 -> 1)']);
    assert.deepEqual(f([I('a', { 'S.Phone': 1 }), base[1]]), ['a: lost 2 Book (2 -> 0)']);
    assert.deepEqual(f([I('a', { 'S.Phone': 1, 'S.Book': 2, 'S.Guitar': 1 }), base[1]]), ['gained: Guitar +1', 'a: 1 more Guitar (0 -> 1)']);
    assert.deepEqual(f([I('a', { 'S.Phone': 2, 'S.Book': 2 }), I('b', { 'S.Phone': 2 })]), ['gained: Phone +2', 'a: 1 more Phone (1 -> 2)', 'b: 1 more Phone (1 -> 2)'], 'the starter-set growth');
    assert.deepEqual(f([I('a', { 'S.Phone': 1, 'S.Book': 3 }), I('b', {})]).length, 3, 'a swap with the same total is seen');
    assert.deepEqual(f([base[0]]), ['b: household gone with 1 item(s)']);
    assert.deepEqual(itemsCheck(base, [I('a', { 'S.Phone': 9 }, { live: 1 }), base[1]]), { fails: [], compared: 1 }, 'a household with a Sim in the world is not judged');
    assert.match(f([I('a', {}, { live: 1 }), I('b', {}, { live: 2 })])[0], /hollow: 0 of 2/);
    assert.match(f([], [])[0], /hollow/);
    assert.match(itemsBase([I('a', { x: 1 }, { live: 1 }), I('b', {})], 1).why, /hollow: 0/);
    assert.equal(itemsBase(base, 2).why, ''); assert.match(itemsBase(base, 3).why, /hollow: 2/); assert.deepEqual(itemsBase([base[0], I('c', { x: 1 }, { live: 1 })], 1).base, [base[0]]);
    const { mkdtempSync } = await import('node:fs'), { tmpdir } = await import('node:os'), dir = mkdtempSync(join(tmpdir(), 'npci-'));
    let rows = base;
    const st = (action: string, x = {}) => npcLedger({ action, name: 't', ...x }, async (c, a) => c === 'npc_items' ? { ok: true, result: { total: rows.length, rows: rows.slice(a.from, a.from + 1) } } : { ok: false, error: c }, dir);
    assert.match((await st('items-check')).error!, /hollow: no item count/);
    assert.match((await st('items-base')).error!, /hollow: 2/);
    assert.match((await st('items-base', { min: 2 })).result, /^items-base: 2 household\(s\), 4 item\(s\), 0 /);
    assert.match((await st('items-check')).result, /^items-check: same, 2 of 2/);
    assert.match((await st('items-live')).error!, /hollow: 0 NPC/);
    rows = [base[0], I('b', { 'S.Phone': 1 }, { live: 2, sim_items: 1 })];
    assert.match((await st('items-live', { min: 3 })).error!, /hollow: 2 NPC.*want 3/); assert.match((await st('items-live', { min: 2 })).result, /^items-live: 2 NPCs/);
    rows = [base[0], I('b', { 'S.Phone': 1 }, { live: 2 })];
    assert.match((await st('items-live')).error!, /with 0 item/);
    rows = [base[0], I('b', { 'S.Phone': 2 })];
    assert.match((await st('items-check')).error!, /^FAIL: 2 item difference\(s\): gained: Phone \+1; b: 1 more Phone/);
    await st('clear'); assert.match((await st('items-check')).error!, /no item count/);
    rmSync(dir, { recursive: true, force: true });
  }
  { // belongings per Sim and family inventory
    const H = (o: Partial<Belong> = {}): Belong => ({ household: 7, name: 'Bee', home: 'F', sims: [{ id: 1, name: 'a', body: true, items: { 'S.Fish': 1, 'S.Phone': 1 } }, { id: 2, name: 'b', body: true, items: { 'S.Fish': 2 } }], family: { 'S.Gem': 1 }, ...o });
    const S = (a: Counts, b: Counts, body = true) => [{ id: 1, name: 'a', body, items: a }, { id: 2, name: 'b', body, items: b }];
    assert.deepEqual(belongCheck(H(), H()), []);
    assert.deepEqual(belongCheck(H(), H({ sims: S({ 'S.Fish': 2, 'S.Phone': 1 }, { 'S.Fish': 1 }) })), ['a: Fish 1 -> 2', 'b: Fish 2 -> 1'], 'same total, other Sims');
    assert.deepEqual(belongCheck(H(), H({ sims: S({ 'S.Phone': 1 }, { 'S.Fish': 2 }), family: { 'S.Gem': 1, 'S.Fish': 1 } })), ['a: Fish 1 -> 0', 'family inventory: Fish 0 -> 1'], 'F2: left with the family');
    assert.deepEqual(belongCheck(H(), H({ sims: H().sims.slice(0, 1) })), ['b: not in the household']);
    assert.deepEqual(belongCheck(H(), H({ sims: S({}, {}, false) })), ['a: no Sim', 'b: no Sim']);
    assert.match(belongCheck(H({ sims: [] }), H()).join(), /hollow/);
    const away = H({ sims: S({}, {}, false), family: { 'S.Gem': 1, 'S.Fish': 3 } });
    assert.deepEqual(belongAway(H(), away, ['S.Fish', 'S.Gem'], 2), [], 'the starter phone is not judged while away');
    assert.deepEqual(belongAway(H(), { ...away, family: { 'S.Gem': 1, 'S.Fish': 2 } }, ['S.Fish', 'S.Gem'], 2), ['Bee: Fish 3 -> 2 in all']);
    assert.match(belongAway(H(), H(), ['S.Fish'], 1).join(), /hollow: 0 Sim/); assert.match(belongAway(H(), away, [], 1).join(), /hollow: no seeded/);
    assert.deepEqual(oppFails({ bodies: 1, named: 1 }), []); assert.equal(oppFails({ bodies: 0, named: 1 }).length, 1); assert.equal(oppFails({ bodies: 1, named: 0 }).length, 1);
    const { mkdtempSync } = await import('node:fs'), { tmpdir } = await import('node:os'), dir = mkdtempSync(join(tmpdir(), 'npcb-'));
    let now = H(), begun = 'recloud: begun recloud:0xF', rc = 'recloud: recloud refused lot=0xF: occupied (desim kept: keep n; )'; const athome = { name: 'Bee', sims: 2, ready: 2 }, made: any = { harvest: 2, fish: 3, gem: 2, potion: 2, book: 2, phone: 2 };
    const st = (action: string, x = {}) => npcLedger({ action, name: 't', key: 'A', ...x }, async (c, a) => ({ ok: true, result: c === 'belong_seed' ? { sims: 2, made, types: { fish: 'S.Fish' } } : c === 'belong_items' ? now : c === 'belong_home' ? athome
      : c === 'belong_opp' || c === 'belong_opp_state' ? { phase: 'accepted', npc: 5, household: 7, name: 'n', bodies: 1, named: 1 } : c === 'reflect_call' && a.args[0] === 'recloud-poll' ? rc : c === 'reflect_call' && String(a.args[0]).startsWith('recloud:') ? begun : -1 }), dir);
    assert.match((await st('belong-check')).error!, /hollow: no belong-base A/); assert.match((await st('opp-check')).error!, /hollow: no opp-start/);
    assert.match((await st('belong-seed')).result, /on 2 Sim/); assert.match((await st('belong-base')).result, /2 of 2 in the world, on them 4, family 1/); assert.match((await st('belong-check')).result, /same/);
    now = away; assert.match((await st('belong-away', { min: 2 })).result, /same, Bee: 0 of 2/); assert.match((await st('belong-check')).error!, /FAIL: a: no Sim/);
    assert.match((await st('opp-start')).result, /names n/); assert.match((await st('opp-check')).result, /one body/); assert.match((await st('opp-cloud')).result, /keep n;/);
    assert.match((await st('belong-home', { household: 'opp' })).result, /2 of 2/); athome.ready = 1; assert.match((await st('belong-home', { waitS: 0 })).error!, /hollow: 1 of 2/);
    assert.equal(homeFails({ sims: 0, ready: 0 }).length, 1);
    assert.match((await st('belong-out')).error!, /hollow: lot 0xF did not cloud: .*desim kept: keep n/, 'a refusal fails with its reason');
    rc = 'recloud: recloud refused lot=0xF: near a household Sim'; assert.match((await st('opp-cloud')).error!, /hollow: .*not refused for n: .*near a household/);
    rc = 'recloud: recloud out lot=0xF objects=3 same=1'; assert.match((await st('belong-out')).result, /^belong-out A: /); assert.match((await st('opp-cloud')).error!, /hollow/);
    rc += ' FAIL outside destroyed'; assert.match((await st('belong-out')).error!, /FAIL outside/);
    rc = 'recloud: running recloud:0xF'; assert.match((await st('belong-out', { waitS: -1 })).error!, /hollow: no re-cloud answer/);
    begun = 'recloud: REFUSED busy with recloud-npc'; assert.match((await st('belong-out')).error!, /did not start: .*busy/);
    delete made.potion; assert.match((await st('belong-seed')).error!, /no potion/);
    await st('clear'); assert.match((await st('belong-check')).error!, /hollow/);
    rmSync(dir, { recursive: true, force: true });
  }
  assert.deepEqual(check(led(), ok.slice(1)).length, 2, 'lost record: count and name');
  assert.match(check(led(), [...ok.slice(0, 2), R('hh', { active: true, sim: false })])[0], /hh \(household\): record but no Sim/);
  { const h = { id: 900, active: true, sim: true } as any, l: Ledger = { marked: {} }; mark(l, [h]);
    assert.match(hold(l, [{ ...h, sim: false }], 1), /hollow: 0 NPC/, 'a household Sim never counts as held'); }
  console.log('npc-ledger self-check: PASS');
}
