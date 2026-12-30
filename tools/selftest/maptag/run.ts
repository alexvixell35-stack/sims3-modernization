// Offline self-check of kCloudedMapTags (docs/370 sec. 62): CloudedMapTagCore rules, mutants, and the hook shape of
// CloudedMapTag.cs (the game DLLs are not loadable here, so the hooks are pinned by text).
//   node tools/selftest/maptag/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'MapTagTest.cs');
const build = (core: string, exe: string, stdio: 'inherit' | 'ignore') =>
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, test, core], { stdio });
const exe = join(out, 'maptag-test.exe');
build(join(SRC, 'CloudedMapTagCore.cs'), exe, 'inherit');
execFileSync(exe, [], { stdio: 'inherit' });

let fails = 0;
const must = (ok: boolean, what: string) => { if (!ok) { fails++; console.log('FAIL ' + what); } };
const m = readFileSync(join(SRC, 'CloudedMapTag.cs'), 'utf8');
const live = readFileSync(join(SRC, 'CloudedRabbitHoleLive.cs'), 'utf8');
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8');
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'latin1');
const tuning = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
must(/kCloudedMapTags = true;/.test(inst), 'switch defaults on');
must(/<kCloudedMapTags value="True" \/>/.test(tuning), 'tuning XML default on');
must(/static void ApplyCloudedMapTagsTuned\(\)\s*\{\s*if \(Instantiator\.kCloudedMapTags\) TunedLog\("kCloudedMapTags", ApplyCloudedMapTags\(\)/.test(m) && /\n\s*ApplyCloudedMapTagsTuned\(\);/.test(readFileSync(join(SRC, 'Fixes.cs'), 'utf8')) && !/ApplyCloudedMapTags\(\)/.test(live), 'hooks only with the switch on, installed in Fixes.ApplyTuned (tuning set)');
must(/static bool MtOn\(\) \{ return RhqOn\(\) && Instantiator\.kCloudedMapTags; \}/.test(m), 'needs the deferred query (records) and rh-live');
// mods see EA types only: the clouded tag is EA's RabbitHoleMapTag built by EA's constructor and added through EA's AddTag
must(/new RabbitHoleMapTag\(null, m\.Actor\)/.test(m) && /if \(m\.AddTag\(t\) != t\) sMt\.Remove\(t\);/.test(m), 'EA class, EA AddTag dedupe (no duplicate tag)');
must(!/class \w+ : (Rabbit\w*)?MapTag\b/.test(m), 'no new MapTag subclass');
// unknown access: Target pages in first, then EA's field
must(/if \(lot != 0\) MtNeed\(t, lot, "target"\);\s*return TargetOrig\(\);/.test(m), 'Target: page-in before the read');
// docs/04 F8: every target is an instance method, so hooks and stubs are instance methods (a static stub ran AddTag with a null this, 0xE51F25)
must(!/public static class Mt(Shell)?Hooks\b/.test(m) && !/public static \w+(<\w+>)?(\[\])? \w+Orig\((MapTagManager|MapTag|RabbitHoleMapTag|ShellMapTag|MapTagsModel|MapTagWin) /.test(m.replace(/public class MtReleasedStubs\s*\{(?:[^{}]|\{[^{}]*\})*\}/, '') /* plain calls for the kept _v036 bodies, never patched in */), 'instance hooks + instance stubs (no static stub on an instance target)');
must(/while \(!ok && CloudedMapTagCore\.RetryPageIn\(tries\)\) \{ tries\+\+; ok = CbPageIn\(lot, "maptag " \+ what\); \}/.test(m) && /MtReattachLot\(lot, ok\);/.test(m), 'bounded page-in retries, then reattach');
must(/if \(CloudedMapTagCore\.PinAfter\(tries, ok\) && !sMtPinned\.ContainsKey\(lot\)\)/.test(m) && /if \(sMtPinned\.ContainsKey\(lot\.LotId\)\) return "map tag page-in failed/.test(m), 'failed page-in pins the lot (re-cloud refused)');
must(/if \(!same && !lotIn\) return false;/.test(m), 'no dangling verdict on a lot that did not come in');
// worker thread: no page-in, the autshadow pass aborts (the sim thread reruns it)
must(/if \(OnWorker\(\)\) \{ sMtWorker\+\+; AutShadowNative\.Abort\(kReasonOther\); return; \}/.test(m), 'worker read aborts the pass');
// save: sweep, clouded tags leave the owner's list for the write, back in finally
must(/Patch\(typeof\(OptionsModel\), "SaveGameSynchronous"/.test(m) && /MtSweep\(\);\s*List<MapTag> off/.test(m) && /finally \{ try \{ MtSaveEnd\(off\); \}/.test(m), 'save hook: sweep, out of the write, restored');
// tag height: EA's draw point (box top centre) recorded at page-out
must(/r\.Tag = MtVanillaPos\(o\);/.test(m) && /c\.y \+= \(hi\.y - lo\.y\) \* 0\.5f;/.test(m), 'vanilla tag position recorded');
must(/"maptag: unknown caller " : "maptag: needs object "\) \+ "asm=" \+ MtAsm \+ " site=" \+ site \+ " pagein lot="/.test(m), 'log line per site');
// known readers: per-caller flags, no stack read
must(/if \(sMtReset != null && type == typeof\(RabbitHole\) && MtResetQuery\(\)\)/.test(live), 'Reset query answered by flag');
must((m.match(/Patch\(typeof\((MapTag|RabbitHoleMapTag|MapTagsModel|MapTagWin|MapTagManager)\), "/g) || []).length === 16, '16 hooks');
must(/MtDropOwner\(m\.Actor\);/.test(m) && /finally \{ sMtReset = null; sMtAfterRh = false; sMtReplace = null; sMtAfterShell = false; sMtShellLots = null; \}/.test(m), 'Reset: stale entries dropped, flags cleared on every path');
// sec. 62.7: born draw point at the mark (native op 9, IC version 2), shells as EA ShellMapTag served from the Lot, City Hall from records
const rhq = readFileSync(join(SRC, 'CloudedRhQuery.cs'), 'utf8');
must(/MtMarkTag\(lot\.LotId, rh\);/.test(rhq) && /CloudedIc\.Mark\(9, /.test(m) && /CloudedIc\.Version\(\) >= 2/.test(m), 'born draw point marked (op 9, native IC 2 only)');
must(/r\.Tag = e\.Tag;/.test(m) && /if \(CloudedIc\.RhRec\(i, 13\) == 1\)/.test(rhq), 'born tag point served');
must(/new ShellMapTag\(null, m\.Actor\)/.test(m) && (m.match(/Patch\(typeof\(ShellMapTag\), "/g) || []).length === 9, 'shells: EA class, 9 getters served');
must(/sMtShellRecs = shellsMarked \? shells : null;/.test(rhq) && /if \(RhqRecs\(\) == null \|\| sMtShellRecs == null\) return null;/.test(m), 'shells without the marker: fail closed (no tag)');
must(/if \(sMtReset != null && type == typeof\(Shell\)\) sMtAfterShell = true;/.test(live) && /SuppressLotTag\(true, sMtAfterShell, true, sMtShellLots\.ContainsKey\(lot\.LotId\)\)/.test(m), 'shell lot tag suppressed only after the shell query');
must(/if \(t == RabbitHoleType\.CityHall && MtCityHallServed\(\)\)/.test(rhq) && /if \(sMtRecloud\.ContainsKey\(e\.Lot\)\) return false;/.test(m), 'City Hall served, re-clouded halls page in');
must(/r == null \|\| r\.Shell \? Vector3\.Invalid/.test(m) && /== null \? CustomOrig\(\) : !MtShellOf\(/.test(m) && /return r != null && r\.Shell;/.test(m), 'shell position / custom = EA (lot box draw)');
must(/if \(p == null\) return false;/.test(m), 'a type that cannot be served: Reset pages in as before');
// reattach list
must(/sMtTargetField\.SetValue\(t, o\);/.test(m) && /AddEventHandler\(o, MtHandler\(t\)\)/.test(m), 'page-in: target back + destroy re-subscribed');
must(/RemoveEventHandler\(o, MtHandler\(t\)\)/.test(m) && /sMt\[t\] = r;(?: sMtAdds\+\+;)?   \/\/ before the field goes/.test(m), 'page-out: unsubscribed before the destroy, key kept');
must(/MtRelease\(lot\);/.test(live) && /\?\? MtRecloudRefusal\(lot\);/.test(live), 're-cloud wired (release + refusal)');
must(/MtSweep\(\);/.test(born), 'sweep each step (any page-in path)');
must(/if \(m\.GetTag\(new ObjectGuid\(r\.Obj\)\) == t\) m\.RemoveTag\(t\);/.test(m), 'dangling: EA tag leaves, EA AddTag remakes');
must(/if \(op == "maptagstats"\) return MtStats\(\);/.test(born) && /if \(op == "maptagprobe"\) return MtProbe\(\);/.test(born), 'harness ops');
must(/static void RhqReset\(\) \{ MtReset\(\); /.test(readFileSync(join(SRC, 'CloudedRhQuery.cs'), 'utf8')), 'reset per world');

const core = readFileSync(join(SRC, 'CloudedMapTagCore.cs'), 'utf8');
const mutants: [string, string, string][] = [
  ['Target served', 'case "get_Target": case "get_HoverText":', 'case "get_HoverText":'],
  ['position not served', 'case "get_UsesCustomPosition": case "get_Position":', 'case "get_UsesCustomPosition":'],
  ['id always hidden', 'return clouded && inMapWin;', 'return clouded;'],
  ['suppress before the query', 'return inReset && afterRhQuery && isLot && lotReplaced;', 'return inReset && isLot && lotReplaced;'],
  ['suppress outside Reset', 'return inReset && afterRhQuery && isLot && lotReplaced;', 'return afterRhQuery && isLot && lotReplaced;'],
  ['overridden tag served', 'return !createMapTagOverridden && tuningRead;', 'return tuningRead;'],
  ['page-out never refuses', 'return otherTags > 0 ?', 'return otherTags > 99 ?'],
  ['mods known', 'site.StartsWith("Sims3.Gameplay.MapTags.") || site.StartsWith("Sims3.UI.")', 'true'],
  ['log every time', 'return n == 0;', 'return true;'],
  ['unbounded retries', 'return triesSoFar < kPageInTries;', 'return true;'],
  ['no retry', 'return triesSoFar < kPageInTries;', 'return triesSoFar < 1;'],
  ['no pin after a retry', 'return tries > 1 || !ok;', 'return !ok;'],
  ['no pin after failure', 'return tries > 1 || !ok;', 'return tries > 1;'],
  ['buildable shell tagged', 'return communityLot || !buildableShell;', 'return true;'],
  ['community shell untagged', 'return communityLot || !buildableShell;', 'return !buildableShell;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) { console.log('FAIL mutant anchor missing: ' + name); process.exit(1); }
  const mf = join(out, 'CloudedMapTagCore.mutant.cs'), me = join(out, 'maptag-mutant.exe');
  writeFileSync(mf, core.replace(from, to));
  if (kill(name, () => {
    build(mf, me, 'ignore');
    return testPasses(me, name, 120_000);
  })) killed++;
}
console.log(`maptag: shape ${fails ? 'FAIL' : 'ok'}, mutations killed ${killed}/${mutants.length}`);
if (fails || killed !== mutants.length) process.exit(1);
