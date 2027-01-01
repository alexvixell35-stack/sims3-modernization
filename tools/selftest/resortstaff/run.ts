// Hired resort staff kept while the lot is out (docs/handoff/resort-staff-1228.md): rules of ResortStaffCore and their wiring.
//   node tools/selftest/resortstaff/run.ts            rules + wiring
//   node tools/selftest/resortstaff/run.ts --mutate   each mutation of a scratch copy (core or wiring) must FAIL
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), OUT = join(ROOT, 'build', 'selftest');
mkdirSync(OUT, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('ResortStaffCore.cs');

function run(src: string, tag: string): boolean {
  const c = join(OUT, `resortstaff-core${tag}.cs`), exe = join(OUT, `resortstaff${tag}.exe`);
  writeFileSync(c, src);
  // a mutant that does not compile throws here: it must not count as killed
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'ResortStaffTest.cs'), c], { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 60000);   // a compile error, start failure, crash or hang throws: never a kill (tools/selftest/mutant.ts)
}

const files = ['CloudedResortStaff.cs', 'CloudedIdentity.cs', 'CloudedIdentityUrn.cs', 'CloudedRecloud.cs', 'CloudedBorn.cs'];
type Src = Record<string, string>;
const real: Src = Object.fromEntries(files.map(f => [f, rd(f)]));
const before = (t: string, a: string, b: string) => { const i = t.indexOf(a), j = t.indexOf(b); return i >= 0 && j > i; };
const wiring = (s: Src): [string, boolean][] => {
  const rs = s['CloudedResortStaff.cs'], id = s['CloudedIdentity.cs'], rc = s['CloudedRecloud.cs'];
  const unreg = rs.slice(rs.indexOf('static bool RsfUnregister('), rs.indexOf('static List<ResortWorker> RsfServices('));
  return [
    ['the shift ends before any answer, so EA\'s body finds none', before(unreg, 'RsfEndShift(w, info);', 'bool keep = dispose')],
    ['switch off: EA only, no shift ended and no record touched by us', before(unreg, '!RsfOn() ||', 'RsfEndShift(w, info);') && rs.includes('if (!RsfOn()) { DisposeOrig(ownerObject); return; }')],
    ['the Sim leaves in EA\'s one-shot task, never in our frame', rs.includes('OneShotFunctionTask(s.SetToLeave)') && !rs.includes('SetToLeave()') && rs.split('DisposeOrig(ownerObject);').length === 2],
    ['ids noted before the drop', before(rc, 'sRsf.Out(id, vector);', 'RcSliceIndex(sl);')],
    ['a broken drop names what stayed', rc.includes('sRsf.StillLive(s.Id, s.Vector.FindAll(o => RcObj(o) != null));')],
    ['only the page-in that passed is whole', id.includes('RsfPageIn(id, false);') && /CiResPageIn\(id\);[^\n]*\n\s*RsfPageIn\(id, true\);/.test(id)],
    ['records move with the collision pairs', id.includes('RsfMove(o, nu);')],
    ['failed page-in keeps everything', id.includes('if (CloudedIdentityCore.LotIn(rc)) { CiResPageIn(id); RsfPageIn(id, false); }')],
    ['checked page-in: pairs first, then the missing', /CiResPageIn\(id\);[^\n]*\n\s*RsfPageIn\(id, true\);\n\s*CiReattach\(id\);/.test(id)],
    ['identity switch off still checks', id.includes('if (!CiOn()) { RsfPageIn(id, true); return; }')],
    ['world load and quit', id.includes('static void CiResWorld(bool born)\n        {\n            RsfWorld(born);')],
    ['urn path', s['CloudedIdentityUrn.cs'].includes('if (isIn) { CiResPageIn(lot); RsfPageIn(lot, false); }')],
    ['Dispose is asked by id, the staffing pass by what is out', rs.includes('bool keep = dispose ? sRsf.KeepOnDispose(id.Value) : sRsf.KeepOnPass(GameObject.GetObject(id) != null, CbCount() > 0);')],
    ['world change: forget, then note what the load left out', before(rs, 'sRsf.Clear(); sRsfRec.Clear(); sRsfKept', 'sCiMark.TryGetValue(lot, out ids); sRsf.Out(lot, ids);')],
    ['page-in check: switch first, a record goes only without its object, its shift ended before', rs.includes('sRsf.In(lot, whole, v => GameObject.GetObject(new ObjectGuid(v)) != null);') && rs.includes('if (ids.Count == 0 || !RsfOn()) return;') && /if \(!all\.TryGetValue\(id, out info\) \|\| GameObject\.GetObject\(id\) != null\) continue;\s*RsfEndShift\(w, info\);\s*all\.Remove\(id\);/.test(rs)],
    ['a move ends the shift of the record it replaces', rs.includes('if (old != null) RsfEndShift(w, old);')],
    ['records of posts that are out: forgotten at a world change, noted at load', rs.includes('sRsfRec.Clear();') && before(rs, 'sRsf.Out(lot, ids);', 'if (born && RsfOn()) RsfNoteOut();')],
    ['a record a mod replaced comes back: pass, move, page-in', unreg.includes('if (keep && sRsfRec.ContainsKey(id.Value)) RsfPutBack(all, id); else if (keep) sRsfRec[id.Value] = info;') && before(rs, 'RsfPutBack(all, new ObjectGuid(from));', 'ResortStaffCore.Move(all') && before(rs, 'if (RsfOn()) RsfBackIn();', 'if (ids.Count == 0 || !RsfOn()) return;')],
    ['a Sim hired for a post that is out counts as assigned, resort workers only', rs.includes('return TaskOrig(sim) || ((object)this is ResortWorker && RsfHiredAway(sim));')],
    ['hooks applied', s['CloudedBorn.cs'].includes('ApplyCloudedResortStaff();')],
  ];
};

const MUT: [string, string, string][] = [
  ['late Dispose deletes', 'ids.Contains(id)) return true;', 'ids.Contains(id)) return false;'],
  ['any object kept while a lot is out', 'ids != null && ids.Contains(id)', 'ids != null'],
  ['cancelled drop keeps survivors', '!live.Contains(v)', 'true'],
  ['only the first lot out is asked', 'if (ids != null && ids.Contains(id)) return true;', 'return ids != null && ids.Contains(id);'],
  ['cancelled drop forgets the lot', 'mOut[lot] = ids.FindAll(v => !live.Contains(v));', 'mOut.Remove(lot);'],
  ['cancelled drop notes a lot of its own', 'if (mOut.TryGetValue(lot, out ids) && ids != null) mOut', 'if (!mOut.TryGetValue(lot, out ids)) ids = new List<ulong>(); if (ids != null) mOut'],
  ['cancelled drop with unknown ids throws', 'if (mOut.TryGetValue(lot, out ids) && ids != null) mOut', 'if (mOut.TryGetValue(lot, out ids)) mOut'],
  ['re-cloud after unknown ids throws', '&& mOut.TryGetValue(lot, out old) && old != null)', '&& mOut.TryGetValue(lot, out old))'],
  ['re-cloud writes into the caller\'s list', 'ids = new List<ulong>(ids); ids.AddRange(old);', 'ids.AddRange(old);'],
  ['whole page-in with unknown ids: null', 'return ids ?? new List<ulong>();', 'return ids;'],
  ['short page-in deletes', 'mOut[lot] = ids; return new List<ulong>();', 'mOut.Remove(lot); return ids;'],
  ['short page-in forgets the missing', '!whole && ids != null', 'false'],
  ['short keeps present objects noted', '!found(v)', 'true'],
  ['re-cloud forgets the missing', 'ids.AddRange(old); ', ''],
  ['pass deletes while a lot is out', '(anyLotOut || mOut.Count > 0)', 'anyLotOut'],
  ['pass ignores the native list', '(anyLotOut || mOut.Count > 0)', 'mOut.Count > 0'],
  ['pass always keeps', '!found && (anyLotOut || mOut.Count > 0)', '!found'],
  ['found object kept', '!found && (', '('],
  ['lot stays out after page-in', 'mOut.Remove(lot);', ''],
  ['page-in names no object', 'return ids ?? new List<ulong>();', 'return new List<ulong>();'],
  ['record not moved', 'records[to] = rec;', ''],
  ['old id keeps the record', 'records.Remove(from);', ''],
  ['replaced record not handed back', 'records.TryGetValue(to, out replaced);', ''],
  ['quit keeps lots', 'public void Clear() { mOut.Clear(); }', 'public void Clear() { }'],
];
const WMUT: [string, string, string, string][] = [
  ['EA leave call in our frame', 'CloudedResortStaff.cs', 'Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(s.SetToLeave))', 's.SetToLeave()'],
  ['shift not ended', 'CloudedResortStaff.cs', '            RsfEndShift(w, info);\n            bool keep', '            bool keep'],
  ['switch off ends the shift', 'CloudedResortStaff.cs', 'if (!RsfOn() || all', 'if (all'],
  ['switch off skips EA on a sale', 'CloudedResortStaff.cs', 'if (!RsfOn()) { DisposeOrig(ownerObject); return; }', ''],
  ['ids not noted', 'CloudedRecloud.cs', 'sRsf.Out(id, vector);', ''],
  ['broken drop not reported', 'CloudedRecloud.cs', 'sRsf.StillLive(s.Id,', 'sRsf.Count.ToString(s.Id,'],
  ['short page-in taken as whole', 'CloudedIdentity.cs', 'RsfPageIn(id, false);', 'RsfPageIn(id, true);'],
  ['broken drop names every object', 'CloudedRecloud.cs', 's.Vector.FindAll(o => RcObj(o) != null)', 's.Vector'],
  ['Dispose answered as a staffing pass', 'CloudedResortStaff.cs', 'bool keep = dispose ?', 'bool keep = !dispose ?'],
  ['world quit keeps the lots', 'CloudedResortStaff.cs', 'sRsf.Clear(); sRsfRec.Clear(); sRsfKept', 'sRsfRec.Clear(); sRsfKept'],
  ['world load notes no lots', 'CloudedResortStaff.cs', 'sRsf.Out(lot, ids);', ''],
  ['found reads inverted', 'CloudedResortStaff.cs', 'v => GameObject.GetObject(new ObjectGuid(v)) != null)', 'v => GameObject.GetObject(new ObjectGuid(v)) == null)'],
  ['switch off still removes records', 'CloudedResortStaff.cs', 'ids.Count == 0 || !RsfOn()', 'ids.Count == 0'],
  ['a record goes though its object is there', 'CloudedResortStaff.cs', 'out info) || GameObject.GetObject(id) != null) continue;', 'out info)) continue;'],
  ['the removed record keeps its shift', 'CloudedResortStaff.cs', 'RsfEndShift(w, info);\n                        all.Remove(id);', 'all.Remove(id);'],
  ['the replaced record keeps its shift', 'CloudedResortStaff.cs', 'if (old != null) RsfEndShift(w, old);', ''],
  ['pairs not followed', 'CloudedIdentity.cs', 'RsfMove(o, nu);', ''],
  ['failed page-in deletes', 'CloudedIdentity.cs', '{ CiResPageIn(id); RsfPageIn(id, false); }', 'CiResPageIn(id); RsfPageIn(id, false);'],
];

let bad = 0;
if (!run(core, '')) bad++;
for (const [n, ok] of wiring(real)) if (!ok) { bad++; console.log(`FAIL wiring: ${n}`); }
if (process.argv.includes('--mutate')) {
  let killed = 0;
  MUT.forEach(([n, a, b], i) => {
    if (isKilled(n, () => run(once(core, a, b), `-m${i}`))) killed++; else bad++;
  });
  for (const [n, f, a, b] of WMUT) {
    if (real[f].split(a).length !== 2) { bad++; console.log(`FAIL mutant text not unique: ${n}`); continue; }
    if (wiring({ ...real, [f]: real[f].replace(a, () => b) }).every(r => r[1])) { bad++; console.log(`SURVIVED ${n}`); } else killed++;
  }
  console.log(`mutants killed ${killed} of ${MUT.length + WMUT.length}`);
}
console.log(bad ? `FAIL resortstaff ${bad}` : 'PASS resortstaff');
process.exit(bad ? 1 : 0);
