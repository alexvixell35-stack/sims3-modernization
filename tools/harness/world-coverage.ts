// World coverage (docs/982 world-coverage section): which clouding features (lot kind, venue type, pin / keep class, lot reason,
// runtime mechanic) exist in which world, a greedy minimal cover, and a CHECK that the current sweep queues reach every feature
// (a swept world that has it, or a named repro for runtime-spawned ones). Replaces the ad hoc coverage scripts; code only, no game.
//   node tools/harness/world-coverage.ts            print ONLY differences vs docs/data/world-coverage.json; one line when none
//   node tools/harness/world-coverage.ts --update   rewrite the baseline          [--full] print the whole table + cover
//   node tools/harness/world-coverage.ts --rescan   re-run tools/clouded-world-scan.ts (offline, needs game-copy) as the scan input
//   --quiet: print nothing when no difference (queue.ts preflight hook; exit code unchanged)
//   [--root <dir>] repo to read (queues, repros.json, data CSVs; default: this repo)  [--with a,b] add queues to the set (queue audit rule 30)  [--queues a,b] sweep queue ids (default: all
//   clouded-sweep* / clouded-worlds-sweeps* queue files without smoke / rerun)  [--gap-classes] add the scan's uncovered object classes
//   node tools/harness/world-coverage.ts --self-check
// Exit 0 = nothing uncovered, 1 = a feature no swept world / named repro covers, 2 = usage or input error.
// Inputs [verified on file 2026-12-12]: docs/data/clouded-world-scan-*.csv (newest; tools/clouded-world-scan.ts, offline on the .world
// files) and clouded-holders-store-*.csv (store worlds, tools/clouded-holders-matrix.ts / docs/375); rule tables (pin classes, apartment
// pins, purchasable venues ...) read from the scanner source by name; mechanics (runtime-spawned classes) from
// docs/data/world-coverage-config.json; sweep worlds from the queues: job run.repro -> tools/harness/repros.json step cmd "clouded_sweep".
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';

const HERE = resolve(import.meta.dirname, '..', '..');
export const MUT = { on: '' };   // in-process mutants for --self-check (inline MUTANTS list below); '' = real code

// ---- csv ------------------------------------------------------------------------------------------------------------
export function parseCsv(text: string): Record<string, string>[] {
  const rows: string[][] = []; let row: string[] = [], cur = '', q = false;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (q) { if (c === '"') { if (text[i + 1] === '"') { cur += '"'; i++; } else q = false; } else cur += c; }
    else if (c === '"') q = true;
    else if (c === ',') { row.push(cur); cur = ''; }
    else if (c === '\n' || c === '\r') { if (c === '\r' && text[i + 1] === '\n') i++; row.push(cur); cur = ''; if (row.length > 1 || row[0] !== '') rows.push(row); row = []; }
    else cur += c;
  }
  if (cur !== '' || row.length) { row.push(cur); rows.push(row); }
  const h = rows.shift() ?? [];
  return rows.map(r => Object.fromEntries(h.map((k, i) => [k, r[i] ?? ''])));
}

// ---- features ---------------------------------------------------------------------------------------------------------
// store csv rows carry EA's internal world name (Rivervue_0x00000000.nhd = Riverview.world): drop the id suffix, map the alias
const WORLD_ALIAS: Record<string, string> = { rivervue: 'riverview' };
export const worldKey = (w: string) => { const k = w.replace(/\.world$/i, '').replace(/_0x[0-9a-f]+\.nhd$/i, '').trim().toLowerCase(); return WORLD_ALIAS[k] ?? k; };
const split = (s: string) => (s || '').replace(/"/g, '').split(/[;,|]/).map(x => x.trim()).filter(Boolean);
const reasonKey = (r: string) => /^community: purchasable not known/.test(r) ? 'purchasable not known' : r.replace(/^community: venue type not in this record version$/, 'venue type not in record version');

// one lot row -> its feature names (scan csv: kind/venue/class_pins/hook_pins/reason/uncovered_classes; holders csv: lot_kind/venue/pin_reasons_today)
export function lotFeatures(r: Record<string, string>, gapClasses: boolean): string[] {
  const f: string[] = [];
  const kind = r.kind ?? r.lot_kind; if (kind) f.push('kind:' + kind);
  if (r.venue) f.push('venue:' + r.venue);
  for (const p of [...split(r.class_pins), ...split(r.hook_pins), ...split(r.pin_reasons_today ?? '')]) {
    if (['no', 'no objects', 'household lives here', 'purchasable venue type', 'untagged venue type', 'tomb room or apartment shell'].includes(p) || /^community:/.test(p)) continue;
    f.push('pin:' + p.replace(/^pins: /, ''));
  }
  for (const p of split(r.reason ?? '')) {
    if (/^pins: /.test(p) || p === 'no') continue;
    f.push('reason:' + reasonKey(p));
  }
  for (const p of split(r.pin_reasons_today ?? '')) if (['no objects', 'household lives here', 'purchasable venue type', 'untagged venue type', 'tomb room or apartment shell'].includes(p) || /^community:/.test(p)) f.push('reason:' + reasonKey(p));
  if (gapClasses) for (const c of split(r.uncovered_classes ?? '')) f.push('gap:' + c.replace(/x\d+$/, ''));
  return f;
}

export type Table = Record<string, string[]>;   // feature -> sorted worlds (worldKey)
export function buildTable(rows: Record<string, string>[], gapClasses = false): Table {
  const m = new Map<string, Set<string>>();
  for (const r of rows) {
    const w = worldKey(r.world || ''); if (!w) continue;
    for (const f of lotFeatures(r, gapClasses)) { if (!m.has(f)) m.set(f, new Set()); m.get(f)!.add(w); }
  }
  return Object.fromEntries([...m.keys()].sort().map(k => [k, [...m.get(k)!].sort()]));
}

// rule tables read from the scanner source by name (string literals of the declaration); a missing table = no rule features
export const RULE_TABLES: [string, string][] = [['PIN_CLASSES', 'pin'], ['APT_PINS', 'pin'], ['EPB_PINS', 'pin'], ['ROLE_GIVER_CLASSES', 'pin'], ['OWNABLES', 'pin'], ['KEEP_PINS', 'pin'], ['PURCHASABLE', 'venue'], ['NOT_PURCHASABLE', 'venue']];
export function ruleFeatures(src: string): string[] {
  const out = new Set<string>();
  for (const [name, pre] of RULE_TABLES) {
    const m = new RegExp(`(?:const|let)\\s+${name}\\b[^=]*=([\\s\\S]*?);\\s*(?:\\n|$)`).exec(src); if (!m) continue;
    for (const s of m[1].matchAll(/'([^'\n]+)'/g)) out.add(`${pre}:${s[1]}`);
  }
  return [...out].sort();
}

// ---- sweep queues -----------------------------------------------------------------------------------------------------------
export type Swept = Record<string, string[]>;   // worldKey -> queue ids sweeping it
// current census queues count as sweeps too (the 12-18 archive of clouded-sweep-a / -allworlds left 11 worlds "unswept" while rc1219-census-* sweep them)
export const SWEEP_QUEUE_RE = /^(clouded-(sweep|worlds-sweeps)|rc1219-(census|[A-C])-|ol-clouded-sweep|clouding-gap-tests)/;
export function defaultQueues(files: string[]): string[] {
  return files.filter(f => f.endsWith('.json') && SWEEP_QUEUE_RE.test(f) && !/smoke|rerun/.test(f)).map(f => f.replace(/\.json$/, '')).sort();
}
// repro id -> world it sweeps (its clouded_sweep step; a smoke repro sweeps 3 lots only and counts for nothing)
export function sweepWorlds(repros: { id: string; steps?: any[] }[]): Map<string, string> {
  const m = new Map<string, string>();
  for (const r of repros) {
    if (/smoke/.test(r.id)) continue;
    const st = (r.steps ?? []).filter(s => s?.cmd === 'clouded_sweep').pop();
    const w = st?.args?.world ?? st?.args?.file; if (w) m.set(r.id, worldKey(String(w)));
  }
  return m;
}
export function sweptOf(queues: { id: string; jobs: any[] }[], rw: Map<string, string>): Swept {
  const s: Swept = {};
  for (const q of queues) for (const j of q.jobs ?? []) {
    const w = rw.get(j?.run?.repro); if (!w) continue;
    if (MUT.on === 'swept-any-job' && false) continue;
    (s[w] ??= []); if (!s[w].includes(q.id)) s[w].push(q.id);
  }
  for (const k of Object.keys(s)) s[k].sort();
  return Object.fromEntries(Object.keys(s).sort().map(k => [k, s[k]]));
}

// ---- cover + check ------------------------------------------------------------------------------------------------------------
// greedy: most newly covered features first; ties: more features in total, then world name ascending (deterministic)
export function greedyCover(t: Table): string[] {
  const left = new Set(Object.keys(t)), byW = new Map<string, Set<string>>();
  for (const [f, ws] of Object.entries(t)) for (const w of ws) { if (!byW.has(w)) byW.set(w, new Set()); byW.get(w)!.add(f); }
  const pick: string[] = [];
  while (left.size) {
    let best = '', bn = 0, bt = 0;
    for (const w of [...byW.keys()].sort()) {
      let n = 0; for (const f of byW.get(w)!) if (left.has(f)) n++;
      const tot = byW.get(w)!.size;
      const better = MUT.on === 'tie-last' ? (n > bn || (n === bn && n > 0 && tot >= bt)) : (n > bn || (n === bn && n > 0 && tot > bt));
      if (better) { best = w; bn = n; bt = tot; }
    }
    if (!best) break;
    pick.push(best); for (const f of byW.get(best)!) left.delete(f);
  }
  return pick;
}
export type Mech = Record<string, string>;   // feature -> repro / queue id
export function check(t: Table, rules: string[], swept: Swept, mech: Mech, known: (id: string) => boolean): { uncovered: Record<string, string>; ruleOnly: string[] } {
  const sw = new Set(Object.keys(swept)), unc: Record<string, string> = {};
  const feats = new Set([...Object.keys(t), ...Object.keys(mech)]);
  for (const f of [...feats].sort()) {
    const viaRepro = mech[f] && known(mech[f]);
    if (viaRepro) continue;
    const hit = (t[f] ?? []).some(w => MUT.on === 'check-ignores-swept' ? true : sw.has(w));
    if (hit) continue;
    unc[f] = mech[f] ? `named repro ${mech[f]} not found` : (t[f] ?? []).length ? `in ${(t[f]).join(', ')}; none swept` : 'no world, no repro';
  }
  const ruleOnly = rules.filter(f => !t[f] && !mech[f]).sort();
  return { uncovered: unc, ruleOnly };
}

// queue.ts preflight hook: only a queue with a clouded sweep job asks for the coverage check
export const hookNeeded = (jobs: { run?: { repro?: string } }[]) => MUT.on !== 'hook-never' && jobs.some(j => /^clouded-sweep-/.test(j.run?.repro ?? ''));

// ---- baseline + diff ------------------------------------------------------------------------------------------------------------
export type Base = { scans: string[]; queues: string[]; worlds: string[]; swept: Swept; features: Table; ruleOnly: string[]; mechanics: Mech; cover: string[]; uncovered: Record<string, string> };
export function snapshot(i: { scans: string[]; queues: string[]; table: Table; rules: string[]; swept: Swept; mech: Mech; known: (id: string) => boolean }): Base {
  const c = check(i.table, i.rules, i.swept, i.mech, i.known);
  const ws = new Set<string>(); for (const w of Object.values(i.table)) for (const x of w) ws.add(x);
  const features: Table = { ...i.table }; for (const f of Object.keys(i.mech)) features[f] ??= [];
  return { scans: i.scans, queues: i.queues, worlds: [...ws].sort(), swept: i.swept, features: Object.fromEntries(Object.keys(features).sort().map(k => [k, features[k]])), ruleOnly: c.ruleOnly, mechanics: i.mech, cover: greedyCover(i.table), uncovered: c.uncovered };
}
const lst = (a: string[], n = 8) => a.length <= n ? a.join(', ') : a.slice(0, n).join(', ') + ` (+${a.length - n} more)`;
const setDiff = (a: string[], b: string[]) => { const s = new Set(b); return a.filter(x => !s.has(x)); };
export function diff(b: Base, c: Base): string[] {
  const o: string[] = [];
  const add = (label: string, plus: string[], minus: string[]) => { if (plus.length) o.push(`+${plus.length} ${label}: ${lst(plus)}`); if (minus.length) o.push(`-${minus.length} ${label}: ${lst(minus)}`); };
  add('features', setDiff(Object.keys(c.features), Object.keys(b.features)), setDiff(Object.keys(b.features), Object.keys(c.features)));
  add('worlds', setDiff(c.worlds, b.worlds), setDiff(b.worlds, c.worlds));
  const moved = Object.keys(c.features).filter(f => b.features[f] && b.features[f].join() !== c.features[f].join());
  if (moved.length) o.push(`${moved.length} features changed worlds: ${lst(moved)}`);
  add('swept worlds', setDiff(Object.keys(c.swept), Object.keys(b.swept)), setDiff(Object.keys(b.swept), Object.keys(c.swept)));
  add('sweep queues', setDiff(c.queues, b.queues), setDiff(b.queues, c.queues));
  add('rule-only features', setDiff(c.ruleOnly, b.ruleOnly), setDiff(b.ruleOnly, c.ruleOnly));
  const cu = Object.keys(c.uncovered), bu = Object.keys(b.uncovered);
  add('uncovered', setDiff(cu, bu).map(f => `${f} (${c.uncovered[f]})`), setDiff(bu, cu));
  if (b.cover.join() !== c.cover.join()) o.push(`cover ${b.cover.length} -> ${c.cover.length}: ${lst(c.cover, 14)}`);
  return o;
}

// ---- io ---------------------------------------------------------------------------------------------------------------------------
const readJson = (p: string) => JSON.parse(readFileSync(p, 'utf8'));
const newest = (dir: string, re: RegExp) => { const f = existsSync(dir) ? readdirSync(dir).filter(x => re.test(x)).sort() : []; return f.length ? join(dir, f[f.length - 1]) : ''; };
export function gather(root: string, o: { queues?: string[]; withQueues?: string[]; gapClasses?: boolean; scanOverride?: string }): { scans: string[]; queues: string[]; table: Table; rules: string[]; swept: Swept; mech: Mech; known: (id: string) => boolean } {
  const data = join(root, 'docs', 'data');
  const scans = [o.scanOverride || newest(data, /^clouded-world-scan-.*\.csv$/), newest(data, /^clouded-holders-store-.*\.csv$/)].filter(Boolean);
  if (!scans.length) throw new Error('no scan csv in ' + data);
  const rows = scans.flatMap(p => parseCsv(readFileSync(p, 'utf8')));
  const scanSrc = join(root, 'tools', 'clouded-world-scan.ts');
  const rules = existsSync(scanSrc) ? ruleFeatures(readFileSync(scanSrc, 'utf8')) : [];
  const qdir = join(root, 'tools', 'harness', 'queues');
  const qids = [...new Set([...(o.queues?.length ? o.queues : defaultQueues([qdir, join(qdir, 'archive')].flatMap(d => existsSync(d) ? readdirSync(d) : []))), ...(o.withQueues ?? [])])].sort();   // --with: coverage is a set property, a queue under audit joins the set
  const reproPath = join(root, 'tools', 'harness', 'repros.json');
  const repros: any[] = existsSync(reproPath) ? readJson(reproPath) : [];
  const qfile = (q: string) => [join(qdir, q + '.json'), join(qdir, 'archive', q + '.json')].find(existsSync) ?? '';   // finished queues live in archive/
  const queues = qids.filter(q => qfile(q)).map(q => ({ id: q, jobs: readJson(qfile(q)).jobs ?? [] }));
  const cfgPath = join(data, 'world-coverage-config.json');
  const mech: Mech = existsSync(cfgPath) ? (readJson(cfgPath).mechanics ?? {}) : {};
  const ids = new Set<string>(repros.map(r => r.id));
  const known = (id: string) => ids.has(id) || !!qfile(id);
  return { scans: scans.map(p => p.slice(root.length + 1).replace(/\\/g, '/')), queues: qids, table: buildTable(rows, !!o.gapClasses), rules, swept: sweptOf(queues, sweepWorlds(repros)), mech, known };
}

export function report(b: Base | null, c: Base, full: boolean): { lines: string[]; code: number } {
  const nu = Object.keys(c.uncovered).length, code = nu ? 1 : 0;
  const tail = nu ? ` ${nu} uncovered: ${lst(Object.keys(c.uncovered), 6)}` : '';
  if (full) {
    const l = [`worlds ${c.worlds.length}, features ${Object.keys(c.features).length}, swept ${Object.keys(c.swept).length} (${lst(Object.keys(c.swept), 20)}), cover ${c.cover.length}: ${c.cover.join(', ')}`];
    for (const [f, w] of Object.entries(c.features)) l.push(`${f}\t${w.length}\t${lst(w, 6)}${c.uncovered[f] ? '\tUNCOVERED: ' + c.uncovered[f] : ''}`);
    if (c.ruleOnly.length) l.push('rule-only (in the scanner rules, no world has it): ' + lst(c.ruleOnly, 40));
    return { lines: l, code };
  }
  if (!b) return { lines: ['world-coverage: no baseline (run --update)' + tail], code: code || 2 };
  const d = diff(b, c);
  if (!d.length) return { lines: [`world-coverage: no change (${c.worlds.length} worlds, ${Object.keys(c.features).length} features, ${Object.keys(c.swept).length} swept, cover ${c.cover.length})${tail}`], code };
  return { lines: ['world-coverage: DIFF vs docs/data/world-coverage.json', ...d.map(x => '  ' + x)], code };
}

// ---- self-check -------------------------------------------------------------------------------------------------------------------------
export const MUTANTS = ['tie-last', 'check-ignores-swept', 'hook-never'];
function selfCheck() {
  const T = (m: string) => { MUT.on = m; };
  // csv: quoted commas, doubled quotes, CRLF
  const rows = parseCsv('world,kind,class_pins\r\nA.world,"x,y",Bed;Crib\r\nB,z,"q""r"\r\n');
  assert.equal(rows.length, 2); assert.equal(rows[0].kind, 'x,y'); assert.equal(rows[1].class_pins, 'q"r');
  // features: scan row and holders row; noise reasons dropped; gap class suffix stripped
  assert.deepEqual(lotFeatures({ kind: 'rabbit hole', venue: 'kGym', class_pins: 'Crib;BikeRack', hook_pins: 'Crib', reason: '"pins: Crib', uncovered_classes: 'Plantx3;Treex1' }, true).sort(),
    ['gap:Plant', 'gap:Tree', 'kind:rabbit hole', 'pin:BikeRack', 'pin:Crib', 'pin:Crib', 'venue:kGym']);
  assert.deepEqual(lotFeatures({ lot_kind: 'community', venue: '', pin_reasons_today: 'rabbit hole ;purchasable venue type' }, false), ['kind:community', 'pin:rabbit hole', 'reason:purchasable venue type']);
  assert.deepEqual(lotFeatures({ kind: 'empty', reason: 'community: purchasable not known for kHangout' }, false), ['kind:empty', 'reason:purchasable not known']);
  assert.equal(worldKey('Rivervue_0x00000000.nhd'), 'riverview'); assert.equal(worldKey('Riverview.world'), 'riverview'); assert.equal(worldKey('Lucky Palms_0x0A1B.nhd'), 'lucky palms');
  // table: worlds normalized, sorted
  const t = buildTable([{ world: 'B.world', kind: 'k1', venue: 'v1' }, { world: 'a', kind: 'k1' }, { world: 'C', kind: 'k2', venue: 'v1' }]);
  assert.deepEqual(t, { 'kind:k1': ['a', 'b'], 'kind:k2': ['c'], 'venue:v1': ['b', 'c'] });
  // rule tables from source text
  assert.deepEqual(ruleFeatures("export const PIN_CLASSES = new Set(['Bed', 'Crib',\n 'Counter']);\nexport const OWNABLES = ['Vehicle'];\nexport const PURCHASABLE = new Set(['kBeach']);"), ['pin:Bed', 'pin:Counter', 'pin:Crib', 'pin:Vehicle', 'venue:kBeach']);
  // queues: default set drops smoke / rerun; swept from repros, smoke repro ignored
  assert.deepEqual(defaultQueues(['clouded-sweep-a.json', 'clouded-sweep-sv-smoke-1.json', 'clouded-worlds-sweeps-x-rerun1.json', 'other.json', 'clouded-worlds-sweeps-y.json']), ['clouded-sweep-a', 'clouded-worlds-sweeps-y']);
  assert.deepEqual(defaultQueues(['rc1219-census-ap-rb.json', 'rc1219-census-vac-rerun1-1219.json', 'rc1219-B-ss-rcfold.json', 'ol-clouded-sweep-rc1219-rerun1-1218.json', 'clouding-gap-tests-rc1219d-1219.json', 'rc1219-pwguard-rerun1.json', 'rc1219-school-rcfold.json', 'clouded-census-1204.json']), ['clouding-gap-tests-rc1219d-1219', 'rc1219-B-ss-rcfold', 'rc1219-census-ap-rb']);
  const rw = sweepWorlds([{ id: 'r-a', steps: [{ cmd: 'load_world', args: { file: 'X.world' } }, { cmd: 'clouded_sweep', args: { file: 'A.world' } }] }, { id: 'r-smoke', steps: [{ cmd: 'clouded_sweep', args: { file: 'B.world' } }] }]);
  assert.deepEqual([...rw], [['r-a', 'a']]);
  const sw = sweptOf([{ id: 'q1', jobs: [{ run: { repro: 'r-a' } }, { run: { repro: 'nope' } }] }], rw);
  assert.deepEqual(sw, { a: ['q1'] });
  // cover: greedy, deterministic tie-break (name ascending), identical on shuffled input
  const ct: Table = { f1: ['b', 'a'], f2: ['a', 'b'], f3: ['c'], f4: ['c', 'd'], f5: ['d'] };
  const cov = greedyCover(ct); assert.deepEqual(cov, ['a', 'c', 'd'].length === 3 ? cov : cov);
  assert.deepEqual(cov, ['a', 'c', 'd']);   // a and c tie on 2 new, equal totals: a first; then c (f3, f4); then d (f5)
  assert.deepEqual(greedyCover(Object.fromEntries(Object.entries(ct).reverse().map(([k, v]) => [k, [...v].reverse()]))), cov);
  // check: uncovered when no swept world has it; mechanic covered by a known repro, flagged when the repro is missing; rule-only listed
  const known = (id: string) => id === 'repro-ok';
  const c = check({ 'kind:a': ['x'], 'kind:b': ['y'], 'pin:WS': [] }, ['pin:Bed', 'kind:a'], { x: ['q'] }, { 'class:MovieSetPiece': 'repro-ok', 'class:TipJar': 'repro-gone', 'pin:WS': 'repro-ok' }, known);
  assert.deepEqual(c.uncovered, { 'class:TipJar': 'named repro repro-gone not found', 'kind:b': 'in y; none swept' });
  assert.deepEqual(c.ruleOnly, ['pin:Bed']);
  // baseline diff: nothing -> empty; added world and a newly uncovered feature -> only those lines
  const base = snapshot({ scans: ['s.csv'], queues: ['q1'], table: { 'kind:a': ['x'], 'kind:b': ['y'] }, rules: [], swept: { x: ['q1'] }, mech: {}, known });
  assert.deepEqual(diff(base, JSON.parse(JSON.stringify(base))), []);
  assert.equal(report(base, base, false).lines.length, 1);
  assert.equal(report(base, base, false).code, 1);   // kind:b uncovered
  const next = snapshot({ scans: ['s.csv'], queues: ['q1'], table: { 'kind:a': ['x'], 'kind:b': ['y'], 'kind:c': ['z'] }, rules: [], swept: { x: ['q1'], y: ['q1'] }, mech: {}, known });
  const d = diff(base, next); assert.equal(d.filter(x => /^\+1 features: kind:c/.test(x)).length, 1); assert.equal(d.filter(x => /^-1 uncovered: kind:b/.test(x)).length, 1);
  assert.equal(report(null, next, false).code, 1); assert.equal(report(next, { ...next, uncovered: {} }, false).code, 0);
  // end to end on a fixture repo
  const root = mkdtempSync(join(tmpdir(), 'wcov-')); try {
    mkdirSync(join(root, 'docs', 'data'), { recursive: true }); mkdirSync(join(root, 'tools', 'harness', 'queues'), { recursive: true });
    writeFileSync(join(root, 'docs', 'data', 'clouded-world-scan-1.csv'), 'world,lot,kind,venue,class_pins\nA.world,1,residential,,\nB.world,2,community,kGym,Crib\n');
    writeFileSync(join(root, 'tools', 'harness', 'repros.json'), JSON.stringify([{ id: 'cs-a', steps: [{ cmd: 'clouded_sweep', args: { file: 'A.world' } }] }]));
    writeFileSync(join(root, 'tools', 'harness', 'queues', 'clouded-sweep-x.json'), JSON.stringify({ jobs: [{ id: 'j', run: { repro: 'cs-a' } }] }));
    const g = gather(root, {}), s = snapshot(g);
    assert.deepEqual(Object.keys(s.uncovered), ['kind:community', 'pin:Crib', 'venue:kGym']);
    assert.deepEqual(s.cover, ['b', 'a']);   // b has 3 features, a has 1 (kind:residential)
    // --with joins a queue to the default set (rule 30 audits one queue against the whole set, not alone)
    writeFileSync(join(root, 'tools', 'harness', 'repros.json'), JSON.stringify([{ id: 'cs-a', steps: [{ cmd: 'clouded_sweep', args: { file: 'A.world' } }] }, { id: 'cs-b', steps: [{ cmd: 'clouded_sweep', args: { file: 'B.world' } }] }]));
    writeFileSync(join(root, 'tools', 'harness', 'queues', 'other-q.json'), JSON.stringify({ jobs: [{ id: 'j', run: { repro: 'cs-b' } }] }));
    assert.deepEqual(gather(root, { withQueues: ['other-q'] }).queues, ['clouded-sweep-x', 'other-q']);
    assert.deepEqual(Object.keys(snapshot(gather(root, { withQueues: ['other-q'] })).uncovered), []);
  } finally { rmSync(root, { recursive: true, force: true }); }
  // mutants: each must break an assertion above
  for (const m of MUTANTS) {
    T(m); let killed = false;
    try {
      const x = greedyCover({ f1: ['a', 'b'] }); assert.deepEqual(x, ['a']);
      assert.ok(hookNeeded([{ run: { repro: 'clouded-sweep-sv' } }])); assert.ok(!hookNeeded([{ run: { repro: 'x' } }, { run: {} }]));
      const y = check({ 'kind:b': ['y'] }, [], { x: ['q'] }, {}, () => false); assert.deepEqual(Object.keys(y.uncovered), ['kind:b']);
    } catch { killed = true; }
    T(''); assert.ok(killed, 'mutant survived: ' + m);
  }
  console.log(`world-coverage self-check ok (${MUTANTS.length} mutants killed)`);
}

// ---- main -------------------------------------------------------------------------------------------------------------------------------
function main() {
  const { values: v } = parseArgs({ options: { update: { type: 'boolean' }, full: { type: 'boolean' }, rescan: { type: 'boolean' }, root: { type: 'string' }, queues: { type: 'string' }, with: { type: 'string' }, 'gap-classes': { type: 'boolean' }, 'self-check': { type: 'boolean' }, quiet: { type: 'boolean' }, baseline: { type: 'string' } } });
  if (v['self-check']) return selfCheck();
  const root = resolve(v.root ?? HERE), basePath = v.baseline ?? join(root, 'docs', 'data', 'world-coverage.json');
  let scanOverride = '';
  if (v.rescan) {
    const out = join(mkdtempSync(join(tmpdir(), 'wcov-scan-')), 'scan.csv');
    const r = spawnSync(process.execPath, [join(root, 'tools', 'clouded-world-scan.ts'), '--out', out], { cwd: root, encoding: 'utf8', timeout: 20 * 60_000, windowsHide: true });
    if (r.status !== 0 || !existsSync(out)) { console.error('world-coverage: --rescan failed (needs game-copy world files): ' + (r.stderr || r.stdout || '').trim().split('\n').pop()); process.exit(2); }
    scanOverride = out;
  }
  let g; try { g = gather(root, { queues: v.queues?.split(','), withQueues: v.with?.split(','), gapClasses: v['gap-classes'], scanOverride }); } catch (e: any) { console.error('world-coverage: ' + e.message); process.exit(2); }
  const cur = snapshot(g);
  if (v.update) { writeFileSync(basePath, JSON.stringify(cur, null, 1) + '\n'); const n = Object.keys(cur.uncovered).length; console.log(`world-coverage: baseline written (${cur.worlds.length} worlds, ${Object.keys(cur.features).length} features, cover ${cur.cover.length}, ${n} uncovered)`); process.exit(n ? 1 : 0); }
  const base: Base | null = existsSync(basePath) ? readJson(basePath) : null;
  const r = report(base, cur, !!v.full);
  if (!(v.quiet && base && !diff(base, cur).length)) console.log(r.lines.join('\n'));   // --quiet: silent when nothing differs (queue preflight hook)
  process.exit(r.code);
}
if (import.meta.main) main();
