// The opportunity tie, the resume and the early return: the shipped methods compiled against stubs, then their call sites. Windows (.NET Framework csc).
//   node tools/selftest/othersims-opportunity/run.ts [--mutate]   (--mutate: each mutation must FAIL)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const method = (file: string, start: string): string => {
  const t = rd(file), at = t.indexOf(start), end = t.indexOf('\n        }\n', at);
  if (at < 0 || end < 0) throw new Error(file + ': no method ' + start);
  return t.slice(at, end) + '\n        }\n';
};
const named = rd('FarSimSearchCore.cs').split('\n').find(l => l.includes('static bool Named('))!;
const shipped = [
  method('FarSimSearch.cs', 'static bool FqOppTie('), method('FarSimSearch.cs', 'static void OppNote('), method('FarSimSearch.cs', 'static List<Opportunity> OppSuspended('),
  method('FarSimSearch.cs', 'static bool OppHot('), method('FarSimSearch.cs', 'static void OppMarkHot('), method('FarSimSearch.cs', 'static bool OppMayLeave('),
  rd('FarSimSearch.cs').split('\n').find(l => l.includes('static bool OppNarrow()'))!,
  method('FarSimSearch.cs', 'static void OppWalkDrop('), method('FarSimSearch.cs', 'static void OppDropOne('),
  rd('FarSimSearch.cs').split('\n').filter(l => l.includes('static bool sOppWalkKeep') || l.includes('static readonly System.Reflection.FieldInfo sOppListener')).join('\n'),
  method('FarSimSearch.cs', 'static bool OppWaits('), method('FarSimSearch.cs', 'static void OppResume('),
  method('CloudedOtherSimsMoverCore.cs', 'public static string Tie('),
  'static long sOppNoted = -1;\n',
  'static bool sOppHooks = false; const int kOppHotHours = 3, kOppHotMax = 64; static readonly Dictionary<ulong, long> sOppHot = new Dictionary<ulong, long>();\n',
  'static class FS { ' + named.trim() + ' }\n',
].join('\n');
const rules = (text: string, tag: string): boolean => {
  const c = join(out, `othersims-opportunity${tag}.cs`), exe = join(out, `othersims-opportunity${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(c, readFileSync(join(import.meta.dirname, 'OppTest.cs'), 'utf8').replace('//EXTRACTED', () => text));
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, c], { stdio });
  try { execFileSync(exe, [], { stdio, timeout: 60000 }); return true; } catch { return false; } // selftest-pure-ok: a hang limit only
};
let bad = 0;
const check = (name: string, ok: boolean) => { if (!ok) { bad++; console.log('FAIL ' + name); } };
// [what, file, start of the method, exact text it must hold]
type Row = [string, string, string, string];
const rows: Row[] = [
  ['hooks off by default', 'FarSimSearch.cs', 'static long sOppNoted', 'static bool sOppHooks = false;'],
  ['cleared at load and quit', 'DesimReturn.cs', 'static void DrReset(', 'sOppHot.Clear();'],
  ['every body take', 'FarSimRebuild.cs', 'static bool UdTied(', 'FqOppTie(Household.ActiveHousehold, s) || '],
  ['unreadable keeps the body', 'FarSimRebuild.cs', 'static bool UdTied(', 'catch (Exception) { return true; }'],
  ['npc cancel', 'CloudedRecloudNpcCancel.cs', 'static RtNc RtNcAsk(', ' || FqOppTie(hh, s)'],
  ['other sims', 'CloudedOtherSimsTied.cs', 'static string OsTie(', 'FqOppTie(hh, s)'],
  ['return make', 'UnloadDesim.cs', 'static Sim UdRsInstantiate(', 'OppResume(d, s);'],
  ['claim wake', 'FarSimRebuild.cs', 's = d.Instantiate(at);', 'OppResume(d, s);'],
  ['save build', 'DesimSave.cs', 'static void DsAccept(', 'OppResume(d, d.CreatedSim);'],
  ['early return', 'DesimReturn.cs', 'static int DrOne(', ' || OppWaits(d);'],
  ['claim near home', 'DesimReturn.cs', 'static void DrTick(', ' && !OppWaits(d)'],
  ['never given up', 'DesimReturn.cs', 'static int DrFail(', 'n >= UD.kRetMaxTries && OppWaits(d)'],
  ['hooks all or none', 'CloudedOppTarget.cs', 'static void ApplyCloudedOppTarget(', 'sOppHooks = ok;'],
  ['walk exception, household walks only', 'CloudedRecloud.cs', 'public int Step(long untilUs)', 'if (!lotObjects) OppWalkDrop(e.Key, kids);'],
  ['save walk keeps the target', 'CloudedSaveLoad.cs', 'bool hwOn = ShortcutOn("householdtargets")', 'sOppWalkKeep = true;'],
  ['hooks installed', 'EaFixes.cs', 'ApplyFarSimSearch();', 'ApplyCloudedOppTarget();'],
  ['click marks hot, then wakes', 'CloudedOppTarget.cs', 'static void OppClick(', 'OppMarkHot(d.SimDescriptionId);\n                Ft4Wake(d, -1);'],
  ['player never woken or tagged', 'CloudedOppTarget.cs', 'static SimDescription OppAway(', ' || IsPlayerDesc(d)'],
  ['resume marks hot', 'CloudedOppTarget.cs', 'static void OppResumed(', 'OppMarkHot(o.TargetSimDescription.SimDescriptionId);'],
  ['tag name only without a body', 'CloudedOppTarget.cs', 'static string OppName(', '|| o.TargetObject != null'],
];
const holds = (text: string, r: Row): boolean => {
  const at = text.indexOf(r[2]), end = text.indexOf('\n        }\n', at);
  return at >= 0 && text.slice(at, end).includes(r[3]);
};
check('rules', rules(shipped, ''));
for (const r of rows) check('source: ' + r[0], holds(rd(r[1]), r));
if (process.argv.includes('--mutate')) {
  const mutants: [string, string, string][] = [
    ['narrow without the hooks', 'sOppHooks && ShortcutOn', 'ShortcutOn'],
    ['narrow with the switch off', 'sOppHooks && ShortcutOn("clouddesimopp")', 'sOppHooks'],
    ['source leaves', ' && o.SourceObject != s', ''],
    ['custom target leaves', ' && o.CustomTarget == null', ''],
    ['homeless leaves', ' && d.LotHome != null', ''],
    ['player leaves', '&& !IsPlayerDesc(d) && !OppHot', '&& !OppHot'],
    ['hot leaves', ' && !OppHot(d.SimDescriptionId);', ';'],
    ['hot for ever', ' && now - at < SimClock.ConvertToTicks(kOppHotHours, TimeUnit.Hours)', ''],
    ['table unbounded', 'sOppHot.Count >= kOppHotMax', 'false'],
    ['resume not hot', 'OppMarkHot(d.SimDescriptionId); DiagLine', 'DiagLine'],
    ['waits at once when narrow', '!OppNarrow() || OppHot', 'true || OppHot'],
    ['waits when not hot', 'return !OppNarrow() || OppHot', 'return true || !OppNarrow() || OppHot'],
    ['unknown household leaves', 'if (act == null) return true;', 'if (act == null) return false;'],
    ['member without a body holds everything', 'Sim hs = h.CreatedSim;', 'Sim hs = h.CreatedSim; if (hs == null) return true;'],
    ['history target not asked', 'i.TargetSimDescriptionId == id || ', ''],
    ['history source not asked', ' || i.SourceSimDescriptionId == id', ''],
    ['history holds any Sim', 'i != null && (', 'i != null || ('],
    ['list missing silent', 'OppNote(h.FullName + " has a body', 'string.Concat(h.FullName + " has a body'],
    ['toddler logs', 'hs != null && !h.ToddlerOrBelow', 'hs != null'],
    ['history throw leaves', 'every Sim held"); return true;', 'every Sim held"); continue;'],
    ['list throw holds everything', 'history read"); }\n', 'history read"); return true; }\n'],
    ['no rate limit', '< SimClock.ConvertToTicks(1, TimeUnit.Hours)) return;', '< 0) return;'],
    ['clock going back silences', ' && now >= sOppNoted', ''],
    ['target not asked', 'o.TargetSimDescription == s.SimDescription || ', ''],
    ['source and custom target not asked', ' || FS.Named(true, o.TargetObject, o.SourceObject, s)', ''],
    ['resume for another Sim', 'o.TargetSimDescription == d && ', ''],
    ['resume although the target is there', ' && o.TargetObject == null', ''],
    ['walk without the listener', 'sOppListener.GetValue(o) == null || ', ''],
    ['walk in the save', 'o == null || sOppWalkKeep || ', 'o == null || '],
    ['walk drops any id copy', 'if (id != null && id.ObjectId != s.ObjectId) id = null;', ''],
    ['walk keeps the id copy', 'if (id != null) OppDropOne(kids, id);', ''],
    ['household target returns early', ' && !IsPlayerDesc(d)', ''],
  ];
  for (const [name, from, to] of mutants) {
    check('mutant text: ' + name, shipped.includes(from));
    let survived = false;
    try { survived = rules(shipped.replace(from, () => to), '-m'); } catch { } // a mutant that does not compile is killed
    check('SURVIVED: ' + name, !survived);
  }
  for (const r of rows) {
    const t = rd(r[1]), i = t.indexOf(r[3], t.indexOf(r[2]));
    check('SURVIVED without: ' + r[0], !holds(t.slice(0, i) + t.slice(i + r[3].length), r));
  }
  console.log(`othersims-opportunity mutations: ${mutants.length + rows.length} tried`);
}
console.log(bad ? `othersims-opportunity: ${bad} FAIL` : 'othersims-opportunity ok');
process.exit(bad ? 1 : 0);
