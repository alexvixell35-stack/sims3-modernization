// Offline self-check of kCloudedRabbitHoleLive (docs/370 sec. 68): CloudedRhLiveCore rules, mutants, and the hook shape of
// CloudedRabbitHoleLive.cs / CloudedProxy.cs (the game DLLs are not loadable here, so the choke points are pinned by text).
//   node tools/selftest/rhlive/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'RhLiveTest.cs');
const deps = [join(SRC, 'CloudedCore.cs'), join(SRC, 'UnloadDesimCore.cs')];
const build = (core: string, exe: string, stdio: 'inherit' | 'ignore') =>
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, test, core, ...deps], { stdio });
const exe = join(out, 'rhlive-test.exe');
build(join(SRC, 'CloudedRhLiveCore.cs'), exe, 'inherit');
execFileSync(exe, [], { stdio: 'inherit' });

let fails = 0;
const must = (ok: boolean, what: string) => { if (!ok) { fails++; console.log('FAIL ' + what); } };
const live = readFileSync(join(SRC, 'CloudedRabbitHoleLive.cs'), 'utf8');
const proxy = readFileSync(join(SRC, 'CloudedProxy.cs'), 'utf8');
const fixes = readFileSync(join(SRC, 'Fixes.cs'), 'latin1');
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'latin1');
// every choke point keeps its hook
for (const [what, re] of [
  ['engine query hook', /Patch\(typeof\(Sims3\.SimIFace\.Queries\), "GetObjects", new Type\[\] \{ typeof\(Type\) \}/],
  ['count hook', /Patch\(typeof\(Sims3\.SimIFace\.Queries\), "CountGlobalObjects"/],
  ['job list hook', /Patch\(typeof\(Career\), "get_Locations"/],
  ['story progression held-Sim guard', /GetNestedType\("SimSearchContext"/],
  ['re-cloud detach writes the owner id', /sRhOwner\.SetValue\(o, rh\.ObjectId\)/],
] as [string, RegExp][]) must(re.test(live), what);
must(/ApplyCloudedRabbitHoleLive\(\);/.test(fixes), 'ApplyCloudedRabbitHoleLive called');
must(/kCloudedRabbitHoleLive = true;/.test(inst), 'switch defaults on');
// household / selected / unknown scope = household; a throw fails closed
// RhScope = CloudedRhLiveCore.Scope(IsPlayerDesc(d), ...); the shared predicate (PlayerScopeCore, householdexempt) holds the rule
const rhCore = readFileSync(join(SRC, 'CloudedRhLiveCore.cs'), 'utf8'), ps = readFileSync(join(SRC, 'PlayerSims.cs'), 'utf8'), psc = readFileSync(join(SRC, 'PlayerScopeCore.cs'), 'utf8');
const scopeWired = /return CloudedRhLiveCore\.Scope\(IsPlayerDesc\(d\), /.test(live) && /public static int Scope\(bool player, bool created\) \{ return player \? kHousehold :/.test(rhCore);
must(scopeWired && /if \(d == null\) return true;/.test(ps) && /return descNull \|\| householdNull \|\| activeNull \|\| sameHousehold \|\| simSelectedOrSelectable;/.test(psc)
  && /PlayerScopeCore\.PlayerDesc\(false, h == null, act == null, h == act, /.test(ps), 'household + unknown household scope');
must(scopeWired && /c != null && \(c == PlumbBob\.SelectedActor \|\| c\.IsSelectable\)\);/.test(ps), 'selected Sim = household');
must(/catch \(Exception\) \{ return CloudedRhLiveCore\.kHousehold; \}/.test(live), 'scope throw = household');
must(/catch \(Exception\) \{ return "rabbit hole"; \}/.test(live), 'must-load throw = page in (fail closed)');
must(/if \(!RhLiveOn\(\)\) return "rabbit hole";/.test(live), 'switch off = old rule');
must(/why = RhLiveMust\(fl\)/.test(proxy), 'scan uses the live rule');
must(/bool ceiling = !live && /.test(proxy), 'live: no ceiling drop of a held job');

// mutants of the core: each must make the test fail
const core = readFileSync(join(SRC, 'CloudedRhLiveCore.cs'), 'utf8');
const mutants: [string, string, string][] = [
  ['household not always due', 'if (scope != kUnseen) return true;', 'if (scope == kHousehold) return true;'],
  ['unknown schedule not due', 'if (!scheduleKnown) return true;', 'if (!scheduleKnown) return false;'],
  ['old row hosts nothing', 'if (!HasMap(flags)) return true;', 'if (!HasMap(flags)) return false;'],
  ['role row read as map', 'return (flags & CloudedReaderProxyCore.kPxRoleGiver) == 0 && (flags & kPxRhMap) != 0;', 'return (flags & kPxRhMap) != 0;'],
  ['no commute lead', 'public const double kCommuteLeadMinutes = 180;', 'public const double kCommuteLeadMinutes = 0;'],
  ['day off ignored', 'if (!workDay && leadStart >= 0 && !overnightTail) return false;', 'if (false) return false;'],
  ['overnight tail dropped', 'bool overnightTail = startHour + dayLengthHours > 24 && ', 'bool overnightTail = false && '],
  ['household re-cloud allowed', 'if (householdBound > 0) return', 'if (householdBound > 99) return'],
  ['Sim inside re-cloud allowed', 'if (simsInside > 0) return', 'if (simsInside > 99) return'],
  ['unknown re-cloud allowed', 'if (!known) return "rabbit hole facts unknown";', 'if (false) return null;'],
  ['map over CL_PAGED', 'const uint kMapBits = 13;', 'const uint kMapBits = 14;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) { console.log('FAIL mutant anchor missing: ' + name); process.exit(1); }
  const mf = join(out, 'CloudedRhLiveCore.mutant.cs'), me = join(out, 'rhlive-mutant.exe');
  writeFileSync(mf, core.replace(from, to));
  if (kill(name, () => {
    build(mf, me, 'ignore');
    return testPasses(me, name, 120_000);
  })) killed++;
}
console.log(`rhlive: shape ${fails ? 'FAIL' : 'ok'}, mutations killed ${killed}/${mutants.length}`);
if (fails || killed !== mutants.length) process.exit(1);
