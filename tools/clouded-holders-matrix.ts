// Master holder matrix for clouded load (docs/370): joins two clouded-world-scan runs (today = no lever flags; levers = --houseboats
// --world-types [--ownables], plus the venue columns) into one row per lot and a holder family ranking.
//   node tools/clouded-holders-matrix.ts --base base.csv --levers all.csv [--csv docs/data/clouded-holders-matrix-1206.csv] [--md docs/data/clouded-holders-matrix-1206.md]
//   node tools/clouded-holders-matrix.ts --self-check
// Offline facts only: the world files list NPC households (occupied homes), never the player's, so 'occupied' = NPC home here.
import { readFileSync, writeFileSync } from 'node:fs';
import { parseArgs } from 'node:util';
import assert from 'node:assert/strict';

export type Row = Record<string, string>;
export function parseCsv(text: string): Row[] {
  const L = text.replace(/\r/g, '').split('\n').filter(Boolean), h = L.shift()!.split(',');
  return L.map(l => { const o: string[] = []; let c = '', q = false; for (let i = 0; i < l.length; i++) { const ch = l[i]; if (ch === '"') { if (q && l[i + 1] === '"') { c += '"'; i++; } else q = !q; } else if (ch === ',' && !q) { o.push(c); c = ''; } else c += ch; } o.push(c); return Object.fromEntries(h.map((k, i) => [k, o[i] ?? ''])); });
}

// holder family of one reason token: [family, hook, owner]. Hook ids are gap A's H1-H8 table; '-' = a rule, not a creator hook. [inferred mapping]
const NONE = 'NONE';
export const FAMILY: Record<string, [string, string, string]> = {
  'household lives here': ['occupied NPC home (Sim on lot / LotHome / occupied)', '-', 'de-sim stub (gap F, docs/370 §42)'],
  'houseboat lot': ['houseboat lot', 'H7', 'lever 2 (houseboats, §44)'], 'unit partner refused': ['houseboat unit partner (dock/boat count cap)', 'H7', 'lever 2 (houseboats, §44)'],
  Houseboat: ['houseboat hull', 'H7', 'lever 2 (houseboats, §44)'], Gangway: ['gangway (dock)', 'H7', 'lever 2 (houseboats, §44)'], MooringPost: ['mooring post (dock)', 'H7', 'lever 2 (houseboats, §44)'],
  'purchasable venue type': ['purchasable venue type (rule 14)', '-', 'lever 1 (venues, §43)'],
  'untagged venue type': ['untagged venue type (kCommercialUndefined)', '-', NONE + ' (lever 1 §43.4 leaves it: EA counts objects)'],
  'community: venue type not in this record version': ['no venue type field in record v32 (verified: tail dump of 24 Sunset Valley community lots; the game marks 3, refuses 21 on 12-06; since B3 live 12-09: 26 of 28 marked, docs/415 §1)', '-', 'lifted in game (B3 + lever 1); live-only, offline unknowable'],
  'future world': ['future world (rule 12)', 'H8', 'lever 3b (Oasis Landing, §45)'],
  'future world: descendant home pick': ['future world residential: descendant home pick', 'H8', 'lever 3b (Oasis Landing, §45)'],
  'rabbit hole': ['rabbit hole', 'H7', 'native per-object skip (planned)'], 'role giver': ['role giver (IRoleGiver)', 'H7', 'native per-object skip (planned)'],
  urnstone: ['urnstone (IUrnstone)', 'H7', 'native per-object skip (planned)'], Vehicle: ['vehicle', 'H3', 'kCloudedOwnables (docs/370 §50): replayed at page-in'],
  'resident vehicle': ['vehicle of a resident household (read from other lots)', 'H7', 'native per-object keep (rh-roleskip; docs/370 §50)'],
  BikeRack: ['pin class BikeRack', 'H3', 'kCloudedOwnables (docs/370 §50): replayed at page-in'], Crib: ['pin class Crib', 'H3', 'kCloudedOwnables (docs/370 §50): replayed at page-in'],
  BuildableShell: ['pin class BuildableShell', 'H7', 'native per-object keep (rh-roleskip; docs/370 §50: Lot.BuildableShells read world-wide)'],
  ObjectSpawner: ['ObjectSpawner (vacation pre-spawn)', 'H6', 'kCloudedSpawners (docs/370 §63): spawners kept loaded, lot born'],
  TubeElevator: ['pin class TubeElevator', 'H3', 'kCloudedFutureReplays (docs/370 §63): replayed at page-in'],
  HoloGraphicPlantObject: ['pin class HoloGraphicPlantObject', 'H3', 'kCloudedFutureReplays (docs/370 §63): replayed at page-in'], 'cause-effect spawner': ['cause-effect spawner (future worlds)', 'H6', NONE], 'time statue': ['time statue (future worlds)', 'H8', NONE], TimePortal: ['time portal', 'H8', 'kCloudedTimePortal (docs/370 §77): replayed at page-in, arrival waits for the home lot'],
  TombRoomMarker: ['tomb room / apartment shell (rule 15)', 'H8', NONE],
  'tomb room or apartment shell': ['tomb room / apartment shell (rule 15)', 'H8', NONE],
  'no objects': ['empty lot (nothing to cloud)', '-', 'not a holder (nothing to load or unload)'],
  'lot type not decoded': ['lot type not decoded (tool gap)', '-', NONE + ' (scan tool gap)'], 'object list not decoded': ['object list not decoded (tool gap)', '-', NONE + ' (scan tool gap)'],
  'occupancy unknown': ['occupancy unknown (no Atlas script facts)', '-', NONE + ' (scan tool gap)'],
};
const RP = ['BikeRack', 'Crib', 'Piano', 'StereoCommunity', 'BuffetTable', 'HorseJump', 'PublicRoomMarker', 'BuildableShell', 'ElevatorInterior', 'TubeElevator', 'HoloGraphicPlantObject', 'ClothingPedestal', 'Counter', 'Bed', 'TV', 'ParkingSpace', 'Mailbox'];
export function famOf(tok: string): [string, string, string] {
  if (FAMILY[tok]) return FAMILY[tok];
  if (tok.startsWith('community: purchasable not known')) return ['venue purchasable flag unknown', '-', 'lever 1 (venues, §43) once the type is classed'];
  if (RP.includes(tok)) return [`pin class ${tok}`, 'H3', NONE];
  return [`class ${tok}`, '?', NONE];
}
// pin tokens of a reason string ('pins: a,b' -> [a, b]; a rule reason -> [reason])
export const tokens = (reason: string): string[] => reason === '' ? [] : reason.startsWith('pins: ') ? reason.slice(6).split(',') : [reason];

// "never" families: lots still held after every lever, by reason family, with whether an exact fix is known. [fix status from docs/370; offline facts only]
export const NEVER: [string, (t: string) => boolean, string][] = [
  ['empty lot (no objects)', t => t === 'no objects', 'not a holder: nothing to load or unload'],
  ['untagged venue type (EA counts objects at world load)', t => t === 'community: venue type not in this record version' || t === 'untagged venue type' || t.startsWith('community: purchasable not known'),
    'LIVE-ONLY: lifted in game (B3 CloudedVenueType + lever 1, docs/415 §1: live 12-09 26 of 28 Sunset Valley lots marked, the 10 untagged equal=yes); the offline record v32 has no sub type, so this row is not a real hold [verified, counted]. Was: the mark refused (rule 20, seen live 12-06: lot 0x090800218A79BDF0 Sunset Valley); the EA object-count rule is mirrored in CloudedCore.CountedVenueType, so an exact mark-time fix looks possible [inferred], not built'],
  ['resort / purchasable venue type kept by rule 14', t => t === 'purchasable venue type', 'OPEN: ResortManager reads resort objects hourly; no fix designed'],
  ['household home (player household)', t => t === 'household lives here' || t === 'household home', 'by rule, never cloudable (household exemption); the world files cannot list player homes, so 0 rows here'],
  ['time statue (future world)', t => t === 'time statue', 'fix built (kCloudedTimeStatue, §72) and counted as lifted when --time-statue is on'],
  ['urnstone', t => t === 'urnstone' || t === 'Urnstone', 'fix built (kCloudedBornUrns, §71.6), per-urn live check; counted as lifted (upper bound) when --urns is on'],
];
export const neverFamily = (ts: string[]): string => { for (const [f, m] of NEVER) if (ts.some(m)) return f; return 'other: ' + ts.join(' | '); };

export type Out = { world: string; lot: string; kind: string; venue: string; objects: number; occupied: string; bornToday: string; bornAll: string; todayReasons: string[]; allReasons: string[] };
export function joinRows(base: Row[], all: Row[]): Out[] {
  const am = new Map(all.map(r => [r.world + '|' + r.lot, r]));
  return base.map(b => {
    const a = am.get(b.world + '|' + b.lot) ?? b;
    const occ = b.reason_hooks === 'household lives here' || b.reason === 'household lives here';
    // today: the mark (hook classifier); rule reasons first, then its pins
    const todayR = b.reason_hooks || (b.would_born_hooks === 'yes' ? '' : b.reason);
    let allR = a.reason === 'unit partner refused' ? a.reason : a.reason_venues;
    const pins = (a.hook_pins || '').split(';').filter(Boolean);
    let allT: string[];
    if (occ) { // the stub lifts the occupied rules; every later rule and pin still counts
      allT = [...(a.kind === 'apartment' ? ['tomb room or apartment shell'] : []), ...pins];
      if (!+a.objects && !allT.length) allT = ['no objects'];
    } else if (allR === '' || allR.startsWith('pins: ')) allT = pins; else allT = [allR];
    if (!occ && allR.startsWith('pins: ') && !pins.length) allT = [];
    if (allR === 'unit partner refused') allT = [allR];
    // a --reader-proxy --desim scan: its proxy column is the last lever (rabbit hole hold, proxied readers, stub); it is built
    // without lever 2 unit pairing, so a lot the venue column already lifts drops its Gangway / Houseboat pins
    if (a.would_born_proxy) allT = a.would_born_proxy === 'yes' ? [] : tokens(a.reason_proxy).filter(t => a.would_born_venues !== 'yes' || (t !== 'Gangway' && t !== 'Houseboat'));
    return { world: b.world.replace('.world', ''), lot: b.lot, kind: b.kind, venue: b.venue, objects: +b.objects, occupied: occ ? 'NPC home' : a.reason === 'occupancy unknown' ? 'unknown' : 'none',
      bornToday: b.would_born_hooks || b.would_born, bornAll: allT.length ? 'n' : 'y', todayReasons: tokens(todayR), allReasons: allT };
  });
}

function selfCheck() {
  assert.deepEqual(tokens('pins: a,b'), ['a', 'b']); assert.deepEqual(tokens(''), []); assert.deepEqual(parseCsv('a,b\n1,"x,y"\n'), [{ a: '1', b: 'x,y' }]);
  const base: Row[] = [{ world: 'W.world', lot: '1', kind: 'residential', venue: '', objects: '3', would_born: 'no', reason: 'household lives here', would_born_hooks: 'no', reason_hooks: 'household lives here', hook_pins: '' }];
  assert.equal(joinRows(base, base.map(r => ({ ...r, hook_pins: '' })))[0].bornAll, 'y');            // stub lifts an NPC home with no pins
  assert.equal(joinRows(base, base.map(r => ({ ...r, hook_pins: 'rabbit hole' })))[0].bornAll, 'n'); // a pin still holds it
  const px = (y: string, r: string, v: string) => joinRows(base, base.map(b => ({ ...b, hook_pins: 'rabbit hole', would_born_proxy: y, reason_proxy: r, would_born_venues: v })))[0];
  assert.equal(px('yes', '', 'no').bornAll, 'y');                                   // the proxy column lifts a served pin
  assert.equal(px('no', 'pins: Gangway,Houseboat', 'yes').bornAll, 'y');            // lever 2 unit lifts the dock pins
  assert.deepEqual(px('no', 'pins: Gangway,Piano', 'yes').allReasons, ['Piano']);
  assert.equal(joinRows([], []).length, 0);
  assert.equal(neverFamily(['no objects']), 'empty lot (no objects)'); assert.equal(neverFamily(['community: venue type not in this record version']).startsWith('untagged'), true);
  assert.equal(neverFamily(['household lives here']).startsWith('household'), true); assert.equal(neverFamily(['Zzz']), 'other: Zzz'); assert.equal(neverFamily(['urnstone']), 'urnstone');
  assert.equal(famOf('rabbit hole')[2].startsWith('native'), true); assert.equal(famOf('Zzz')[2], NONE);
  console.log('clouded-holders-matrix self-check ok');
}

if (import.meta.main) {
  const { values: a } = parseArgs({ options: { 'self-check': { type: 'boolean' }, base: { type: 'string' }, levers: { type: 'string' }, csv: { type: 'string' }, md: { type: 'string' }, date: { type: 'string' } } });
  if (a['self-check']) { selfCheck(); process.exit(0); }
  // houseboats parked for the next RC (Rodney 12-08): scan rows the tool marked excluded leave every count and are listed once
  const isEx = (r: Row) => (r.reason || '').startsWith('excluded: houseboat');
  const baseAll = parseCsv(readFileSync(a.base!, 'utf8')), exRows = baseAll.filter(isEx);
  const rows = joinRows(baseAll.filter(r => !isEx(r)), parseCsv(readFileSync(a.levers!, 'utf8')));
  const esc = (s: string) => /[",]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s;
  const tag = (t: string) => { const [f, hk, own] = famOf(t); return `${t}=${f} [${hk}]`; };
  const lines = ['world,lot,lot_kind,venue,objects,occupied,born_today,born_all_levers,pin_reasons_today,pin_reasons_all_levers,hook_ids_today'];
  for (const r of rows) lines.push([r.world, r.lot, r.kind, r.venue, r.objects, r.occupied, r.bornToday, r.bornAll, r.todayReasons.join(' | '), r.allReasons.join(' | '),
    [...new Set(r.todayReasons.map(t => famOf(t)[1]).filter(h => h !== '-'))].join(';')].map(v => esc(String(v))).join(','));
  if (a.csv) writeFileSync(a.csv, lines.join('\n') + '\n');
  // ---- markdown
  const DATE = a.date ?? new Date().toISOString().slice(0, 10), worlds = [...new Set(rows.map(r => r.world))].sort(), md: string[] = [];
  md.push('# Clouded holder matrix, ' + DATE, '', 'One row per lot in the `--csv` file. Offline scan (`tools/clouded-world-scan.ts`, joined by `tools/clouded-holders-matrix.ts`) over the 14 installed worlds',
    '(Riverview is not installed). **born today** = the hook classifier mark (gap E), no lever flags. **born with all levers** = `--world-types` (lever 3) + venue lift',
    '(lever 1) + the de-sim stub (gap F) lifting the occupied-home rules + `--ownables` (kCloudedOwnables, docs/370 §50) + `--lever3b --desim --apartments --reader-proxy` + `--tombs --festivals` (docs/370 §59; adventure keys are not visible offline, §59.4/§59.5 upper bound). Pins that no lever touches still hold. [inferred] offline: pins come from class lists and the hook table, not from a game run;',
    'the world files list NPC households only, so every occupied lot is an NPC home; household lots of a player save stay held by rule.', '',
    ...(exRows.length ? [`**excluded: houseboat (next RC)**: ${exRows.length} lots (${[...new Set(exRows.map(r => r.world.replace('.world', '')))].map(w => w + ' ' + exRows.filter(r => r.world.replace('.world', '') === w).length).join(', ')}), parked by decision 12-08, not holders and not misses; scan them with --houseboats for the next RC.`, ''] : []), '## Per-world totals', '', '| world | lots | born today | born all levers | still held | NPC homes | held by pins |', '|---|---:|---:|---:|---:|---:|---:|');
  let tl = 0, tb = 0, ta = 0;
  for (const w of worlds) { const rs = rows.filter(r => r.world === w), bt = rs.filter(r => r.bornToday === 'yes').length, ba = rs.filter(r => r.bornAll === 'y').length;
    tl += rs.length; tb += bt; ta += ba; md.push(`| ${w} | ${rs.length} | ${bt} | ${ba} | ${rs.length - ba} | ${rs.filter(r => r.occupied === 'NPC home').length} | ${rs.filter(r => r.allReasons.some(t => !FAMILY[t])).length} |`); }
  md.push(`| **total** | ${tl} | ${tb} | ${ta} | ${tl - ta} | ${rows.filter(r => r.occupied === 'NPC home').length} | |`, '', 'Born today counts only `yes`; `venue?` (venue purchasable flag unknown) lots are not counted as born.', '');
  const rank = (get: (r: Out) => string[], title: string) => {
    const m = new Map<string, { lots: number; sole: number; per: Map<string, number>; own: string; fam: string; hk: string }>();
    for (const r of rows) { const ts = [...new Set(get(r))]; for (const t of ts) { const [fam, hk, own] = famOf(t), key = fam; const v = m.get(key) ?? { lots: 0, sole: 0, per: new Map(), own, fam, hk }; v.lots++; if (ts.length === 1) v.sole++; v.per.set(r.world, (v.per.get(r.world) ?? 0) + 1); m.set(key, v); } }
    md.push(title, '', '| # | holder family | hook | lots held | sole holder | owner | per world |', '|--:|---|---|--:|--:|---|---|');
    [...m.values()].sort((x, y) => y.lots - x.lots).forEach((v, i) => md.push(`| ${i + 1} | ${v.fam} | ${v.hk} | ${v.lots} | ${v.sole} | ${v.own.startsWith(NONE) ? '**NO OWNER** ' + v.own.slice(NONE.length).trim() : v.own} | ${[...v.per].sort((x, y) => y[1] - x[1]).map(([w, n]) => `${w} ${n}`).join(', ')} |`));
    md.push('');
    return m;
  };
  rank(r => r.todayReasons, '## Holder family ranking, today (the mark names only the first failing rule per lot, so occupied homes hide their pins; a lot counts once per family it carries; "sole holder" = the only family on that lot, so lifting it frees the lot)');
  const after = rank(r => r.allReasons, '## Holder family ranking, after all levers (what is still held; the target list)');
  const noOwner = [...after.values()].filter(v => v.own.startsWith(NONE)), planned = [...after.values()].filter(v => v.own.includes('planned'));
  const nv = rows.filter(r => r.bornAll === 'n'), nf = new Map<string, { lots: number; per: Map<string, number> }>();
  for (const r of nv) { const f = neverFamily(r.allReasons), v = nf.get(f) ?? { lots: 0, per: new Map() }; v.lots++; v.per.set(r.world, (v.per.get(r.world) ?? 0) + 1); nf.set(f, v); }
  md.push('## Never, even with all levers (' + nv.length + ' lots) by reason family', '', '| family | lots | per world | fix |', '|---|--:|---|---|',
    ...[...nf].sort((x, y) => y[1].lots - x[1].lots).map(([f, v]) => `| ${f} | ${v.lots} | ${[...v.per].sort((x, y) => y[1] - x[1]).map(([w, n]) => w + ' ' + n).join(', ')} | ${NEVER.find(n => n[0] === f)?.[2] ?? 'OPEN: no fix known'} |`), '');
  md.push('## Families with no owner yet (after all levers)', '', ...noOwner.sort((x, y) => y.lots - x.lots).map(v => `- **${v.fam}** (${v.hk}): ${v.lots} lots, ${v.sole} sole${v.own.length > NONE.length ? ' ' + v.own.slice(NONE.length).trim() : ''}`), '',
    '## Planned owners (not built)', '', ...planned.map(v => `- ${v.fam}: ${v.lots} lots, ${v.sole} sole, ${v.own}`), '',
    '## Rules and caveats', '', '- Household lots of a player save are never cloudable by rule; the world files cannot show them, so they are absent here.',
    '- Hook ids are mapped from the pin names (H7 = rabbit hole / role giver / urnstone / vehicle / houseboat, H6 = spawner, H8 = future-world and tomb markers, H3 = replay-list pin classes) [inferred].',
    '- Lever 2 unit rule is offline: a dock and its houseboat lot are born only whole; pairs are capped by count, not decoded (scan tool shortcut).',
    '- With a `--reader-proxy --desim` levers scan, born all levers = its proxy column (rabbit hole hold, proxied readers, de-sim stub) plus the lever 2 unit lift from the venue column.');
  if (a.md) writeFileSync(a.md, md.join('\n') + '\n');
  console.log(`rows ${rows.length}, born today ${tb}, born all levers ${ta}`);
}
