// Offline self-check of the EP census fixes (mods/ts3fixes/src/CloudedEpCensusCore.cs, docs/370 §165): core tests on real
// log lines, branch coverage (every condition outcome seen), core mutants (each must FAIL) and source-shape checks of the
// shells (each with a source mutant it must catch). Windows (.NET Framework csc).
//   node tools/selftest/epcensus/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync, existsSync, rmSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest', 'epcensus');
mkdirSync(out, { recursive: true });
const TEST = join(import.meta.dirname, 'EpCensusTest.cs');
const core0 = readFileSync(join(SRC, 'CloudedEpCensusCore.cs'), 'utf8');
let bad = 0;
const fail = (m: string) => { console.log(`FAIL ${m}`); bad++; };

function run(tag: string, core: string, extra: string[] = []): boolean | 'nocompile' {
  const cs = join(out, `core-${tag}.cs`), exe = join(out, `t-${tag}.exe`);
  writeFileSync(cs, core);
  try { execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, TEST, cs, ...extra], { stdio: 'pipe' }); } catch { return 'nocompile'; }
  return testPasses(exe, tag === 'base' ? '' : tag, 60000);   // a start failure, crash or hang throws: never a kill (tools/selftest/mutant.ts)
}

if (run('base', core0) !== true) { console.log('FAIL epcensus core tests'); process.exit(1); }

// branch coverage: every condition of the rules wrapped, each must be seen true and false
const COV = `namespace Ts3Fixes { public static class Cov { static readonly System.Collections.Generic.Dictionary<string, int> s = new System.Collections.Generic.Dictionary<string, int>();
  static Cov() { System.AppDomain.CurrentDomain.ProcessExit += delegate { var l = new System.Collections.Generic.List<string>(); foreach (var e in s) l.Add(e.Key); System.IO.File.WriteAllLines(System.Environment.GetEnvironmentVariable("EPCOV"), l.ToArray()); }; }
  public static bool B(string id, bool v) { s[id + (v ? ":T" : ":F")] = 1; return v; } } }`;
const CONDS: [string, string][] = [
  ['origin == kOriginSpawnerSpirit && isSpirit', 'Cov.B("a.origin", origin == kOriginSpawnerSpirit) && Cov.B("a.spirit", isSpirit)'],
  ['origin == kOriginSocialJig && isSocialJig', 'Cov.B("d.origin", origin == kOriginSocialJig) && Cov.B("d.jig", isSocialJig)'],
  ['return travelDone && lifted && (rowFlags & kRowPaged) == 0;', 'return Cov.B("b.travel", travelDone) && Cov.B("b.lift", lifted) && Cov.B("b.born", (rowFlags & kRowPaged) == 0);'],
  ['if (!had.ContainsKey(v))', 'if (Cov.B("b.new", !had.ContainsKey(v)))'],
  ['return !isStatic && returnsVoid && paramCount == 0 && hasTarget;', 'return Cov.B("c.inst", !isStatic) && Cov.B("c.void", returnsVoid) && Cov.B("c.noarg", paramCount == 0) && Cov.B("c.target", hasTarget);'],
  ['if (stations == null || stations.Count == 0) return lotPiecesNow == 0 ? r : null;', 'if (Cov.B("e.nostation", stations == null || stations.Count == 0)) return Cov.B("e.nopieces", lotPiecesNow == 0) ? r : null;'],
  ['if (!mark.ContainsKey(s.Id) || !now.ContainsKey(s.Id) || s.Slots.Count != s.Contained.Count) return null;', 'if (Cov.B("e.idmark", !mark.ContainsKey(s.Id)) || Cov.B("e.idnow", !now.ContainsKey(s.Id)) || Cov.B("e.len", s.Slots.Count != s.Contained.Count)) return null;'],
  ['if (s.Slots.Count == 0) { if (s.MarkPieces.Count == 0) continue; return null; }', 'if (Cov.B("e.noslots", s.Slots.Count == 0)) { if (Cov.B("e.unassembled", s.MarkPieces.Count == 0)) continue; return null; }'],
  ['if (v != s.Contained[i] || seen.ContainsKey(v) || (!now.ContainsKey(v) && !LateSlot(s, v, late))) return null;', 'if (Cov.B("e.link", v != s.Contained[i]) || Cov.B("e.twice", seen.ContainsKey(v)) || (Cov.B("e.absent", !now.ContainsKey(v)) && Cov.B("e.notlate", !LateSlot(s, v, late)))) return null;'],
  ['else if (!mark.ContainsKey(v)) r.Add(v);', 'else if (Cov.B("e.new", !mark.ContainsKey(v))) r.Add(v);'],
  ['return late != null && late.Contains(v);', 'return Cov.B("l.set", late != null) && Cov.B("l.in", late.Contains(v));'],
  ['foreach (ulong v in s.MarkPieces) if (!now.ContainsKey(v))', 'foreach (ulong v in s.MarkPieces) if (Cov.B("e.gone", !now.ContainsKey(v)))'],
  ['bool before = s.MarkPieces.Count == 0 && s.MarkPending && gone == 0;', 'bool before = Cov.B("e.mark0", s.MarkPieces.Count == 0) && Cov.B("e.pending", s.MarkPending) && gone == 0;'],
  ['bool remade = s.MarkPieces.Count == s.Slots.Count;', 'bool remade = Cov.B("e.count", s.MarkPieces.Count == s.Slots.Count);'],
  ['if (!before && !remade) return null;', 'if (Cov.B("e.notbefore", !before) && !remade) return null;'],
  ['if (lotPiecesNow != slots - lateN) return null;', 'if (Cov.B("e.dup", lotPiecesNow != slots - lateN)) return null;'],
  ['if (!d.ContainsKey(ids[i]))', 'if (Cov.B("e.keep", !d.ContainsKey(ids[i])))'],
  ['return taggedByParentStartup && parentCounted;', 'return Cov.B("s198.tag", taggedByParentStartup) && Cov.B("s198.parent", parentCounted);'],
  ['return isSpirit && !parented;', 'return Cov.B("s169.spirit", isSpirit) && Cov.B("s169.parent", !parented);'],
  ['return isPiece && parentIsStation && stationLate;', 'return Cov.B("s170.piece", isPiece) && Cov.B("s170.station", parentIsStation) && Cov.B("s170.late", stationLate);'],
  ['return isNull && dynSlotKey && hiddenModel && !parented;', 'return Cov.B("s172.null", isNull) && Cov.B("s172.key", dynSlotKey) && Cov.B("s172.hidden", hiddenModel) && Cov.B("s172.parent", !parented);'],
  ['return hasTreasure && !adventure && travelDone && (rowFlags & kRowPaged) == 0 && !inMark;', 'return Cov.B("b2.has", hasTreasure) && Cov.B("b2.adv", !adventure) && Cov.B("b2.travel", travelDone) && Cov.B("b2.born", (rowFlags & kRowPaged) == 0) && Cov.B("b2.new", !inMark);'],
];
let inst = core0;
for (const [a, b] of CONDS) { if (inst.split(a).length !== 2) { fail(`coverage anchor: ${a}`); continue; } inst = inst.replace(a, b); }
const covCs = join(out, 'cov.cs'), covOut = join(out, 'cov.txt');
writeFileSync(covCs, COV);
if (existsSync(covOut)) rmSync(covOut);
process.env.EPCOV = covOut;
if (run('cov', inst, [covCs]) !== true) fail('instrumented tests');
const seen = existsSync(covOut) ? new Set(readFileSync(covOut, 'utf8').split(/\r?\n/).filter(Boolean)) : new Set<string>();
const ids = [...inst.matchAll(/Cov\.B\("([^"]+)"/g)].map((m) => m[1]);
let hit = 0;
for (const id of ids) for (const v of ['T', 'F']) { if (seen.has(`${id}:${v}`)) hit++; else fail(`branch not covered: ${id}:${v}`); }
console.log(`epcensus branch coverage: ${hit}/${ids.length * 2} condition outcomes`);

// core mutants: [name, exact text, replacement]; each must FAIL the tests
const MUTS: [string, string, string][] = [
  ['250: what was held is never read', 'return marked || held == null ? inMark : held.ContainsKey(v);', 'return inMark;'],
  ['250: held beats the mark', 'return marked || held == null ? inMark : held.ContainsKey(v);', 'return held == null ? inMark : held.ContainsKey(v);'],
  ['250: unknown is kept', 'return marked || held == null ? inMark : held.ContainsKey(v);', 'return marked ? inMark : held != null && held.ContainsKey(v);'],
  ['250: treasures counted as panels', 'foreach (bool panel in held.Values) if (panel) n++;', 'n = held.Count;'],
  ['198: tag check removed', 'return taggedByParentStartup && parentCounted;', 'return parentCounted;'],
  ['198: parent check removed', 'return taggedByParentStartup && parentCounted;', 'return taggedByParentStartup;'],
  ['198: blanket exemption', 'return taggedByParentStartup && parentCounted;', 'return true;'],
  ['A: origin check removed (class alone)', 'origin == kOriginSpawnerSpirit && isSpirit', 'isSpirit'],
  ['A: class check removed (origin alone)', 'origin == kOriginSpawnerSpirit && isSpirit', 'origin == kOriginSpawnerSpirit'],
  ['D: origin check removed (class alone)', 'origin == kOriginSocialJig && isSocialJig', 'isSocialJig'],
  ['D: class check removed', 'origin == kOriginSocialJig && isSocialJig', 'origin == kOriginSocialJig'],
  ['A/D: or of origins', '(origin == kOriginSpawnerSpirit && isSpirit) || (origin == kOriginSocialJig && isSocialJig)', '(origin != kOriginNone) && (isSpirit || isSocialJig)'],
  ['195: release ignores the lost count', 'return miss <= 0 || keptN <= 0 ? 0 : miss < keptN ? miss : keptN;', 'return keptN;'],
  ['195: release ignores the kept count', 'return miss <= 0 || keptN <= 0 ? 0 : miss < keptN ? miss : keptN;', 'return miss <= 0 ? 0 : miss;'],
  ['195: release without a loss', 'return miss <= 0 || keptN <= 0 ? 0 : miss < keptN ? miss : keptN;', 'return keptN <= 0 ? 0 : keptN < miss || miss < 0 ? keptN : miss;'],
  ['B: re-roll allowed on re-cloud', 'return travelDone && lifted && (rowFlags & kRowPaged) == 0;', 'return travelDone && lifted;'],
  ['B: travel ignored', 'return travelDone && lifted && (rowFlags & kRowPaged) == 0;', 'return lifted && (rowFlags & kRowPaged) == 0;'],
  ['B: lift ignored', 'return travelDone && lifted && (rowFlags & kRowPaged) == 0;', 'return travelDone && (rowFlags & kRowPaged) == 0;'],
  ['B: wrong paged bit', 'kRowPaged = 0x00800000u', 'kRowPaged = 0x00000008u'],
  ['B: made keeps duplicates', 'if (!had.ContainsKey(v)) { had[v] = true; r.Add(v); }', 'if (!had.ContainsKey(v)) { r.Add(v); }'],
  ['B: made lists lot content', 'if (!had.ContainsKey(v))', 'if (true)'],
  ['C: static binds', 'return !isStatic && returnsVoid && paramCount == 0 && hasTarget;', 'return returnsVoid && paramCount == 0 && hasTarget;'],
  ['C: valued binds', 'return !isStatic && returnsVoid && paramCount == 0 && hasTarget;', 'return !isStatic && paramCount == 0 && hasTarget;'],
  ['C: arguments bind', 'return !isStatic && returnsVoid && paramCount == 0 && hasTarget;', 'return !isStatic && returnsVoid && hasTarget;'],
  ['C: no target binds', 'return !isStatic && returnsVoid && paramCount == 0 && hasTarget;', 'return !isStatic && returnsVoid && paramCount == 0;'],
  ['E: duplicate parts allowed (lot piece count ignored)', 'if (lotPiecesNow != slots - lateN) return null;', ''],
  ['E: late slots counted as pieces', 'slots - lateN', 'slots'],
  ['E: late slot not subtracted', 'lateN++;', ';'],
  ['E: missing slot allowed when not late', '(!now.ContainsKey(v) && !LateSlot(s, v, late))', 'false'],
  ['E: late set ignored', 'return late != null && late.Contains(v);', 'return true;'],
  ['E: why assembled dropped', 'why = "assembled"; }', 'why = "other"; }'],
  ['E: count check dropped', 'if (!before && !remade) return null;', ''],
  ['E: pending ignored', 'bool before = s.MarkPieces.Count == 0 && s.MarkPending && gone == 0;', 'bool before = s.MarkPieces.Count == 0 && gone == 0;'],
  ['E: station identity dropped', 'if (!mark.ContainsKey(s.Id) || !now.ContainsKey(s.Id) || s.Slots.Count != s.Contained.Count', 'if (s.Slots.Count != s.Contained.Count'],
  ['E: station gone allowed', '!mark.ContainsKey(s.Id) || !now.ContainsKey(s.Id)', '!mark.ContainsKey(s.Id)'],
  ['E: links dropped', 'v != s.Contained[i] || ', ''],
  ['E: one piece in two slots', 'seen.ContainsKey(v) || ', ''],
  ['E: slot piece off the lot allowed', ' || (!now.ContainsKey(v) && !LateSlot(s, v, late))) return null;', ') return null;'],
  ['E: slots gone after pieces at the mark allowed', 'if (s.MarkPieces.Count == 0) continue; return null; }', 'continue; }'],
  ['E: unassembled station refused', 'if (s.MarkPieces.Count == 0) continue; return null; }', 'return null; }'],
  ['E: length check dropped', ' || s.Slots.Count != s.Contained.Count) return null;', ') return null;'],
  ['E: kept pieces counted remade', 'else if (!mark.ContainsKey(v)) r.Add(v);', 'else r.Add(v);'],
  ['E: mark drop dropped', 'if (markDrop != null) markDrop.AddRange(drop);', ''],
  ['E: pieces without a station allowed', 'return lotPiecesNow == 0 ? r : null;', 'return r;'],
  ['E: why pending ignores the mark pieces', 'if (s.MarkPieces.Count != 0) why = "pieces";', ''],
  ['E: why pending allows a missing id', 'if (!(mark.ContainsKey(s.Id) && now.ContainsKey(s.Id))) return "id";', ''],
  ['E: why pending ignores pending flag', 'else if (!s.MarkPending)', 'else if (false)'],
  ['E: why ignores slots', 'if (s.Slots.Count != s.Contained.Count) return "len";', ''],
  ['E: Without keeps all', 'if (!d.ContainsKey(ids[i]))', 'if (true)'],
  ['B2: re-roll allowed (re-cloud page kept)', 'travelDone && (rowFlags & kRowPaged) == 0 && !inMark;', 'travelDone && !inMark;'],
  ['B2: keep by class without origin', 'return hasTreasure && !adventure && travelDone && (rowFlags & kRowPaged) == 0 && !inMark;', 'return hasTreasure && !adventure;'],
  ['B2: mark ids ignored (saved treasure kept)', ' && (rowFlags & kRowPaged) == 0 && !inMark;', ' && (rowFlags & kRowPaged) == 0;'],
  ['B2: adventure treasure kept', 'return hasTreasure && !adventure && travelDone', 'return hasTreasure && travelDone'],
  ['B2: travel ignored', '!adventure && travelDone && (rowFlags', '!adventure && (rowFlags'],
  ['B2: empty point keeps', 'return hasTreasure && !adventure', 'return !adventure'],
  ['3: one-sided subtract (mark keeps Sim content)', 'return raw - simHeldVec;', 'return raw;'],
  ['169: parented Spirit out too', 'return isSpirit && !parented;', 'return isSpirit;'],
  ['169: any unlisted object out', 'return isSpirit && !parented;', 'return !parented;'],
  ['173: any station piece out', 'return isPiece && parentIsStation && stationLate;', 'return isPiece && parentIsStation;'],
  ['173: any piece out', 'return isPiece && parentIsStation && stationLate;', 'return isPiece && stationLate;'],
  ['174: parented Spirit out', 'return UnlistedSpiritOut(isSpirit, parented);', 'return isSpirit;'],
  ['174: any unparented object out', 'return UnlistedSpiritOut(isSpirit, parented);', 'return !parented;'],
  ['175: any Null out', 'return isNull && dynSlotKey && hiddenModel && !parented;', 'return isNull && hiddenModel && !parented;'],
  ['175: visible footprint out', 'return isNull && dynSlotKey && hiddenModel && !parented;', 'return isNull && dynSlotKey && !parented;'],
  ['175: parented footprint out', 'return isNull && dynSlotKey && hiddenModel && !parented;', 'return isNull && dynSlotKey && hiddenModel;'],
  ['3: subtract doubled', 'return raw - simHeldVec;', 'return raw - 2 * simHeldVec;'],
];
let killed = 0;
MUTS.forEach(([name, a, b], i) => {
  const done = isKilled(name, () => { const ok = run(`m${i}`, once(core0, a, b)); if (ok === 'nocompile') throw new Error('mutant does not compile'); return ok; });
  if (done) killed++; else bad++;
});

// source shape: the shells call the rules where the census reads (each with a source mutant that must be caught)
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8');
type Shape = [string, string, RegExp];
const SHAPES: Shape[] = [
  ['CloudedRecloud.cs', '190: re-cloud census lines leave out no-content objects, vector kept', /if \(ids != null\) ids\.Add\(o\);\r?\n\s*if \(RcNoContent\(o\)\) continue;[^\n]*\r?\n\s*lines\.Add\(RcLine\(o\)\);/],
  ['CloudedRecloud.cs', '190: RcNoContent is the born rule', /return CbLateObj\(p == null \? null : p\.Target as GameObject\);/],
  ['CloudedBorn.cs', 'A/D: CbRandomObj takes the transient rule', /SwStock\(g\) \|\| CbTransientObj\(g\) \|\| CbLateObj\(g\); \}/],
  ['CloudedBorn.cs', 'A: native-only spirit out of the key list after NativeOnlyOut', /NativeOnlyOut\(kt\)\) \{ s\.Fx\+\+; continue; \}\r?\n(?:[^\n]*NRowLeft[^\n]*\r?\n)?\s*if \(CbTransientNative\(o\.Value\)\) continue;/],
  ['CloudedBorn.cs', 'A/D: origin records cleared at world quit', /MpReset\(\);[^\n]*\r?\n\s*sCbTransient\.Clear\(\);/],
  ['CloudedBorn.cs', 'A/D: hooks applied', /ApplyCloudedEpCensus\(\);/],
  ['CloudedEpCensus.cs', 'A: spirit recorded only inside MakeSpiritFromSpawner', /r && spirit != null && sCbSpiritSpawner > 0\) CbTransientAdd\(spirit\.ObjectId\.Value, CloudedEpCensusCore\.kOriginSpawnerSpirit\)/],
  ['CloudedEpCensus.cs', 'D: jig recorded only after world start', /if \(sCbWorldStarted\) CbTransientAdd\(ObjectId\.Value, CloudedEpCensusCore\.kOriginSocialJig\)/],
  ['CloudedEpCensus.cs', 'A/D: rule reads class and origin', /TransientOut\(o, g is Sims3\.Gameplay\.Objects\.Spawners\.Spirit, g is SocialJig\)/],
  ['CloudedSpecial.cs', 'B: roll guarded by the row flags', /bool lifted = [^\n]*\r?\n\s*if \(!CloudedEpCensusCore\.TreasureRollDue\(sSpTravelDone, lifted, rowFlags\)\)/],
  ['CloudedSpecial.cs', '180: replay reads the replay\'s own row flags', /static void CbTreasureReplay\(Lot lot, uint rowFlags\)/],
  ['CloudedSpecial.cs', '180: special replay hands them on', /CbTreasureReplay\(lot, flags\); \}\);/],
  ['CloudedReplay.cs', '180: world-start replay passes its flags to the special replay', /CbSpecialReplay\(lot, flags, ref fail\);/],
  ['CloudedRecloud.cs', '180 + 190: pose skips native-only entries, then no-content objects', /if \(g == null( \|\| \(skip != null && skip\.ContainsKey\(g\.ObjectId\.Value\)\))?\) continue;[^\n]*\r?\n\s*if \(CbLateObj\(g\)\) continue;[^\n]*\r?\n\s*Vector3 v = g\.Position, f = g\.ForwardVector;/],
  ['CloudedSpawnGate.cs', '182: the EA-cleared spawners hand their set to the unspawn list', /foreach \(object k in set\.Keys\) \{ GameObject mg = k as GameObject; if \(mg != null\) \{ goneIds\.Add\(mg\.ObjectId\.Value\); gone\.Add\(mg\); \} \}\r?\n\s*CbInvoke0\(s, clear\);/],
  ['CloudedSpawnGate.cs', '182: destroyed drop-list spawns join the unspawn list', /g\.Destroy\(\); n\+\+; goneIds\.Add\(id\); gone\.Add\(g\);/],
  ['CloudedSpawnGate.cs', '182: destroyed one-shots join the unspawn list', /SgDestroy\(g\); m\+\+; goneIds\.Add\(id\); gone\.Add\(g\);/],
  ['CloudedSpawnGate.cs', '182: unspawn runs after every destroy, before the count line', /SgUnspawn\(sps, gone, lot\.LotId\);\r?\n\s*\}\r?\n\s*catch \(Exception\) \{ PatchCounters\(\)\[6022\]\+\+; \}/],
  ['CloudedSpawnGate.cs', '182: EA RemoveObjectFromSpawner(GameObject, bool) is the removal', /GetMethod\("RemoveObjectFromSpawner", [^\n]*new Type\[\] \{ typeof\(GameObject\), typeof\(bool\) \}/],
  ['CloudedSpawnGate.cs', '182: only entries still in the set are removed', /if \(!set\.Contains\(g\)\) continue;/],
  ['CloudedRecloud.cs', '180: Dangling line names the holder chain', /held-by " \+ RcHolders\(via, g\)/],
  ['CloudedSpecial.cs', 'B: made objects kept', /CloudedEpCensusCore\.Made\(before, CbLotObjIds\(lot\)\)\)[^\n]*CbKeepLate\(g, lot\.LotId, false, true\)/],
  ['CloudedSpecial.cs', 'B2: replay keeps each point\'s own treasure', /int made = CbTreasureKeepPoints\(sp, lot\.LotId, rowFlags, false\) \+ /],
  ['CloudedSpecial.cs', 'B2: the rule reads the point, adventure flag, travel, row and mark ids', /CloudedEpCensusCore\.TreasureKeep\(t != null && !t\.HasBeenDestroyed, p\.IsAdventureTreasure, sSpTravelDone, rowFlags, t == null \|\| SpContent\(lotId, t\.ObjectId\.Value\)\)/],
  ['CloudedSpecial.cs', '250: what the points and chests held is noted before any roll', /static void CbTreasureReplay\(Lot lot, uint rowFlags\)\r?\n\s*\{\r?\n\s*SpHeldNote\(lot\);/],
  ['CloudedSpecial.cs', '250: the mark first, then what was held', /RollContent\(sCiMarkSet\.ContainsKey\(lotId\), CiInMark\(lotId, v\), h, v\)/],
  ['CloudedSpecial.cs', '250: held notes end with the world', /sSpTravelDone = false; sSpHeld\.Clear\(\);/],
  ['CloudedSpecial.cs', '250: panels are paired without a mark too', /int markN = mark == null \? CloudedEpCensusCore\.HeldPanels\(held\) : 0/],
  ['CloudedSpecial.cs', 'B2: check keeps with the row flags', /CbTreasureKeepPoints\(sp, id, rowFlags, true\)/],
  ['CloudedBorn.cs', 'B2: treasure check before the page-in state', /try \{ CbTreasureCheck\(lot, id\); \}[^\n]*\r?\n[^\n]*\r?\n\s*CbLotState st = CbStateMk\(lot, id, null, "pagein", CbCarryLedger\(id\)\);/],
  ['CloudedIdentity.cs', 'B2: no mark ids = in mark (fail-closed)', /return !sCiMarkSet\.TryGetValue\(lot, out set\) \|\| set\.ContainsKey\(v\);/],
  ['CloudedBorn.cs', '3: Sim content out of the count in the shared state (mark, page-in, round trip)', /s\.Count = CloudedEpCensusCore\.LotCount\(s\.Raw, s\.SimHeldVec\);/],
  ['CloudedBorn.cs', '169: unlisted Spirit out of count and worth in the shared state', /UnlistedSpiritOut\(u is Sims3\.Gameplay\.Objects\.Spawners\.Spirit, u\.Parent != null\)\) \{ spiritOut\+\+; randValue \+= u\.Value; \}/],
  ['CloudedBorn.cs', '169: spirit count subtracted from the native count', /CountNow\(native - s\.Fx - spiritOut, s\.Rand,/],
  ['CloudedSpecial.cs', '169: replay keeps the chest panel the roll made', /CbTreasureKeepPoints\(sp, lot\.LotId, rowFlags, false\) \+ CbTreasureKeepChests\(lot\.GetObjects<TreasureChest>\(\), lot\.LotId, rowFlags, false\)/],
  ['CloudedSpecial.cs', '195: the check pairs remade panels after keeping them', /CbTreasureKeepChests\(cs, id, rowFlags, true\);[^\n]*\r?\n\s*try \{ CbPairRemade\(lot, id\); \}/],
  ['CloudedSpecial.cs', '195: the pairing reads the mark panels, kept and replay record', /!sCbKept\.TryGetValue\(id, out keep\) \|\| !sCbReplayKept\.TryGetValue\(id, out rk\)\) return;\r?\n\s*sCbMarkClasses\.TryGetValue\(id, out mark\);/],
  ['CloudedSpecial.cs', '195: released ones leave kept and the record', /keep\.Remove\(kp\[i\]\); rk\.Remove\(kp\[i\]\);/],
  ['CloudedSpecial.cs', '169: check keeps chest panels', /CbTreasureKeepChests\(cs, id, rowFlags, true\)/],
  ['CloudedSpecial.cs', '169: the panel is slot 0 content, same rule as the points', /GetContainedObject\(Slot\.ContainmentSlot_0\) as TreasureChestKeystonePanel;\r?\n[^\n]*TreasureKeep\(t != null && !t\.HasBeenDestroyed, false, sSpTravelDone, rowFlags, t == null \|\| SpContent\(lotId, t\.ObjectId\.Value\)\)/],
  ['CloudedEpCensus.cs', '198: pole startup patched, only tags', /Patch\(typeof\(FirefighterPole\), "OnStartup", Type\.EmptyTypes, typeof\(CbPoleHook\)/],
  ['CloudedEpCensus.cs', '198: pole kid rule reads the tag and the live pole', /StartupChildOut\(true, p is FirefighterPole && !p\.HasBeenDestroyed\)/],
  ['CloudedEpCensus.cs', '198: late rule checks the pole kids', /if \(CbPoleKidOut\(g\)\) return true;/],
  ['CloudedWeatherStone.cs', '198: create hook records ids made in a pole startup', /if \(sFpPole != 0 && sFpKids\.Count < 512\) sFpKids\[g\.Value\] = sFpPole;/],
  ['CloudedRecloud.cs', '198: pole tags cleared at world load', /sFpKids\.Clear\(\); sFpPole = 0;/],
  ['CloudedEpCensus.cs', '173: pending only with no piece on the lot', /why == "pending" && pieces == 0 \? "pending"/],
  ['CloudedEpCensus.cs', '173: late station recorded at the mark (pending, no piece)', /if \(s\.MarkPending && s\.MarkPieces\.Count == 0\) sCbStationLate\[s\.Id\] = true; else sCbStationLate\.Remove\(s\.Id\);/],
  ['CloudedEpCensus.cs', '173: piece rule reads class, station parent and the late set', /StationPieceOut\(g is MultiGameObjectPiece, true, sCbStationLate\.ContainsKey\(b\.ObjectId\.Value\)\)/],
  ['CloudedIdentity.cs', '173: late stations cleared with the mark', /sCbStations\.Clear\(\); sCbStationLate\.Clear\(\);/],
  ['CloudedEpCensus.cs', '174: Spirit rule on every Spirit by parent', /LooseSpiritOut\(true, g\.Parent != null\)/],
  ['CloudedEpCensus.cs', '175: footprint rule reads Null, key 0x37F, hidden model, parent', /FootprintOut\(true, key, \(g\.GetHiddenFlags\(\) & HiddenFlags\.Model\) != 0, g\.Parent != null\)/],
  ['CloudedBorn.cs', '173-175: late objects counted in the shared state', /else if \(CbRandomObj\(g\)\) \{ s\.Rand\+\+; randValue \+= g\.Value; if \(CbLateObj\(g\)\) \{ s\.Late\+\+; /],
  ['CloudedWorldTypes.cs', '173-175: parts line carries late=', /" late=" \+ st\.Late \+/],
  ['CloudedIdentity.cs', '4: new ids carry class names', /return CloudedIdentityCore\.AliveGone\(want, ids, sCiWhere\) \+ CiNewClasses\(want, ids\);/],
  ['CloudedSpecial.cs', 'C: SpCall binds', /try \{ CbInvoke0\(o, m\); return true; \}/],
  ['CloudedBorn.cs', 'E: stations recorded at the mark', /CiMark\(lot\.LotId, st\.Ids\); CbStationsMark\(lot\);/],
  ['CloudedIdentity.cs', 'E: first ids check pairs without the station pieces', /sNew = CbStationsNow\(id, want, ids, sDrop\);[^\n]*\r?\n[^\n]*Without\(want, markCls, sDrop, out pw, out pwc\); CloudedEpCensusCore\.Without\(ids, classes, sNew, out pi, out pic\); \}\r?\n\s*int un = CloudedIdentityCore\.Pair\(pw, pwc, pi, pic,/],
  ['CloudedIdentity.cs', 'E: station records cleared with the mark', /static void CiMarkClear\(\) \{ sCiMark\.Clear\(\); sCiMarkSet\.Clear\(\); sCbStations\.Clear\(\);/],
  ['CloudedEpCensus.cs', 'E: lot piece count from every MultiGameObjectPiece of the lot', /foreach \(ulong v in ids\) if \(GameObject\.GetObject\(new ObjectGuid\(v\)\) is MultiGameObjectPiece\) pieces\+\+;/],
  ['CloudedBorn.cs', '217: kept note leaves a keep row\'s live ids (native page-in) as lot content', /foreach \(GameObject g in spKept\) if \(!CloudedCore\.KeepLiveOriginal\(rowFlags, live != null && live\.ContainsKey\(g\.ObjectId\.Value\)\)\) spawns\.Add\(g\);/],
  ['CloudedBorn.cs', '209: clear-ensure reads the row flags before its page-in', /int hidden = nk? - e\.Count - p\.Count - sp\.Count;[^\n]*\r?\n\s*uint rowFlags = CloudedIc\.Expect\(Lo\(id\), Hi\(id\), 3\);/],
  ['CloudedBorn.cs', '217: clear-ensure notes kept spawns with the row flags and live ids', /CbKeptNote\(id, spKept, hidIds, rowFlags, live\);/],
  ['CloudedBorn.cs', '217: a keep row\'s live native-only ids leave the hidden ids', /foreach \(ulong v in new List<ulong>\(hidIds\.Keys\)\) if \(CloudedCore\.KeepLiveOriginal\(rowFlags, live\.ContainsKey\(v\)\)\) hidIds\.Remove\(v\);/],
  ['CloudedBorn.cs', '217: spawn hint note passes the row flags and the live ids read after the page-in', /CbKeptNote\(id, hint, null, k\.Flags, \(k\.Flags & CloudedCore\.kFlagKeeps\) != 0 \? CbKeepLiveRead\(id\) : null\);/],
];
let shapeKilled = 0;
for (const [f, name, re] of SHAPES) {
  const t = rd(f);
  if (!re.test(t)) { fail(`shape: ${name}`); continue; }
  const mutated = t.replace(re, '/*dropped*/');
  if (re.test(mutated)) fail(`shape mutant survived: ${name}`); else shapeKilled++;
}
// C, all sites: no instance no-argument MethodInfo.Invoke left in the clouded replay shells (a swap would throw TargetException)
for (const f of ['CloudedSpecial.cs', 'CloudedReplay.cs', 'CloudedTomb.cs', 'CloudedWorldTypes.cs', 'CloudedSpawnGate.cs']) {
  const hits = rd(f).split('\n').filter((l) => /\b(?:alarm|vr|reset|fires|clear|stop|start|auto|m)\.Invoke\((?!null)[^,]+, null\)/.test(l) || /\)\.Invoke\(lot\.TombRoomManager, null\)/.test(l));
  if (hits.length) fail(`C: ${f} still invokes an instance method by reflection: ${hits[0].trim().slice(0, 120)}`);
}
// §170 3: no page-in-only subtraction of the in-vector Sim content (the shared CbState does it at every end)
// §180: the treasure replay never reads the live native row word (a re-cloud page-in lost the paged bit there and rolled twice)
{
  const body = /static void CbTreasureReplay\([\s\S]*?\r?\n        \}\r?\n/.exec(rd('CloudedSpecial.cs'));
  if (!body) fail('180: CbTreasureReplay not found');
  else {
    if (/CloudedIc\.Expect/.test(body[0])) fail('180: CbTreasureReplay reads the live row flags again');
    else if (!/CloudedIc\.Expect/.test(body[0] + '\nuint rowFlags = CloudedIc.Expect(1, 2, 3);')) fail('180: live-flag check cannot see its mutant');
  }
}
// §186: the spawner set is never edited directly (no Remove / Clear on it in the gate)
if (/\bset\.(Remove|Clear)\(/.test(rd('CloudedSpawnGate.cs'))) fail('182: the gate edits the spawner set directly');
else if (!/\bset\.(Remove|Clear)\(/.test(rd('CloudedSpawnGate.cs') + '\nset.Remove(g);')) fail('182: direct-edit check cannot see its mutant');
// §168 3: no page-in-only subtraction of the in-vector Sim content (the shared CbState does it at every end)
if (/count -= st\.SimHeldVec/.test(rd('CloudedBorn.cs'))) fail('3: one-sided page-in subtract of SimHeldVec is back');
else if (!/count -= st\.SimHeldVec/.test(rd('CloudedBorn.cs') + '\ncount -= st.SimHeldVec;')) fail('3: one-sided check cannot see its mutant');
console.log(`epcensus mutations: killed ${killed}/${MUTS.length} core, ${shapeKilled}/${SHAPES.length} shape`);
if (bad) process.exit(1);
console.log('epcensus ok');
