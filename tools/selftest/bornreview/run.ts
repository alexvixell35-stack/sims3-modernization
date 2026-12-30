// Offline self-check of the born-lot review fixes (docs/handoff/managed-born-review-1229.md, P1-P7, 5, 7): the real functions are
// cut out of mods/ts3fixes/src and run on a model world; every fix is then taken out again (mutants) and the check must FAIL.
//   node tools/selftest/bornreview/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const src = (f: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'utf8').replace(/\r\n/g, '\n');
function cut(f: string, a: string, b: string): string {
  const t = src(f), from = t.indexOf(a), to = t.indexOf(b, from + a.length);
  if (from < 0 || to < 0) { console.log(`FAIL: ${a.trim()} not found in ${f}`); process.exit(1); }
  return t.slice(from, to);
}
const born = 'CloudedBorn.cs';
const body = [
  cut(born, '        static void CbClock()', '        static void CbWorldLoaded('),
  cut(born, '        static ulong sCbMarkGuid;', '        static void CbMark()'),
  cut(born, '        static ulong sCbSaveGuid;', '        static void CbSaveSnapTake()'),
  cut('CloudedRecloud.cs', '        static long sRcSavedTicks;', '        static bool sRcDamaged;'),
  cut(born, '        static void CbDropKeepTwins(', '        static string CbKeyOf('),
  cut(born, '        static void CbPageAll(', '        // docs/370 §60 B4'),
  cut('CloudedBornUrn.cs', '        static void BuParkOne(', '        // ---- page-in (CiUrnsReattach)'),
  cut('CloudedBornScript.cs', '        static void BsBind(', '        // DisposeSaveHook, before EA writes.'),
].join('\n');

const pre = 'using System;\nusing System.Collections.Generic;\nusing System.Reflection;\nusing Sims3.SimIFace;\nnamespace Ts3Fixes {\npublic static partial class Fixes {\n';
function run(code: string, tag: string): 'pass' | 'fail' | 'no-compile' {
  const f = join(out, `bornreview${tag}.cs`), exe = join(out, `bornreview-test${tag}.exe`);
  writeFileSync(f, pre + code + '\n}\n}\n');
  try {
    execFileSync(CSC, ['/nologo', '/nowarn:0649,0169,0414', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'BornReviewTest.cs'), join(import.meta.dirname, '..', '..', '..', 'mods', 'ts3fixes', 'src', 'CloudedRhCloudCore.cs'), f], { stdio: tag ? 'ignore' : 'inherit' });
  } catch { return 'no-compile'; }
  try { execFileSync(exe, [], { stdio: tag ? 'ignore' : 'inherit', timeout: 300000 }); return 'pass'; } catch { return 'fail'; }
}
if (run(body, '') !== 'pass') { console.log('FAIL bornreview'); process.exit(1); }

const mutants: [string, string, string][] = [
  ['5b a bind under another id is not held', 'if (got.Value == 0) continue;', 'continue;'],
  ['4 a failed detach keeps the alarm', 'p.Group.DetachObject(u);\n', 'AlarmManager.Global.RemoveAlarm(a);\np.Group.DetachObject(u);\n'],
  ['3 lists of a never saved game are dropped', '(sCbMarkGuid != 0 || n != 0)', 'sCbMarkGuid != 0'],
  ['9 a new game on the same world keeps the lists', 'fresh = newGame && !trip', 'fresh = false'],
  ['9 a new game on another world drops them', 'n != 0 && world != sCbMarkWorld', 'false'],
  ['9 a kept list takes the new guid', 'else if (fresh && n != 0) sCbMarkGuid = game;', ''],
  ['9 a trip is judged by the guid', 'newGame && !trip', 'newGame'],
  ['3 the first save names the lists', 'if (g != 0) sCbMarkGuid = g;', ''],
  ['8b an older save drops the re-cloud census', 'ticks == sRcSavedTicks', 'true'],
  ['8 an older save drops the snapshot', ' || ticks != sCbSaveTicks) CbSnapClear();', ') CbSnapClear();'],
  ['P1 a dropped twin is recorded', 'sCiTwinDropped[pair[i]] = true;', ''],
  ['P2 a held or filled twin is kept', 'if (tw.InInventory || (tw.Inventory != null && !tw.Inventory.IsEmpty)) continue;', ''],
  ['P4 another game drops the mark lists', 'if (drop) { sCbMarkGuid = 0; CbMarkDataClear(); FpClear(); }', 'if (drop) { }'],
  ['P5 one lot does not stop the others', 'catch (Exception x) { ShortcutLog("cloudedborn: "', 'catch (ArgumentNullException x) { ShortcutLog("cloudedborn: "'],
  ['P5 a reset goes through', 'catch (Sims3.SimIFace.ResetException) { throw; }\n                catch (Exception x) { ShortcutLog', 'catch (Exception x) { ShortcutLog'],
  ['P6 the twin drop is gated', 'CbDestroyGated(tw);', 'tw.Destroy();'],
  ['5 a failed bind stays held', 'try\n                {\n                    if (GameObject', 'sBsHeld.Remove(index);\n                try\n                {\n                    if (GameObject'],
  ['5 a reset goes through', 'catch (Sims3.SimIFace.ResetException) { throw; }\n                catch (Exception x) { sBsFail++;', 'catch (Exception x) { sBsFail++;'],
  ['7 a detached urn is recorded first', 'p.Group.DetachObject(u);\n', 'p.Group.DetachObject(u);\n                Simulator.DestroyObject(new ObjectGuid(p.Guid));\n'],
];
let bad = 0;
for (const [name, a, b] of mutants) {
  const m = body.replace(a, () => b);
  const r = m === body ? 'no anchor' : run(m, '-m');
  if (r !== 'fail') { console.log(`FAIL mutant ${name}: ${r}`); bad++; }
}

// wiring in the real file (P3, P4, P7, 8)
const t = src(born);
const need = (ok: boolean, what: string) => { if (!ok) { console.log('FAIL ' + what); bad++; } };
need(t.includes('CbSnapFor(g, t);\n'), '8 world load checks the save of the snapshot');
need(t.includes('sCbSaveTicks = SimClock.CurrentTicks;'), '8 the snapshot is stamped with the save clock');
const bar = src('CloudedSaveBarrier.cs');
need(src('CloudedRecloud.cs').includes('if (!RcSavedFor(g, t, trip))'), '8b world load checks the save of the census');
need(t.includes('sRcSavedTicks = sCbSaveTicks;') && bar.includes('sRcSavedGuid = rcGuid; sRcSavedTicks = rcTicks;'), '8b the census is stamped, and kept by the rollback');
need(/sCbKept\.Clear\(\); sCbKeepLive\.Clear\(\);/.test(t), 'P3 keep rows cleared at world quit');
need(/sCbKeepLive\.Remove\(id\);\s*\n\s*if \(!spi\) rc = CloudedIc\.PageIn/.test(t), 'P3 keep row dropped before each page-in');
need(t.includes('CbMarkDataFor(g);\n'), 'P4 world load checks the game');
need(t.includes('CbMarkDataClear(); sCbMarkGuid = CbGameGuid(); sCbMarkWorld = World.GetWorldFileName();'), '9 the mark names its world');
need(t.indexOf('sCbMarkIds[lot.LotId] = ') > 0 && t.indexOf('sCbMarkIds[lot.LotId] = ') < t.indexOf('CbSpecialMarkKeys(lot.LotId);'), 'P7 mark lists before the calls that can throw');
need(t.indexOf('CloudedIc.Mark(6, ') > 0 && t.indexOf('CloudedIc.Mark(6, ') < t.indexOf('CbSpecialState(lot, "mark")'), 'P7 keep ids before the calls that can throw');
if (bad) process.exit(1);
console.log(`PASS bornreview (${mutants.length} mutants failed as they must)`);
