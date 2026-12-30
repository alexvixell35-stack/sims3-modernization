// Offline self-check of the careers settle design (docs/370 sec. 201): CloudedCareersSettleCore rules + load-order simulation,
// core mutants, the three managed call sites and the native rule pinned by text (the game DLLs are not loadable here).
//   node tools/selftest/careerssettle/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'CareersSettleTest.cs');
const deps = [join(SRC, 'CloudedCore.cs'), join(SRC, 'UnloadDesimCore.cs'), join(SRC, 'CloudedRhLiveCore.cs')];
const build = (core: string, exe: string, stdio: 'inherit' | 'ignore') =>
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, test, core, ...deps], { stdio });
const corePath = join(SRC, 'CloudedCareersSettleCore.cs');
const exe = join(out, 'careerssettle-test.exe');
build(corePath, exe, 'inherit');
execFileSync(exe, [], { stdio: 'inherit' });

let fails = 0;
const must = (ok: boolean, what: string) => { if (!ok) { fails++; console.log('FAIL ' + what); } };
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8');
const proxy = rd('CloudedProxy.cs'), live = rd('CloudedRabbitHoleLive.cs');
const native = readFileSync(join(ROOT, 'native', 'ts3native', 'clouded.cpp'), 'utf8');
// the three managed sites
must(/if \(!CloudedCareersSettleCore\.ProxyAllowed\(p\)\) return 0;/.test(proxy), 'mark: proxy record asks the settle rule first');
must(proxy.indexOf('if (!CloudedCareersSettleCore.ProxyAllowed(p)) return 0;') < proxy.indexOf('if (p == "rabbit hole")'), 'mark: rule before the old rabbit-hole branch');
must(/if \(CloudedCareersSettleCore\.MustLoad\(fl\)\) why = CloudedCareersSettleCore\.kWhy;/.test(proxy), 'scan: rabbit-hole row must-load');
must(/string settle = CloudedCareersSettleCore\.RecloudRefusal\(rhs == null \? 0 : rhs\.Length, true\);\s*\n\s*if \(settle != null \|\| rhs == null \|\| rhs\.Length == 0\) return settle;/.test(live), 're-cloud: gate refuses before the old refusal / detach');
must(/catch \(Exception\) \{ return CloudedCareersSettleCore\.RecloudRefusal\(0, false\); \}/.test(live), 're-cloud: a failed read refuses');
// keep identity 1210 (docs/370 sec. 56.5): the two keep-load bugs that made the 1210 triage drop RabbitHole are fixed at the
// source (tools/selftest/keepidentity), so a rabbit hole is a kept kind again: loaded at world load, sec. 201 rule 1 holds
// merge 1208z: CbKeepKind returns the kind name (docs/990 keep kinds); a rabbit hole and its door jigs return "rabbit hole"
const keepKind = /static string CbKeepKind\(GameObject g, Lot lot, bool hhExempt, List<string> partners\)\s*\{[\s\S]*?\n        \}/.exec(rd('CloudedBorn.cs'))?.[0] ?? '';
must(/if \(g is RabbitHole \|\| g is Sims3\.Gameplay\.Abstracts\.RabbitHoleDoorJig\)/.test(keepKind) && /return "rabbit hole";/.test(keepKind) && !/g is RabbitHole\) return null;/.test(keepKind), 'mark: a rabbit hole (and its door jigs) is a kept kind');
// native: the rule sits in ClWhy before the residential / capacity checks, with the managed bit value
must(/static const DWORD CL_PX_RH = 0x40;/.test(native) && /public const uint kPxRabbitHole = 64,/.test(rd('CloudedCore.cs')), 'native bit = managed kPxRabbitHole');
must(/if \(k < 0\) return 6;\r?\n    if \(ClStaysIn\(g_clSkip\[k\]\.flags, g_clKeepOn, ClCloudCount\(\*id\)\)\) return 13;/.test(native), 'native: why 13 right after the list lookup');
must(/if \(\(flags & CL_PROXY\) && \(flags & CL_PX_RH\)\) return true;\r?\n    return \(flags & CL_KEEPS\) && !\(keepOn && cloudCount > 0\);/.test(native), 'native rule body = managed mirror');
// the settle core reads no Sim, career or save
const core = readFileSync(corePath, 'utf8');
must(!/SimDescription|Occupation|Career\b|Household\b/.test(core.replace(/\/\/.*$/gm, '')), 'core touches no Sim / career');

const mutants: [string, string, string][] = [
  ['proxy takes rabbit holes', 'return pin != "rabbit hole";', 'return true;'],
  ['proxy refuses every pin', 'return pin != "rabbit hole";', 'return false;'],
  ['must-load without the kind', '&& (rowFlags & CloudedReaderProxyCore.kPxRabbitHole) != 0;', '&& (rowFlags & CloudedReaderProxyCore.kPxRoleGiver) != 0;'],
  ['must-load without the proxy bit', 'return (rowFlags & CloudedReaderProxyCore.kFlagProxy) != 0 && ', 'return '],
  ['must-load never', 'return (rowFlags & CloudedReaderProxyCore.kFlagProxy) != 0 && ', 'return false && '],
  ['re-cloud allowed', 'return !known || rabbitHoles > 0 ? kWhy : null;', 'return !known ? kWhy : null;'],
  ['re-cloud unknown allowed', 'return !known || rabbitHoles > 0 ? kWhy : null;', 'return rabbitHoles > 0 ? kWhy : null;'],
  ['re-cloud always refused', 'return !known || rabbitHoles > 0 ? kWhy : null;', 'return kWhy;'],
  ['old proxy row skipped', 'if (MustLoad(rowFlags)) return true;', 'if (false) return true;'],
  ['keep row skipped with keep off', '&& !(keepOn && cloudCount > 0);', '&& !(cloudCount > 0);'],
  ['keep row skipped without cloud list', '&& !(keepOn && cloudCount > 0);', '&& !(keepOn);'],
  ['keep row never kept', '&& !(keepOn && cloudCount > 0);', ';'],
  ['unlisted lot out', 'if (!listed || StaysIn(rowFlags, keepOn, cloudCount)) return kWhole;', 'if (StaysIn(rowFlags, keepOn, cloudCount)) return kWhole;'],
  ['kept without the rabbit hole', 'return rabbitHoleInKeepSet ? kKept : kOut;', 'return kKept;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) { must(false, `mutant "${name}": source text not found`); continue; }
  const mp = join(out, 'careerssettle-mutant.cs'), mx = join(out, 'careerssettle-mutant.exe');
  writeFileSync(mp, core.replace(from, to));
  let dead = false;
  try { build(mp, mx, 'ignore'); execFileSync(mx, [], { stdio: 'ignore' }); } catch { dead = true; }
  if (dead) killed++; else must(false, `mutant "${name}" survived`);
}
console.log(`careerssettle: mutants ${killed}/${mutants.length} killed, pins ${fails === 0 ? 'ok' : fails + ' FAIL'}`);
process.exit(fails ? 1 : 0);
