// Offline self-check of docs/370 §242 (docs/1056 H15, lane T4): the token / seen-set prune rule of
// mods/ts3fixes/src/TokenPruneCore.cs (referenced token kept, dead unreferenced dropped, cap, cadence, quit), and the game-side
// wiring by text (switch off = one bool at every entry, quit clears, call sites). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/tokenprune/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'tokenprune-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'TokenPruneTest.cs'), src('TokenPruneCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

const read = (n: string) => readFileSync(src(n), 'utf8').replace(/\r\n/g, '\n');   // CRLF checkouts: the pins use LF
const tp = read('TokenPrune.cs'), core = read('TokenPruneCore.cs'), rc = read('CloudedRecloud.cs'), born = read('CloudedBorn.cs');
const cd = read('CloudedCreate.cs'), mg = read('ModGuard.cs'), rt = read('CloudedRecloudTrigger.cs'), inst = read('Instantiator.cs'), fixes = read('Fixes.cs');
const drpl = read('DeadRefsPerLot.cs');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
const body = (s: string, head: string) => { const i = s.indexOf(head); if (i < 0) return ''; const j = s.indexOf('\n        }\n', i); return s.slice(i, j < 0 ? undefined : j); };
const quit = body(tp, 'static void TkpWorldQuit()');
const shape: [string, boolean][] = [
  ['switch default off', /\[Tunable\] public static bool kCloudedTokenPrune = false;/.test(inst) && bf.includes('<kCloudedTokenPrune value="False" />')],
  ['switch name maps to the tunable', fixes.includes('case "cloudedtokenprune": return Instantiator.kCloudedTokenPrune;') && tp.includes('static bool TkpOn() { return ShortcutOn("cloudedtokenprune"); }')],
  ['every slot is the placeholder (names only)', (core.match(/public const int kSlot\w+ = kSlotTbd;/g) || []).length === 6 && core.includes('public const int kSlotTbd = -1;')],
  // off: one bool, nothing recorded or cleared
  ['off: the seed records nothing', tp.includes('static void TkpSeedLot(ulong lot) { if (TkpOn()) sTkp.SeedLot(lot); }')],
  ['off: the tick returns at once', /static void TkpTick\(\)\s*\{\s*if \(!TkpOn\(\)\) return;/.test(tp)],
  ['off: a full set is not counted', /static void TkpSeenFull\(\)\s*\{\s*if \(!TkpOn\(\)\) return;/.test(tp)],
  ['off: quit clears only our own state', /bool on = TkpOn\(\);\s*if \(on\)\s*\{/.test(quit) && (quit.match(/\.Clear\(\)/g) || []).length === 8 && /\}\s*sTkp\.Quit\(\);\s*sTkpCdDrop\.Clear\(\); sTkpMgDrop\.Clear\(\); sTkpGone\.Clear\(\);/.test(quit)],
  // quit clears (MEM-M5, MEM-M6): what must survive stays
  ['quit: trips, served orders, seen sets', quit.includes('sRhHhTrips.Clear();') && quit.includes('sSvcDone.Clear();') && quit.includes('sMgCreator.Clear(); sCdSeen.Clear();')],
  ['quit: commute lines kept while a baseline is armed', quit.includes('if (sRhHhCommuteBase == null) { n += sRhHhCommutes.Count; sRhHhCommutes.Clear(); }') && !/sRhHhCommuteBase = [^=]/.test(quit)],
  ['quit hook: before RcWorldQuit drops the maps', /UdReset\(\); RhReset\(\);\n\s*TkpWorldQuit\(\);[^\n]*\n\s*RcWorldQuit\(\);/.test(born)],
  ['token maps still dropped at quit and load (switch or not)', /static void RcWorldQuit\(\)[^]*?RcDropTokens\(\);/.test(rc) && /static void RcWorldLoaded\(\)[^]*?RcDropTokens\(\);/.test(rc)],
  // the prune runs only between ops, on the four maps with a permanent death
  ['prune only while idle', tp.includes('if (sRcJob != null || sRcSlice != null || sFpoIt != null || sFpoId != 0 || sRcDamaged || sSaveBarrier || SaveInProgress()) return;')],
  ['out lots are the re-clouded lots', tp.includes('c.MinOut(sRcLots.Keys)')],
  ['four maps, desc and household left', /case 0: return sRcTokObject; case 1: return sRcTokSim; case 2: return sRcTokLot; case 3: return sRcTokPruned;/.test(tp) && !/TkpMap[^]*sRcTokDesc/.test(tp) && !/TkpMap[^]*sRcTokHh/.test(tp)],
  ['dead = destroyed game object', tp.includes('GameObject g = o as GameObject; return g != null && g.HasBeenDestroyed;')],
  ['seen prune never during our own creates', tp.includes('else if (sCdOwn > 0) return;')],
  ['an object being made is alive', tp.includes('CloudedHouseboatsCore.Fallback(Simulator.GetProxy(og), Simulator.GetProxyPreInit(og))') && tp.includes('catch (Exception) { return false; }')],
  // seen-set ids: proven destroyed only (review 7954082504); a paged-out id (no proxy, same id at page-in) never counts
  ['seen id dead = recorded destroy, no out lot, no live object', /bool gone = sTkpGone\.ContainsKey\(id\);\s*if \(!gone\) return false;/.test(tp) && tp.includes('bool live = p != null && (g == null || !g.HasBeenDestroyed);') && tp.includes('return TokenPruneCore.IdDead(gone, sTkp.Out.Has(id), live);') && !/if \(p == null\) return true;/.test(tp)],
  ['destroy record: game destroys only, not our drop or a frozen lot', tp.includes('TokenPruneCore.RecordDestroy(sMgOwn > 0 || sRcSlice != null || sFpoId != 0, g != null && g.HasBeenDestroyed, inSet, sTkpGone.Count)') && /static void TkpDestroyed\(object o, ulong id\)\s*\{\s*if \(id == 0 \|\| !TkpOn\(\)\) return;/.test(tp)],
  ['destroy hook records after EA\'s Destroy (not a tombstoned one)', /try \{ DestroyOrig\(\); \} finally \{ sMgDying = was; \}[^]*?FpoDestroyNote\(this, id\);[^\n]*\n\s*TkpDestroyed\(this, id\);/.test(drpl) && (drpl.match(/TkpDestroyed\(/g) || []).length === 1 && drpl.indexOf('MgDestroy(this, id)) return;') < drpl.indexOf('TkpDestroyed(this, id)')],
  ['out ids synced from every out lot before a seen step', tp.includes('else if (!TkpOutSync(c)) return;') && tp.includes('c.Out.Sync(sRcLots, sTkpOutDropped, sTkpOutCensus);') && tp.includes('delegate (RcLot r) { return r.Dropped; }') && tp.includes('delegate (RcLot r) { return r.Census; }')],
  ['the drop ids are the out lot\'s', rc.includes('r.Dropped = new List<ulong>(s.Vector); r.Dropped.AddRange(s.NativeOnly);') && rc.includes('r.Census = s.Before;')],
  ['the drop runs inside sMgOwn', /sMgOwn\+\+;[^\n]*\n[^]*?g\.Destroy\(\); s\.Destroyed\+\+;[^]*?finally \{ sMgOwn--;/.test(rc)],
  // call sites
  ['seed numbered right before RcSeed', rc.includes('try { TkpSeedLot(id); seeded = RcSeed(kinds, seedTm); }') && (rc.match(/RcSeed\(kinds, seedTm\)/g) || []).length === 1],
  ['tick at the start of RtStep', /static void RtStep\(\)\s*\{\s*TkpTick\(\);/.test(rt)],
  ['full sets counted', cd.includes('if (sCdSeen.Count < kCdPendingMax) sCdSeen[g] = true; else TkpSeenFull(); return; }') && /if \(!MgLogOn\(\)\) return;\s*if \(sMgCreator\.Count >= kMgMax\) \{ TkpSeenFull\(\); return; \}/.test(mg)],
  ['tokens written only by the seed', (rc.match(/sRcTok(Object|Sim|Desc|Hh|Lot)\[[^\]]+\] = /g) || []).length === 5 && (rc.match(/sRcTokPruned\[[^\]]+\] = /g) || []).length === 1],
  ['the seed skips destroyed objects', /foreach \(GameObject o in Sims3\.Gameplay\.Queries\.GetObjects<GameObject>\(\)\)\s*\{\s*if \(o == null \|\| o\.HasBeenDestroyed\) continue;/.test(rc)],
  ['nothing of ours in a save', !/Persistable/.test(tp + core)],
];
let bad = 0;
for (const [n, ok] of shape) if (!ok) { console.log('FAIL shape: ' + n); bad++; }
if (bad) process.exit(1);
console.log(`tokenprune source shape ok (${shape.length} checks)`);
