// Which pet idle picks have a clip (docs/891 §7): reads the `petidle pick:` lines petidletrace writes to ts3native.log and looks
// up, per (species/age, idle, version), the CLIP keys the game's resolver tries (docs/388 §2 Q4, ledger §714), in the installed
// packages' indexes only (no resource is read, nothing EA is written or copied).
//   node tools/pet-idle-clips.ts [--log <ts3native.log | folder of saved logs>]... [--game <The Sims 3 folder>] [--mods <Mods folder>] [--all]
//   node tools/pet-idle-clips.ts --self-check
// Defaults: --log $TS3_BIN/ts3native.log, --game $TS3_BIN/../..; --log may repeat or name a folder (every *.log in it: the game
// overwrites ts3native.log at each launch, so sessions are copied away first); --mods adds every .package under it.
// Resolver order [verified for 0x7F8AC0 in docs/388]: the pet's (age, species) variant, then the adult variant of the species, each
// first in the version's group, then in group 0. Variant key = FNV64(name) with the top bit cleared, top byte XOR the mask, top bit
// set [verified on the EP5 breathe keys]. Group from the version [verified: BaseGame 0, EP5 0x48000000; inferred for other packs:
// the version's bit number times 8 in the top byte]. Output: one row per pick, MISSING when no tried key exists.
import { closeSync, existsSync, openSync, readFileSync, readSync, readdirSync, statSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';

export const CLIP = 0x6b20c4f3;
// (species, age) -> variant mask (top byte of the breathe clip keys in EP5: ac F4 cc F7 ad F1 cd F0 al F3 ah E9 ch E8 vs base 0x79)
const MASK: Record<string, number> = { 'Cat/Adult': 0x0d, 'Cat/Child': 0x0e, 'Dog/Adult': 0x08, 'Dog/Child': 0x09, 'LittleDog/Adult': 0x0a,
  'LittleDog/Child': 0x09, 'Horse/Adult': 0x10, 'Horse/Child': 0x11 };
export const mask = (species: string, age: string): number | null => MASK[`${species}/${age === 'Elder' ? 'Adult' : age}`] ?? null;

export function fnv64(text: string): bigint {
  let h = 0xcbf29ce484222325n;
  for (const b of Buffer.from(text.toLowerCase(), 'latin1')) { h = (h * 0x100000001b3n) & 0xffffffffffffffffn; h ^= BigInt(b); }
  return h;
}
// The machine holds the species clip name (ac_idle_stand_lookLeft_x, run 2026-12-08), but the clip is keyed by the a_ name plus the
// mask: ac_/cc_/ad_/cd_/al_/ah_/ch_ -> a_ [inferred: those keys exist, the ac_ names' own hashes do not]
export const baseName = (name: string): string => name.replace(/^(ac|cc|ad|cd|al|ah|ch)_/i, 'a_');
export const variantKey = (name: string, m: number): bigint => {
  const base = fnv64(baseName(name)) & 0x7fffffffffffffffn;
  return (base ^ (BigInt(m) << 56n)) | (1n << 63n);
};
// ProductVersion value -> CLIP group; null when it is not a single product (a name hash, 0)
export const groupOf = (pv: number): number | null => {
  if (pv === 0 || (pv & (pv - 1)) !== 0 || pv > 0x80000000) return null;
  return ((31 - Math.clz32(pv)) * 8) * 0x1000000 >>> 0;
};
export type Pick = { species: string; age: string; idle: string; pv: number; bad: boolean; n: number };
export const PICK_RE = /^petidle pick: t=\S+ sim=\S+ \S+ .*? ([A-Za-z]+)\/([A-Za-z]+) (\S+) pv=(\d+) hash=([0-9A-F]{8})/;
export function parsePicks(log: string): Pick[] {
  const m = new Map<string, Pick>();
  for (const line of log.split(/\r?\n/)) {
    const r = PICK_RE.exec(line.replace(/^ts3fixes: /, ''));  // ts3native.log lines carry the mod's prefix
    if (!r) continue;
    const k = `${r[1]}/${r[2]} ${r[3]} ${r[4]}`;
    const p = m.get(k) ?? { species: r[1], age: r[2], idle: r[3], pv: Number(r[4]), bad: / BAD$/.test(line), n: 0 };
    p.n++;
    m.set(k, p);
  }
  return [...m.values()];
}
// the keys the resolver tries for a pick, in order
export function tries(p: Pick): { key: bigint; group: number; what: string }[] {
  const out: { key: bigint; group: number; what: string }[] = [], g = groupOf(p.pv);
  const ms = [mask(p.species, p.age), mask(p.species, 'Adult')].filter((x, i, a): x is number => x !== null && a.indexOf(x) === i);
  for (const groupTry of g === null || g === 0 ? [0] : [g, 0])
    for (const mk of ms) out.push({ key: variantKey(p.idle, mk), group: groupTry, what: `mask ${mk.toString(16)} group ${groupTry.toString(16)}` });
  return out;
}

// CLIP keys of one package from its index only (a FullBuild package is GBs: only the header and the index are read)
export function clipKeys(file: string, into: Map<string, string>) {
  const fd = openSync(file, 'r');
  try {
    const head = Buffer.alloc(96);
    readSync(fd, head, 0, 96, 0);
    if (head.toString('latin1', 0, 4) !== 'DBPF') return;
    const count = head.readUInt32LE(36), size = head.readUInt32LE(44), at = head.readUInt32LE(64);
    const ix = Buffer.alloc(size);
    readSync(fd, ix, 0, size, at);
    let p = 0;
    const flags = ix.readUInt32LE(p); p += 4;
    const cType = flags & 1 ? ix.readUInt32LE((p += 4) - 4) : 0, cGroup = flags & 2 ? ix.readUInt32LE((p += 4) - 4) : 0, cHi = flags & 4 ? ix.readUInt32LE((p += 4) - 4) : 0;
    for (let i = 0; i < count; i++) {
      const type = flags & 1 ? cType : ix.readUInt32LE((p += 4) - 4), group = flags & 2 ? cGroup : ix.readUInt32LE((p += 4) - 4);
      const hi = flags & 4 ? cHi : ix.readUInt32LE((p += 4) - 4), lo = ix.readUInt32LE(p);
      p += 20;
      if (type === CLIP) into.set(`${group.toString(16)}:${((BigInt(hi) << 32n) | BigInt(lo)).toString(16)}`, file);
    }
  } finally { closeSync(fd); }
}
const packagesUnder = (dir: string): string[] => !existsSync(dir) ? [] : readdirSync(dir, { recursive: true }).map(String)
  .filter(f => f.toLowerCase().endsWith('.package')).map(f => join(dir, f)).filter(f => statSync(f).isFile());

if (import.meta.main) {
  const { values } = parseArgs({ options: { log: { type: 'string', multiple: true }, game: { type: 'string' }, mods: { type: 'string' }, all: { type: 'boolean' }, 'self-check': { type: 'boolean' } } });
  if (values['self-check']) {
    const assert = (await import('node:assert')).strict;
    // docs/388 C2: a_idle_stand_breathe_x -> 0x79530DBEC5994AD9; cat adult F4.., cat child F7.., horse child E8..
    assert.equal(fnv64('a_idle_stand_breathe_x') & 0x7fffffffffffffffn, 0x79530dbec5994ad9n);
    assert.equal(variantKey('a_idle_stand_breathe_x', 0x0d), 0xf4530dbec5994ad9n);
    assert.equal(variantKey('a_idle_stand_breathe_x', 0x0e) >> 56n, 0xf7n);
    assert.equal(variantKey('a_idle_stand_breathe_x', 0x11) >> 56n, 0xe8n);
    // docs/388 §4: the cat key of a_idle_neutral_loop_1 is B07F317DED703364
    assert.equal(variantKey('a_idle_neutral_loop_1', 0x0d), 0xb07f317ded703364n);
    // real trace line idles (run 2026-12-08): the ac_ name resolves to the a_ name's cat key in EP5 (found in FullBuild0_p10)
    assert.equal(variantKey('ac_idle_stand_lookLeft_x', 0x0d), 0xc12ee95ff4551796n);
    assert.equal(variantKey('ac_idle_stand_listen_loop2_x', 0x0d), 0xa2d156b9ba0f0574n);
    assert.equal(baseName('cd_idle_x'), 'a_idle_x'); assert.equal(baseName('a_idle_x'), 'a_idle_x'); assert.equal(baseName('acx_idle'), 'acx_idle');
    assert.equal(groupOf(512), 0x48000000); assert.equal(groupOf(1), 0); assert.equal(groupOf(0), null); assert.equal(groupOf(2532820111), null); assert.equal(groupOf(513), null, 'two products (EP5 and the base game)');
    assert.equal(mask('Cat', 'Elder'), 0x0d); assert.equal(mask('Human', 'Adult'), null);
    // the line petidletrace writes (PetIdleTrace.cs format)
    const real = 'petidle pick: t=20:21:01.798Z sim=Monday 7.000 Kr?tki Ogon Malec Cat/Adult ac_idle_stand_lookLeft_x pv=512 hash=10CE6D15 lod=high jazz=- posture=PetStandingPosture int=-';
    assert.deepEqual(parsePicks(real), [{ species: 'Cat', age: 'Adult', idle: 'ac_idle_stand_lookLeft_x', pv: 512, bad: false, n: 1 }]);
    assert.equal(parsePicks('ts3fixes: ' + real).length, 1, 'the ts3native.log form, with the mod prefix');
    assert.equal(parsePicks('ts3fixes: petidle default: t=20:20:56.712Z sim=Monday 7.000 Kr?tki Ogon Malec name=85DBCB44 pv=2532820111 from=Idle posture=PetStandingPosture int=-').length, 0, 'default lines are not picks');
    const line = 'petidle pick: t=19:42:01.123Z sim=Monday 7.957 Krótki Ogon Malec Cat/Adult ac_idle_stand_perkUpHappy_x pv=1 hash=A72E7658 lod=high jazz=- posture=PetStandingPosture int=- BAD';
    const ps = parsePicks(`${line}\n${line}\npetidle default: t=1 sim=x y name=85DBCB44 pv=1 from=Idle\n`);
    assert.deepEqual(ps, [{ species: 'Cat', age: 'Adult', idle: 'ac_idle_stand_perkUpHappy_x', pv: 1, bad: true, n: 2 }]);
    const t = tries({ species: 'Cat', age: 'Child', idle: 'a_x', pv: 512, bad: false, n: 1 });
    assert.deepEqual(t.map(x => x.what), ['mask e group 48000000', 'mask d group 48000000', 'mask e group 0', 'mask d group 0']);
    assert.deepEqual(tries({ species: 'Cat', age: 'Adult', idle: 'a_x', pv: 1, bad: false, n: 1 }).map(x => x.what), ['mask d group 0']);
    console.log('pet-idle-clips self-check ok');
    process.exit(0);
  }
  const bin = process.env.TS3_BIN ?? '';
  const logs = (values.log ?? [join(bin, 'ts3native.log')]).flatMap(l => statSync(l).isDirectory() ? readdirSync(l).filter(f => f.endsWith('.log')).map(f => join(l, f)) : [l]);
  const logFile = logs.length === 1 ? logs[0] : `${logs.length} logs`, game = values.game ?? resolve(bin, '..', '..');
  const picks = parsePicks(logs.map(l => readFileSync(l, 'latin1')).join('\n'));
  if (!picks.length) { console.log(`no "petidle pick:" lines in ${logFile} (load with kPetIdleTrace True: build-fixes.ts --on kPetIdleTrace)`); process.exit(1); }
  const keys = new Map<string, string>();
  const pkgs = [...readdirSync(game).filter(d => d === 'GameData' || /^(EP|SP)\d+$/i.test(d)).flatMap(d => packagesUnder(join(game, d, 'GameData', 'Shared', 'Packages'))),
    ...packagesUnder(join(game, 'GameData', 'Shared', 'Packages')), ...(values.mods ? packagesUnder(values.mods) : [])].filter((f, i, a) => a.indexOf(f) === i);
  for (const f of pkgs) { try { clipKeys(f, keys); } catch (e) { console.log(`skipped ${f}: ${e}`); } }
  console.log(`${picks.length} distinct picks from ${logFile}; ${keys.size} CLIP keys in ${pkgs.length} packages`);
  let missing = 0;
  for (const p of picks.sort((a, b) => b.n - a.n)) {
    const hit = tries(p).find(t => keys.has(`${t.group.toString(16)}:${t.key.toString(16)}`));
    if (!hit) missing++;
    if (!hit || p.bad || values.all)
      console.log(`${hit ? 'ok     ' : 'MISSING'} ${p.species}/${p.age} ${p.idle} pv=${p.pv} x${p.n}${p.bad ? ' BAD' : ''}: ${hit ? `${hit.what} in ${keys.get(`${hit.group.toString(16)}:${hit.key.toString(16)}`)!.split('/').slice(-3).join('/')}` : tries(p).map(t => t.key.toString(16).toUpperCase()).join(' ')}`);
  }
  console.log(`${missing} of ${picks.length} picks have no clip the resolver finds`);
}
// mutant: ["elder has no mask","age === 'Elder' ? 'Adult' : age","age"]
// mutant: ["species name not mapped","name.replace(/^(ac|cc|ad|cd|al|ah|ch)_/i, 'a_')","name"]
// mutant: ["two products read as one","(pv & (pv - 1)) !== 0 ||",""]
// mutant: ["default lines counted as picks","if (!r) continue;","if (!r) { if (/petidle default/.test(line)) m.set(line, { species: '', age: '', idle: '', pv: 0, bad: false, n: 1 }); continue; }"]
// mutant: ["no adult fallback","[mask(p.species, p.age), mask(p.species, 'Adult')]","[mask(p.species, p.age)]"]
