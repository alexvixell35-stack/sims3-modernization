// Offline self-check of the lost-Sim list (mods/ts3fixes/src/LostSimCore.cs, LostSim.cs). Windows (.NET Framework csc).
//   node tools/selftest/lostsim/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'lostsim-test.exe');
execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'LostSimTest.cs'), join(SRC, 'LostSimCore.cs'), join(SRC, 'ClearNpcCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

const src = (f: string) => readFileSync(join(SRC, f), 'latin1').replace(/\r/g, '');
const shapes = (patch: Record<string, string> = {}): [string, boolean][] => {
  const get = (f: string) => patch[f] ?? src(f);
  const born = get('CloudedBorn.cs'), loaded = born.indexOf('static void CbWorldLoaded(');
  return [
    ['noted at the end of DsBeforeSave', get('DesimSave.cs').includes('listRisk = LsRecord(hhLost, n.Lost, desc, canRefuse);')],
    ['list refusal stops go-on and is in the names', get('DesimSave.cs').includes('if (listRisk != null) { sCnGo = false; sCnWarn = null; if (names.Length == 0) names = listRisk; }')],
    ['a throwing record with a household Sim refuses', get('DesimSave.cs').includes('risk.AddRange(sLsNames.Keys);') && get('DesimSave.cs').includes('LsHousehold(id, desc[id]); } catch (Exception) { return true; } }));') && get('DesimSave.cs').includes('if (canRefuse && risk.Count > 0)')],
    ['a throwing record names every Sim it marks warned', get('DesimSave.cs').includes('listRisk = sLsRefused = LostSimCore.Names(risk,')],
    ['a throwing record without the native refuses once', get('DesimSave.cs').includes('if (noNative && LostSimCore.GoesOn(sLsWarned, risk)) sLsGo = true;') && get('DesimSave.cs').includes('if (noNative) sLsWarn = risk;')],
    ['no native: refusal skips the copy path', get('DesimSave.cs').includes('if (sLsWarn != null) sCnCopy = false;')],
    ['no native: warned before is written', get('DesimSave.cs').includes('if (sLsGo && !hhThrew && sDsShortRefused.Count == 0) { names = ""; sCnCopy = sCnGo = false; sCnWarn = null; }')],
    ['no native: told only after the dialog or notice', get('DesimSave.cs').includes('if (sLsWarn != null) foreach (ulong id in sLsWarn) sLsWarned[id] = true;')],
    ['no native: NPC-only loss is written, never past a list refusal or a household Sim', get('DesimSave.cs').includes('if (listRisk == null && sDsShortRefused.Count == 0 && LostSimCore.NpcGoesOn(sLsTest == 2 || !CbLive(), canRefuse, hh || hhThrew, n.Lost,') && get('DesimSave.cs').includes('delegate (ulong id) { return LsHousehold(id, desc[id]); }))')],
    ['once starts again on a load from file', get('LostSim.cs').includes('if (!sLsTravel && !sLsMoving) sLsWarned.Clear();')],
    ['old list text is reset before the early returns', get('DesimSave.cs').includes('sLsRefused = null; sLsWarn = null; sLsGo = false;   // LostSim.cs')],
    ['travel, move and hold are never refused', get('DesimSave.cs').includes('bool canRefuse = !travel && !sSgMove && kind != CloudedSaveGuardCore.kHold;')],
    ['only household or unknown NPCs count', get('LostSim.cs').includes('(!desc.TryGetValue(id, out d) || LsHousehold(id, d))) atRisk.Add(id);')],
    ['past household counts as household (same test as clearnpc)', get('LostSim.cs').includes('return ClearNpcCore.NeedsCopy(delegate (ulong i) { return CnScope(d); }, id, delegate { return CnPast(d); });') && get('LostSim.cs').includes('atRisk.Contains(id) || !LsHousehold(id, d) || DsHasSim(d)')],
    ['no native: go-on is asked of the at-risk list only', get('LostSim.cs').includes('if (noNative && LostSimCore.GoesOn(sLsWarned, atRisk))')],
    ['clouded lot and de-sim hold keep the entry', get('LostSim.cs').includes('CbIndex(home.LotId) >= 0 || LsHeld(d)') && get('LostSim.cs').includes('sDs.ContainsKey(id) || sFt4.Has(id) || sFt4Desc.ContainsKey(id) || sDvHold.Contains(d)')],
    ['noted when DsBeforeSave throws', /noSim = DsBeforeSave\(travel, kind\); \}\s*\n\s*catch \(Sims3\.SimIFace\.ResetException\) \{[^\n]*throw; \}[^\n]*\n\s*catch \(Exception x\) \{[^\n]*LsRecordThrown\(\);/.test(get('CloudedSaveBarrier.cs'))],
    ['written only after a good non-travel save', born.includes('if (r == 0 && !travel) try { LsWrite(); }')],
    ['load hook runs with clouding off too', born.indexOf('LsWorldLoaded();', loaded) > 0 && born.indexOf('LsWorldLoaded();', loaded) < born.indexOf('if (!CbLive()) return;', loaded)],
    ['check fault: DsBeforeSave throw asks the once rule and cleans up', get('CloudedSaveBarrier.cs').includes('noSim = DsCheckThrew("DsBeforeSave", x, false) ? "?" : null;') && get('CloudedSaveBarrier.cs').includes('DsThrowCleanup(); }')],
    ['check fault: household pass throw asks the once rule', get('DesimSave.cs').includes('if (DsCheckThrew("switched-to save pass", x, true)) { names = "?"; hhThrew = true; }')],
    ['check fault: told only after the dialog or notice', get('DesimSave.cs').includes('if (sLsFault.Fault) { sLsFault.Told(); return; }')],
    ['check fault: no copy or go-on', get('DesimSave.cs').includes('if (sLsFault.Fault) { sCnCopy = sCnGo = false; sCnWarn = null; }')],
    ['check fault: world load starts again', get('LostSim.cs').includes('sLsFault.Load();')],
    ['lostsimkeep off without the native still warns once', get('LostSim.cs').includes('if (!LostSimCore.Lists(ShortcutOn("lostsimkeep"), sLsTest == 2 || !CbLive())) return null;')],
    ['household throw: claims noted before the list is recorded', /sLsFault\.NoteHousehold\(LsRecordThrown\); \}[^}]*\}\s*try \{ listRisk = LsRecord\(/.test(get('DesimSave.cs'))],
    ['check fault: a written travel save shows the notice', /string w = sLsFault\.WrittenNotice\(\);\s*if \(w != null\) SgNotice\(w\);/.test(get('DesimSave.cs'))],
    ['switch ON by default', get('Instantiator.cs').includes('kLostSimKeep = true;') && get('Fixes.cs').includes('case "lostsimkeep": return Instantiator.kLostSimKeep;')],
  ];
};
let bad = 0;
for (const [name, ok] of shapes()) if (!ok) { bad++; console.log(`FAIL ${name}`); }
console.log(`lostsim source: ${shapes().length} checks, ${bad} FAIL`);

// mutants: the source shapes, then the pure decisions against the compiled test
const wiring: [string, string, string][] = [
  ['DesimSave.cs', 'listRisk = LsRecord(hhLost, n.Lost, desc, canRefuse);', ''],
  ['DesimSave.cs', 'sCnGo = false; sCnWarn = null; if (names.Length == 0)', 'if (names.Length == 0)'],
  ['DesimSave.cs', 'risk.AddRange(sLsNames.Keys);', ''],
  ['DesimSave.cs', 'GoesOn(sLsWarned, risk)) sLsGo = true;', 'GoesOn(sLsWarned, risk)) ;'],
  ['LostSim.cs', 'GoesOn(sLsWarned, atRisk))', 'GoesOn(sLsWarned, lost))'],
  ['LostSim.cs', 'return ClearNpcCore.NeedsCopy(delegate (ulong i) { return CnScope(d); }, id, delegate { return CnPast(d); });', 'return DsPlayer(d);'],
  ['DesimSave.cs', 'if (sLsWarn != null) sCnCopy = false;', ''],
  ['DesimSave.cs', 'if (listRisk == null && sDsShortRefused', 'if (sDsShortRefused'],
  ['DesimSave.cs', 'listRisk == null && sDsShortRefused.Count == 0 && ', 'listRisk == null && '],
  ['DesimSave.cs', 'hh || hhThrew, n.Lost,', 'hhThrew, n.Lost,'],
  ['DesimSave.cs', 'if (sLsGo && !hhThrew && sDsShortRefused.Count == 0)', 'if (false)'],
  ['DesimSave.cs', '!hhThrew && sDsShortRefused.Count == 0)', '!hhThrew)'],
  ['DesimSave.cs', 'sLsWarned[id] = true;', ';'],
  ['LostSim.cs', 'if (!sLsTravel && !sLsMoving) sLsWarned.Clear();', ''],
  ['DesimSave.cs', '!travel && !sSgMove && kind != CloudedSaveGuardCore.kHold;', '!travel;'],
  ['LostSim.cs', '|| LsHousehold(id, d))) atRisk.Add(id);', '|| true)) atRisk.Add(id);'],
  ['LostSim.cs', 'CbIndex(home.LotId) >= 0 || LsHeld(d)', 'LsHeld(d)'],
  ['CloudedSaveBarrier.cs', 'LsRecordThrown();', ''],
  ['DesimSave.cs', 'sLsFault.NoteHousehold(LsRecordThrown);', ''],
  ['DesimSave.cs', 'if (w != null) SgNotice(w);', ''],
  ['CloudedSaveBarrier.cs', 'DsCheckThrew("DsBeforeSave", x, false) ? "?" : null', '"?"'],
  ['CloudedSaveBarrier.cs', 'DsThrowCleanup(); }', '}'],
  ['DesimSave.cs', 'if (DsCheckThrew("switched-to save pass", x, true))', 'if (true)'],
  ['DesimSave.cs', 'sLsFault.Told(); ', ''],
  ['DesimSave.cs', 'if (sLsFault.Fault) { sCnCopy = sCnGo = false; sCnWarn = null; }', ''],
  ['LostSim.cs', 'sLsFault.Load();', ''],
  ['LostSim.cs', 'LostSimCore.Lists(ShortcutOn("lostsimkeep"), sLsTest == 2 || !CbLive())', 'ShortcutOn("lostsimkeep")'],
  ['CloudedBorn.cs', 'if (r == 0 && !travel) try { LsWrite(); }', 'try { LsWrite(); }'],
  ['CloudedBorn.cs', 'try { LsWorldLoaded(); }', 'try { }'],
  ['Instantiator.cs', 'kLostSimKeep = true;', 'kLostSimKeep = false;'],
];
const core: [string, string][] = [
  ['return broken || !mTold;', 'return true;'],
  ['return broken || !mTold;', 'return broken;'],
  ['return broken || !mTold;', 'return !mTold;'],
  ['public void Load() { mTold = false; }', 'public void Load() { }'],
  ['return keep || noNative;', 'return keep;'],
  ['return keep || noNative;', 'return true;'],
  ['if (hasSim || gone) return kDrop;', 'if (gone) return kDrop;'],
  ['if (hasSim || gone) return kDrop;', 'if (hasSim) return kDrop;'],
  ['if (away || held) return kKept;', ''],
  ['if (away || held) return kKept;', 'if (away) return kKept;'],
  ['canRefuse && !written && householdAtRisk > 0', 'canRefuse && !written'],
  ['canRefuse && !written && householdAtRisk > 0', '!written && householdAtRisk > 0'],
  ['canRefuse && !written && householdAtRisk > 0', 'canRefuse && householdAtRisk > 0'],
  ['return make() ? kBuilt : kFailed;', 'make(); return kBuilt;'],
  ['if (!hasSim(id)) r.Add(id);', 'r.Add(id);'],
  ['catch (Exception) { r.Add(id); }', 'catch (Exception) { }'],
  ['travelling || moving ? "1 "', 'travelling ? "1 "'],
  ['live && !travelling && household && !udPending', 'live && household && !udPending'],
  ['live && !travelling && household && !udPending', 'live && !travelling && household'],
  ['(noted && readable)', 'noted'],
  ['if (!lost.Contains(id)) warned.Remove(id);', ';'],
  ['!noNative || !canRefuse || householdLost', '!canRefuse || householdLost'],
  ['!noNative || !canRefuse || householdLost', '!noNative || householdLost'],
  ['!noNative || !canRefuse || householdLost', '!noNative || !canRefuse'],
  ['|| lost.Count == 0) return false;', ') return false;'],
  ['if (household(id)) return false;', ';'],
  ['catch (Exception) { return false; }', 'catch (Exception) { }'],
  ['if (!warned.ContainsKey(id)) return false;', ';'],
  ['return lost.Count > 0;', 'return true;'],
  ['if (!seen.Contains(id)) { seen.Add(id); r.Add(name(id)); }', 'r.Add(name(id));'],
  ['if (!seen.Contains(id)) { seen.Add(id); r.Add(name(id)); }', 'if (seen.Count == 0) { seen.Add(id); r.Add(name(id)); }'],
];
let killed = 0;
for (const [f, a, b] of wiring) {
  const t = src(f);
  if (t.includes(a) && shapes({ [f]: t.replace(a, b) }).some(([, ok]) => !ok)) killed++; else console.log(`FAIL mutant lives: ${f} ${a}`);
}
const mutated = join(out, 'LostSimCore.mutant.cs'), mexe = join(out, 'lostsim-mutant.exe');
for (const [a, b] of core) {
  const t = src('LostSimCore.cs').replace(/^.*\/\/ mutant:.*$/gm, '');
  if (!t.includes(a)) { console.log(`FAIL mutant text gone: ${a}`); continue; }
  writeFileSync(mutated, t.replace(a, b));
  if (kill(`${a}`, () => {
    execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${mexe}`, join(import.meta.dirname, 'LostSimTest.cs'), mutated, join(SRC, 'ClearNpcCore.cs')], { stdio: 'ignore' });
    return testPasses(mexe, `${a}`, 120_000);
  })) killed++;
}
console.log(`lostsim mutants killed ${killed}/${wiring.length + core.length}`);
process.exit(bad || killed < wiring.length + core.length ? 1 : 0);
