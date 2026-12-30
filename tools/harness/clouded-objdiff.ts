// No-AI object diff of clouded round trips (docs/370 §96): reads the `cloudedborn: objdiff ...` rows of a job log, a ts3native log
// or a folder of them, and prints which objects differ, per lot and grouped by class across lots and worlds (one file = one world).
//   node tools/harness/clouded-objdiff.ts <log | folder> [--lots] [--json]
//   node tools/harness/clouded-objdiff.ts <old> <new> [--json]     compare two runs: same / new / gone diffs
//   node tools/harness/clouded-objdiff.ts --self-check
//   node tools/harness/clouded-objdiff.ts --mutate        each mutant (MUTANTS below) must fail the self-check
// Known causes are matched by class and kind (KNOWN below), not by message text, so a recurring class labels itself.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

export type Row = { world: string; lot: string; kind: 'missing' | 'extra' | 'changed'; cls: string; key: string; id: string; pos: string; owner: string; fields: string };
export type Sum = { world: string; lot: string; via: string; basis: string; missing: number; extra: number; changed: number; rows: number };
export type None = { world: string; lot: string; via: string; fields: string; basis: string };

export const ROW = /cloudedborn: objdiff lot=(0x[0-9A-F]{16}) kind=(missing|extra|changed) class=(\S+) key=(\S+) id=(\S+) pos=(\S+) owner=(\S+)(?: fields=(\S+))?/;
export const SUM = /cloudedborn: objdiff-sum lot=(0x[0-9A-F]{16}) via=(\w+)(?: basis=(\w+))? missing=(\d+) extra=(\d+) changed=(\d+) rows=(\d+)/;
// a differing lot with no object row: the check fields that differ (census, worth, level, random, objects, inv), or `-`
export const NONE = /cloudedborn: objdiff lot=(0x[0-9A-F]{16}) via=(\w+) none (.*?)(?: basis=(\w+))?\s*$/;
// differing lots over the per-pass cap, not logged
export const MORELOTS = /cloudedborn: objdiff more-lots=(\d+)(?: via=(\w+))?/;
// docs/370 §104: what a check left out of the lot count (R1 native-only effects, R2 spawn-set objects); logged only when any
export const LEFTOUT = /cloudedborn: left-out lot=(0x[0-9A-F]{16}) via=(\w+) fx=(\d+) spawn=(\d+)\s*$/;
// docs/370 §202: a tagged kept WeatherStone paired with a marked one the page-in lacks (CbPageInStonePaired)
export const STONEPAIRED = /cloudedborn: stone-paired lot=(0x[0-9A-F]{16}) kept=(0x[0-9A-F]{16}) mark=(0x[0-9A-F]{16}) mark-live=([01]) pos=(-?\d+\.\d,-?\d+\.\d,-?\d+\.\d)\s*$/;
// docs/370 §194/§196/§202: a re-cloud census line new since the page-out, paired with its maker (RcFinish stone-made DiagLine)
export const STONEMADE = /recloud stone-made lot=(0x[0-9A-F]{16}) (\S.*)=(WeatherStone|Meteor|Harness|ObjectSpawner)\.(spawn|part|fx)\s*$/;
// docs/384 §16 / docs/370 §205: world quit drops a sliced page-in and a sliced re-cloud drop (no flush at quit)
export const QUITCANCEL = /(?:sliced-pagein: cancelled lot=0x[0-9A-F]{16} why=quit slices=\d+ \(fiber dropped: no post, no creates; freed \d+\)|sliced-pagein: quit-cancel lot=0x[0-9A-F]{16} loading=\d+ queued=\d+ \(no flush at quit\)|recloud: quit-cancel lot=0x[0-9A-F]{16} at=\d+ ticks=\d+ \(no flush at quit\))/;
export type LeftOut = { world: string; lot: string; via: string; fx: number; spawn: number };

// recurring classes of known causes (docs/370 sec. 17 kept spawns, sec. 41 world builder data, sec. 87/94 global manager and VFX)
export const KNOWN: { cause: string; cls: RegExp; kind?: Row['kind'][] }[] = [
  { cause: 'kept script spawn (WeatherStone)', cls: /^WeatherStone/, kind: ['extra', 'missing'] },
  { cause: 'world builder data object', cls: /^WorldBuilderData/ },
  // the game writes the class as `<no_script>`; since §104 R3 the mark stores its native-only keys, so a row is a real per-key diff (effects are out by R1)
  { cause: 'native-only entry by key (no script object, sec. 104 R3)', cls: /^(NoScript|<no_script>)$/ },
  { cause: 'global-manager or Sim-held object (sec. 87/94)', cls: /^(TrashPile|Vfx|Effect|FX)/ },
];
export const noScript = (cls: string): boolean => cls === 'NoScript' || cls === '<no_script>';
export const knownCause = (r: { cls: string; kind: string }): string => KNOWN.find((k) => k.cls.test(r.cls) && (!k.kind || k.kind.includes(r.kind as Row['kind'])))?.cause ?? '';

export type Parsed = { rows: Row[]; sums: Sum[]; nones: None[]; moreLots: number; leftOut: LeftOut[] };
// CloudedCore.DiagPieces: a game line over 470 chars goes out in pieces, each after the first as "ts3fixes: + <rest>" (cut mid-word);
// joined back onto the last line of the same source prefix (time stamp ignored), so a long identity line parses whole
export const PIECE = /^(.*?\bts3fixes: )\+ (.*)$/;
const srcOf = (head: string): string => head.replace(/^\S*\d\d:\d\d:\d\d\S*\s+/, '');
export function joinPieces(lines: string[]): string[] {
  const out: string[] = [], last = new Map<string, number>();
  for (const ln of lines) {
    const m = PIECE.exec(ln);
    if (m && last.has(srcOf(m[1]))) { out[last.get(srcOf(m[1]))!] += m[2]; continue; }
    const t = /^(.*?\bts3fixes: )/.exec(ln);
    if (t && !m) last.set(srcOf(t[1]), out.length);
    out.push(ln);
  }
  return out;
}

export function parse(text: string, world: string): Parsed {
  const rows: Row[] = [], sums: Sum[] = [], nones: None[] = [], leftOut: LeftOut[] = [];
  let moreLots = 0;
  for (const ln of joinPieces(text.split(/\r?\n/))) {
    let m = ROW.exec(ln);
    if (m) { rows.push({ world, lot: m[1], kind: m[2] as Row['kind'], cls: m[3], key: m[4], id: m[5], pos: m[6], owner: m[7], fields: m[8] ?? '' }); continue; }
    m = SUM.exec(ln);
    if (m) { sums.push({ world, lot: m[1], via: m[2], basis: m[3] ?? 'id', missing: +m[4], extra: +m[5], changed: +m[6], rows: +m[7] }); continue; }
    m = NONE.exec(ln);
    if (m) { nones.push({ world, lot: m[1], via: m[2], fields: m[3].trim(), basis: m[4] ?? 'id' }); continue; }
    m = MORELOTS.exec(ln);
    if (m) { moreLots += +m[1]; continue; }
    m = LEFTOUT.exec(ln);
    if (m) leftOut.push({ world, lot: m[1], via: m[2], fx: +m[3], spawn: +m[4] });
  }
  return { rows, sums, nones, moreLots, leftOut };
}

export function logFiles(p: string): string[] {
  if (!existsSync(p)) throw new Error(`not found: ${p}`);
  if (statSync(p).isFile()) return [p];
  const out: string[] = [];
  const walk = (d: string, depth: number) => {
    for (const e of readdirSync(d, { withFileTypes: true })) {
      if (e.isDirectory() && depth < 3) walk(join(d, e.name), depth + 1);
      else if (e.isFile() && /\.log$/i.test(e.name)) out.push(join(d, e.name));
    }
  };
  walk(p, 0);
  return out;
}

export function load(p: string): Parsed {
  const rows: Row[] = [], sums: Sum[] = [], nones: None[] = [], leftOut: LeftOut[] = [];
  let moreLots = 0;
  for (const f of logFiles(p)) { const r = parse(readFileSync(f, 'utf8'), f.slice(resolve(p).length).replace(/^[\\/]/, '') || f); rows.push(...r.rows); sums.push(...r.sums); nones.push(...r.nones); leftOut.push(...r.leftOut); moreLots += r.moreLots; }
  return { rows, sums, nones, moreLots, leftOut };
}

export type Group = { cls: string; key: string; kind: string; count: number; lots: number; worlds: number; cause: string; fields: string };
export function group(rows: Row[]): Group[] {
  const g = new Map<string, { r: Row; n: number; lots: Set<string>; worlds: Set<string>; fields: Set<string> }>();
  for (const r of rows) {
    const k = `${r.cls}\t${r.kind}\t${noScript(r.cls) ? r.key : ''}`;   // §104 R3: no-script rows group per key
    const e = g.get(k) ?? { r, n: 0, lots: new Set(), worlds: new Set(), fields: new Set() };
    e.n++; e.lots.add(`${r.world}|${r.lot}`); e.worlds.add(r.world); if (r.fields) for (const f of r.fields.split(',')) e.fields.add(f);
    g.set(k, e);
  }
  return [...g.values()].map((e) => ({ cls: e.r.cls, key: noScript(e.r.cls) ? e.r.key : '', kind: e.r.kind, count: e.n, lots: e.lots.size, worlds: e.worlds.size, cause: knownCause(e.r), fields: [...e.fields].sort().join(',') }))
    .sort((a, b) => Number(!!a.cause) - Number(!!b.cause) || b.count - a.count || a.cls.localeCompare(b.cls));
}

export const sig = (r: Row): string => `${r.lot}\t${r.kind}\t${r.cls}\t${r.key}`;
export function compare(oldRows: Row[], newRows: Row[]): { same: string[]; added: string[]; gone: string[] } {
  const cnt = (rs: Row[]) => { const m = new Map<string, number>(); for (const r of rs) m.set(sig(r), (m.get(sig(r)) ?? 0) + 1); return m; };
  const a = cnt(oldRows), b = cnt(newRows), same: string[] = [], added: string[] = [], gone: string[] = [];
  for (const [k, n] of b) { const o = a.get(k) ?? 0; for (let i = 0; i < Math.min(n, o); i++) same.push(k); for (let i = o; i < n; i++) added.push(k); }
  for (const [k, o] of a) for (let i = b.get(k) ?? 0; i < o; i++) gone.push(k);
  const fmt = (k: string) => { const [lot, kind, cls, key] = k.split('\t'); return `${lot} ${kind} ${cls} key=${key}`; };
  return { same: same.map(fmt), added: added.map(fmt), gone: gone.map(fmt) };
}

function report(p: string, lots: boolean): string[] {
  const { rows, sums, nones, moreLots, leftOut } = load(p);
  const out: string[] = [];
  if (!rows.length && !nones.length) return [`no objdiff rows in ${p} (no differing lot, or a build before docs/370 §96)`];
  const tail = () => {
    if (nones.length) out.push(`${nones.length} differing lot${nones.length === 1 ? '' : 's'} with no object row (check fields only):`);
    for (const n of nones) out.push(`  ${n.lot} via=${n.via} ${n.fields}${n.basis === 'classcount' ? ' (basis=classcount)' : ''}`);
    if (moreLots) out.push(`${moreLots} further differing lot(s) not logged (per-pass cap)`);
    if (leftOut.length) out.push(`left out by rule (sec. 104): ${leftOut.length} check(s), fx=${leftOut.reduce((s, l) => s + l.fx, 0)} spawn=${leftOut.reduce((s, l) => s + l.spawn, 0)}${lots ? '' : ' (--lots per lot)'}`);
    if (lots) for (const l of leftOut) out.push(`  ${l.lot} via=${l.via} fx=${l.fx} spawn=${l.spawn}`);
    return out;
  };
  if (!rows.length) return tail();
  const nl = new Set(rows.map((r) => `${r.world}|${r.lot}`)).size;
  out.push(`${rows.length} differing objects on ${nl} lots, ${new Set(rows.map((r) => r.world)).size} world log(s)`);
  for (const g of group(rows)) out.push(`  ${g.cls}${g.key ? ' key=' + g.key : ''} ${g.kind} x${g.count} on ${g.lots} lot${g.lots === 1 ? '' : 's'}${g.fields ? ` (${g.fields})` : ''}  ${g.cause ? `[known: ${g.cause}]` : '[UNKNOWN]'}`);
  if (lots) for (const s of sums) out.push(`  lot ${s.lot} via=${s.via}${s.basis === 'classcount' ? ' basis=classcount' : ''} missing=${s.missing} extra=${s.extra} changed=${s.changed}${s.rows > 40 ? ' (capped, +' + (s.rows - 40) + ' more)' : ''}`);
  if (lots) for (const r of rows) out.push(`    ${r.lot} ${r.kind} ${r.cls} key=${r.key} id=${r.id} pos=${r.pos} owner=${r.owner}${r.fields ? ' fields=' + r.fields : ''}`);
  return tail();
}

// docs/370 §145 (kCloudedBornIdentity): one identity diff line per differing page-in, both sources (native vector + script query)
// `cloudedborn: objdiff lot=0x.. via=pagein basis=identity total=N shown=N missing=N[e; e] extra=N[..] moved=N[..] nativeonly=N[..]`
export const IDENT = /cloudedborn: objdiff lot=(0x[0-9A-F]{16}) via=(\w+) basis=identity total=(\d+) shown=(\d+) missing=(\d+)\[(.*?)\] extra=(\d+)\[(.*?)\] moved=(\d+)\[(.*?)\] nativeonly=(\d+)\[(.*?)\]\s*$/;
// one entry = space-separated key=value fields in this order (values never hold a space, "; " or "]"); schema in docs/370 §145.
// Required: id class key src lot level pos. Optional: name spawn inv parent slot flags side was. One regex per field (FIELD_CASES pins each).
export const IDENT_FIELDS: Record<string, RegExp> = {
  id: /^(0x[0-9A-F]{16}|\?)$/,                                  // object id (? = none)
  class: /^[^\s=;\]]+$/,                                         // script class short name; NoScript = native entry without a script object
  key: /^0x[0-9A-F]{8}-0x[0-9A-F]{8}-0x[0-9A-F]{16}$|^-$/,       // product key type-group-instance, hex
  name: /^[^\s;\]]+$/,                                           // runtime catalog name, spaces as _
  src: /^(native\+script|native|script)$/,                       // which source(s) list it: native lot vector, script lot query
  spawn: /^(spawner|spawned|oneshot)$/,                          // ObjectSpawner / a spawner's set member / a one-shot spawn class
  inv: /^(sim|obj):[^\s:;\]]+:0x[0-9A-F]{16}$/,                   // inventory kind:owner class:owner id
  parent: /^[^\s:;\]]+:0x[0-9A-F]{16}$/,                          // parent class:parent id
  slot: /^0x[0-9A-F]{8}$/,                                       // the parent's slot hash (Slots.GetParentSlot)
  lot: /^(this|none|0x[0-9A-F]{16})$/,                           // LotCurrent (this = the line's lot)
  level: /^-?\d+$/,                                              // floor level
  pos: /^-?\d+(\.\d)?,-?\d+(\.\d)?,-?\d+(\.\d)?$|^-$/,            // position, tenths (- = none: a native entry without a script object)
  flags: /^(destroyed|no-target|simheld)(,(destroyed|no-target|simheld))*$/,
  side: /^(\+|-|(both|native|script)>(both|native|script))$/,    // nativeonly: + only now, - only at the mark (via=recloud: the page-out), a>b sources changed
  was: /^(parent:[^\s,;\]]+,slot:0x[0-9A-F]{8},)?(inv:[^\s,;\]]+,)?lot:(this|none|0x[0-9A-F]{16}),level:-?\d+,pos:\S+$/,   // moved: the mark's place
};
export const IDENT_REQUIRED = ['id', 'class', 'key', 'src', 'lot', 'level', 'pos'];
// field -> [values that must match, values that must not]
export const FIELD_CASES: Record<string, [string[], string[]]> = {
  id: [['0x000000000000001F', '?'], ['0x1F', '0x000000000000001f']], class: [['Obj13', 'NoScript', 'Sims3.Gameplay.Objects.Phone'], ['a=b', '']],
  key: [['0x319E4F1D-0x00000000-0x000000000000000D', '-'], ['319e4f1d:00000000:000000000000000d', '0x319E4F1D-0x00000000-0xD']],
  name: [['Cell_Phone', 'Gem_Spawner_3'], ['a]b', '']], src: [['native+script', 'native', 'script'], ['both', 'native+']],
  spawn: [['spawner', 'spawned', 'oneshot'], ['spawn', '']], inv: [['sim:Sim:0x0000000000000077', 'obj:Fridge:0x0000000000000001'], ['sim:Sim:0x77', 'pet:Dog:0x0000000000000077']],
  parent: [['Counter:0x0000000000000002'], ['Counter', 'Counter:0x2']], slot: [['0x0000ABCD'], ['0xABCD', 'ABCD0000']],
  lot: [['this', 'none', '0x0000000000000DEF'], ['0xDEF', 'that']], level: [['0', '-1', '12'], ['L0', '1.5']],
  pos: [['0.4,0,0', '-12.3,4,-0.1', '-'], ['0.45,0,0', '1,2', '--']], flags: [['destroyed', 'no-target,simheld'], ['destroyed simheld', 'gone']],
  side: [['+', '-', 'both>native', 'script>native'], ['+-', 'both>gone']],
  was: [['lot:this,level:0,pos:0.5,0,0', 'parent:Counter,slot:0x0000ABCD,inv:Fridge,lot:none,level:1,pos:1,2,3'], ['lot:this,L0,0.5,0,0', 'level:0']],
};
export type IdEntry = { via: string; bucket: 'missing' | 'extra' | 'moved' | 'nativeonly'; f: Record<string, string>; side: string; id: string; cls: string; key: string; name: string; src: string; spawn: string;
  inv: string; invT: string; invId: string; parT: string; parId: string; slot: string; lot: string; level: number; pos: string; flags: string[]; was: string };
export type IdLine = { lot: string; via: string; total: number; shown: number; counts: Record<IdEntry['bucket'], number>; entries: IdEntry[]; bad: string[] };
// null = not a valid entry (unknown, repeated or malformed field, or a required one missing)
export function parseEntry(e: string): Record<string, string> | null {
  const f: Record<string, string> = {};
  for (const tok of e.split(' ')) {
    const i = tok.indexOf('='), k = tok.slice(0, i), v = tok.slice(i + 1);
    if (i <= 0 || !(k in IDENT_FIELDS) || k in f || !IDENT_FIELDS[k].test(v)) return null;
    f[k] = v;
  }
  return IDENT_REQUIRED.every(k => k in f) ? f : null;
}
export function parseIdentity(line: string): IdLine | null {
  const m = IDENT.exec(line); if (!m) return null;
  const r: IdLine = { lot: m[1], via: m[2], total: +m[3], shown: +m[4], counts: { missing: +m[5], extra: +m[7], moved: +m[9], nativeonly: +m[11] }, entries: [], bad: [] };
  for (const [b, txt] of [['missing', m[6]], ['extra', m[8]], ['moved', m[10]], ['nativeonly', m[12]]] as const)
    for (const e of txt ? txt.split('; ') : []) {
      const f = parseEntry(e);
      if (!f) { r.bad.push(e); continue; }
      const inv = (f.inv ?? '').split(':'), par = (f.parent ?? '').split(':');
      r.entries.push({ via: m[2], bucket: b, f, side: f.side ?? '', id: f.id, cls: f.class, key: f.key, name: f.name ?? '', src: f.src, spawn: f.spawn ?? '', inv: f.inv ? inv[0] : '', invT: inv[1] ?? '', invId: inv[2] ?? '',
        parT: f.parent ? par[0] : '', parId: par[1] ?? '', slot: f.slot ?? '', lot: f.lot === 'this' ? m[1] : f.lot, level: +f.level, pos: f.pos, flags: f.flags ? f.flags.split(',') : [], was: f.was ?? '' });
    }
  return r;
}
// "extra: Cell_Phone (Phone) in Sim 0x..'s inventory at lot 0x.. [script only]": runtime catalog name, else the static name
// (tools/product-names.ts), class from the line, else the static class; spawner / one-shot / effect type named
export function explain(e: IdEntry, names?: Map<string, { name?: string; cls?: string }>): string {
  const inst = /([0-9A-Fa-f]{1,16})$/.exec(e.key)?.[1]?.toLowerCase().padStart(16, '0'), st = inst ? names?.get(inst) : undefined;
  const nm = e.name || st?.name || '?', cls = e.cls !== 'NoScript' ? e.cls : st?.cls?.split('.').pop() ?? 'no script object';
  const tags = [e.spawn, /^0x2DA18F83-/i.test(e.key) ? 'effect' : '', /Spawner/i.test(cls) && !e.spawn ? 'spawner class' : '', ...e.flags].filter(Boolean);
  const where = e.inv ? `in ${e.inv === 'sim' ? 'Sim' : e.invT} ${e.invId}'s inventory` : e.parT ? `on ${e.parT} ${e.parId} slot ${e.slot}` : `at pos ${e.pos} L${e.level}`;
  const then = e.via === 'recloud' ? 'the page-out' : 'the mark';   // §145.7: a re-cloud line compares the page-out with the page-in
  const side = e.side === '+' ? ' (only now)' : e.side === '-' ? ` (only at ${then})` : e.side ? ` (sources ${e.side})` : '';
  return `${e.bucket}${side}: ${nm} (${cls}${tags.length ? ', ' + tags.join(', ') : ''}) ${where} at lot ${e.lot} [${e.src}${e.was ? ', was ' + e.was : ''}] id ${e.id}`;
}

function selfCheck(): void {
  {   // §145 identity line (the game's CloudedCore.IdentityDiff output, selftest cloudedcensus)
    const ln = '07:01:02 cloudedborn: objdiff lot=0x0000000000000ABC via=pagein basis=identity total=4 shown=4 missing=1[id=0x0000000000000003 class=Obj11 key=0x319E4F1D-0x00000000-0x000000000000000B src=native+script lot=this level=0 pos=0.9,0,0] extra=1[id=0x000000000000001F class=Obj13 key=0x319E4F1D-0x00000000-0x000000000000000D name=Cell_Phone src=script inv=sim:Sim:0x0000000000000077 lot=this level=0 pos=0.4,0,0] moved=1[id=0x0000000000000016 class=Obj10 key=0x319E4F1D-0x00000000-0x000000000000000A src=native+script lot=this level=0 pos=0.6,0,0 was=lot:this,level:0,pos:0.5,0,0] nativeonly=1[id=0x000000000000001E class=NoScript key=0x319E4F1D-0x00000000-0x000000000000000C src=native lot=this level=0 pos=0,0,0 flags=no-target side=+]';
    const p = parseIdentity(ln)!;
    assert.ok(p && p.bad.length === 0 && p.entries.length === 4, JSON.stringify(p?.bad));
    assert.deepEqual(p.counts, { missing: 1, extra: 1, moved: 1, nativeonly: 1 });
    const names = new Map([['000000000000000c', { name: 'SculptureRock', cls: 'Sims3.Gameplay.Objects.Decorations.Sculpture' }], ['000000000000000b', { name: 'StoveCountry' }]]);
    assert.equal(explain(p.entries[1], names), 'extra: Cell_Phone (Obj13) in Sim 0x0000000000000077\'s inventory at lot 0x0000000000000ABC [script] id 0x000000000000001F');
    assert.equal(explain(p.entries[3], names), 'nativeonly (only now): SculptureRock (Sculpture, no-target) at pos 0,0,0 L0 at lot 0x0000000000000ABC [native] id 0x000000000000001E');
    assert.equal(explain(p.entries[0], names), 'missing: StoveCountry (Obj11) at pos 0.9,0,0 L0 at lot 0x0000000000000ABC [native+script] id 0x0000000000000003');
    assert.match(explain(p.entries[2]), /^moved: \? \(Obj10\) .* was lot:this,level:0,pos:0.5,0,0\] /);
    const sl = parseIdentity('cloudedborn: objdiff lot=0x0000000000000ABC via=pagein basis=identity total=1 shown=1 missing=0[] extra=1[id=0x0000000000000009 class=RockSpawner key=0x319E4F1D-0x00000000-0x0000000000000009 src=script spawn=spawner parent=Counter:0x0000000000000002 slot=0x0000ABCD lot=0x0000000000000DEF level=1 pos=1,2,3 flags=destroyed,simheld] moved=0[] nativeonly=0[]')!;
    assert.equal(sl.entries[0].parT, 'Counter'); assert.deepEqual(sl.entries[0].flags, ['destroyed', 'simheld']);
    assert.equal(explain(sl.entries[0]), 'extra: ? (RockSpawner, spawner, destroyed, simheld) on Counter 0x0000000000000002 slot 0x0000ABCD at lot 0x0000000000000DEF [script] id 0x0000000000000009');
    for (const bad of ['cloudedborn: objdiff lot=0x0000000000000ABC via=pagein basis=classcount total=1 shown=1 missing=0[] extra=0[] moved=0[] nativeonly=0[]',
      'cloudedborn: objdiff lot=0x0ABC via=pagein basis=identity total=1 shown=1 missing=0[] extra=0[] moved=0[] nativeonly=0[]',
      'cloudedborn: objdiff lot=0x0000000000000ABC via=pagein basis=identity total=1 shown=1 missing=0[] extra=0[] moved=0[]']) assert.equal(IDENT.test(bad), false, bad);
    // one regex case set per field (the schema the offline knowledge base reads; docs/370 §145)
    assert.deepEqual(Object.keys(FIELD_CASES).sort(), Object.keys(IDENT_FIELDS).sort(), 'every field has cases');
    for (const [k, [yes, no]] of Object.entries(FIELD_CASES)) { for (const v of yes) assert.ok(IDENT_FIELDS[k].test(v), `${k} should match ${v}`); for (const v of no) assert.ok(!IDENT_FIELDS[k].test(v), `${k} should not match ${v}`); }
    const base = 'id=0x0000000000000003 class=Obj11 key=0x319E4F1D-0x00000000-0x000000000000000B src=native lot=this level=0 pos=0,0,0';
    assert.ok(parseEntry(base)); assert.equal(parseEntry(base.replace(' level=0', '')), null, 'required field missing');
    assert.equal(parseEntry(base + ' color=red'), null, 'unknown field'); assert.equal(parseEntry(base + ' src=script'), null, 'repeated field');
    assert.equal(parseEntry(base.replace('src=native', 'src=both')), null, 'src both is not a value');
    // §145.7 re-cloud line: a lost owner-slotted effect (no position, parent = owner + slot), split by DiagPieces and joined back
    const rl = 'cloudedborn: objdiff lot=0x7D6F001A00D62480 via=recloud basis=identity total=1 shown=1 missing=0[] extra=0[] moved=0[] nativeonly=1[id=0x0000000000000042 class=NoScript key=0x2DA18F83-0x00000000-0x00000000ABCD0002 src=native parent=LoveTesterMachine:0x0000000000000040 slot=0x00000012 lot=this level=0 pos=- flags=no-target side=-]';
    const cut = ['07:01:02 ts3fixes: ' + rl.slice(0, 120), '07:01:02 ts3native: unrelated', '07:01:02 ts3fixes: + ' + rl.slice(120, 300), '07:01:03 ts3fixes: + ' + rl.slice(300)];
    const jl = joinPieces(cut);
    assert.deepEqual([jl.length, jl[0].endsWith(rl), jl[1]], [2, true, '07:01:02 ts3native: unrelated']);
    const rp = parseIdentity(jl[0])!;
    assert.ok(rp && rp.bad.length === 0 && rp.via === 'recloud', JSON.stringify(rp?.bad));
    assert.equal(explain(rp.entries[0], new Map([['00000000abcd0002', { name: 'LoveTesterIdle' }]])), 'nativeonly (only at the page-out): LoveTesterIdle (no script object, effect, no-target) on LoveTesterMachine 0x0000000000000040 slot 0x00000012 at lot 0x7D6F001A00D62480 [native] id 0x0000000000000042');
    assert.deepEqual(joinPieces(['ts3fixes: + orphan piece', 'plain']), ['ts3fixes: + orphan piece', 'plain'], 'a piece with no head stays');
    assert.equal(PIECE.test('ts3fixes: cloudedborn: marked lot=0x1 + x'), false);
    // the identity-equal none line still parses as a none line
    assert.ok(NONE.test('cloudedborn: objdiff lot=0x0000000000000ABC via=pagein none identity-equal basis=identity'));
    // distinct per-bucket counts (header numbers, not the entry count), two entries in one bucket, a malformed entry kept in bad
    const mv = base.replace('id=0x0000000000000003', 'id=0x0000000000000005') + ' was=lot:this,level:0,pos:0.5,0,0';
    const dc = parseIdentity(`cloudedborn: objdiff lot=0x0000000000000ABC via=pagein basis=identity total=9 shown=3 missing=2[${base}; ${base.replace('Obj11', 'Obj12')}] extra=0[] moved=3[${mv}; bogus entry] nativeonly=4[]`)!;
    assert.deepEqual([dc.total, dc.shown, dc.counts], [9, 3, { missing: 2, extra: 0, moved: 3, nativeonly: 4 }]);
    assert.deepEqual([dc.entries.map((e) => `${e.bucket}:${e.cls}`), dc.bad], [['missing:Obj11', 'missing:Obj12', 'moved:Obj11'], ['bogus entry']]);
    assert.equal(dc.entries[2].was, 'lot:this,level:0,pos:0.5,0,0');
    assert.equal(IDENT.test('cloudedborn: objdiff lot=0x0000000000000ABC via=pagein basis=identity total=0 shown=0 missing=0[] extra=0[] moved=0[] nativeonly=0[] junk'), false, 'trailing text');
    for (const k of ['id', 'class', 'key', 'src', 'lot', 'level', 'pos']) assert.equal(parseEntry(base.split(' ').filter((t) => !t.startsWith(k + '=')).join(' ')), null, `required ${k} missing`);
    assert.deepEqual(joinPieces(['ts3fixes: + a', 'ts3fixes: + b']), ['ts3fixes: + a', 'ts3fixes: + b'], 'an orphan piece is no head for the next piece');
    assert.deepEqual(joinPieces(['x ts3fixes: head', 'y ts3fixes: + piece']), ['x ts3fixes: head', 'y ts3fixes: + piece'], 'a piece joins only its own source');
  }
  const log = [
    '12:00:01 cloudedborn: objdiff-sum lot=0x00000000000000AB via=save missing=1 extra=2 changed=1 rows=4',
    '12:00:01 cloudedborn: objdiff lot=0x00000000000000AB kind=missing class=TreePlumbPurple key=0x1234 id=0x00000000000000C1 pos=3,0,3 owner=-',
    '12:00:01 cloudedborn: objdiff lot=0x00000000000000AB kind=extra class=WeatherStone key=0x99 id=0x00000000000000C2 pos=1.5,0,2 owner=-',
    '12:00:01 cloudedborn: objdiff lot=0x00000000000000AB kind=extra class=NoScript key=0x5 id=? pos=- owner=Door:00000000000000C3',
    '12:00:01 cloudedborn: objdiff lot=0x00000000000000AB kind=changed class=Chair key=0x7 id=0x00000000000000C4 pos=1,5,2 owner=- fields=pos,level',
    'cloudedborn: objdiff lot=0x00000000000000AB more=3',
    'cloudedborn: objdiff-sum lot=0x00000000000000CD via=pagein basis=classcount missing=1 extra=0 changed=0 rows=1',
    '12:00:02 cloudedborn: objdiff lot=0x00000000000000EF via=save none census=0000000a/0000000b worth=5/6 level=+Chair@L1_x2 basis=id',
    'cloudedborn: objdiff lot=0x00000000000000F0 via=pagein none - basis=classcount',
    'cloudedborn: objdiff more-lots=7',
    'cloudedborn: objdiff more-lots=2 via=pagein',
    'cloudedborn: objdiff lot=0x00000000000000CD kind=missing class=TreePlumbPurple key=- id=? pos=- owner=-',
    'unrelated line lot=0x00000000000000AB kind=missing',
  ].join('\n');
  const { rows, sums } = parse(log, 'w1');
  const pr = parse(log, 'w1');
  assert.equal(rows.length, 5); assert.equal(sums.length, 2);
  assert.deepEqual([pr.nones.length, pr.moreLots, sums[0].basis, sums[1].basis], [2, 9, 'id', 'classcount']);
  assert.deepEqual([pr.nones[0].via, pr.nones[0].fields, pr.nones[0].basis, pr.nones[1].fields, pr.nones[1].basis], ['save', 'census=0000000a/0000000b worth=5/6 level=+Chair@L1_x2', 'id', '-', 'classcount']);
  assert.deepEqual([rows[0].kind, rows[0].cls, rows[0].key, rows[0].id, rows[0].pos], ['missing', 'TreePlumbPurple', '0x1234', '0x00000000000000C1', '3,0,3']);
  assert.equal(rows[2].owner, 'Door:00000000000000C3'); assert.equal(rows[3].fields, 'pos,level'); assert.equal(rows[2].id, '?');
  assert.equal(sums[0].via, 'save'); assert.equal(sums[1].rows, 1);
  // regex cases: no match for a bad kind, a short lot, a "more=" line, a summary mistaken for a row
  for (const bad of ['cloudedborn: objdiff lot=0xAB kind=missing class=A key=k id=? pos=- owner=-', 'cloudedborn: objdiff lot=0x00000000000000AB kind=gone class=A key=k id=? pos=- owner=-', 'cloudedborn: objdiff lot=0x00000000000000AB more=3'])
    assert.equal(ROW.test(bad), false, bad);
  assert.equal(SUM.test('cloudedborn: objdiff-sum lot=0x00000000000000AB via=save missing=1 extra=2 changed=1'), false);
  assert.equal(SUM.test('cloudedborn: objdiff-sum lot=0x00000000000000AB via=save basis=id missing=1 extra=2 changed=1 rows=4'), true);   // new format
  assert.equal(SUM.test('cloudedborn: objdiff-sum lot=0x00000000000000AB via=save missing=1 extra=2 changed=1 rows=4'), true);   // build before basis=
  assert.equal(ROW.test('cloudedborn: objdiff lot=0x00000000000000EF via=save none census=1/2 basis=id'), false);   // a none line is not a row
  // none / more-lots regex cases: short lot, missing "none", no field text, more-lots with and without via, a row-cut "more=" line
  assert.equal(NONE.test('cloudedborn: objdiff lot=0xEF via=save none census=1/2 basis=id'), false);
  assert.equal(NONE.test('cloudedborn: objdiff lot=0x00000000000000EF via=save census=1/2 basis=id'), false);
  assert.equal(NONE.test('cloudedborn: objdiff lot=0x00000000000000EF via=save none'), false);
  assert.equal(NONE.test('cloudedborn: objdiff lot=0x00000000000000EF more=3'), false);
  assert.equal(NONE.exec('cloudedborn: objdiff lot=0x00000000000000EF via=pagein none random=3/0 basis=classcount')![3], 'random=3/0');
  assert.equal(NONE.exec('cloudedborn: objdiff lot=0x00000000000000EF via=save none census=1/2')![4], undefined);   // no basis (older)
  assert.equal(MORELOTS.test('cloudedborn: objdiff more-lots=7'), true);
  assert.equal(MORELOTS.exec('cloudedborn: objdiff more-lots=12 via=pagein')![2], 'pagein');
  assert.equal(MORELOTS.test('cloudedborn: objdiff more-lots=x'), false);
  assert.equal(MORELOTS.test('cloudedborn: objdiff lot=0x00000000000000AB more=3'), false);
  // grouping across lots and worlds, known cause by class and kind
  const two = [...rows, ...parse(log, 'w2').rows];
  const g = group(two), tp = g.find((x) => x.cls === 'TreePlumbPurple')!;
  assert.deepEqual([tp.kind, tp.count, tp.lots, tp.worlds, tp.cause], ['missing', 4, 4, 2, '']);
  assert.equal(g.find((x) => x.cls === 'WeatherStone')!.cause, 'kept script spawn (WeatherStone)');
  assert.equal(g.find((x) => x.cls === 'NoScript')!.cause.startsWith('native-only'), true);
  assert.equal(knownCause({ cls: 'WeatherStone', kind: 'changed' }), '');   // only extra / missing is the kept spawn
  assert.equal(g[0].cause, '');   // unknown first
  // compare: same / new / gone
  const c = compare(rows, rows.filter((r) => r.cls !== 'Chair').concat([{ ...rows[0], cls: 'Rock' }]));
  assert.deepEqual([c.same.length, c.added.length, c.gone.length], [4, 1, 1]);
  assert.ok(c.gone[0].includes('Chair') && c.added[0].includes('Rock'));
  // a row with another kind, key or lot is a different diff; duplicates count one by one
  for (const d of [{ kind: 'extra' as const }, { key: '0x9999' }, { lot: '0x00000000000000AC' }])
    assert.deepEqual(Object.values(compare([rows[0]], [{ ...rows[0], ...d }])).map((x) => x.length), [0, 1, 1], JSON.stringify(d));
  assert.deepEqual(Object.values(compare([rows[0]], [rows[0], rows[0], rows[0]])).map((x) => x.length), [1, 2, 0]);
  assert.deepEqual(Object.values(compare([rows[0], rows[0]], [rows[0]])).map((x) => x.length), [1, 0, 1]);
  // §104: left-out lines (R1 fx, R2 spawn) and per-key no-script rows (R3, the class as the game writes it)
  const lo = parse([
    '12:00:03 ts3fixes: cloudedborn: left-out lot=0x5DE50057603B9C90 via=pagein fx=1 spawn=1',
    'cloudedborn: left-out lot=0x5DE500574031EB30 via=mark fx=3 spawn=0',
    'cloudedborn: objdiff lot=0x5DE500574031EB30 kind=missing class=<no_script> key=319e4f1d:00000000:0000000000000b87 id=? pos=- owner=-',
    'cloudedborn: objdiff lot=0x5DE500574031EB30 kind=missing class=<no_script> key=319e4f1d:00000000:0000000000000b86 id=? pos=- owner=-',
    'cloudedborn: objdiff lot=0x5DE500574031EB31 kind=missing class=<no_script> key=319e4f1d:00000000:0000000000000b86 id=? pos=- owner=-',
  ].join('\n'), 'ol');
  assert.deepEqual(lo.leftOut.map((l) => [l.lot, l.via, l.fx, l.spawn]), [['0x5DE50057603B9C90', 'pagein', 1, 1], ['0x5DE500574031EB30', 'mark', 3, 0]]);
  for (const bad of ['cloudedborn: left-out lot=0x5DE5 via=pagein fx=1 spawn=1', 'cloudedborn: left-out lot=0x5DE50057603B9C90 via=pagein fx=x spawn=1',
    'cloudedborn: left-out lot=0x5DE50057603B9C90 via=pagein fx=1', 'cloudedborn: left-out lot=0x5DE50057603B9C90 via=pagein fx=1 spawn=1 more'])
    assert.equal(LEFTOUT.test(bad), false, bad);
  assert.ok(STONEPAIRED.test('cloudedborn: stone-paired lot=0x6C1100342B1C14A0 kept=0xFFD200F62ACC2C41 mark=0xFFD200F62ACC2C40 mark-live=0 pos=1660.0,104.3,945.1'));
  for (const bad of ['cloudedborn: stone-paired lot=0x6C11 kept=0xFFD200F62ACC2C41 mark=0xFFD200F62ACC2C40 mark-live=0 pos=1.0,1.0,1.0',
    'cloudedborn: stone-paired lot=0x6C1100342B1C14A0 kept=0xFFD200F62ACC2C41 mark=0xFFD200F62ACC2C40 mark-live=2 pos=1.0,1.0,1.0',
    'cloudedborn: stone-paired lot=0x6C1100342B1C14A0 kept=0xFFD200F62ACC2C41 mark=0xFFD200F62ACC2C40 mark-live=0 pos=1.0,1.0'])
    assert.equal(STONEPAIRED.test(bad), false, bad);
  assert.ok(STONEMADE.test('ts3fixes: recloud stone-made lot=0x6C1100342B1C14A0 FFD200F62ACC2C41:WeatherStone=Harness.spawn'));
  assert.ok(STONEMADE.test('recloud stone-made lot=0x6C1100342B1C14A0 FFD200F62ACC2C42:Rock=ObjectSpawner.part'));
  for (const bad of ['recloud stone-made lot=0x6C1100342B1C14A0 FFD200F62ACC2C41:WeatherStone=Harness.other', 'recloud stone-made lot=0x6C11 X:Y=Harness.spawn',
    'recloud stone-made lot=0x6C1100342B1C14A0 FFD200F62ACC2C41:WeatherStone=Spawner.spawn'])
    assert.equal(STONEMADE.test(bad), false, bad);
  assert.ok(QUITCANCEL.test('sliced-pagein: cancelled lot=0x6C1100342B1C14A0 why=quit slices=4 (fiber dropped: no post, no creates; freed 1)'));
  assert.ok(QUITCANCEL.test('ts3fixes: sliced-pagein: quit-cancel lot=0x6C1100342B1C14A0 loading=1 queued=2 (no flush at quit)'));
  assert.ok(QUITCANCEL.test('ts3fixes: recloud: quit-cancel lot=0x6C1100342B1C14A0 at=12 ticks=3 (no flush at quit)'));
  for (const bad of ['sliced-pagein: flush lot=0x6C1100342B1C14A0 why=quit', 'sliced-pagein: cancelled lot=0x6C1100342B1C14A0 why=quit slices=4 (fiber dropped: no post, no creates; freed x)',
    'recloud: quit-cancel lot=0x6C11 at=1 ticks=1 (no flush at quit)'])
    assert.equal(QUITCANCEL.test(bad), false, bad);
  const ng = group(lo.rows);
  assert.deepEqual(ng.map((x) => [x.cls, x.key, x.count, x.lots]), [['<no_script>', '319e4f1d:00000000:0000000000000b86', 2, 2], ['<no_script>', '319e4f1d:00000000:0000000000000b87', 1, 1]]);
  assert.ok(ng.every((x) => x.cause.startsWith('native-only entry by key')));
  assert.equal(group(rows).find((x) => x.cls === 'TreePlumbPurple')!.key, '');   // script classes still group by class only
  console.log('clouded-objdiff self-check: PASS');
}

// ---- mutants ---- (--mutate: each [name, from, to] is applied to the code above this line in a temp copy; its --self-check must fail)
// Left out as unable to change an answer: parseEntry `i <= 0` -> `i < 0` (an empty key is never in IDENT_FIELDS, still null).
const MUTANTS: [string, string, string][] = [
  ['IDENT: other basis accepted', 'via=(\\w+) basis=identity total=', 'via=(\\w+) basis=\\w+ total='],
  ['IDENT: trailing text accepted', 'nativeonly=(\\d+)\\[(.*?)\\]\\s*$/', 'nativeonly=(\\d+)\\[(.*?)\\]/'],
  ['IDENT: short lot id accepted', 'objdiff lot=(0x[0-9A-F]{16}) via=(\\w+) basis=identity', 'objdiff lot=(0x[0-9A-F]+) via=(\\w+) basis=identity'],
  ['total and shown swapped', 'total: +m[3], shown: +m[4]', 'total: +m[4], shown: +m[3]'],
  ['missing and extra counts swapped', 'missing: +m[5], extra: +m[7]', 'missing: +m[7], extra: +m[5]'],
  ['moved and nativeonly counts swapped', 'moved: +m[9], nativeonly: +m[11]', 'moved: +m[11], nativeonly: +m[9]'],
  ['missing entries put in extra', "[['missing', m[6]]", "[['extra', m[6]]"],
  ['extra and moved entry lists swapped', "['extra', m[8]], ['moved', m[10]]", "['extra', m[10]], ['moved', m[8]]"],
  ['nativeonly entries put in moved', "['nativeonly', m[12]]", "['moved', m[12]]"],
  ['entries split on ";" only', "txt ? txt.split('; ') : []", "txt ? txt.split(';') : []"],
  ['empty list gives one bad entry', "txt ? txt.split('; ') : []", "txt.split('; ')"],
  ['malformed entry dropped, not kept in bad', 'if (!f) { r.bad.push(e); continue; }', 'if (!f) continue;'],
  ['moved entry loses was', "was: f.was ?? '' });", "was: '' });"],
  ['lot=this not resolved to the line lot', "lot: f.lot === 'this' ? m[1] : f.lot", 'lot: f.lot'],
  ['repeated field accepted', '!(k in IDENT_FIELDS) || k in f ||', '!(k in IDENT_FIELDS) ||'],
  ['field values not checked', ' || !IDENT_FIELDS[k].test(v)) return null;', ') return null;'],
  ['one required field is enough', 'IDENT_REQUIRED.every(k => k in f)', 'IDENT_REQUIRED.some(k => k in f)'],
  ['pos not required', "'lot', 'level', 'pos'];", "'lot', 'level'];"],
  ['joinPieces: time stamp kept in the source', "head.replace(/^\\S*\\d\\d:\\d\\d:\\d\\d\\S*\\s+/, '')", 'head'],
  ['joinPieces: an orphan piece becomes a head', 'if (t && !m) last.set', 'if (t) last.set'],
  ['joinPieces: piece joined onto any line', 'if (m && last.has(srcOf(m[1])))', 'if (m && last.size)'],
  ['group: script classes split per key', "const k = `${r.cls}\\t${r.kind}\\t${noScript(r.cls) ? r.key : ''}`", 'const k = `${r.cls}\\t${r.kind}\\t${r.key}`'],
  ['group: no-script rows merged across keys', "const k = `${r.cls}\\t${r.kind}\\t${noScript(r.cls) ? r.key : ''}`", 'const k = `${r.cls}\\t${r.kind}\\t`'],
  ['compare: kind left out of the signature', 'sig = (r: Row): string => `${r.lot}\\t${r.kind}\\t', 'sig = (r: Row): string => `${r.lot}\\t-\\t'],
  ['compare: key left out of the signature', '\\t${r.cls}\\t${r.key}`;', '\\t${r.cls}\\t`;'],
  ['compare: duplicates counted once', 'for (let i = o; i < n; i++) added.push(k);', 'if (o < n) added.push(k);'],
  ['compare: gone ignores the new count', 'for (let i = b.get(k) ?? 0; i < o; i++) gone.push(k);', 'for (let i = b.has(k) ? o : 0; i < o; i++) gone.push(k);'],
];
function mutate(): void {
  const text = readFileSync(fileURLToPath(import.meta.url), 'utf8'), cut = text.indexOf('\n// ---- mutants ----'), head = text.slice(0, cut);
  const dir = mkdtempSync(join(tmpdir(), 'objdiff-mut-'));
  let bad = 0;
  try {
    MUTANTS.forEach(([name, from, to], i) => {
      if (!head.includes(from)) { console.log(`MUTATION ${i + 1} NOT APPLIED (text moved): ${name}`); bad++; return; }
      const f = join(dir, `m${i + 1}.ts`);
      writeFileSync(f, head.replace(from, () => to) + text.slice(cut));
      let failed = false;
      try { execFileSync(process.execPath, [f, '--self-check'], { stdio: 'pipe', windowsHide: true }); } catch { failed = true; }
      if (!failed) { console.log(`mutation ${i + 1} (${name}): PASSED - the self-check does not guard this`); bad++; }
    });
  } finally { rmSync(dir, { recursive: true, force: true }); }
  if (bad) { console.log(`clouded-objdiff mutations: ${bad} not caught`); process.exit(1); }
  console.log(`clouded-objdiff mutations: ${MUTANTS.length} of ${MUTANTS.length} caught`);
}

if (import.meta.main) {
  const args = process.argv.slice(2);
  if (args.includes('--self-check')) selfCheck();
  else if (args.includes('--mutate')) mutate();
  else {
    const json = args.includes('--json'), lots = args.includes('--lots'), paths = args.filter((a) => !a.startsWith('--'));
    if (paths.length < 1 || paths.length > 2) { console.error('usage: clouded-objdiff.ts <log|folder> [<new log|folder>] [--lots] [--json]'); process.exit(1); }
    try {
      if (paths.length === 2) {
        const c = compare(load(paths[0]).rows, load(paths[1]).rows);
        if (json) console.log(JSON.stringify(c, null, 1));
        else {
          console.log(`same ${c.same.length}, new ${c.added.length}, gone ${c.gone.length}`);
          for (const k of c.added) console.log(`  NEW  ${k}`);
          for (const k of c.gone) console.log(`  GONE ${k}`);
        }
      } else if (json) { const { rows, sums, nones, moreLots, leftOut } = load(paths[0]); console.log(JSON.stringify({ groups: group(rows), rows, sums, nones, moreLots, leftOut }, null, 1)); }
      else console.log(report(paths[0], lots).join('\n'));
    } catch (e: any) { console.error(e.message); process.exit(1); }
  }
}
