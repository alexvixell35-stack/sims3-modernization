// Offline self-check of kCloudedRabbitHoleDeferredQuery (docs/370 sec. 69): CloudedRhQueryCore rules, mutants, and the hook shape
// of CloudedRhQuery.cs / CloudedRabbitHoleLive.cs (the game DLLs are not loadable here, so the hooks are pinned by text).
//   node tools/selftest/rhquery/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'RhQueryTest.cs');
const build = (core: string, exe: string, stdio: 'inherit' | 'ignore') =>
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, test, core], { stdio });
const exe = join(out, 'rhquery-test.exe');
build(join(SRC, 'CloudedRhQueryCore.cs'), exe, 'inherit');
execFileSync(exe, [], { stdio: 'inherit' });

let fails = 0;
const must = (ok: boolean, what: string) => { if (!ok) { fails++; console.log('FAIL ' + what); } };
const q = readFileSync(join(SRC, 'CloudedRhQuery.cs'), 'utf8');
const live = readFileSync(join(SRC, 'CloudedRabbitHoleLive.cs'), 'utf8');
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8');
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'latin1');
const tuning = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
must(/kCloudedRabbitHoleDeferredQuery = true;/.test(inst), 'switch defaults on');
must(/<kCloudedRabbitHoleDeferredQuery value="True" \/>/.test(tuning), 'tuning XML default on');
must(/static bool RhqOn\(\) \{ return RhLiveOn\(\) && Instantiator\.kCloudedRabbitHoleDeferredQuery; \}/.test(q), 'needs kCloudedRabbitHoleLive');
// fail closed: unusable records, unknown type keys, incomplete rows, unclassified callers
must(/sRhqBad = true; ShortcutLog\("rhquery: record type unknown, fail closed"\); return null;/.test(q), 'unknown type key fails closed');
must(/return CloudedRhQueryCore\.Complete\(rows\.Count, with\) \? r : null;/.test(q), 'incomplete records fail closed');
must(/if \(cls != CloudedRhQueryCore\.kCount\) return false;/.test(q), 'only class 1 handled at the engine query');
must(/if \(RhqObjects\(type, ref site, ref cls\)\) return GetObjectsOrig\(type\);\s*RhqNote\(cls, site, RhqNarrow\(type, RabbitHoleType\.Any/.test(live), 'unhandled query pages in its rows (RhqNarrow)');
must(/if \(outs == null\) RhPageRows\(f => true, why\);/.test(q), 'unusable records: every out row pages in (sec. 55)');
must(/Patch\(typeof\(Sims3\.SimIFace\.Queries\), "CountObjects", new Type\[\] \{ typeof\(Type\) \}/.test(q), 'CountObjects(Type) hooked (the CountObjects<T> path)');
must(/if \(extra >= 0\) return \(obj \? CountObjOrig\(type\) : CountOrig\(type\)\) \+ \(uint\)extra;/.test(live), 'count = loaded + records');
must(/if \(\(pxRec & CloudedReaderProxyCore\.kPxRabbitHole\) != 0\) RhRecMark\(lot\);/.test(born), 'mark collects the proxy rows');
must(/RhRecMarkAll\(\);[^\n]*\n\s*int listed = CloudedIc\.Mark\(2, /.test(born), 'records written before the list closes');
must(/foreach \(RabbitHole rh in Sims3\.Gameplay\.Queries\.GetObjects<RabbitHole>\(\)\)/.test(q), 'records in global query order (rank = index)');
// sec. 69.4 pick-one sites: RNG put back on every path, vanilla length, fallback when not answerable
must(/try \{ return RhqLiveOf\(c\[draw \? Sims3\.Gameplay\.Core\.RandomUtil\.GetInt\(0, c\.Count - 1\) : 0\], t\); \}\s*finally \{ CloudedIc\.Rng\(2\); \}/.test(q), 'peek draw = the caller GetInt(0, n - 1), RNG restored');
must(/if \(!draw && !\(c\[0\] is RhqRec\)\) return c\[0\];/.test(q), 'one candidate: no draw (EA returns [0])');
must(/Array a = Array\.CreateInstance\(t, c\.Count\);/.test(q), 'padded answer keeps the vanilla length');
must(/if \(go == null \|\| !rank\.TryGetValue\(go\.ObjectId\.Value, out k\)\) return null;/.test(q), 'a loaded candidate without a rank: cannot order, fall back');
must((q.match(/^\s*"Sims3\.Gameplay\.[\w.+]+",/gm) || []).length === 24, '21 pick-one sites + 3 class 1 Length sites registered');
must(/static void ApplyCloudedRhqLengthTuned\(\)\s*\{\s*if \(!Instantiator\.kCloudedRhqLength\) return;\s*string\[\] sites = \{\s*"Sims3\.Gameplay\.Objects\.RabbitHoles\.Subway\+TravelTo\+Definition\.Test",\s*"Sims3\.Gameplay\.Objects\.RabbitHoles\.Subway\+TravelToWith\+Definition\.Test",\s*"Sims3\.Gameplay\.Careers\.School\.ShowGraduationMessageCallback",\s*\};\s*foreach \(string s in sites\) CloudedRhQueryCore\.Site\(s, CloudedRhQueryCore\.kPadDraw\);/.test(q) && /\n\s*ApplyCloudedRhqLengthTuned\(\);/.test(readFileSync(join(SRC, 'Fixes.cs'), 'utf8')), 'class 1 Length sites: null-padded, only with kCloudedRhqLength (docs/370 §133), registered in Fixes.ApplyTuned');
must(/BarBrawlSituation\.CallPoliceAndJoinBrawl", CloudedRhQueryCore\.kPadDraw\)/.test(q), 'bar-brawl police draw: no page-in');
must(/if \(p\.Type == t && p\.Site == RhqCaller\(\)\) return RhqFill\(p\.Winner, p\.Count\);/.test(q), 'joined pick: second half answered from the same draw');
must(/site \+= " \(pad fallback\)"; cls = CloudedRhQueryCore\.kUnknown;/.test(q), 'pad fallback narrows as unknown');
// route station lookup: own caller hook, empty answer only where the body returns anyway
must(/Patch\(typeof\(SimRoutingComponent\), "CheckAndUpdateRouteForStations", typeof\(RhqStationHook\), "StationsHook", "StationsOrig"\);/.test(q), 'station lookup hooked');
must(/try \{ StationsOrig\(r\); \} finally \{ sRhqRoute = null; \}/.test(q), 'station route cleared on every path');
must(/return Array\.CreateInstance\(type, 0\);/.test(q) && /if \(!CloudedRhQueryCore\.StationProceeds\(/.test(q), 'empty answer only when the body returns');
must(/if \(op == "rhqstats"\) return RhqStats\(\);/.test(born), 'harness op rhqstats');
must(/"cloudedborn: rhquery: class=" \+ cls \+ " site=" \+ site \+ " pagein=" \+ pageins/.test(q), 'per-site log line');
// pick helpers: each hooked helper falls back to EA's body when the records are unusable
let helpers = 0;
for (const m of q.matchAll(/Patch\(typeof\(RabbitHole\), "(\w+)", typeof\(RhqHelperHook\), "\w+", "(\w+)"\)/g)) {
  helpers++;
  must(q.includes(`if (!RhqLive()) return ${m[2]}(`), `helper ${m[1]}: switch off / no rows out = EA's body`);
}
must(helpers === 2, 'both helper hooks (GetRabbitHolesOfType, GetClosestRabbitHoleOfType)');
must(q.includes('if (outs == null) n = RhqNarrow(typeof(RabbitHole), t, "query closest "'), 'closest: unusable records fail closed');
// docs/370 sec. 77 kCloudedRhAway: off by default, needs the deferred query, checked before any page-in at both query hooks
const aw = readFileSync(join(SRC, 'CloudedRhAway.cs'), 'utf8');
must(/kCloudedRhAway = true;/.test(inst), 'away switch defaults on');
must(/<kCloudedRhAway value="True" \/>/.test(tuning), 'away tuning XML default on');
must(/static bool RhAwayOn\(\) \{ return RhqOn\(\) && Instantiator\.kCloudedRhAway; \}/.test(aw), 'away needs the deferred query');
must(/static void ApplyCloudedRhAwayTuned\(\)\s*\{\s*if \(!Instantiator\.kCloudedRhAway\) return;/.test(aw) && /\n\s*ApplyCloudedRhAwayTuned\(\);/.test(readFileSync(join(SRC, 'Fixes.cs'), 'utf8')) && !/ApplyCloudedRhAway/.test(live), 'away hooks only with the switch on, installed in Fixes.ApplyTuned');
must(/if \(CloudedRhQueryCore\.NotThere\(cls, site, RhAwayOn\(\), RhqHhOnOut\(cls, site\)\)\) \{ RhqNote\(CloudedRhQueryCore\.kAway, site, 0\); return OfTypeOrig\(t\); \}[^\n]*\s*List<RhqRec> outs = RhqOut/.test(q), 'H3: away before the narrow page-in');
must(/if \(CloudedRhQueryCore\.NotThere\(cls, site, RhAwayOn\(\), RhqHhOnOut\(cls, site\)\)\) \{ RhqNote\(CloudedRhQueryCore\.kAway, site, 0\); return GetObjectsOrig\(type\); \}[^\n]*\s*if \(RhqObjects\(/.test(live), 'GetObjects: away before the narrow page-in');
must(/CloudedRhQueryCore\.Site\("Sims3\.Gameplay\.Abstracts\.RabbitHole\.InitAmbientSounds", CloudedRhQueryCore\.kAway\)/.test(q), 'ambient site registered away (rerun-open-1209)');
must(/static bool RhqHhOnOut[^]{0,700}CbIndex\(l\.LotId\) >= 0\) return true;[^]{0,80}catch \(Exception\) \{ return true; \}/.test(q), 'ambient household guard: active Sim on an out lot (or unreadable) keeps the page-in');
must(/GameStates\.IsLiveState && !RhLocAway\(\)\)/.test(live), 'job list: away skips the page-in');
must(/!RhAwayPlayer\(s\)\) sRhLocAwaySim = true;/.test(aw) && /finally \{ sRhLocAwaySim = was; \}/.test(aw), 'job search: household scope pages in, flag restored');
must(/return d == null \|\| \(d\.CreatedSim != null \? IsPlayerSim\(d\.CreatedSim\) : IsPlayerDesc\(d\)\);/.test(aw) && /catch \(Exception\) \{ return true; \}/.test(aw), 'unknown scope = household');
must(/"station", "away" \};/.test(q), 'rhqstats names the away class');
must((aw.match(/^\s*"Sims3\.[\w.+]+",/gm) || []).length === 4, '4 away sites registered (docs/data/clouded-rhq48-sites-1205.tsv AWAY rows)');
must(/if \(op == "rhaway"\) return RhAwayStats\(\);/.test(born), 'harness op rhaway');

// mutants of the core: each must make the test fail
const core = readFileSync(join(SRC, 'CloudedRhQueryCore.cs'), 'utf8');
const mutants: [string, string, string][] = [
  ['tie does not page in', 'if (outSq[i] <= b && ', 'if (outSq[i] < b && '],
  ['farther out record pages in', 'if (outSq[i] <= b && (best < 0 || outSq[i] < outSq[best]))', 'if (best < 0)'],
  ['exists ignores loaded', 'return loadedMatches > 0 || outMatches <= 0 ? -1 : 0;', 'return outMatches <= 0 ? -1 : 0;'],
  ['exists pages in nothing', 'return loadedMatches > 0 || outMatches <= 0 ? -1 : 0;', 'return -1;'],
  ['incomplete records accepted', 'return outRows == outRowsWithRecords;', 'return true;'],
  ['unknown site handled', ': kUnknown;', ': kCount;'],
  ['type key 0 allowed', 'return h == 0 ? 1u : h;', 'return 0;'],
  ['station tie answered', 'if (outD[k] == loadedBest) return -2;', ''],
  ['station out tie answered', 'if (i != k && outD[i] == outD[k]) return -2;', 'if (false) return -2;'],
  ['station farther out wins', 'if (outD[k] > loadedBest) return -1;', ''],
  ['station never boards', 'return found && !same && !(dStart + dDest > remaining + mustSave && !hoverInteraction);', 'return false;'],
  ['station hover flag ignored', '&& !hoverInteraction);', ');'],
  ['order duplicate accepted', 'if (ranks[idx[i]] == ranks[idx[i - 1]]) return null;', '{ }'],
  ['order unsorted', 'Array.Sort((int[])ranks.Clone(), idx);', ''],
  ['single candidate draws', 'public static bool Draws(int n) { return n > 1; }', 'public static bool Draws(int n) { return n > 0; }'],
  ['away ignores class', 'if (cls == kAway) return true;', ''],
  ['away for every unknown', 'return cls == kUnknown && IsModSite(site);', 'return cls == kUnknown;'],
  ['away for EA frames', 'return !(site.StartsWith("Sims3.") ||', 'return !(false ||'],
  ['away for unreadable caller', "if (site == null || site.Length == 0 || site[0] == '?') return false;", 'if (site == null) return true;'],
  ['ambient household guard dropped', 'if (cls == kAway && ExactNotThere(site)) return !hhOnOut;', 'if (cls == kAway && ExactNotThere(site)) return true;'],
  ['ambient needs the switch', 'if (cls == kAway && ExactNotThere(site)) return !hhOnOut;', ''],
  ['every away site exact', 'return awayOn && Away(cls, site);', 'return Away(cls, site);'],
  ['exact for any site', 'public static bool ExactNotThere(string site) { return site == "Sims3.Gameplay.Abstracts.RabbitHole.InitAmbientSounds"; }', 'public static bool ExactNotThere(string site) { return site != null; }'],
  ['random draw unclamped', 'return draw < 0 ? 0 : draw >= n ? n - 1 : draw;', 'return draw;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) { console.log('FAIL mutant anchor missing: ' + name); process.exit(1); }
  const mf = join(out, 'CloudedRhQueryCore.mutant.cs'), me = join(out, 'rhquery-mutant.exe');
  writeFileSync(mf, core.replace(from, to));
  if (kill(name, () => {
    build(mf, me, 'ignore');
    return testPasses(me, name, 120_000);
  })) killed++;
}
console.log(`rhquery: shape ${fails ? 'FAIL' : 'ok'}, mutations killed ${killed}/${mutants.length}`);
if (fails || killed !== mutants.length) process.exit(1);
