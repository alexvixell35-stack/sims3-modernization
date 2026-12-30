// Offline self-check of the keep-row live-id twin rule (docs/370 §219, docs/413 §4, docs/1000 §4). Replaces keepwbd (§213/§214):
// the keep page-in asks FindById per off-list record; live = twin (id 0, flagged), dead = load with its own id. Native writes the
// live ids, managed reads them as the row's kept originals. Text checks on native + managed sources, then mutants that must fail.
//   node tools/selftest/identitykeep/run.ts
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const files = {
  nat: readFileSync(join(ROOT, 'native', 'ts3native', 'clouded.cpp'), 'utf8'),
  born: readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8'),
  core: readFileSync(join(SRC, 'CloudedCore.cs'), 'utf8'),
  second: readFileSync(join(SRC, 'CloudedSecondMark.cs'), 'utf8'),
};
type F = typeof files;
function checks(f: F): [string, boolean][] {
  // merge 1208z: live twins (§219, §219.3) or an off-list §56.5 kept id destroyed since (Steam keep identity)
  const gate = /static int ClGateAct\(int gate, bool clouds, bool live, bool kept\) \{\s*return gate == 1 \? \(clouds \? 1 : 0\) : gate == 2 \? \(live \|\| \(!clouds && kept\) \? 2 : 0\) : 0;\s*\}/;
  return [
    ['native: gate 2 twins every live record (§219.3: cloud-list too)', gate.test(f.nat)],
    ['native: FindById asked on every keep page-in record', f.nat.includes('const bool live = g_clGate == 2 && RkLive(svc, id);')],
    ['native: live ids recorded for managed', f.nat.includes('if (live) ClKeepLiveAdd(g_clGateLot, id);')],
    ['native: the lot\'s rows cleared at its keep page-in', f.nat.includes('if (s.keepGate == 2) ClKeepLiveClear(s.id);')],
    ['native: Expect 6 / 0x100+ read the live ids', f.nat.includes('if (what == 6) return (DWORD)ClKeepLiveGet(ClU(lo, hi), -1);')],
    ['managed: same rule in CloudedCore', /public static int KeepLiveAct\(bool onCloudList, bool live\) \{ return live \? 2 : 0; \}/.test(f.core)],
    ['managed: originals = live ids (kept note)', /foreach \(GameObject g in spKept\) if \(!CloudedCore\.KeepLiveOriginal\(rowFlags, live != null && live\.ContainsKey\(g\.ObjectId\.Value\)\)\) spawns\.Add\(g\);/.test(f.born)],
    ['managed: hidden originals filtered after the page-in', f.born.indexOf('Dictionary<ulong, bool> live = (rowFlags & CloudedCore.kFlagKeeps) != 0 ? CbKeepLiveRead(id) : null;') > f.born.indexOf('int rc = CloudedIc.PageIn(Lo(id), Hi(id));')],
    ['managed: idledger cost line', f.born.includes('CbDiag("idledger: lot=0x" + id.ToString("X16") + " n=" + n + " us=" + (CbNowUs() - t0));')],
    ['managed: §211 collision twins skip keep rows', f.born.includes('if (!sCbKeepLive.ContainsKey(id)) CiDropCollisionTwins(lot, id, dropped);')],
    ['managed: sliced keep page-in reads the live ids (§219.4)', f.born.includes('else if (spi && (k.Flags & CloudedCore.kFlagKeeps) != 0 && (rc == 0 || rc == -21))') && f.born.includes('foreach (ulong v in CbKeepLiveRead(id).Keys) lw.Set(v, CloudedCore.kRoleW);')],
    ['managed: a hole\'s own door jigs are content, per hole and slot (§56.6)', /foreach \(RabbitHole rh in lot\.GetObjects<RabbitHole>\(\)\)[\s\S]{0,400}px\.SlotToSlotInfo\.Values\)\r?\n\s*if \(si\.Footprint is Sims3\.Gameplay\.Abstracts\.RabbitHoleDoorJig && !si\.Footprint\.HasBeenDestroyed\) d\[si\.Footprint\.ObjectId\.Value\] = true;/.test(f.born)],
    ['managed: combo doors read on the proxy (§56.6)', f.born.includes('rh.HasBeenDestroyed ? null : rh.RabbitHoleProxy ?? rh;')],
    ['managed: door jigs leave the kept spawns and the hidden ids (§56.6)', f.born.includes('if (hidIds != null) foreach (ulong j in jigs.Keys) hidIds.Remove(j);') && f.born.includes('spKept.FindAll(g => !jigs.ContainsKey(g.ObjectId.Value) && !CbKeptIdAssert(')],
    ['managed: kept-settle never moves a door jig (§56.6)', f.born.includes('!g.InWorld || g is Sims3.Gameplay.Abstracts.RabbitHoleDoorJig ||')],
    ['retired: §209 mark stores gone', !/sCbMarkKeepNat|KeepRowOriginal/.test(f.born + f.core)],
    // §219.7: the dead-id rule alone brought the data object back empty (France r1 Nectary readers objects=0, tomb made=0 of 70, every
    // keep row old-instance=1): its record must be flagged at the world load, so the §214 snapshot is back on the keep cloud list
    ['§219.7: data-object snapshot before EA StartupComplete', (() => { const h = f.born.indexOf('public static void WbCompleteHook()'); const s1 = f.born.indexOf('CbWbdSnapTake();', h), o = f.born.indexOf('WbCompleteOrig();', h); return h >= 0 && s1 > h && o > s1; })()],
    ['§219.7: keep cloud list adds the snapshot ids', f.born.includes('foreach (ulong[] w in sCbWbdSnap)') && f.born.includes('if (CloudedCore.KeepCloudWbd(w[1] == lot.LotId, w[1] == 0, w[1] == 0 && w[2] == lot.LotId)) { cloud.Add(id); sCbKeepWbd++; }')],
    ['§219.7: on-lot or off-lot-standing-here rule', /public static bool KeepCloudWbd\(bool onThisLot, bool offAnyLot, bool standsHere\)\s*\{\s*return onThisLot \|\| \(offAnyLot && standsHere\);/.test(f.core)],
    // §219.9: France r2 A170 door twin `tail=kept` (EA's tail skipped it): the spot rule on the live W originals drops the twin
    ['§219.9: keep rows drop the twin EA\'s tail kept', f.born.includes('else CbDropKeepTwins(lot, id, dropped);')],
    ['§219.9: the paired lot object (twin) is destroyed, not the original', f.born.includes('tw = GameObject.GetObject<GameObject>(new ObjectGuid(pair[i]));') && f.born.includes('try { CbDestroyGated(tw); }') && f.born.includes('static void CbDestroyGated(GameObject g) { string t = CbDestroyEnter(); try { g.Destroy(); } finally { CbDestroyLeave(t); } }')],
    ['§219.9: household or unknown-scope lot never touched', f.born.includes('if (lot == null || lot.Household != null || !sCbKeepLive.TryGetValue(id, out live) || live.Count == 0) return;')],
    ['§224: both marks hand the lot\'s pin keys to the keep plan', f.born.includes('cloudIds = CbKeepCloud(lot, wbKnown, spawnerQuiet, f.Pins);') && f.second.includes('CbKeepCloud(lot, wbKnown, spawnerQuiet, f.Pins);')],
    ['§224: an uncovered hold refuses before the keep plan', /if \(!CloudedCore\.KeepPinsCovered\(lotPins, checkedKeys\)\) return null;\r?\n\s*bool\[\] keep = CloudedCore\.KeepPlan\(/.test(f.born)],
    ['§219.9: drop line', f.born.includes('CbDiag("cloudedborn: keep-twin drop lot=0x"')],
  ];
}
let bad = 0;
for (const [n, ok] of checks(files)) if (!ok) { console.log('FAIL identitykeep: ' + n); bad++; }
if (bad) process.exit(1);
const mutants: [string, (f: F) => F][] = [
  ['old rule: every off-list record twins (Nectary objects=0)', f => ({ ...f, nat: f.nat.replace('(live || (!clouds && kept) ? 2 : 0)', '(clouds ? 0 : 2)') })],
  ['no FindById: live always false', f => ({ ...f, nat: f.nat.replace('g_clGate == 2 && RkLive(svc, id);', 'g_clGate == 2 && false;') })],
  ['live ids never recorded', f => ({ ...f, nat: f.nat.replace('if (live) ClKeepLiveAdd(g_clGateLot, id);', '') })],
  ['stale rows kept across page-ins', f => ({ ...f, nat: f.nat.replace('if (s.keepGate == 2) ClKeepLiveClear(s.id);', '') })],
  ['managed rule inverted', f => ({ ...f, core: f.core.replace('return live ? 2 : 0;', 'return live ? 0 : 2;') })],
  ['hidden filter before the page-in', f => ({ ...f, born: f.born.replace('Dictionary<ulong, bool> live = (rowFlags & CloudedCore.kFlagKeeps) != 0 ? CbKeepLiveRead(id) : null;', '').replace('int rc = CloudedIc.PageIn(Lo(id), Hi(id));', 'Dictionary<ulong, bool> live = (rowFlags & CloudedCore.kFlagKeeps) != 0 ? CbKeepLiveRead(id) : null;\n            int rc = CloudedIc.PageIn(Lo(id), Hi(id));') })],
  ['§219 cloud-list exemption back (France doors collide)', f => ({ ...f, nat: f.nat.replace('(live ? 2 : 0)', '(clouds || !live ? 0 : 2)').replace('g_clGate == 2 && RkLive(svc, id);', 'g_clGate == 2 && !clouds && RkLive(svc, id);') })],
  ['collision twins back on keep rows', f => ({ ...f, born: f.born.replace('if (!sCbKeepLive.ContainsKey(id)) CiDropCollisionTwins', 'CiDropCollisionTwins') })],
  ['sliced keep page-in without the live read (China Shang Simla Market tomb made=0)', f => ({ ...f, born: f.born.replace('else if (spi && (k.Flags & CloudedCore.kFlagKeeps) != 0 && (rc == 0 || rc == -21))', 'else if (false)') })],
  ['door jigs filed as spawns (IP El Hospital 7/9)', f => ({ ...f, born: f.born.replace('!jigs.ContainsKey(g.ObjectId.Value) && ', '') })],
  ['door jigs left in the hidden ids', f => ({ ...f, born: f.born.replace('if (hidIds != null) foreach (ulong j in jigs.Keys) hidIds.Remove(j);', '') })],
  ['any jig counts, not the hole\'s own', f => ({ ...f, born: f.born.replace('foreach (RabbitHole rh in lot.GetObjects<RabbitHole>())', 'foreach (RabbitHole rh in new RabbitHole[0])') })],
  ['combo piece read instead of its proxy', f => ({ ...f, born: f.born.replace('rh.RabbitHoleProxy ?? rh;', 'rh;') })],
  ['destroyed jig counted', f => ({ ...f, born: f.born.replace(' && !si.Footprint.HasBeenDestroyed', '') })],
  ['kept-settle moves a door jig', f => ({ ...f, born: f.born.replace('g is Sims3.Gameplay.Abstracts.RabbitHoleDoorJig || g is Sims3.Gameplay.Objects.Vehicles', 'g is Sims3.Gameplay.Objects.Vehicles') })],
  ['§219 as run in r1: no data-object snapshot (France Nectary readers 0)', f => ({ ...f, born: f.born.replace(/\n\s+try \{ if \(ShortcutOn\("cloudedborn"\)\) CbWbdSnapTake\(\);[^\n]*/, '') })],
  ['snapshot after EA destroy (the §213 foldfd bug)', f => ({ ...f, born: f.born.replace(/(\n\s+try \{ if \(ShortcutOn\("cloudedborn"\)\) CbWbdSnapTake\(\);[^\n]*)(\n\s+WbCompleteOrig\(\);)/, '$2$1') })],
  ['keep list ignores the snapshot', f => ({ ...f, born: f.born.replace('{ cloud.Add(id); sCbKeepWbd++; }', '{ sCbKeepWbd++; }') })],
  ['off-lot data object not adopted', f => ({ ...f, core: f.core.replace('return onThisLot || (offAnyLot && standsHere);', 'return onThisLot;') })],
  ['§219.9: kept twin not dropped (France r2 extra door)', f => ({ ...f, born: f.born.replace('else CbDropKeepTwins(lot, id, dropped);', '') })],
  ['§219.9: original dropped instead of the twin', f => ({ ...f, born: f.born.replace('tw = GameObject.GetObject<GameObject>(new ObjectGuid(pair[i]));', 'tw = w[i];') })],
  ['§219.9: twin destroy put under a condition', f => ({ ...f, born: f.born.replace('try { g.Destroy(); }', 'try { if (t != null) g.Destroy(); }') })],
  ['§224: first mark drops the pin keys', f => ({ ...f, born: f.born.replace('spawnerQuiet, f.Pins);', 'spawnerQuiet, null);') })],
  ['§224: second pass drops the pin keys', f => ({ ...f, second: f.second.replace('spawnerQuiet, f.Pins);', 'spawnerQuiet, null);') })],
  ['§224: guard not asked', f => ({ ...f, born: f.born.replace('if (!CloudedCore.KeepPinsCovered(lotPins, checkedKeys)) return null;', '') })],
  ['§219.9: household lot touched', f => ({ ...f, born: f.born.replace('if (lot == null || lot.Household != null || !sCbKeepLive', 'if (lot == null || !sCbKeepLive') })],
];
for (const [name, m] of mutants) {
  const f2 = m(files);
  if (JSON.stringify(f2) === JSON.stringify(files)) { console.log('FAIL identitykeep mutation anchor missing: ' + name); process.exit(1); }
  if (checks(f2).every(([, ok]) => ok)) { console.log('FAIL identitykeep mutant survived: ' + name); process.exit(1); }
}
console.log(`identitykeep source checks ok (${checks(files).length}), mutations killed ${mutants.length}/${mutants.length}`);
