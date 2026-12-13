// Offline self-check of the preload ring (mods/ts3fixes/src/CloudedPreloadCore.cs + CloudedPreload.cs + CloudedPageInSeam.cs,
// docs/384 §4 P4). Windows (.NET Framework csc).
//   node tools/selftest/cloudedpreload/run.ts            rules + source shape
//   node tools/selftest/cloudedpreload/run.ts --mutate   each mutation must FAIL (prints which survived)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

function run(core: string, tag: string): boolean {
  const c = join(out, `cloudedpreload-core${tag}.cs`), exe = join(out, `cloudedpreload-test${tag}.exe`);
  writeFileSync(c, core);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'PreloadTest.cs'), c], { stdio: tag ? 'ignore' : 'inherit' });
  try { execFileSync(exe, [], { stdio: tag ? 'ignore' : 'inherit' }); return true; } catch { return false; }
}

const core = readFileSync(join(SRC, 'CloudedPreloadCore.cs'), 'utf8');
const pr = readFileSync(join(SRC, 'CloudedPreload.cs'), 'utf8');
const ps = readFileSync(join(SRC, 'CloudedPageInSeam.cs'), 'utf8');
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8');
const rcl = readFileSync(join(SRC, 'CloudedRecloud.cs'), 'utf8');
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'utf8');
const xml = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
const cpn = readFileSync(join(ROOT, 'native', 'ts3native', 'compaction.cpp'), 'utf8');
const ini = readFileSync(join(ROOT, 'native', 'ts3native', 'ts3native.ini'), 'utf8');
const shape: [string, boolean][] = [
  ['switch default on', /kCloudedPreload = true;/.test(inst) && /<kCloudedPreload value="True" \/>/.test(xml)],
  ['switch gate: tuning + cloudedborn + native live', /Instantiator\.kCloudedPreload && !sPlHarnessOff && ShortcutOn\("cloudedborn"\) && CbLive\(\)/.test(pr)],
  ['harness off is set only by CloudedPreloadCheck off / on', (pr.match(/sPlHarnessOff = /g) || []).length === 1 && /if \(op == "off" \|\| op == "on"\) \{ sPlHarnessOff = op == "off";/.test(pr)],
  ['CbStep calls the ring before the pause line', /if \(CdPageOne\(\)\) return;[^\n]*\n\s*if \(PlStep\(tickMs\)\) return;[^\n]*\n\s*if \(sCbHold \|\| Sims3\.Gameplay\.Gameflow\.CurrentGameSpeed == /.test(born)],
  ['player pause = Pause, no speed lock, live, not travelling (docs/384 §13.2)', /GameSpeed\.Pause && !Sims3\.Gameplay\.Gameflow\.GameSpeedLocked && GameStates\.IsLiveState\s+&& !GameStates\.IsTravelling/.test(pr)],
  ['seam fallback starts nothing in a pause (it cannot hide the lot)', /if \(Sims3\.Gameplay\.Gameflow\.CurrentGameSpeed == Sims3\.SimIFace\.Gameflow\.GameSpeed\.Pause\) return false;\s+PsReq best = null;/.test(ps)],
  ['pause / CAS / Buy-Build / Edit Town / save gate; a player pause passes', /\(!PlPlayerPaused\(\) && SimFrozenOrNotLive\(\)\) \|\| GameStates\.IsCasState \|\| GameStates\.IsBuildBuyLikeState \|\| GameStates\.IsEditTownState \|\| sSaveBarrier/.test(pr)],
  ['gated: nothing starts', /PatchCounters\(\)\[kPlGated\]\+\+; \}\s*\n\s*return false;/.test(pr)],
  ['anchors household scope only (unknown = household)', /if \(s == null \|\| s\.HasBeenDestroyed \|\| !IsPlayerSim\(s\)\) continue;/.test(pr)],
  ['route end = planned destination', /GetSegmentEndPoint\(n - 1, out end\)/.test(pr)],
  ['memory gate shared with the household plan', /bool tight = HpTight\(\);/.test(pr)],
  ['cancel goes through the seam', /if \(v == PreloadCore\.kCancel\) \{ PsCancel\(p\.Id\);/.test(pr)],
  ['joins capped in ETA order', /PreloadCore\.Admit\(etas, sPlLots\.Count, cap\)/.test(pr)],
  ['requests go through the seam', /if \(!PsRequest\(ids\[k\], "preload", etas\[k\]\)\) continue;/.test(pr)],
  ['world change resets the ring', /if \(sPlEpoch != sCbEpoch\)/.test(pr)],
  ['re-cloud refuses ring members', /if \(PlHeld\(id\)\) \{ ans\[0\] = "recloud: REFUSED/.test(rcl)],
  ['seam: one page-in per frame within the slack bank or its fill floor', /CloudedCore\.SlackGo\(ref sPsBank, ref sPsLastUs, tickMs,/.test(ps) && /CbPageIn\(best\.Id, best\.Reason\);/.test(ps)],
  ['seam: requests in by another path dropped', /sPsQueue\.RemoveAll\(x => CbIndex\(x\.Id\) < 0\);/.test(ps)],
  ['log lines', ['clouded-preload: start lot=0x', 'clouded-preload: done lot=0x', 'clouded-preload: cancel lot=0x', 'clouded-preload: release lot=0x'].every(t => pr.includes(t))],
  ['native cap op before the mode gate', /static u8 CpOp\(DWORD lo\) \{\r?\n\s*if \(lo >= 0x20100 && lo <= 0x20108\)/.test(cpn)],
  ['native cap read with Compaction off', /GetPrivateProfileStringW\(L"Clouded", L"Level", L"normal"/.test(cpn) && cpn.indexOf('L"Level"') < cpn.search(/if \(!g_cpMode\) return;\r?\n    if \(!g_udOn/)],
  // rerun-tail 1209: the harness walk plans before it queues, over every armed lot; walk-poll answers for the walked lot only
  ['walk: candidates from the core, every armed lot', /PreloadCore\.WalkTargets\(kCldFarM\)/.test(pr) && /foreach \(ulong cand in sPlTest\)/.test(pr)],
  ['walk: point kept only in band and when a route plan from the selected Sim succeeds', /if \(!PreloadCore\.WalkInBand\(CldDist\(p, l\), kCldFarM\)\) continue;/.test(pr) && /Route r = sel\.CreateRoute\(\); ok = r != null && r\.PlanToPoint\(p\)\.Succeeded\(\);/.test(pr)],
  ['walk: plans bounded', /if \(tries >= PreloadCore\.kWalkMaxTries\) break;/.test(pr)],
  ['walk answer ends planned= tries=', /\+ " planned=" \+ planned \+ " tries=" \+ tries;/.test(pr)],
  ['walk marks the done counter and the lot', /sPlWalkLot = id; sPlWalkDoneMark = PatchCounters\(\)\[kPlDone\]; sPlWalkLotDone = 0;/.test(pr)],
  ['per-lot done counted in PlDone', /PatchCounters\(\)\[kPlDone\]\+\+;\r?\n\s*if \(p\.Id == sPlWalkLot\) sPlWalkLotDone\+\+;/.test(pr)],
  ['walk-poll op', /if \(op == "walk-poll"\) return PlWalkPoll\(\);/.test(pr) && /" lot-done=" \+ sPlWalkLotDone \+ " done-moved=" \+ \(PatchCounters\(\)\[kPlDone\] != sPlWalkDoneMark\)/.test(pr)],
  ['world change forgets the walk', /sPlCapLogged = -1; sPlWalkLot = 0; \}/.test(pr)],
  ['ini documents Level / PreloadCap', /\r?\nLevel=normal\r?\nPreloadCap=0\r?\n/.test(ini)],
];
let bad = 0;
for (const [n, ok] of shape) if (!ok) { console.log(`FAIL source shape: ${n}`); bad++; }

if (process.argv.includes('--mutate')) {
  const muts: [string, string, string][] = [
    ['memory gate', 'inRing && !memTight ? kJoin', 'inRing ? kJoin'],
    ['dwell', 'inOut || loadedS < kDwellS ? kStay', 'inOut ? kStay'],
    ['cancel', 'return inOut ? kStay : kCancel;', 'return kStay;'],
    ['cap', 'int room = Math.Max(0, cap - members);', 'int room = cap;'],
    ['eta order', 'int c = etas[a].CompareTo(etas[b]);', 'int c = 0;'],
    ['camera margin', '+ (camera ? kCamExtraM : 0f)', ''],
    ['no answer default', '(bits & 0x100) == 0 ? kDefaultCap', '(bits & 0x100) == 0 ? 0'],
    ['walk band near edge', 'd > farM + kWalkEdgeM &&', 'd >= farM &&'],
    ['walk band ring edge', 'd < InM(farM, false) - kWalkEdgeM', 'd < InM(farM, false)'],
    ['walk offset out of band', '{ 30f, 15f, 45f }', '{ 30f, 15f, 55f }'],
    ['walk bearings', '{ 0f, 15f, -15f, 30f, -30f, 45f, -45f }', '{ 0f, 15f, 30f, 45f }'],
    ['walk order', 'l.Add(new float[] { a, farM + o });', 'l.Insert(0, new float[] { a, farM + o });'],
    ['walk distance order', '{ 30f, 15f, 45f }', '{ 15f, 30f, 45f }'],
    ['rotate sign', 'rz = (float)(x * s + z * c)', 'rz = (float)(-x * s + z * c)'],
    ['ray from the Sim end', 'float t = len;', 'float t = 0f;'],
    ['ray none', 'return t > 0f ? t : -1f;', 'return t;'],
    ['ray stop test', 'distAt(t) > target', 'distAt(t) >= target + kWalkStepM'],
  ];
  let survived = 0;
  muts.forEach(([n, a, b], i) => {
    const c2 = core.replace(a, b);
    if (c2 === core) { console.log(`FAIL mutation anchor missing: ${n}`); survived++; return; }
    const ok = run(c2, `-m${i}`);
    console.log(`${ok ? 'SURVIVED' : 'killed'} mutation: ${n}`);
    if (ok) survived++;
  });
  process.exit(survived ? 1 : 0);
}

if (!run(core, '') || bad) process.exit(1);
console.log(`cloudedpreload source shape ok (${shape.length} checks)`);
