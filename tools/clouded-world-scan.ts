// Offline clouded-load scan of installed worlds (docs/370 §40): per lot of every .world file, its kind, its object classes,
// whether the current cloudedborn mark rules would let it be born, and which classes on would-born lots no rule covers yet
// (not seen in a clouded run log, not a pin, not architecture or a replayed pin). Read only; no game run.
//
//   node tools/clouded-world-scan.ts [--game <TS3 install dir>] [--decomp <decompiled script dir>] [--seen <class list>]
//        [--out docs/data/clouded-world-scan-1205.csv] [--worlds a.world,b.world] [--houseboats]   (lever 2 units, docs/370 §44)
//        [--world-types]   (lever 3 rules, docs/370 §45)
//        [--lever3b] (implies --world-types: descendant pick served, cause-effect spawners lifted at a clean world state, §46)
//        [--desim]   (kCloudedDesimStub: NPC homes no longer refused for their household, §42)
//        [--apartments]   (needs --desim: apartment lots lose rule 16 and the apartment pins, docs/370 §48)
//        [--ownables]   (kCloudedOwnables: Vehicle / BikeRack / Crib replayed at page-in, docs/370 §50)
//        [--tombs] [--festivals]   (kCloudedTombs / kCloudedFestivals: tomb and festival pins lifted, docs/370 §70)
//        [--reader-proxy]   (kCloudedReaderProxy: served reader pins no longer hold the lot, docs/370 §52)
//        [--calib-rules]   (pin rules of the build that recorded the marks fixture: EP-B statics still pins; for the calibration csv)
//        [--future-replays] [--spawners] [--small-replays]   (kCloudedFutureReplays / kCloudedSpawners / kCloudedSmallReplays, docs/370 §63)
//        [--household-plan]   (kCloudedHouseholdPlan: NPC home cars no longer pin, docs/376 GC-12)
//        [--urns]   (kCloudedBornUrns: urn pin lifted, upper bound, docs/370 §71.6)  [--time-statue]   (kCloudedTimeStatue, §72)
//        [--time-portal]   (kCloudedTimePortal: world-file time portals replayed at page-in, docs/370 §77)
//        [--behaviour <csv>]   (GC-6, docs/376 §11.5: tools/clouded-asm-behaviour.ts csv; adds beh_buckets + beh_unscanned per lot, uncovered classes only)
//   node tools/clouded-world-scan.ts --self-check        synthetic fixtures, no game data
//
// Formats [verified on file 2026-12-05, Sunset Valley + 13 other worlds; Atlas docs/063 for the object list]:
//   object list 0x4D1A5589 (instance = lot id): u32 20, u32 1, u32 0x02DC343F, u32 K, K x 12 B, u32 M, M x (u32, u32 c,
//     c x 12 B), lot block 32 B (+28: u32 section length), u32 count, then records: u64 id, u32 10, u32 n, n x u32 component
//     hash, 3 x u16 key-table index. The first index starts the object's key block in the lot's key table.
//   key table 0x05ED1226 group 0xF0B54D (same instance): u8 3, u16, u32 count, count x (u32 type, u32 group, u64 instance,
//     u16). An object's block runs from its first index to the next larger first index in the list; its OBJK 0x02DC343F (or
//     OBJD 0x319E4F1D, same instance) names the product, whose OBJK holds the "scriptClass" string.
//   lot record 0xD063545B: u32 at length - 16 = lot type (0 residential, 1 community) [verified: 42 HouseName lots read 0,
//     14 named venues read 1, Sunset Valley]. Record versions 32 .. 69 (see lotType): the sub type (venue) follows the type from
//     version 38 on; version 32 (Sunset Valley) has none, so its community lots without a pin read "venue?".
//   script stream 0x06B981ED (Atlas lot-census parseStream layout): Household records, u64 mLotId at record offset 13
//     [verified: 38 of 45 Sunset Valley households hit a lot id, 7 read 0 (no home)]. Occupied = a household's mLotId.
// Mark rules applied (CloudedCore.Decide + CldPinOf + PinLifted, docs/370 §27/§30/§31, new game, kCloudedVacant on,
// mark after EA's world-start steps): occupied home, future world, pins (rabbit hole, IUrnstone, IRoleGiver, unknown
// assembly, pin classes by base walk; Counter/Bed/TV/ParkingSpace/MooringPost lifted, ObjectSpawner lifted off vacation and
// future worlds, IHasWorldBuilderData lifted when the world holds a WorldBuilderDataObject), no objects. Sims on the lot,
// refs, camera and household rules need a live game: at a new game they hit the occupied homes (docs/370 §12.4) [inferred].
import assert from 'node:assert/strict';
import { closeSync, existsSync, openSync, readdirSync, readFileSync, readSync, statSync, writeFileSync } from 'node:fs';
import { basename, join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { readIndex, refpack, type Entry } from './extract-assemblies.ts';
import { fnv64 } from './dbpf.ts';
import { parseCsv as parseBehaviour, type Beh } from './clouded-asm-behaviour.ts';

const ROOT = resolve(import.meta.dirname, '..');
const T_OBJLIST = 0x4d1a5589, T_REFS = 0x05ed1226, G_REFS = 0xf0b54d, T_LOT = 0xd063545b, T_OBJS = 0x06b981ed;
const T_OBJK = 0x02dc343f, T_OBJD = 0x319e4f1d;

// ---- DBPF --------------------------------------------------------------------------------------------------------
// index of a package without reading its body (game packages are 0.1-1.8 GB)
export function packageIndex(path: string): { fd: number; e: Entry[] } {
  const fd = openSync(path, 'r'), h = Buffer.alloc(96);
  readSync(fd, h, 0, 96, 0);
  const off = h.readUInt32LE(64), size = h.readUInt32LE(44), ib = Buffer.alloc(size);
  readSync(fd, ib, 0, size, off);
  const fake = Buffer.concat([h, ib]);
  fake.writeUInt32LE(96, 64);
  return { fd, e: readIndex(fake) };
}
export const unpack = (raw: Buffer, e: Entry) => e.compressed === 0xffff ? refpack(raw) : raw;

export function scriptClassOf(objk: Buffer): string | null {
  const m = /scriptClass[\s\S]{1,8}?(Sims3\.[A-Za-z0-9_.+]+)/.exec(objk.toString('latin1'));
  return m ? m[1] : null;
}

// Purchasable venue types (RealEstateData.IsPurchasableType reads the "RealEstate" XmlDbData table, not found by name or
// by a <Venues> scan of every installed _XML resource). Taken from the in-game mark instead [verified, 2026-12-05]: of 253
// lots the clouded runs refused (SV/BP/IP), the 46 refused as "purchasable venue type" decode to these sub types, and the 207
// others never to one of them. Types in neither set read "venue?" (unknown until a mark line names them).
export const PURCHASABLE = new Set(['kArtGallery', 'kBeach', 'kBigPark', 'kEP10_Resort', 'kEP3_CocktailLoungeAsian', 'kEP3_CocktailLoungeCelebrity',
  'kEP3_CocktailLoungeVampire', 'kEP3_DanceClubLiveMusic', 'kEP3_DanceClubPool', 'kEP3_DanceClubRave', 'kEP3_DiveBarCriminal', 'kEP3_DiveBarIrish',
  'kEP3_DiveBarSports', 'kFishingSpot', 'kGraveyard', 'kGym', 'kLibrary', 'kPool']);
export const NOT_PURCHASABLE = new Set(['kCommercialUndefined', 'kEP10_Port', 'kHospital', 'kMisc_NoVisitors', 'kMisc_Visitors', 'kRestaurant', 'kSmallPark']);
// enum member names in declaration order (decompiled SimIFace)
function enumNames(decomp: string, name: string): string[] {
  const src = readFileSync(join(decomp, 'SimIFace/Sims3.SimIFace', name + '.cs'), 'utf8');
  return (/\{([^}]*)\}/.exec(src)?.[1] ?? '').split(',').map(s => s.trim()).filter(Boolean);
}

// lot type (0 residential, 1 community) right after the record's last string; from version 38 on the sub type follows
// (CommercialLotSubType / ResidentialLotSubType) [verified 2026-12-05: 38/39 sub values name the lots sensibly, e.g. Egypt tombs 26/27, Twinbrook
// fishing spots 12; SWE7 dormitory / fraternity / sorority 70-72; version 32 (Sunset Valley) has no sub field: the 28 community lots read type 1 and a
// zero word, and the purchasable ones cannot be told apart by any field]. Found by the last length-prefixed UTF-16 string (any printable character, not
// only ASCII: "rue de la Riviere" with an accent broke it), since the fields before it change with the record version (32 .. 69).
// Stub records (no strings at all: v45 / v56 / v57, 127 B) keep the same trailer, so the type sits 29 bytes before the end [verified: the stub
// words read 1 + sub 12 / 70 / 71 / 72 where the named records of the same worlds read the same shape]. A type word above 1 or a sub word above 255 is
// refused (a chance string match). null = not decodable (fails closed).
export function lotType(b: Buffer): { type: number; sub: number } | null {
  const ver = b.readUInt16LE(0), subOn = ver >= 38, ok = (p: number) => p + 8 <= b.length && b.readUInt32LE(p) <= 1 && (!subOn || b.readUInt32LE(p + 4) < 256);
  const at = (p: number) => ({ type: b.readUInt32LE(p), sub: subOn ? b.readUInt32LE(p + 4) : -1 });
  for (let p = b.length - 8; p > b.length - 120 && p > 30; p--)
    for (let n = 3; n < 80; n++) {
      const s = p - 2 * n - 4; if (s < 0) break;
      if (b.readUInt32LE(s) === n && /^[^\u0000-\u001f]+$/.test(b.toString('utf16le', s + 4, p)) && ok(p)) return at(p);
    }
  if (ver >= 43 && b.length > 60 && b.length < 140 && ok(b.length - 29)) return at(b.length - 29);
  // v35 stub (Egypt, 119 B, no strings): the trailer is the v38 named layout, type 21 bytes before the end, no sub word [inferred: one lot, its trailer matches
  // the v38 records of the same world byte for byte]
  return ver === 35 && b.length === 119 && ok(b.length - 21) ? at(b.length - 21) : null;
}

// World.IsHouseboatLot flag: byte 6 from the end of a lot record of version 69+ (EP10) [verified: 10 of 119 Isla Paradiso lots read 1, the 10 lots
// the game refused as 'houseboat'; 0 of 65 Oasis Landing and no lot of the 12 older record versions in the other worlds]
export function isHouseboatLot(b: Buffer): boolean { return b.length > 40 && b.readUInt16LE(0) >= 69 && b[b.length - 6] === 1; }

// product instance -> script class, from every OBJK of the install (later packages win: EP / SP after base, delta after full)
// ccDirs (--cc-dir): extra folders whose every .package is read after the install (Mods\Packages\<set>); CC_OVERRIDES lists the
// instances whose class a mod package changed (a rabbit-hole rug replacing an EA rabbit hole shows here).
// --wb-known: a save's .nhd holds no WorldBuilderDataObject when the world file does (CAW worlds); the live game loads both
export const WBFORCE = { on: false };
export const CC_OVERRIDES: { inst: bigint; from: string; to: string; file: string }[] = [];
// products whose OBJK has no scriptClass (component list without a script component: rocks, kelp, planters, signs): plain native
// objects with no script proxy, read by the same lot stream reader as any object (docs/370 §41.1 Gap D, §104 point 2, §151)
export const NOSCRIPT_OBJK = new Set<bigint>();
// no "scriptClass" key at all (a class outside Sims3.* that scriptClassOf does not name is not script-less); a class read from any package
// wins, as before (the map keeps its earlier behaviour for the other tools)
export const objkScriptless = (objk: Buffer) => !objk.toString('latin1').includes('scriptClass');
const noteObjk = (map: Map<bigint, string>, inst: bigint, objk: Buffer): string | null => {
  const c = scriptClassOf(objk);
  if (c) { map.set(inst, c); NOSCRIPT_OBJK.delete(inst); } else if (objkScriptless(objk) && !map.has(inst)) NOSCRIPT_OBJK.add(inst);
  return c;
};
export function productClasses(game: string, ccDirs: string[] = []): Map<bigint, string> {
  const dirs = [join(game, 'GameData/Shared/Packages')];
  for (const d of readdirSync(game)) if (/^(EP|SP)\d+$/.test(d)) dirs.push(join(game, d, 'GameData/Shared/Packages'));
  const map = new Map<bigint, string>();
  for (const dir of dirs) {
    if (!existsSync(dir)) continue;
    const files = readdirSync(dir).filter(f => /^(FullBuild|DeltaBuild)/i.test(f) && f.endsWith('.package')).sort((a, b) => (a.startsWith('Delta') ? 1 : 0) - (b.startsWith('Delta') ? 1 : 0));
    for (const f of files) {
      const { fd, e } = packageIndex(join(dir, f));
      for (const x of e) if (x.type === T_OBJK) {
        const raw = Buffer.alloc(x.fileSize); readSync(fd, raw, 0, x.fileSize, x.offset);
        noteObjk(map, x.inst, unpack(raw, x));
      }
      closeSync(fd);
    }
  }
  for (const dir of ccDirs) for (const f of readdirSync(dir).filter(f => f.endsWith('.package'))) {
    const { fd, e } = packageIndex(join(dir, f));
    for (const x of e) if (x.type === T_OBJK) {
      const raw = Buffer.alloc(x.fileSize); readSync(fd, raw, 0, x.fileSize, x.offset);
      const before = map.get(x.inst), c = noteObjk(map, x.inst, unpack(raw, x));
      if (c && before !== c) CC_OVERRIDES.push({ inst: x.inst, from: before ?? '(new)', to: c, file: f });
    }
    closeSync(fd);
  }
  return map;
}

// ---- object list + key table -------------------------------------------------------------------------------------
export function objectKeyStarts(b: Buffer): number[] {
  if (b.readUInt32LE(0) !== 20 || b.readUInt32LE(8) !== T_OBJK) throw new Error('object list: header not version 20 / OBJK');
  let p = 16 + b.readUInt32LE(12) * 12;
  const M = b.readUInt32LE(p); p += 4;
  for (let m = 0; m < M; m++) p += 8 + b.readUInt32LE(p + 4) * 12;
  const sectionEnd = p + 32 + b.readUInt32LE(p + 28); p += 32;
  const count = b.readUInt32LE(p);
  // record heads: id != 0, u32 10, n 1..40 distinct hashes > 0xffff (a chance match inside a record fails the count check)
  const starts: number[] = [];
  for (let q = p + 4; q + 20 <= sectionEnd && starts.length < count; q++) {
    if (b.readUInt32LE(q + 8) !== 10 || b.readBigUInt64LE(q) === 0n) continue;
    const n = b.readUInt32LE(q + 12);
    if (n < 1 || n > 40 || q + 16 + 4 * n + 6 > sectionEnd) continue;
    const hs = Array.from({ length: n }, (_, i) => b.readUInt32LE(q + 16 + 4 * i));
    if (!hs.every(h => h > 0xffff) || new Set(hs).size !== n) continue;
    starts.push(b.readUInt16LE(q + 16 + 4 * n));
    q += 15 + 4 * n;
  }
  if (starts.length !== count) throw new Error(`object list: ${starts.length} record heads for a count of ${count}`);
  return starts;
}

// version 3: u8 3, u16, u32 count at 3, entries from 7; version 2 (SWE7 test world): u8 2, u8, u32 count at 2, entries from 6; same 18-byte entry
// [verified 2026-12-05: SWE7UniversityTest, 11 lot key tables, count x 18 + 6 + 4 trailing bytes = length]
export function keyTable(b: Buffer): { type: number; inst: bigint }[] {
  if (b[0] !== 3 && b[0] !== 2) throw new Error(`key table: version ${b[0]} not decoded`);
  const at = b[0] === 3 ? 3 : 2, base = at + 4, n = b.readUInt32LE(at);
  if (base + n * 18 > b.length) throw new Error(`key table: ${n} entries do not fit ${b.length} bytes`);
  return Array.from({ length: n }, (_, i) => ({ type: b.readUInt32LE(base + i * 18), inst: b.readBigUInt64LE(base + i * 18 + 8) }));
}

// script class per object (null = no product key in its block, e.g. a bare decor piece)
export function objectClasses(list: Buffer, refs: Buffer, product: Map<bigint, string>): (string | null)[] {
  const starts = objectKeyStarts(list), keys = keyTable(refs);
  const sorted = [...new Set(starts)].sort((a, b) => a - b);
  return starts.map(s => {
    const end = sorted.find(x => x > s) ?? keys.length;
    let cls: string | null = null;
    for (let i = s; i < end && i < keys.length; i++)
      if (keys[i].type === T_OBJK || keys[i].type === T_OBJD) { cls = product.get(keys[i].inst) ?? cls ?? `?product ${keys[i].inst.toString(16)}`; if (keys[i].type === T_OBJK) break; }
    return cls;
  });
}

// every product class in an object's key block (a block can hold several products: a mooring post's block also names the Gangway
// [verified: IP dock lots, block of MooringPostWater holds a second OBJD]); the primary class is objectClasses()'s
export function blockClasses(list: Buffer, refs: Buffer, product: Map<bigint, string>): string[][] {
  const starts = objectKeyStarts(list), keys = keyTable(refs), sorted = [...new Set(starts)].sort((a, b) => a - b);
  return starts.map(s => {
    const end = sorted.find(x => x > s) ?? keys.length, out = new Set<string>();
    for (let i = s; i < end && i < keys.length; i++) if (keys[i].type === T_OBJK || keys[i].type === T_OBJD) { const c = product.get(keys[i].inst); if (c) out.add(c); }
    return [...out];
  });
}

// ---- class hierarchy (decompiled script sources: one file per type, ILSpy lists every interface) -------------------
export type ClassInfo = { full: string; asm: string; base: string | null; ifaces: string[]; hook: boolean; path?: string; h3: boolean; h4: boolean; h5: boolean };
const HOOK = /PostWorldLoadFixup|OnWorldLoadFinished|PostWorldInit|OnPostWorldLoad|WorldLoadFixup|PostLoadFixup|OnStartupApp/;
export function parseClassFile(src: string, asm: string): ClassInfo | null {
  const ns = /^namespace ([\w.]+);/m.exec(src)?.[1] ?? '';
  const m = /^(?:public |internal )?(?:abstract |sealed |static )*(?:partial )?class (\w+)(?:<[^>]*>)?(?: : ([^\r\n{]+))?/m.exec(src);
  if (!m) return null;
  const list = (m[2] ?? '').split(',').map(s => s.trim().replace(/<.*$/, '').split('.').pop()!).filter(Boolean);
  const base = list.length && !/^I[A-Z]/.test(list[0]) ? list[0] : null;
  return { full: ns ? `${ns}.${m[1]}` : m[1], asm, base, ifaces: list.filter(s => /^I[A-Z]/.test(s)), hook: HOOK.test(src),
    // gap A's hook kinds by text (docs/370 §36): H3 static PostWorld*/PostLoad*, H4 instance OnStartup/OnLoad/OnCreation/OnLoadFixup override, H5 world-load subscriber
    h3: /static\s+\w+\s+(PostWorld|PostLoad|OnPostWorld|WorldLoadFixup)\w*\s*\(/.test(src), h4: /override\s+void\s+(OnStartup|OnLoad|OnCreation|OnLoadFixup)\b/.test(src),
    h5: /(OnWorldLoadFinished|WorldLoadFinished|OnStartupApp|OnWorldLoaded)\s*\+=|EventTypeId\.kWorldLoadFinished/.test(src) };
}
export class Hierarchy {
  byFull = new Map<string, ClassInfo>(); bySimple = new Map<string, ClassInfo>();
  add(c: ClassInfo) { this.byFull.set(c.full, c); const s = c.full.split('.').pop()!; if (!this.bySimple.has(s) || c.asm !== 'UI') this.bySimple.set(s, c); }
  // extra: more roots of the same shape (one folder per assembly), e.g. decompiled CC / store script assemblies
  static load(dir: string, extra: string[] = []): Hierarchy {
    const h = new Hierarchy();
    const walk = (d: string, asm: string) => { for (const f of readdirSync(d)) { const p = join(d, f); if (statSync(p).isDirectory()) walk(p, asm); else if (f.endsWith('.cs')) { const c = parseClassFile(readFileSync(p, 'utf8'), asm); if (c) { c.path = p; h.add(c); } } } };
    for (const root of [dir, ...extra]) for (const asm of readdirSync(root)) if (statSync(join(root, asm)).isDirectory()) walk(join(root, asm), asm);
    return h;
  }
  // nested classes (A+B) resolve to their outer file only for the assembly; their chain is unknown
  info(full: string) { return this.byFull.get(full.replace(/\+.*$/, '')) ?? null; }
  chain(full: string): ClassInfo[] {
    const out: ClassInfo[] = []; let c = this.info(full);
    while (c && out.length < 40 && !out.includes(c)) { out.push(c); c = c.base ? this.bySimple.get(c.base) ?? null : null; }
    return out;
  }
  is(full: string, simple: string) { return this.chain(full).some(c => c.full.endsWith('.' + simple) || c.ifaces.includes(simple)); }
}

// ---- mark rules (CloudedCensus.CldPinOf + CloudedCore.PinClass / PinLifted) -----------------------------------------
export const PIN_CLASSES = new Set(['Bed', 'Crib', 'Counter', 'BarProfessional', 'PoolBar', 'DigitalFishTank', 'FishTank',
  'HoloGraphicPlantObject', 'StereoCommunity', 'TV', 'HorseJump', 'MinorPetBirdLarge', 'BuffetTable', 'TimePortal', 'VelvetRopes',
  'ClothingPedestal', 'KeystonePanel', 'TombRoomMarker', 'ObjectSpawner', 'BuyModeSuite', 'SeasonalLotMarker', 'TreasureSpawnPoint',
  'TubeElevator', 'ElevatorInterior', 'Scrap', 'BikeRack', 'MooringPost', 'ParkingSpace', 'Vehicle', 'PublicRoomMarker',
  'BuildableShell', 'Houseboat', 'Gangway', 'Piano', 'ShoppingRegister', 'BaristaBar', 'ShowStage', 'FutureFoodSynthesizer',
  'StylingStation', 'TattooChair', 'KissingBooth', 'BotShopRegister']);
const GAMEPLAY = new Set(['Sims3GameplaySystems', 'Sims3GameplayObjects', 'Sims3StoreObjects']);
// --houseboats (lever 2, docs/370 §44, kCloudedHouseboats): a dock and its moored houseboat lot are one unit, so the Houseboat hull and
// the Gangway are no pins and the houseboat-lot rule is lifted; a unit is born only whole (unitCap below)
export const HB = { on: false };
// Rodney 12-08: houseboats are parked for the next RC (kCloudedHouseboats stays off in the RC). Houseboat lots, port lots (kEP10_Port,
// docked hull or empty) and the hull / gangway / mooring-post docks leave every count; they print as EXCLUDED, never as holders. --houseboats = opt-in.
export const HB_EXCL = 'excluded: houseboat (next RC)';
export const hbExcluded = (kind: string, venue: string): boolean => !HB.on && (kind === 'houseboat' || kind === 'dock' || venue === 'kEP10_Port');
export function excludeHb(r: LotRow): LotRow {
  return { ...r, born: 'no', reason: HB_EXCL, bornVenues: 'no', reasonVenues: HB_EXCL, uncovered: new Map(), excluded: true, ...(r.hookPins ? { bornHooks: 'no' as const, reasonHooks: HB_EXCL, disagree: [] } : {}), bornKeep: 'no', reasonKeep: HB_EXCL, kept: 0,
    ...(r.bornProxy ? { bornProxy: 'no' as const, reasonProxy: HB_EXCL } : {}) };
}
// --ownables (kCloudedOwnables, docs/370 §50): Vehicle / BikeRack / Crib replayed at page-in; a vehicle on an occupied home stays a
// pin ('resident vehicle': its household reads its LotHome from other lots). Owner-elsewhere and preferred vehicles need a live game.
export const OWN = { on: false };
// --household-plan (kCloudedHouseholdPlan, docs/376 GC-12, CloudedHouseholdCore.CarPins): with the plan on an NPC home's car no longer pins
// (world files list NPC households only, so every occupied home's owner is NPC scope); a household-scope or reserved car still pins live.
export const HHP = { on: false };
export const residentCarPins = (occ: boolean, hasVehicle: boolean) => occ && hasVehicle && !HHP.on;
export const OWNABLES = ['Vehicle', 'BikeRack', 'Crib'];
// --desim / --apartments (docs/370 §42/§48, kCloudedDesimStub): with the stub the occupied-home rule is lifted (the household is decided live);
// with --apartments (needs --desim) an apartment lot also loses rule 16 and the four apartment pins (CloudedCore.AptUnitLifted)
export const DS = { desim: false, apt: false };
export const APT_PINS = ['TombRoomMarker', 'PublicRoomMarker', 'ElevatorInterior', 'BuildableShell'];
export const aptLifted = (kind: string) => DS.desim && DS.apt && kind === 'apartment';
// docs/370 §77 [verified, Lot.UpdateVirtualResidentialSlots, decompiled 1.67]: a residential lot with a PublicRoomMarker has virtual
// residential slots, so the live mark's LotFacts.ApartmentUnit is yes (B2 unit) even without a shell or an elevator
export const aptByMarker = (lotType: number | undefined, publicRoom: boolean) => lotType === 0 && publicRoom;
const dropApt = (kind: string, pins: string[]) => aptLifted(kind) ? pins.filter(p => !APT_PINS.includes(p)) : pins;
// --calib-rules: the pin rules of the build that recorded docs/data/clouded-marks-fixture-1205.csv, before the §48 replayed EP statics
// (StereoCommunity, BuffetTable, PoolBar, BarProfessional, VelvetRopes, TreasureChestEP10 were still pins), so the scan can be checked against those marks
export const CALIB = { on: false };
export const EPB_PINS = ['StereoCommunity', 'BuffetTable', 'PoolBar', 'BarProfessional', 'VelvetRopes', 'TreasureChestEP10'];
// --tombs / --festivals (kCloudedTombs / kCloudedFestivals, docs/370 §70): CloudedCore.SpecialLifted; tombs also lift rule 16 on a lot
// that is not an apartment (CloudedCore.TombRuleLifted)
export const SP = { tombs: false, festivals: false };
// --urns (kCloudedBornUrns, §71.6): the urnstone type pin drops; each urn is judged live (player-scope dead Sim, inventory urn, claimed grave, ghost out, haunt, travel keep it), so offline this is an UPPER bound.
// --time-statue (kCloudedTimeStatue, §72): the future-world time statue pin drops (needs --world-types).
export const UR = { on: false }, TS = { on: false };
export const statuePin = (isStatue: boolean) => isStatue && !TS.on ? 'time statue' : '';
export const specialLifted = (key: string) => (UR.on && (key === 'urnstone' || key === 'Urnstone')) || (SP.tombs && ['TombRoomMarker', 'KeystonePanel', 'TreasureSpawnPoint'].includes(key)) || (SP.festivals && key === 'SeasonalLotMarker');
// docs/370 §63: --future-replays (kCloudedFutureReplays: TubeElevator / HoloGraphicPlantObject replayed at page-in), --spawners
// (kCloudedSpawners: vacation spawner lots born, EA's pre-spawn redone at page-in, random-equal). CUR.community = the lot being scanned is a
// community lot: EA's RoleManagerTask skips role givers elsewhere (CloudedCore.ClassifyHooks community argument, §48).
export const FR = { on: false }, SPW = { on: false }, SR = { on: false }, TP = { on: false }, CUR = { community: true };
export const ROLE_GIVER_CLASSES = ['Piano', 'ShoppingRegister', 'BaristaBar', 'ShowStage', 'FutureFoodSynthesizer', 'StylingStation', 'TattooChair', 'KissingBooth'];
export function pinLifted(key: string, wbKnown: boolean, spawnerQuiet: boolean) {
  if (CALIB.on && EPB_PINS.includes(key)) return false;
  if (specialLifted(key)) return true;
  if (HB.on && (key === 'Houseboat' || key === 'Gangway')) return true;
  if (FR.on && (key === 'TubeElevator' || key === 'HoloGraphicPlantObject')) return true;
  if (SPW.on && key === 'ObjectSpawner') return true;
  if (SR.on && ['DigitalFishTank', 'ClothingPedestal', 'MinorPetBirdLarge'].includes(key)) return true;   // §63 kCloudedSmallReplays
  if (TP.on && key === 'TimePortal') return true;   // §77 kCloudedTimePortal
  if (['HorseJump', 'Potion', 'SculptingStation', 'SlidingBookcase'].includes(key)) return true;   // CloudedCore.PinLifted: always replayed (§41.8, §60)
  if (OWN.on && OWNABLES.includes(key)) return true;
  return key === 'world builder data' ? wbKnown : ['Counter', 'Bed', 'TV', 'ParkingSpace', 'MooringPost', 'Mailbox', 'IPartOfCookingProcess', 'IDataDrivenObject', 'IArtPedestal',
    'StereoCommunity', 'BuffetTable', 'PoolBar', 'BarProfessional', 'VelvetRopes', 'TreasureChestEP10'].includes(key) || (key === 'ObjectSpawner' && spawnerQuiet);
}
// Lever 1 (kCloudedVenues, docs/370 §43): pins the venue lever handles by destination page-in instead of a pin. Empty by the §43
// table: rabbit holes (careers bind at world start), role givers (staff up to 30 sim-min late) stay pins.
export const VENUE_LIFT = new Set<string>([]);
// §43: rule 14 lifts only for tagged venue types; resorts stay (ResortManager reads the front desk and resort objects hourly)
export const venueRuleLifted = (venue: string) => venue !== '' && venue !== 'kCommercialUndefined' && venue !== 'kEP10_Resort' && !venue.startsWith('sub ');
export function pinOf(h: Hierarchy, cls: string, wbKnown: boolean, spawnerQuiet: boolean, venues = false): string | null {
  const p = pinOfRaw(h, cls, wbKnown, spawnerQuiet);
  return p !== null && venues && VENUE_LIFT.has(p) ? null : p;
}
function pinOfRaw(h: Hierarchy, cls: string, wbKnown: boolean, spawnerQuiet: boolean): string | null {
  const ch = h.chain(cls);
  if (!ch.length) return null;   // unknown class: not a pin by itself; reported as uncovered
  const has = (s: string) => ch.some(c => c.full.endsWith('.' + s) || c.ifaces.includes(s));
  if (has('RabbitHole')) return 'rabbit hole';
  if (has('IUrnstone') && !UR.on) return 'urnstone';   // --urns: kCloudedBornUrns lifts the type pin (§71.6)
  if (has('IHasWorldBuilderData') && !wbKnown) return 'world builder data';
  if (has('IRoleGiver') && CUR.community) return 'role giver';
  if (!GAMEPLAY.has(ch[0].asm)) return 'unknown scope ' + cls;
  for (const c of ch) {
    const s = c.full.split('.').pop()!;
    if (ROLE_GIVER_CLASSES.includes(s)) { if (CUR.community) return 'role giver'; continue; }   // role giver by class (the parsed ifaces can miss IRoleGiver)
    if (PIN_CLASSES.has(s)) return pinLifted(s, wbKnown, spawnerQuiet) ? null : s;
  }
  return null;
}
// ---- the mark's hook classifier (CloudedCore.ClassifyHooks, docs/370 §41.2), offline. Its tables are read from CloudedCore.cs
// itself (one source of truth): H3(kRuleX, "A", ...) calls and the sH7 list. lifts = true (the mark). Statics/instance from the
// decompiled source (ClassInfo h3|h5 / h4); a static constructor is not seen offline (matters only for non-EA types).
type HookTables = { h3: Map<string, string>; h7: Set<string> };
export function hookTables(src: string): HookTables {
  const h3 = new Map<string, string>(), h7 = new Set<string>();
  for (const m of src.matchAll(/\bH3\(kRule(\w+),([^;]*)\);/g)) for (const n of m[2].matchAll(/"(\w+)"/g)) h3.set(n[1], m[1].toUpperCase());
  const s7 = /foreach \(string c in new string\[\] \{ "TombRoomMarker"([^}]*)\}\) sH7\[c\] = true;/.exec(src);
  if (s7) for (const n of ('"TombRoomMarker"' + s7[1]).matchAll(/"(\w+)"/g)) h7.add(n[1]);
  if (h3.size < 50 || h7.size < 10) throw new Error(`CloudedCore.cs hook tables not parsed (H3 ${h3.size}, H7 ${h7.size})`);
  return { h3, h7 };
}
// first pinning match (null = no pin), as ClassifyHooks with lifts: RP keys pin unless pinLifted
export function hookPinOf(h: Hierarchy, t: HookTables, cls: string, wbKnown: boolean, spawnerQuiet: boolean): string | null {
  const all = h.chain(cls);
  if (!all.length) return null;   // as pinOf: reported as uncovered
  const gi = all.findIndex(c => /[.](GameObject|ScriptObject)$/.test(c.full)), ch = gi >= 0 ? all.slice(0, gi) : all;
  const ifs = new Set(all.flatMap(c => c.ifaces)), nm = (c: ClassInfo) => c.full.split(/[.+]/).pop()!, has = (n: string) => ch.some(c => nm(c) === n);
  const m: [string, string][] = [];   // [rule, key]
  if (has('RabbitHole')) m.push(['PIN', 'rabbit hole']);
  if (ifs.has('IUrnstone')) m.push(['PIN', 'urnstone']);
  if (ifs.has('IHasWorldBuilderData')) m.push(['RP', 'world builder data']);
  if (CUR.community && (ifs.has('IRoleGiver') || ch.some(c => ROLE_GIVER_CLASSES.includes(nm(c))))) m.push(['PIN', 'role giver']);
  for (const c of ch) if (!GAMEPLAY.has(c.asm) && (c.h3 || c.h5 || c.h4)) m.push(['PIN', 'unknown scope ' + nm(c)]);
  for (const c of ch) { if (!GAMEPLAY.has(c.asm)) continue; const r = t.h3.get(nm(c)); if (r) m.push([r, nm(c)]); if (t.h7.has(nm(c)) && !ROLE_GIVER_CLASSES.includes(nm(c))) m.push(['PIN', nm(c)]); }
  for (const [r, k] of m) if ((r === 'PIN' && !specialLifted(k)) || (r === 'RP' && !pinLifted(k, wbKnown, spawnerQuiet))) return k;
  return null;   // REC / ENSURE / WHOLE / WF never pin
}

// handled without a log sighting: architecture made by the lot managers (§31), replayed pins (§27), data objects, ponds (§16)
const HANDLED = ['Stairs', 'Pool', 'WorldBuilderDataObject', 'LotPond', 'Counter', 'Bed', 'TV', 'ParkingSpace', 'MooringPost', 'ObjectSpawner'];
export function covered(h: Hierarchy, cls: string, seen: Set<string>) {
  const simple = cls.split(/[.+]/).pop()!;   // nested classes (A+B) by their own name
  return seen.has(simple) || HANDLED.includes(simple) || h.chain(cls).some(c => HANDLED.includes(c.full.split('.').pop()!));
}
// why a class needs gaps A's look: world-start hook in its chain, lives off-lot, world-builder data, spawner-like
export function flags(h: Hierarchy, cls: string): string {
  const ch = h.chain(cls), f: string[] = [];
  if (!ch.length) f.push('class not found');
  if (ch.some(c => c.hook)) f.push('world-start hook');
  if (ch.some(c => c.ifaces.includes('ICanExistNotOnLot'))) f.push('off-lot');
  if (ch.some(c => c.ifaces.includes('IHasWorldBuilderData'))) f.push('wb data');
  if (ch.some(c => /Spawn|Manager/.test(c.full.split('.').pop()!) || c.ifaces.some(i => /Spawn/.test(i)))) f.push('spawn/manager');
  return f.join('+');
}

export function family(h: Hierarchy, cls: string): string {
  const ch = h.chain(cls), i = ch.findIndex(c => /.(GameObject|ScriptObject)$/.test(c.full));
  return (i > 0 ? ch[i - 1] : ch[ch.length - 1] ?? { full: cls }).full.split(/[.+]/).pop()!;
}

// Hook of gap A's table (docs/data/clouded-lot-load-creators.json, H1-H8) that a class falls under, over its whole base chain.
// 'none' = no creator in its chain: the world file is the source, safe. 'unknown' = the class is not in the decompiled tree (native-only
// product, or a name the tree does not resolve): pin until resolved.
export const HOOK_RULE: Record<string, string> = { H1: 'engine-record', H2: 'script-recreate (replayed)', H3: 'script-recreate if in the replay list, else pin', H4: 'world-file (self-replaying)',
  H5: 'pin until the subscriber is read', H6: 'spawn-beside', H7: 'pin', H8: 'pin on future worlds, targets paged in first', none: 'world file is the source, safe', unknown: 'pin until resolved' };
export function hooksOf(h: Hierarchy, cls: string): string[] {
  const all = h.chain(cls), gi = all.findIndex(c => /[.](GameObject|ScriptObject)$/.test(c.full)), ch = gi >= 0 ? all.slice(0, gi) : all,   // GameObject and above hook every object
    out = new Set<string>(), has = (x: string) => ch.some(c => c.full.endsWith('.' + x) || c.full.endsWith('+' + x) || c.ifaces.includes(x));
  if (!all.length) return ['unknown'];
  if (['Stairs', 'Pool', 'Platform', 'LotPond'].some(has)) out.add('H1');
  if (has('IHasWorldBuilderData')) out.add('H2');
  if (ch.some(c => c.h3)) out.add('H3');
  if (ch.some(c => c.h4)) out.add('H4');
  if (ch.some(c => c.h5)) out.add('H5');
  if (has('ObjectSpawner') || ch.some(c => /Spawner/.test(c.full.split('.').pop()!))) out.add('H6');
  if (['ICanExistNotOnLot', 'Houseboat', 'RabbitHole', 'IRoleGiver', 'Vehicle', 'IUrnstone', 'Gangway', 'MooringPost'].some(has)) out.add('H7');
  if (['TombRoomMarker', 'SeasonalLotMarker', 'TimePortal'].some(has)) out.add('H8');
  return out.size ? [...out].sort() : ['none'];
}

// ---- world --------------------------------------------------------------------------------------------------------
export type LotRow = { behaviour?: string; behUnscanned?: number; world: string; lot: string; kind: string; venue: string; objects: number; born: 'yes' | 'no' | 'venue?'; reason: string; bornVenues: 'yes' | 'no'; reasonVenues: string; uncovered: Map<string, number>; classes?: string[];
  bornHooks?: 'yes' | 'no' | 'venue?'; reasonHooks?: string; disagree?: string[]; hookPins?: string[]; classPins?: string[]; occupied?: string; hull?: boolean; hbLot?: boolean; excluded?: boolean;
  bornKeep?: 'yes' | 'no' | 'venue?'; reasonKeep?: string; kept?: number; bornProxy?: 'yes' | 'no' | 'venue?'; reasonProxy?: string };
// kCloudedKeepObjects (docs/370 §56): these pins load alone on a born lot (native per-object keep) instead of pinning it
export const KEEP_PINS = new Set(['rabbit hole', 'role giver']);
// --reader-proxy (kCloudedReaderProxy, docs/370 §52): these pins no longer hold the lot and no object stays loaded; the readers get
// their answer from the lot record, a proxy or an early page-in (CloudedReaderProxy.cs). Venues lever assumed on (community lots).
export const RP = { on: false };
export const PROXY_PINS = new Set(['rabbit hole', 'role giver', 'resident vehicle']);   // BuildableShell: record + reader hooks not built (§52.5)
export const proxyPins = (pins: string[]) => RP.on ? pins.filter(p => !PROXY_PINS.has(p)) : pins;
const VACATION = /^(China|Egypt|France).world$/i, FUTURE = /^(Oasis Landing|GPE8_Future).world$/i;
export type Tuning = { commercial: string[]; residential: string[] };
const last = (c: string) => c.split(/[.+]/).pop()!;

// worldTypes = lever 3 (kCloudedWorldTypes, CloudedWorldTypesCore.cs, docs/370 §45): rule 12 only for residential future lots,
// ObjectSpawner quiet on future worlds, cause-effect spawners and time statues pin there; vacation keeps the spawner pin unless --spawners
export function scanWorld(file: string, product: Map<bigint, string>, h: Hierarchy, seen: Set<string>, script: Script | null, tn: Tuning, ht?: HookTables, worldTypes = false, lever3b = false, desim = false): LotRow[] {
  const w = readFileSync(file), e = readIndex(w), name = basename(file);
  const body = (x: Entry) => unpack(w.subarray(x.offset, x.offset + x.fileSize), x);
  const lists = new Map(e.filter(x => x.type === T_OBJLIST).map(x => [x.inst, x]));
  const refs = new Map(e.filter(x => x.type === T_REFS && x.group === G_REFS).map(x => [x.inst, x]));
  const lots = e.filter(x => x.type === T_LOT);
  const cache = new Map<bigint, (string | null)[] | null>();
  const classesOf = (inst: bigint): (string | null)[] | null => {
    if (!cache.has(inst)) { const l = lists.get(inst), r = refs.get(inst); let v: (string | null)[] | null; try { v = l && r ? objectClasses(body(l), body(r), product) : []; if (l && r) { const prim = v.slice(); blockClasses(body(l), body(r), product).forEach((bc, i) => bc.forEach(c => { if (c !== prim[i]) v!.push(c); })); } } catch { v = null; } cache.set(inst, v); }
    return cache.get(inst)!;
  };
  // EA's StartupComplete sees HasData when any data object exists (lot or layer list): the mark then lifts the wb pin
  const wbKnown = [...lists.keys()].some(i => (classesOf(i) ?? []).some(c => c !== null && last(c) === 'WorldBuilderDataObject')) || !!script?.wb || WBFORCE.on;
  const future = FUTURE.test(name), spawnerQuiet = !VACATION.test(name) && (!future || worldTypes);
  const rows: LotRow[] = lots.map(x => {
    const lt = lotType(body(x)); CUR.community = !lt || lt.type === 1;
    const all = classesOf(x.inst), fileCls = (all ?? []).filter((c): c is string => !!c);
    // script-only objects (stream records that point at the Lot record): GameObjects, no Sims (those follow the occupied homes)
    const extra = (script?.objects.get(x.inst) ?? []).filter(c => h.is(c, 'GameObject') && !h.is(c, 'Sim')), cls = fileCls.concat(extra);
    const has = (s: string) => cls.some(c => h.is(c, s));
    const hbLot = isHouseboatLot(body(x));
    const venue = !lt ? '?' : lt.sub < 0 ? '' : lt.type === 1 ? tn.commercial[lt.sub] ?? `sub ${lt.sub}` : lt.sub ? tn.residential[lt.sub] ?? `sub ${lt.sub}` : '';
    const kind = all === null ? 'not decoded' : hbLot || has('Houseboat') ? 'houseboat' : has('Gangway') || has('MooringPost') ? 'dock'
      : venue === 'kEP9_Apartment' || has('BuildableShell') || has('ElevatorInterior') || aptByMarker(lt?.type, has('PublicRoomMarker')) ? 'apartment' : has('RabbitHole') ? 'rabbit hole'
      : !cls.length ? 'empty' : !lt ? 'lot type ?' : lt.type === 0 ? 'residential' : lt.type === 1 ? 'community' : `type ${lt.type}`;
    const occ = script === null ? null : script.occupied.has(x.inst);
    // CloudedCore.Decide order for the facts a file holds; Sims-on / refs / camera follow the occupied homes at a new game.
    // venues (lever 1): rule 14 off and VENUE_LIFT pins lifted, so the venue sub type no longer decides anything.
    // hp: the hook classifier's pins (gap E) in place of the class-list pins
    const extraPins = (): string[] => future && worldTypes ? [has('ICauseEffectSpawner') && !lever3b ? 'cause-effect spawner' : '', statuePin(has('ITimeStatue'))].filter(Boolean) : [];
    const pinsOf = (venues: boolean) => dropApt(kind, [...new Set(cls.map(c => pinOf(h, c, wbKnown, spawnerQuiet, venues)).filter(Boolean).concat(extraPins()))] as string[]);
    const why = (venues: boolean, hp?: string[]) => {
      const pins = dropApt(kind, hp ? hp.filter(p => !(venues && VENUE_LIFT.has(p))) : [...new Set(cls.map(c => pinOf(h, c, wbKnown, spawnerQuiet, venues)).filter(Boolean))] as string[]);
      pins.push(...extraPins().filter(p => !pins.includes(p)));
      return all === null ? 'object list not decoded' : !lt ? 'lot type not decoded' : occ === null ? 'occupancy unknown'
        : occ && !desim ? 'household lives here' : hbLot && !HB.on ? 'houseboat lot' : future && !worldTypes ? 'future world' : future && lt.type === 0 && !lever3b ? 'future world: descendant home pick' : lt.type === 1 && PURCHASABLE.has(venue) && !(venues && venueRuleLifted(venue)) ? 'purchasable venue type'
        : !venues && lt.type === 1 && venue === 'kCommercialUndefined' ? 'untagged venue type' // §43.4; venues on: B3 stores the counted type (docs/370 §60), live equality checked at the mark
        : (venue === 'kEP9_Apartment' || has('TombRoomMarker')) && !aptLifted(kind) && !(SP.tombs && venue !== 'kEP9_Apartment' && kind !== 'apartment') ? 'tomb room or apartment shell' : pins.length ? 'pins: ' + pins.join(',')
        : !cls.length ? 'no objects' : venues && venueRuleLifted(venue) ? '' : lt.type === 1 && lt.sub < 0 ? (venues ? '' /* live-only: record v32 has no sub type; B3 + lever 1 decide in game (docs/415: live 12-09 26/28 marked, the 10 untagged equal=yes) */ : 'community: venue type not in this record version')
        : lt.type === 1 && !NOT_PURCHASABLE.has(venue) ? 'community: purchasable not known for ' + venue : '';
    };
    const reason = why(false), reasonVenues = why(true), bornOf = (r: string) => r === '' ? 'yes' as const : r.startsWith('community') ? 'venue?' as const : 'no' as const;
    const born = bornOf(reason), bornVenues = reasonVenues === '' ? 'yes' as const : 'no' as const;
    const classPins = dropApt(kind, [...new Set(cls.map(c => pinOf(h, c, wbKnown, spawnerQuiet, false)).filter(Boolean))] as string[]);
    // the hook classifier (the mark since gap E) beside the class lists; disagree = one pins a class the other does not
    const disagree: string[] = [];
    let hpins: string[] | undefined;
    if (ht) {
      const hp = new Set<string>();
      for (const c of new Set(cls)) {
        const a = pinOf(h, c, wbKnown, spawnerQuiet), b = hookPinOf(h, ht, c, wbKnown, spawnerQuiet);
        if (b) hp.add(b);
        if (!a !== !b) disagree.push(`${last(c)} classlist=${a ?? 'none'} hooks=${b ?? 'none'}`);
      }
      extraPins().forEach(x => hp.add(x));
      if (OWN.on && residentCarPins(occ, has('Vehicle'))) hp.add('resident vehicle');
      hpins = dropApt(kind, [...hp]);
    }
    // keep lever: the hook pins minus the kept kinds; kept = objects of a kept kind (the native keep list)
    const kpins = (hpins ?? pinsOf(false)).filter(p => !KEEP_PINS.has(p)), kept = cls.filter(c => KEEP_PINS.has(pinOf(h, c, wbKnown, spawnerQuiet) ?? '')).length;
    const uncovered = new Map<string, number>();
    if (born !== 'no') for (const c of cls) if (!covered(h, c, seen)) uncovered.set(c, (uncovered.get(c) ?? 0) + 1);
    const row: LotRow = { world: name, lot: '0x' + x.inst.toString(16).toUpperCase().padStart(16, '0'), kind, venue, objects: cls.length, classes: cls, born, reason, bornVenues, reasonVenues, uncovered, hull: has('Houseboat') && !hbLot, hbLot, classPins,
      ...(hpins ? { bornHooks: bornOf(why(false, hpins)), reasonHooks: why(false, hpins), disagree, hookPins: hpins } : {}), bornKeep: bornOf(why(false, kpins)), reasonKeep: why(false, kpins), kept,
      ...(RP.on ? { bornProxy: bornOf(why(true, proxyPins([...new Set(pinsOf(true).concat(hpins ?? []))]))), reasonProxy: why(true, proxyPins([...new Set(pinsOf(true).concat(hpins ?? []))])) } : {}) };
    return hbExcluded(kind, venue) ? excludeHb(row) : row;
  });
  return HB.on ? unitCap(rows) : rows;
}

// shortcut: offline the dock -> houseboat-lot pairing (world-builder data HouseboatLotId) is not decoded, so units are capped by count:
// hull docks born <= houseboat lots born and the reverse; the excess (last in file order) reads 'unit partner refused'. Upgrade: decode
// the Houseboat data object's HouseboatLotId to pair exactly.
export function unitCap(rows: LotRow[]): LotRow[] {
  const docks = rows.filter(r => r.hull && r.born === 'yes'), boats = rows.filter(r => r.hbLot && r.born === 'yes');
  const keep = Math.min(docks.length, boats.length);
  for (const r of [...docks.slice(keep), ...boats.slice(keep)]) { r.born = 'no'; r.reason = 'unit partner refused'; r.uncovered = new Map(); }
  return rows;
}

// What the world's script stream says about lots (Atlas lot-census parseStream, imported at run time, not copied):
//  occupied: Household homes. mLotId sits at record offset 13 in Sunset Valley but 21 in Isla Paradiso (layouts differ per world
//    version): a u64 equal to a lot id of this world anywhere in the fixed-size head is the home [verified: IP 36 of 36 households].
//  objects: classes of script records that reference a lot's Lot record and are game objects (rabbit holes, houseboats, gangways,
//    vehicles live only in the stream, not in the lot object list) [verified: IP bookstore rabbit hole on a lot the file list shows
//    as plain community lot, game pin 'rabbit hole'].
//  standalone (docs/370 §64, --script-halves): GameObject records that no Sim, household, description or inventory reaches (household-owned
//    objects ride with their Sims); their native twin is a lot object bound by stream index (LoadSaveManager.BindLoadedObject), so on a
//    born lot the record is stranded and the page-in object starts from defaults.
export type Script = { occupied: Set<bigint>; objects: Map<bigint, string[]>; wb: boolean; standalone: Map<string, number> };
const OWNER = /\.(Sim|Household|SimDescription|SharedFridgeInventory|SharedFamilyInventory|Inventory)$/;
const NOT_LOT_OBJECT = /\.(Lot|WorldLot|PlumbBob|\w+MetaObject|Ocean|WorldPondHelper)$/;
export function standaloneRecords(s: { n: number; code: Uint8Array; refStart: Uint32Array; refs: Int32Array }, cls: (r: number) => string, isGameObject: (c: string) => boolean): Map<string, number> {
  const owned = new Uint8Array(s.n), q: number[] = [];
  for (let r = 0; r < s.n; r++) if (OWNER.test(cls(r))) { owned[r] = 1; q.push(r); }
  for (let i = 0; i < q.length; i++) for (let k = s.refStart[q[i]]; k < s.refStart[q[i] + 1]; k++) { const t = s.refs[k]; if (!owned[t] && cls(t) !== 'Sims3.Gameplay.Core.Lot') { owned[t] = 1; q.push(t); } }
  const out = new Map<string, number>();
  for (let r = 0; r < s.n; r++) { const c = cls(r); if (s.code[r] === 16 && !owned[r] && !c.includes('+') && !NOT_LOT_OBJECT.test(c) && isGameObject(c)) out.set(c, (out.get(c) ?? 0) + 1); }
  return out;
}
async function scriptFacts(w: Buffer, atlas: string | null, h?: Hierarchy): Promise<Script | null> {
  if (!atlas) return null;
  const e = readIndex(w), o = e.find(x => x.type === T_OBJS), out: Script = { occupied: new Set(), objects: new Map(), wb: false, standalone: new Map() };
  if (!o) return out;
  const { parseStream, className } = await import(new URL('file:///' + join(atlas, 'tools/lot-census.ts').replaceAll('\\', '/')).href);
  const s = parseStream(unpack(w.subarray(o.offset, o.offset + o.fileSize), o)), ids = new Set(e.filter(x => x.type === T_LOT).map(x => x.inst));
  const lotRec = new Map<number, bigint>();   // Lot record index -> lot id
  for (const [r, v] of s.lotRefs as Map<number, bigint[]>) if (className(s, r) === 'Sims3.Gameplay.Core.Lot') { const id = v.find(x => ids.has(x)); if (id !== undefined) lotRec.set(r, id); }
  for (let r = 0; r < s.n; r++) {
    const c = className(s, r);
    if (/[.]WorldBuilder/.test(c)) out.wb = true;   // [inferred] any world-builder record counts as data: Sunset Valley holds only WorldBuilderDeathComponent and the game lifted all 12 wb pins
    if (c === 'Sims3.Gameplay.CAS.Household') for (let k = 8; k <= 64; k++) { const v = s.u64(r, k); if (ids.has(v)) out.occupied.add(v); }
    else if (!c.startsWith('<') && !c.startsWith('System.')) for (let k = s.refStart[r]; k < s.refStart[r + 1]; k++) {
      const id = lotRec.get(s.refs[k]);
      if (id !== undefined) { const l = out.objects.get(id) ?? []; l.push(c); out.objects.set(id, l); break; }
    }
  }
  if (h) out.standalone = standaloneRecords(s, r => className(s, r), c => h.is(c, 'GameObject'));
  return out;
}

// --script-halves (docs/370 §64): per world-file standalone script record class, records vs instances on all lots vs on lots the mark
// would let be born (hook classifier when present). records == instances: every instance has saved script state, so the born count is
// exact; otherwise the born count is an upper bound (which instance owns a record needs the native stream index, not decoded).
export function scriptHalves(rows: LotRow[], standalone: Map<string, number>): string[] {
  const out: string[] = []; let tot = 0, exact = true;
  for (const [c, recs] of [...standalone].sort((x, y) => y[1] - x[1])) {
    let all = 0, born = 0;
    for (const r of rows) { const n = (r.classes ?? []).filter(x => x === c).length; all += n; if ((r.bornHooks ?? r.born) === 'yes') born += n; }
    const b = Math.min(recs, born); tot += b; if (recs !== all && b) exact = false;
    out.push(`${last(c)} records ${recs} instances ${all} on born lots ${born} -> affected ${b}${recs === all ? '' : ' (bound)'}`);
  }
  out.push(`TOTAL affected ${tot}${exact ? '' : ' (bound)'}`);
  return out;
}

// ---- self-check ---------------------------------------------------------------------------------------------------
export function selfCheck() {
  // object list with 3 records (key starts 0, 3, 0) and a key table of 5 entries
  const rec = (id: bigint, start: number) => { const b = Buffer.alloc(16 + 8 + 6); b.writeBigUInt64LE(id, 0); b.writeUInt32LE(10, 8); b.writeUInt32LE(2, 12); b.writeUInt32LE(0x54cb7ebb, 16); b.writeUInt32LE(0x23177498, 20); b.writeUInt16LE(start, 24); return b; };
  const recs = Buffer.concat([rec(1n, 0), rec(2n, 3), rec(3n, 0)]);
  const head = Buffer.alloc(24); head.writeUInt32LE(20, 0); head.writeUInt32LE(1, 4); head.writeUInt32LE(T_OBJK, 8); head.writeUInt32LE(0, 12); head.writeUInt32LE(0, 16);
  const block = Buffer.alloc(32); block.writeUInt32LE(4 + recs.length, 28);
  const cnt = Buffer.alloc(4); cnt.writeUInt32LE(3);
  const list = Buffer.concat([head.subarray(0, 20), block, cnt, recs]);
  assert.deepEqual(objectKeyStarts(list), [0, 3, 0]);
  const keys = [[0x736884f1, 9n], [T_OBJD, 0x50n], [T_OBJK, 0x50n], [0x01661233, 7n], [T_OBJD, 0x60n]];
  const refs = Buffer.alloc(7 + keys.length * 18); refs[0] = 3; refs.writeUInt32LE(keys.length, 3);
  keys.forEach(([t, i], k) => { refs.writeUInt32LE(Number(t), 7 + k * 18); refs.writeBigUInt64LE(i as bigint, 7 + k * 18 + 8); });
  const product = new Map([[0x50n, 'Sims3.Gameplay.Objects.A.Lamp'], [0x60n, 'Sims3.Gameplay.Objects.B.Bunk']]);
  assert.deepEqual(objectClasses(list, refs, product), ['Sims3.Gameplay.Objects.A.Lamp', 'Sims3.Gameplay.Objects.B.Bunk', 'Sims3.Gameplay.Objects.A.Lamp']);
  // a count that does not match the heads is refused
  const bad = Buffer.from(list); bad.writeUInt32LE(4, 52); assert.throws(() => objectKeyStarts(bad));
  assert.equal(scriptClassOf(Buffer.from('\x00modelKey\x00scriptClass\x05\x00\x00Sims3.Gameplay.Objects.Beds.BedDouble\x00')), 'Sims3.Gameplay.Objects.Beds.BedDouble');
  // script-less OBJK: no scriptClass key at all; a class outside Sims3.* is not script-less (scriptClassOf does not name it)
  assert.ok(objkScriptless(Buffer.from('\x00modelKey\x00\x02\x00')) && !objkScriptless(Buffer.from('\x00scriptClass\x05NRaas.Thing\x00')));
  assert.equal(scriptClassOf(Buffer.from('\x00scriptClass\x05NRaas.Thing\x00')), null);
  // lot type after the last string; sub type only from record version 43 on
  const lotRec = (ver: number, tail: number[]) => { const str = Buffer.from('World/X/HouseName:abc', 'utf16le'), n = Buffer.alloc(4), v = Buffer.alloc(40); v.writeUInt16LE(ver); n.writeUInt32LE(str.length / 2);
    return Buffer.concat([v, n, str, Buffer.from(Uint32Array.from(tail).buffer)]); };
  assert.deepEqual(lotType(lotRec(43, [1, 15, 0, 0, 0, 0, 0])), { type: 1, sub: 15 });
  assert.deepEqual(lotType(lotRec(38, [1, 23, 0, 0, 0, 0])), { type: 1, sub: 23 });     // v38 / v39 carry the sub type too
  assert.deepEqual(lotType(lotRec(32, [1, 0, 0, 0])), { type: 1, sub: -1 });            // v32 has none
  // v35 stub: no strings, type word 21 bytes before the end (layout of the Egypt stub); a v35 stub that fails the shape stays undecoded
  const stub35 = Buffer.alloc(119); stub35.writeUInt16LE(35, 0); stub35[stub35.length - 21] = 1;
  assert.deepEqual(lotType(stub35), { type: 1, sub: -1 }); stub35[stub35.length - 21] = 7; assert.equal(lotType(stub35), null);
  // key table v2 (SWE7 test world): count at 2, entries from 6; v3: count at 3, entries from 7; any other version refused
  const kt = (ver: number, at: number) => { const t = Buffer.alloc(at + 4 + 2 * 18 + 4); t[0] = ver; t.writeUInt32LE(2, at); [[0x1234, 5n], [T_OBJK, 0x77n]].forEach(([ty, i], k) => { t.writeUInt32LE(Number(ty), at + 4 + k * 18); t.writeBigUInt64LE(i as bigint, at + 4 + k * 18 + 8); }); return t; };
  assert.deepEqual(keyTable(kt(3, 3)), [{ type: 0x1234, inst: 5n }, { type: T_OBJK, inst: 0x77n }]);
  assert.deepEqual(keyTable(kt(2, 2)), [{ type: 0x1234, inst: 5n }, { type: T_OBJK, inst: 0x77n }]);
  assert.throws(() => keyTable(kt(4, 3)), /not decoded/); assert.throws(() => keyTable(kt(2, 2).subarray(0, 20)), /do not fit/);
  assert.deepEqual(lotType(lotRec(38, [46, 0, 0, 0, 0, 0])), null);                      // type word above 1: a chance string match, refused
  assert.equal(lotType(Buffer.alloc(80)), null);
  // standalone script records: 0 Household -> 1 PhoneCell (owned) and -> 2 Lot -> 3 Door (a home Lot does not pass ownership on); 4 FishBowl alone;
  // 5 nested class, 6 a non-GameObject, 7 Lot itself: never counted
  {
    const names = ['Sims3.Gameplay.CAS.Household', 'X.PhoneCell', 'Sims3.Gameplay.Core.Lot', 'X.Door', 'X.FishBowl', 'X.Door+Data', 'X.Data', 'Sims3.Gameplay.Core.Lot'];
    const edges = [[1, 2], [], [3], [], [], [], [], []], refStart = new Uint32Array(names.length + 1);
    edges.forEach((v, i) => { refStart[i + 1] = refStart[i] + v.length; });
    const st = { n: names.length, code: new Uint8Array(names.length).fill(16), refStart, refs: Int32Array.from(edges.flat()) };
    const m = standaloneRecords(st, r => names[r], c => c !== 'X.Data');
    assert.deepEqual([...m].sort(), [['X.Door', 1], ['X.FishBowl', 1]]);
    // mutation: a Sim owner also owns what it references
    names[0] = 'Sims3.Gameplay.Actors.Sim'; assert.equal(standaloneRecords(st, r => names[r], () => true).has('X.PhoneCell'), false);
    const row = (born: 'yes' | 'no', classes: string[]) => ({ born, classes }) as LotRow;
    assert.deepEqual(scriptHalves([row('yes', ['X.Door', 'X.Door']), row('no', ['X.Door'])], new Map([['X.Door', 3]])),
      ['Door records 3 instances 3 on born lots 2 -> affected 2', 'TOTAL affected 2']);
    assert.deepEqual(scriptHalves([row('yes', ['X.Door', 'X.Door'])], new Map([['X.Door', 1]])),
      ['Door records 1 instances 2 on born lots 2 -> affected 1 (bound)', 'TOTAL affected 1 (bound)']);
  }
  // accented name: the string test is not ASCII only
  const acc = lotRec(38, [0, 2, 0, 0, 0, 0]); acc.write('è', 4 + 40 + 4 + 2, 'utf16le'); assert.deepEqual(lotType(acc), { type: 0, sub: 2 });
  // stub record (no string): type and sub 29 bytes before the end, version 43+ only
  const stub = (ver: number, t: number, sub: number) => { const b = Buffer.alloc(127); b.writeUInt16LE(ver); b.writeUInt32LE(t, 127 - 29); b.writeUInt32LE(sub, 127 - 25); return b; };
  assert.deepEqual(lotType(stub(56, 1, 70)), { type: 1, sub: 70 });
  assert.deepEqual(lotType(stub(45, 0, 0)), { type: 0, sub: 0 });
  assert.equal(lotType(stub(35, 1, 70)), null);
  // hierarchy + rules
  const h = new Hierarchy();
  const add = (src: string, asm = 'Sims3GameplayObjects') => h.add(parseClassFile(src, asm)!);
  add('namespace Sims3.Gameplay.Abstracts;\npublic class GameObject : ScriptObject, IGameObject\n{', 'Sims3GameplaySystems');
  add('namespace Sims3.Gameplay.Objects.Beds;\npublic class Bed : GameObject, IHasWorldBuilderData\n{ void PostLoadFixup() {} }');
  add('namespace Sims3.Gameplay.Objects.Beds;\npublic class Bunk : Bed, IHasWorldBuilderData\n{');
  add('namespace Sims3.Gameplay.Objects.Beds;\npublic class Crib : Bed\n{');
  add('namespace Sims3.Gameplay.Objects.Beds;\npublic class BuffetTable : GameObject\n{');
  add('namespace Sims3.Gameplay.Objects.Beds;\npublic class Buffet : BuffetTable\n{');
  add('namespace Sims3.Gameplay.Objects.A;\npublic class Lamp : GameObject, IGameObject\n{');
  add('namespace Sims3.Gameplay.Objects.A;\npublic class Hut : RabbitHole\n{');
  add('namespace Sims3.Gameplay.Objects.A;\npublic abstract class RabbitHole : GameObject\n{');
  add('namespace Sims3.Gameplay.Objects.A;\npublic class Barista : GameObject, IRoleGiver\n{');
  add('namespace Sims3.Gameplay.Objects.A;\npublic class Stairs : GameObject\n{');
  add('namespace Sims3.Gameplay.Objects.A;\npublic class StairsSpiral : Stairs\n{');
  assert.equal(pinOf(h, 'Sims3.Gameplay.Objects.Beds.Bunk', true, true), null);          // Bed lifted, wb known
  assert.equal(pinOf(h, 'Sims3.Gameplay.Objects.Beds.Bunk', false, true), 'world builder data');
  assert.equal(pinOf(h, 'Sims3.Gameplay.Objects.Beds.Crib', true, true), 'Crib');         // subclass on the pin list still pins
    assert.equal(pinOf(h, 'Sims3.Gameplay.Objects.A.Hut', true, true), 'rabbit hole');
  assert.equal(pinOf(h, 'Sims3.Gameplay.Objects.A.Barista', true, true), 'role giver');
  // hook classifier port: tables read from CloudedCore.cs; Bed RP lifted, Crib H3 PIN, Hut rabbit hole, CC override pins
  const ht = hookTables(readFileSync(join(ROOT, 'mods/ts3fixes/src/CloudedCore.cs'), 'utf8'));
  assert.equal(ht.h3.get('Bed'), 'RP'); assert.equal(ht.h3.get('Phone'), 'WF'); assert.equal(ht.h3.get('Urnstone'), 'PIN'); assert.ok(ht.h7.has('Gangway'));
  assert.equal(hookPinOf(h, ht, 'Sims3.Gameplay.Objects.Beds.Bunk', true, true), null);
  assert.equal(hookPinOf(h, ht, 'Sims3.Gameplay.Objects.Beds.Bunk', false, true), 'world builder data');
  assert.equal(hookPinOf(h, ht, 'Sims3.Gameplay.Objects.Beds.Crib', true, true), 'Crib');
  assert.equal(pinOf(h, 'Sims3.Gameplay.Objects.Beds.Buffet', true, true), null);          // §48: BuffetTable replayed, lifted
  assert.equal(hookPinOf(h, ht, 'Sims3.Gameplay.Objects.Beds.Buffet', true, true), null);
  assert.equal(hookPinOf(h, ht, 'Sims3.Gameplay.Objects.A.Hut', true, true), 'rabbit hole');
  add('namespace Cc.Mod;\npublic class Lamp2 : GameObject\n{ public override void OnStartup() {} }', 'CcMod');
  assert.equal(hookPinOf(h, ht, 'Cc.Mod.Lamp2', true, true), 'unknown scope Lamp2');
  assert.throws(() => hookTables('H3(kRulePin, "A");'));
  assert.equal(pinOf(h, 'Sims3.Gameplay.Objects.A.Lamp', true, true), null);
  assert.equal(pinOf(h, 'Sims3.Gameplay.Objects.A.Hut', true, true, true), 'rabbit hole');   // lever 1 keeps rabbit holes pinned (§43 D1/D2)
  assert.equal(venueRuleLifted('kBigPark'), true); assert.equal(venueRuleLifted('kEP10_Resort'), false); assert.equal(venueRuleLifted('kCommercialUndefined'), false);
  assert.equal(covered(h, 'Sims3.Gameplay.Objects.A.StairsSpiral', new Set()), true);    // architecture by base walk
  assert.equal(covered(h, 'Sims3.Gameplay.Objects.A.Lamp', new Set()), false);
  assert.equal(covered(h, 'Sims3.Gameplay.Objects.A.Lamp', new Set(['Lamp'])), true);
  assert.equal(flags(h, 'Sims3.Gameplay.Objects.Beds.Bunk'), 'world-start hook+wb data');
  assert.equal(flags(h, 'Sims3.Gameplay.Objects.Z.Missing'), 'class not found');
  // calibration helpers: mark lines, houseboat flag (record v69+, byte 6 from the end), hook classes
  const mk = parseMarks('ts3fixes: cloudedborn: marked lot=0x08F30051AE9960F0 objects=105 random=0 classes A,B\nts3fixes: cloudedborn: refused lot=0x8F30052956C2AB0 objects=149 rules: houseboat\nts3fixes: cloudedborn: refused lot=0x08F30052956C2AB0 objects=1 rules: other\n');
  assert.deepEqual([...mk.keys()], ['0x08F30051AE9960F0', '0x08F30052956C2AB0']);
  assert.equal(mk.get('0x08F30052956C2AB0')!.why, 'houseboat');   // first sighting wins, short ids padded
  assert.equal(mk.get('0x08F30051AE9960F0')!.n, 105);
  const rec69 = Buffer.alloc(60); rec69.writeUInt16LE(69, 0); rec69[rec69.length - 6] = 1;
  assert.equal(isHouseboatLot(rec69), true);
  rec69.writeUInt16LE(45, 0); assert.equal(isHouseboatLot(rec69), false);
  // lever 2 units: 3 hull docks + 2 houseboat lots born -> 2 units; the third dock reads 'unit partner refused'; houseboat pins lift only with --houseboats
  const row = (hull: boolean, hbLot: boolean): LotRow => ({ world: 'w', lot: 'l', kind: '', venue: '', objects: 1, born: 'yes', reason: '', uncovered: new Map(), hull, hbLot });
  const u = unitCap([row(true, false), row(true, false), row(true, false), row(false, true), row(false, true), row(false, false)]);
  assert.deepEqual(u.map(r => r.born), ['yes', 'yes', 'no', 'yes', 'yes', 'yes']);
  assert.equal(u[2].reason, 'unit partner refused');
  { const base = { world: 'w', lot: 'l', kind: 'dock', venue: 'kEP10_Port', objects: 3, born: 'yes', reason: '', uncovered: new Map([['X', 1]]) } as LotRow;   // houseboat exclusion (Rodney 12-08)
    for (const [k, v] of [['houseboat', ''], ['dock', ''], ['empty', 'kEP10_Port'], ['dock', 'kEP10_Port']]) assert.equal(hbExcluded(k, v), true);
    for (const [k, v] of [['residential', ''], ['community', 'kBeach'], ['apartment', 'kEP9_Apartment'], ['empty', '']]) assert.equal(hbExcluded(k, v), false);
    const e = excludeHb(base); assert.equal(e.excluded, true); assert.equal(e.born, 'no'); assert.equal(e.reason, HB_EXCL); assert.equal(e.uncovered.size, 0); assert.equal(e.bornKeep, 'no');
    HB.on = true; assert.equal(hbExcluded('houseboat', 'kEP10_Port'), false); HB.on = false; }
  assert.equal(pinLifted('Gangway', false, false), false); HB.on = true;
  assert.equal(pinLifted('Gangway', false, false), true); assert.equal(pinLifted('Houseboat', false, false), true); HB.on = false;
  // §48: apartment pins drop only with --desim --apartments and only on apartment lots
  assert.equal(aptLifted('apartment'), false); DS.desim = true; assert.equal(aptLifted('apartment'), false); DS.apt = true;
  assert.equal(aptLifted('apartment'), true); assert.equal(aptLifted('residential'), false);
  assert.equal(aptByMarker(0, true), true); assert.equal(aptByMarker(1, true), false); assert.equal(aptByMarker(0, false), false); assert.equal(aptByMarker(undefined, true), false);
  assert.deepEqual(dropApt('apartment', ['BuildableShell', 'TV']), ['TV']); assert.deepEqual(dropApt('community', ['BuildableShell']), ['BuildableShell']); DS.desim = DS.apt = false;
  // --ownables: Vehicle / BikeRack / Crib lift only with the flag
  // --reader-proxy: only the proxy families leave the pin list, and only with the flag
  assert.deepEqual(proxyPins(['rabbit hole', 'Scrap']), ['rabbit hole', 'Scrap']); RP.on = true;
  assert.deepEqual(proxyPins(['rabbit hole', 'role giver', 'resident vehicle', 'BuildableShell', 'Scrap', 'urnstone']), ['BuildableShell', 'Scrap', 'urnstone']); RP.on = false;
  assert.equal(pinLifted('StereoCommunity', true, true), true); CALIB.on = true; assert.equal(pinLifted('StereoCommunity', true, true), false); assert.equal(pinLifted('TV', true, true), true); CALIB.on = false;
  // --tombs / --festivals: each lifts only its own keys, only with its flag (§70)
  assert.equal(pinLifted('TombRoomMarker', true, true), false); assert.equal(specialLifted('SeasonalLotMarker'), false); SP.tombs = true;
  assert.equal(pinLifted('KeystonePanel', true, true), true); assert.equal(specialLifted('SeasonalLotMarker'), false); SP.tombs = false; SP.festivals = true;
  assert.equal(specialLifted('SeasonalLotMarker'), true); assert.equal(specialLifted('TreasureSpawnPoint'), false); SP.festivals = false;
  // §63: HorseJump always lifted; future replays and vacation spawners only with their flags; residential role givers no pin
  assert.equal(pinLifted('HorseJump', false, false), true); assert.equal(pinLifted('TubeElevator', true, true), false);
  FR.on = true; assert.equal(pinLifted('TubeElevator', true, true), true); assert.equal(pinLifted('HoloGraphicPlantObject', true, true), true); FR.on = false;
  assert.equal(pinLifted('ObjectSpawner', true, false), false); SPW.on = true; assert.equal(pinLifted('ObjectSpawner', true, false), true); SPW.on = false;
  assert.equal(pinLifted('DigitalFishTank', true, false), false); SR.on = true; assert.equal(pinLifted('MinorPetBirdLarge', true, false), true); SR.on = false;
  assert.equal(pinLifted('TimePortal', true, true), false); TP.on = true; assert.equal(pinLifted('TimePortal', true, true), true); TP.on = false;
  CUR.community = false; assert.equal(pinOf(h, 'Sims3.Gameplay.Objects.A.Barista', true, true), null); CUR.community = true;
  assert.equal(residentCarPins(true, true), true); HHP.on = true; assert.equal(residentCarPins(true, true), false); assert.equal(residentCarPins(false, true), false); HHP.on = false;   // GC-12
  assert.equal(statuePin(true), 'time statue'); TS.on = true; assert.equal(statuePin(true), ''); TS.on = false; assert.equal(statuePin(false), '');   // §72
  assert.equal(specialLifted('urnstone'), false); UR.on = true; assert.equal(specialLifted('urnstone'), true); assert.equal(specialLifted('Urnstone'), true); assert.equal(specialLifted('Piano'), false); UR.on = false;   // §71.6
  assert.equal(pinLifted('Crib', true, true), false); OWN.on = true;
  assert.equal(pinLifted('Crib', true, true), true); assert.equal(pinLifted('Vehicle', true, true), true); assert.equal(pinLifted('BuildableShell', true, true), false); OWN.on = false;
  const hk = new Hierarchy(), hadd = (src: string) => hk.add(parseClassFile(src, 'Sims3GameplayObjects')!);
  hadd('namespace N;\npublic class GameObject : ScriptObject\n{ public override void OnStartup() {} }');
  hadd('namespace N;\npublic class Plain : GameObject\n{');
  hadd('namespace N;\npublic class Spawny : ObjectSpawner\n{');
  hadd('namespace N;\npublic class ObjectSpawner : GameObject\n{');
  hadd('namespace N;\npublic class Loud : GameObject, IHasWorldBuilderData\n{ public static void PostWorldInit() {} public override void OnLoad() {} }');
  assert.deepEqual(hooksOf(hk, 'N.Plain'), ['none']);              // GameObject's own override does not count for every object
  assert.deepEqual(hooksOf(hk, 'N.Spawny'), ['H6']);
  assert.deepEqual(hooksOf(hk, 'N.Loud'), ['H2', 'H3', 'H4']);
  assert.deepEqual(hooksOf(hk, 'N.Missing'), ['unknown']);
  // the three calibration worlds: committed scan CSV (would_born) against the game's mark lines (fixture), venue-unknown lots left out
  const scan = join(ROOT, 'docs/data/clouded-world-scan-1205.csv'), fx = join(ROOT, 'docs/data/clouded-marks-fixture-1205.csv');
  if (existsSync(scan) && existsSync(fx)) {
    const off = new Map(readFileSync(scan, 'utf8').split(/\r?\n/).slice(1).filter(Boolean).map(l => { const c = l.split(','); return [lotKey(c[1]), c[5]] as const; }));
    const st = new Map<string, { n: number; ok: number }>();
    for (const l of readFileSync(fx, 'utf8').split(/\r?\n/).slice(1).filter(Boolean)) {
      const [w, lot, g] = l.split(','), o = off.get(lotKey(lot)); if (o === undefined || o === 'venue?') continue;
      const s = st.get(w) ?? { n: 0, ok: 0 }; s.n++; if ((o === 'yes') === (g === 'marked')) s.ok++; st.set(w, s);
    }
    const floor: Record<string, number> = { 'Sunset Valley.world': 0.95, 'Bridgeport.world': 0.99, 'IslaParadiso.world': 0.97 };
    for (const [w, f] of Object.entries(floor)) { const s = st.get(w)!; assert.ok(s && s.ok / s.n >= f, `${w}: offline verdict agrees with the game on ${s?.ok}/${s?.n}, floor ${f}`); }
  }
  // GC-6 behaviour columns
  const bm = parseBehaviour(['h', 'Oven,S,TIMED,1,0,0,0,0,0,0', 'Dragon,S,LISTENER,0,0,1,0,0,0,1', 'Rug,S,INERT,0,0,0,0,0,0,0'].join('\n'));
  assert.deepEqual(behaviourColumns(new Map([['A.Oven', 2], ['Dragon', 1], ['B.Rug', 1], ['Mystery', 4]]), bm), { buckets: 'INERTx1;LISTENERx1;TIMEDx1', unscanned: 1 });
  assert.deepEqual(behaviourColumns(new Map(), bm), { buckets: '', unscanned: 0 });
  console.log('clouded-world-scan self-check ok');
}

// ---- calibration against the game's own marks --------------------------------------------------------------------------
// Game verdict per lot from `cloudedborn: marked|refused lot=0x...` lines (first sighting wins). Offline `venue?` counts as
// excluded from the agreement figure and counted apart: Sunset Valley (record v32) holds no venue sub type, 8 of its 11 community lots with unknown venue were refused and 3 marked.
const lotKey = (s: string) => '0x' + s.replace(/^0x/i, '').toUpperCase().padStart(16, '0');
export function parseMarks(text: string): Map<string, { yes: boolean; why: string; n: number }> {
  const out = new Map<string, { yes: boolean; why: string; n: number }>();
  for (const l of text.split(/\r?\n/)) {
    const m = /cloudedborn: (marked|refused) lot=(0x[0-9A-Fa-f]+)(?: objects=(\d+))?(?: rules: (.*))?/.exec(l);
    if (m && !out.has(lotKey(m[2]))) out.set(lotKey(m[2]), { yes: m[1] === 'marked', why: (m[4] ?? "").trim(), n: Number(m[3] ?? -1) });
  }
  return out;
}
export function calibrate(rows: LotRow[], logs: string[], outFile?: string) {
  const game = new Map<string, { yes: boolean; why: string; n: number }>();
  for (const f of logs) for (const [k, v] of parseMarks(readFileSync(f, 'utf8'))) game.set(k, v);
  const lines = ['world,lot,game,offline,offline_reason,game_reason,kind,offline_objects,game_objects'];
  const per = new Map<string, { n: number; agree: number; over: number; under: number; unk: number }>();
  const known = new Set(rows.map(r => lotKey(r.lot)));
  for (const r of rows) {
    const g = game.get(lotKey(r.lot)); if (!g) continue;
    const off = r.born === 'yes', st = per.get(r.world) ?? { n: 0, agree: 0, over: 0, under: 0, unk: 0 };
    if (r.born === 'venue?') { st.unk++; per.set(r.world, st); continue; }
    st.n++; if (off === g.yes) st.agree++; else if (off) st.over++; else st.under++; per.set(r.world, st);
    if (off !== g.yes) lines.push([r.world, r.lot, g.yes ? 'marked' : 'refused', r.born, r.reason, g.why, r.kind, r.objects, g.n].map(v => /[",]/.test(v) ? `"${v.replace(/"/g, '""')}"` : v).join(','));
  }
  for (const [w, s] of per) console.log(`CAL ${w} | game lots ${s.n + s.unk} | venue unknown ${s.unk} | agree ${s.agree} of ${s.n} (${(100 * s.agree / s.n).toFixed(1)}%) | offline too generous ${s.over} | too strict ${s.under}`);
  console.log(`CAL logged lots without an offline row: ${[...game.keys()].filter(k => !known.has(k)).length}`);
  if (outFile) writeFileSync(outFile, lines.join('\n') + '\n');
}

// GC-6: per lot, the predicted generic-object bucket of each uncovered class (store / Mods assembly scan), 'Class=BUCKET' by count of classes; classes the scan did not see are counted
export function behaviourColumns(uncovered: Map<string, number>, beh: Map<string, Beh>): { buckets: string; unscanned: number } {
  const per = new Map<string, number>(); let unscanned = 0;
  for (const c of uncovered.keys()) { const b = beh.get(c.split('.').pop()!); if (!b) unscanned++; else per.set(b.bucket, (per.get(b.bucket) ?? 0) + 1); }
  return { buckets: [...per].sort().map(([k, n]) => `${k}x${n}`).join(';'), unscanned };
}

// ---- main ---------------------------------------------------------------------------------------------------------
if (import.meta.main) {
  const { values: a } = parseArgs({ options: { 'self-check': { type: 'boolean' }, game: { type: 'string' }, decomp: { type: 'string' }, seen: { type: 'string' },
    out: { type: 'string' }, houseboats: { type: 'boolean' }, worlds: { type: 'string' }, atlas: { type: 'string' }, 'cc-dir': { type: 'string' }, 'wb-known': { type: 'boolean' }, 'extra-files': { type: 'string' }, logs: { type: 'string' }, 'cal-out': { type: 'string' }, 'hooks-out': { type: 'string' }, 'disagree-out': { type: 'string' }, ownables: { type: 'boolean' }, 'world-types': { type: 'boolean' }, lever3b: { type: 'boolean' }, desim: { type: 'boolean' }, apartments: { type: 'boolean' }, 'reader-proxy': { type: 'boolean' }, tombs: { type: 'boolean' }, festivals: { type: 'boolean' }, 'calib-rules': { type: 'boolean' }, 'future-replays': { type: 'boolean' }, spawners: { type: 'boolean' }, 'small-replays': { type: 'boolean' }, 'time-portal': { type: 'boolean' }, 'household-plan': { type: 'boolean' }, urns: { type: 'boolean' }, 'time-statue': { type: 'boolean' }, 'script-halves': { type: 'boolean' }, behaviour: { type: 'string' } } });
  if (a['self-check']) { selfCheck(); process.exit(0); }
  WBFORCE.on = !!a['wb-known']; CALIB.on = !!a['calib-rules']; HB.on = !!a.houseboats; OWN.on = !!a.ownables; SP.tombs = !!a.tombs; SP.festivals = !!a.festivals; FR.on = !!a['future-replays']; SPW.on = !!a.spawners; SR.on = !!a['small-replays']; TP.on = !!a['time-portal']; HHP.on = !!a['household-plan']; UR.on = !!a.urns; TS.on = !!a['time-statue']; RP.on = !!a['reader-proxy']; DS.desim = !!a.desim; DS.apt = !!a.apartments;
  if (DS.apt && !DS.desim) throw new Error('--apartments needs --desim');
  const game = a.game ?? 'C:/Program Files (x86)/Steam/steamapps/common/The Sims 3';
  const decomp = a.decomp ?? join(ROOT, 'game-copy/decompiled');
  const atlas = a.atlas ?? (existsSync(join(ROOT, '../boundless-atlas/tools/lot-census.ts')) ? join(ROOT, '../boundless-atlas') : null);
  const seen = new Set(existsSync(a.seen ?? '') ? readFileSync(a.seen!, 'utf8').split(/\r?\n/).filter(Boolean) : []);
  const files: string[] = [];
  for (const d of ['', ...readdirSync(game).filter(d => /^(EP|SP)\d+$/.test(d))]) {
    const wd = join(game, d, 'GameData/Shared/NonPackaged/Worlds');
    if (existsSync(wd)) for (const f of readdirSync(wd)) if (f.endsWith('.world') && (!a.worlds || a.worlds.split(',').includes(f))) files.push(join(wd, f));
  }
  for (const x of (a["extra-files"] ?? "").split(",").filter(Boolean)) files.push(x); // a save .nhd: the save's lots and objects
  const t0 = Date.now(), h = Hierarchy.load(decomp), product = productClasses(game, a['cc-dir'] ? a['cc-dir'].split(',') : []);
  { const by = new Map<string, number>(); for (const o of CC_OVERRIDES) { const k = `${o.file}: ${o.from} -> ${o.to}`; by.set(k, (by.get(k) ?? 0) + 1); } for (const [k, n] of by) console.log(`CC class ${k} x${n}`); }
  const tn: Tuning = { commercial: enumNames(decomp, 'CommercialLotSubType'), residential: enumNames(decomp, 'ResidentialLotSubType') };
  console.log(`classes ${h.byFull.size}, products ${product.size}, worlds ${files.length}, seen ${seen.size}, atlas ${atlas ? 'yes' : 'no'} (${Date.now() - t0} ms)`);
  let rows: LotRow[] = [];
  const ht = hookTables(readFileSync(join(ROOT, 'mods/ts3fixes/src/CloudedCore.cs'), 'utf8'));
  const halves = new Map<string, Map<string, number>>();
  for (const f of files) { const sf = await scriptFacts(readFileSync(f), atlas, a['script-halves'] ? h : undefined); if (sf) halves.set(basename(f), sf.standalone); rows.push(...scanWorld(f, product, h, seen, sf, tn, ht, !!a['world-types'] || !!a.lever3b, !!a.lever3b, !!a.desim)); }
  // houseboats parked for the next RC: out of every count, one EXCLUDED line per world, rows kept in the CSV (reason column)
  const hbEx = rows.filter(r => r.excluded); rows = rows.filter(r => !r.excluded);
  for (const w of [...new Set(hbEx.map(r => r.world))]) { const e = hbEx.filter(r => r.world === w);
    console.log(`EXCLUDED ${w} | ${HB_EXCL} | lots ${e.length} (houseboat lots ${e.filter(r => r.hbLot).length}, port lots ${e.filter(r => r.venue === 'kEP10_Port').length}, docks with hull/gangway ${e.filter(r => r.kind === 'dock' || r.hull).length}) | objects ${e.reduce((s, r) => s + r.objects, 0)} | not a failure, not a holder`); }
  const beh = a.behaviour ? parseBehaviour(readFileSync(a.behaviour, 'utf8')) : null;
  if (beh) for (const r of rows) { const c = behaviourColumns(r.uncovered, beh); r.behaviour = c.buckets; r.behUnscanned = c.unscanned; }
  if (a.logs) calibrate(rows, a.logs.split(','), a['cal-out']);
  const esc = (s: string) => /[",]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s;
  const csv = ['world,lot,kind,venue,objects,would_born,reason,would_born_hooks,reason_hooks,uncovered_classes,would_born_venues,reason_venues,hook_pins,class_pins,occupied,would_born_keep,reason_keep,kept_objects,would_born_proxy,reason_proxy' + (beh ? ',beh_buckets,beh_unscanned' : '')].concat(rows.concat(hbEx).map(r => [r.world, r.lot, r.kind, r.venue, r.objects, r.born, r.reason, r.bornHooks ?? '', r.reasonHooks ?? '',
    [...r.uncovered].sort((x, y) => y[1] - x[1]).map(([c, n]) => `${c.split('.').pop()}x${n}`).join(';'), r.bornVenues, r.reasonVenues, (r.hookPins ?? []).join(';'), (r.classPins ?? []).join(';'), r.occupied ?? '', r.bornKeep ?? '', r.reasonKeep ?? '', r.kept ?? 0, r.bornProxy ?? '', r.reasonProxy ?? '', ...(beh ? [r.behaviour ?? '', r.behUnscanned ?? 0] : [])].map(v => esc(String(v))).join(','))).join('\n') + '\n';
  if (a.out) writeFileSync(a.out, csv);
  if (a['script-halves']) for (const [w, m] of halves) for (const l of scriptHalves(rows.filter(r => r.world === w), m)) console.log(`HALVES ${w} | ${l}`);
  // summary per world + ranked uncovered classes (lots, objects, flags)
  const agg = new Map<string, { lots: number; objs: number; worlds: Set<string> }>();
  const seenFam = new Set([...seen].map(c => h.bySimple.get(c)).filter(Boolean).map(c => family(h, c!.full)));
  for (const w of [...new Set(rows.map(r => r.world))]) {
    const rs = rows.filter(r => r.world === w), by = (k: string) => rs.filter(r => r.born === k).length;
    const kinds = new Map<string, number>(); rs.forEach(r => kinds.set(r.kind, (kinds.get(r.kind) ?? 0) + 1));
    const unc = new Map<string, number>(); rs.forEach(r => r.uncovered.forEach((n, c) => unc.set(c, (unc.get(c) ?? 0) + 1)));
    const byH = (k: string) => rs.filter(r => r.bornHooks === k).length;
    const gain = rs.filter(r => r.bornKeep === 'yes' && (r.bornHooks ?? r.born) !== 'yes');
    if (RP.on) { const pg = rs.filter(r => r.bornProxy === 'yes' && (r.bornHooks ?? r.born) !== 'yes');
      console.log(`PROXY ${w} | reader proxy on: born yes ${rs.filter(r => r.bornProxy === 'yes').length} (+${pg.length} lots, +${pg.reduce((s, r) => s + r.objects, 0)} objects clouded, 0 kept) | still held: ${[...rs.filter(r => r.bornProxy !== 'yes').reduce((m, r) => m.set(r.reasonProxy!, (m.get(r.reasonProxy!) ?? 0) + 1), new Map<string, number>())].sort((x, y) => y[1] - x[1]).slice(0, 4).map(([k, n]) => `${k} ${n}`).join('; ')}`); }
    console.log(`KEEP ${w} | keep lever on: born yes ${rs.filter(r => r.bornKeep === 'yes').length} (+${gain.length} lots, +${gain.reduce((s, r) => s + r.objects - (r.kept ?? 0), 0)} objects clouded, ${gain.reduce((s, r) => s + (r.kept ?? 0), 0)} kept)`);
    console.log(`WORLD ${w} | lots ${rs.length} | born yes ${by('yes')} venue? ${by('venue?')} no ${by('no')} | hooks: yes ${byH('yes')} venue? ${byH('venue?')} no ${byH('no')} | venues lever on: born yes ${rs.filter(r => r.bornVenues === 'yes').length} (+${rs.filter(r => r.bornVenues === 'yes' && r.born !== 'yes').length} lots, +${rs.filter(r => r.bornVenues === 'yes' && r.born !== 'yes').reduce((n, r) => n + r.objects, 0)} objects) | kinds ${[...kinds].map(([k, n]) => `${k} ${n}`).join(', ')} | uncovered classes ${unc.size}: ${[...unc].sort((x, y) => y[1] - x[1]).slice(0, 6).map(([c, n]) => `${c.split('.').pop()} ${n}`).join(', ')}`);
    rs.forEach(r => r.uncovered.forEach((n, c) => { const v = agg.get(c) ?? { lots: 0, objs: 0, worlds: new Set() }; v.lots++; v.objs += n; v.worlds.add(w.replace('.world', '')); agg.set(c, v); }));
  }
  // cloudedhooks: disagree, offline (class lists vs hook classifier), per class with the lots it decides
  const dis = new Map<string, { lots: number; flips: number; worlds: Set<string> }>();
  for (const r of rows) for (const d of r.disagree ?? []) { const v = dis.get(d) ?? { lots: 0, flips: 0, worlds: new Set() }; v.lots++; if (r.born !== r.bornHooks) v.flips++; v.worlds.add(r.world.replace('.world', '')); dis.set(d, v); }
  for (const [d, v] of [...dis].sort((x, y) => y[1].flips - x[1].flips || y[1].lots - x[1].lots)) console.log(`DISAGREE ${d} | lots ${v.lots} | born flips ${v.flips} | ${[...v.worlds].join('/')}`);
  if (a['disagree-out']) writeFileSync(a['disagree-out'], ['class,lots,born_flips,worlds', ...[...dis].map(([d, v]) => [d, v.lots, v.flips, [...v.worlds].join('/')].map(x => esc(String(x))).join(','))].join('\n') + '\n');
  // uncovered classes grouped by gap A's hook table (only lots the offline rules would still let be born)
  const byHook = new Map<string, { classes: Set<string>; lots: Set<string> }>(), hookOfCls = new Map<string, string[]>();
  for (const r of rows) for (const c of r.uncovered.keys()) {
    if (!hookOfCls.has(c)) hookOfCls.set(c, hooksOf(h, c));
    for (const k of hookOfCls.get(c)!) { const v = byHook.get(k) ?? { classes: new Set(), lots: new Set() }; v.classes.add(c); v.lots.add(r.lot); byHook.set(k, v); }
  }
  for (const [k, v] of [...byHook].sort()) console.log(`HOOK ${k} | classes ${v.classes.size} | lots ${v.lots.size} | ${HOOK_RULE[k]}`);
  if (a['hooks-out']) writeFileSync(a['hooks-out'], 'class,family,hooks,rule,lots,objects,worlds\n' + [...agg].sort((x, y) => y[1].lots - x[1].lots).map(([c, v]) => {
    const hk = hookOfCls.get(c) ?? hooksOf(h, c);
    return [c.split('.').pop()!, family(h, c), hk.join('+'), hk.map(k => HOOK_RULE[k]).join(' / '), v.lots, v.objs, [...v.worlds].join('/')].map(x => esc(String(x))).join(',');
  }).join('\n') + '\n');
  const risky = [...agg].filter(([c]) => !seenFam.has(family(h, c)) || flags(h, c));
  console.log(`UNCOVERED ${agg.size} classes; new family or flagged ${risky.length}; seen families ${seenFam.size}`);
  for (const [c, v] of risky.sort((x, y) => y[1].lots - x[1].lots).slice(0, Number(process.env.SCAN_TOP ?? 60)))
    console.log(`CLASS ${c} | lots ${v.lots} | objects ${v.objs} | worlds ${[...v.worlds].join('/')} | family ${family(h, c)}${seenFam.has(family(h, c)) ? ' (seen)' : ' (new)'} | ${flags(h, c) || '-'}`);
}
