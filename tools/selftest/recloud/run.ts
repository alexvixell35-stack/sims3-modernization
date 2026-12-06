// Offline self-check of the re-cloud rules (mods/ts3fixes/src/RecloudCore.cs, docs/370 §75): page set (kept inventory, the
// Atlas 169 vs 167 case), census, D3 unchanged and save page-in, pick order, D1 token key. Then one mutation per rule is
// compiled from a copy of the core and must FAIL (a mutation that passes = the test does not guard that rule).
// Windows (.NET Framework csc).
//   node tools/selftest/recloud/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'RecloudTest.cs');
const core = join(ROOT, 'mods', 'ts3fixes', 'src', 'RecloudCore.cs');

function build(src: string, exe: string) {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', '/warnaserror+', `/out:${exe}`, test, src], { stdio: 'inherit' });
}

const exe = join(out, 'recloud-test.exe');
build(core, exe);
execFileSync(exe, [], { stdio: 'inherit' });

// one mutation per rule: [name, exact text in RecloudCore.cs, replacement]
const MUTATIONS: [string, string, string][] = [
  ['grown counts kept items', 'keptIds.Contains(v)) continue;', 'false) continue;'],
  ['paged save census counts listed spawns', 'out id) && listed.Contains(id)) continue;', 'out id) && false) continue;'],
  ['paged save census without the page', 'List<string> r = new List<string>(page);', 'List<string> r = new List<string>();'],
  ['grown ignores new ids', 'if (had.ContainsKey(id)) continue;', 'if (!had.ContainsKey(id) || had.ContainsKey(id)) continue;'],
  ["seed maps the 0-based AddObject slot (rc1k off-by-one)", "return addObjectSlot + 1;", "return addObjectSlot;"],
  ["retry every frame", "return g < kRetryGapMinUs ? kRetryGapMinUs", "return g < kRetryGapMinUs ? 0"],
  ["retry gap uncapped", "g > kRetryGapMaxUs ? kRetryGapMaxUs : g", "g"],
  ['kept inventory written inline (pre-option-B Seed, Atlas 169/167)', 'return kind != kPaged;', 'return kind != kPaged && kind != kKeptInventory;'],
  ['unknown inventory owner not household', 'if (!nodes.TryGetValue(up, out u) || u.IsSim) return kHousehold;', 'if (!nodes.TryGetValue(up, out u)) return kOutside; if (u.IsSim) return kHousehold;'],
  ['riding treated as kept', 'return hop > 0 ? kRiding : viaInv', 'return hop > 99 ? kRiding : viaInv'],
  ['RC1b census rule (a moved or state-changed object counts as unchanged)', 'int kept) { return false; }', 'int kept) { return kept == 0 && bornBaseline != null && SameLines(atRecloud, bornBaseline); }'],
  ['pose ignores position', '{0}@{1:F2},{2:F2},{3:F2}/{4:F2},{5:F2}', '{0}@{2:F2},{3:F2}/{4:F2},{5:F2}'],
  ['save pages in born rows too', 'return pagedState >= 0 && (pagedState & kClPaged) != 0;', 'return pagedState >= 0;'],
  ['census multiset ignores twins', 'return a != null && b != null && a.Count == b.Count && Missing(a, b).Count == 0;', 'return a != null && b != null && Missing(a, b).Count == 0 && Missing(b, a).Count == 0 || (a != null && b != null && a.Count != b.Count && Missing(b, a).Count == 0);'],
  ['Sim keyed by ObjectId', 'if (sim) return kTokSim;', 'if (sim) return kTokObject;'],
  ['candidate * accepted anywhere', 'if (i != ps.Length - 1) return null; ids.Add(0);', 'ids.Add(0);'],
  ['candidate zero id accepted', 'out id) || id == 0) return null;', 'out id)) return null;'],
  ['lot keyed by ObjectId', 'if (lot) return kTokLot;', 'if (lot && !gameObject) return kTokLot;'],
  ['pick ignores changed', 'return changed ? 0 : hasBaseline ? 1 : 2;', 'return hasBaseline ? 1 : 2;'],
  ['pick order in world order (ranks ignored)', 'if (ranks[i] == r) order.Add(i);', 'if (r == 0) order.Add(i);'],
  ['walk boxes ref-free struct arrays', ' || et.IsValueType && Fields(et).Length == 0) return true;', ') return true;'],
  ['walk ignores the node budget on arrays', 'if (arr.Length > limit) return false;', ''],
  ['walk reads fields per node (no cache)', 'if (sFields.TryGetValue(type, out r)) return r;', ''],
  ['walk keeps ref-free struct fields', 'if (ft.IsValueType && ft != type && Fields(ft).Length == 0) continue;', ''],
  ['no new task for a new epoch (old task still winding down)', 'return nativeLive && taskEpoch != epoch;', 'return nativeLive && taskEpoch < 0;'],
  ['R3 task serves the epoch at its first frame', 'return createdEpoch == epoch && !shuttingDown;', 'return !shuttingDown;'],
  ['R5 re-cloud runs during the save page-in', 'return job && !paused && !saving;', 'return job && !paused;'],
  ['R2 statics rescanned at every re-cloud', 'if (mFields != null && mAsms == asms.Length) return mFields;', ''],
  ['household route cancelled like an NPC route', 'if (household) return kRtRefuse;', ''],
  ['NPC route waited on without a cancel', 'if (!cancelled) return kRtCancel;', 'if (!cancelled) return kRtWait;'],
  ['NPC faded before the 2 s ceiling', 'if (sinceCancelUs < kRtCeilingUs) return kRtWait;', ''],
  ['near-only NPC faded at the ceiling', 'return reach ? kRtFade : kRtClear;', 'return kRtFade;'],
  ['reach NPC let through at the ceiling', 'return reach ? kRtFade : kRtClear;', 'return kRtClear;'],
  ['§11.10 init-pending object paged as native-only', 'return preInit ? kPxInitPending : kPxNativeOnly;', 'return kPxNativeOnly;'],
  ['§11.10 proxyless object refused (pre-fix)', 'return preInit ? kPxInitPending : kPxNativeOnly;', 'return kPxInitPending;'],
  ['§11.10 a proxy object treated as native-only', 'if (proxy) return kPxScript;', ''],
  ['§88 reload-in leaves out saved ids too', 'if (ClassOf(s) == "<no script>" && !had.ContainsKey(IdOf(s)))', 'if (ClassOf(s) == "<no script>")'],
  ['§88 reload-in leaves out script objects too', 'if (ClassOf(s) == "<no script>" && !had.ContainsKey(IdOf(s)))', 'if (!had.ContainsKey(IdOf(s)))'],
  ['§88 reload-in leaves out a saved native-only object under a new id (rerun1)', 'if (renamed > 0) renamed--;', 'if (renamed > 1000000) renamed--;'],
  ['§11.10 candidate list advances on a retry in flight', 'if (answer == null || answer.Contains(" in flight")) return false;', 'if (answer == null) return false;'],
  ['§11.10 candidate list stops at a non-household refusal (pre-fix)', 'return answer.StartsWith("recloud: recloud refused") || answer.StartsWith("recloud: REFUSED lot ");', 'return false;'],
];
const text = readFileSync(core, 'utf8');
let bad = 0;
MUTATIONS.forEach(([name, from, to], i) => {
  if (!text.includes(from)) { console.log(`MUTATION ${i + 1} NOT APPLIED (text moved): ${name}`); bad++; return; }
  const src = join(out, `recloud-mut${i + 1}.cs`), mexe = join(out, `recloud-mut${i + 1}.exe`);
  writeFileSync(src, text.replace(from, to));
  build(src, mexe);
  let failed = false;
  try { execFileSync(mexe, [], { stdio: 'pipe' }); } catch { failed = true; }
  console.log(`mutation ${i + 1} (${name}): ${failed ? 'FAIL as expected' : 'PASSED - the test does not guard this rule'}`);
  if (!failed) bad++;
});
if (bad) { console.log(`recloud mutations: ${bad} not caught`); process.exit(1); }
console.log(`recloud mutations: ${MUTATIONS.length} of ${MUTATIONS.length} caught`);

// docs/370 §66 wiring (the game DLLs are not loadable here, so the call sites are pinned by text; each check is also run on the
// pre-fix text and must fail there)
const born = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedBorn.cs'), 'utf8');
const rc = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedRecloud.cs'), 'utf8');
const WIRING: [string, (b: string, r: string) => boolean, (b: string, r: string) => [string, string]][] = [
  ['R3 CbTask takes its epoch at creation', (b) => b.includes('new CbTask(sCbEpoch)') && b.includes('int ep = mEp;') && b.includes('RecloudCore.TaskRuns(ep, sCbEpoch,'),
    (b, r) => [b.replace('int ep = mEp;', 'int ep = sCbEpoch;'), r]],
  ['R5 RcStep waits while saving', (_b, r) => r.includes('RecloudCore.StepRuns(sRcJob != null, RcPaused(), sRcSaving || SaveInProgress())'),
    (b, r) => [b, r.replace('sRcSaving || SaveInProgress()', 'false')]],
  ['R5 save page-in sets the saving flag around the walk', (_b, r) => /sRcSaving = true;[^]*?RcSavePageInLot\(id\);[^]*?finally \{ sRcSaving = false; \}/.test(r),
    (b, r) => [b, r.replace('sRcSaving = true;', '')]],
  ['R5 save page-in skips a lot paged in meanwhile', (_b, r) => r.includes('if (!sRcLots.TryGetValue(id, out r)) {') && !r.includes('RcLot r = sRcLots[id];'),
    (b, r) => [b, r.replace('RcLot r;', 'RcLot r = sRcLots[id];')]],
  ['R2 statics scan cached', (_b, r) => r.includes('List<FieldInfo> fields = sRcScan.Get(') && !/RcBuildStatics\(\)\s*\{[^}]*GetTypes\(\)/.test(r),
    (b, r) => [b, r.replace('List<FieldInfo> fields = sRcScan.Get(', 'List<FieldInfo> fields = new RecloudCore.FieldScan().Get(')]],
  ['§11.9 RcOut clears NPC routes before the objects check', (_b, r) => r.includes('why = RcRouteClear(lot) ?? RcObjectsRefusal(lot, vector);'),
    (b, r) => [b, r.replace('why = RcRouteClear(lot) ?? RcObjectsRefusal(lot, vector);', 'why = RcObjectsRefusal(lot, vector);')]],
  ['§11.9 a route cancel in flight retries the op', (_b, r) => r.includes('r.Contains(" in flight") && waited < 60000000L'),
    (b, r) => [b, r.replace('r.Contains(" in flight")', 'r.Contains("desim in flight")')]],
  ['§11.9 only household routes refuse', (_b, r) => r.includes('f.PendingRoutes = CldB(hhRoute);'),
    (b, r) => [b, r.replace('f.PendingRoutes = CldB(hhRoute);', 'f.PendingRoutes = CldB(by.Count > 0);')]],
  ['§11.10 next candidate after any refusal (RecloudCore.NextCandidate)', (_b, r) => r.includes('if (!RecloudCore.NextCandidate(r)) return r;'),
    (b, r) => [b, r.replace('if (!RecloudCore.NextCandidate(r)) return r;', 'if (!r.StartsWith("recloud: recloud refused")) return r;')]],
  ['§11.10 a proxyless object is judged by ProxyKind, not refused as unknown scope', (_b, r) => r.includes('== RecloudCore.kPxInitPending) return at + "script init pending";') && !r.includes('no script proxy (unknown scope)'),
    (b, r) => [b, r.replace('if (RecloudCore.ProxyKind(false, Simulator.GetProxyPreInit(new ObjectGuid(id)) != null) == RecloudCore.kPxInitPending) return at + "script init pending";', 'return at + "no script proxy (unknown scope)";')]],
  ['§11.10 native-only objects dropped by id after the managed destroys', (_b, r) => /List<ulong> nativeOnly = RcNativeOnly\(id, vector\);[^]*?g\.Destroy\(\); destroyed\+\+;[^]*?foreach \(ulong o in nativeOnly\)[^]*?World\.RemoveObjectFromObjectManager\(new ObjectGuid\(o\)\); Simulator\.DestroyObject\(new ObjectGuid\(o\)\);[^]*?int left = CloudedNative\.LotCount/.test(r),
    (b, r) => [b, r.replace('World.RemoveObjectFromObjectManager(new ObjectGuid(o)); Simulator.DestroyObject(new ObjectGuid(o)); ', '')]],
  ['§88 reload-in census drops load-time native-only objects (RecloudCore.ReloadNow)', (_b, r) => r.includes('now = RecloudCore.ReloadNow(now, saved, hidden);'),
    (b, r) => [b, r.replace('now = RecloudCore.ReloadNow(now, saved, hidden);', '')]],
];
let wbad = 0;
for (const [name, ok, mutate] of WIRING) {
  if (!ok(born, rc)) { console.log(`FAIL wiring: ${name}`); wbad++; continue; }
  const [mb, mr] = mutate(born, rc);
  if (ok(mb, mr)) { console.log(`FAIL wiring mutation not caught: ${name}`); wbad++; }
}
if (wbad) process.exit(1);
console.log(`recloud wiring: ${WIRING.length} call sites ok, ${WIRING.length} mutations caught`);
