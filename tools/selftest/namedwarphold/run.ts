// docs/370 §234: named cave / well targets stay loaded outside the mark. Cuts the hold's shipped text out of CloudedSpecial.cs,
// runs it on a fake world (re-cloud path, save-load list path, the state right after a save load), checks that every path asks it,
// and runs mutants of the glue, the cores and the call sites: each must fail. Windows (.NET Framework csc).
//   node tools/selftest/namedwarphold/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').split('\r\n').join('\n');
type Src = Record<string, string>;
const FILES = ['CloudedSpecial.cs', 'CloudedSpecialCore.cs', 'CloudedCore.cs', 'CloudedRecloud.cs', 'CloudedRecloudTrigger.cs', 'CloudedSaveLoad.cs', 'CloudedCarry.cs', 'CloudedCarryCore.cs'];
const real: Src = Object.fromEntries(FILES.map(f => [f, rd(f)]));
let bad = 0;
const fail = (m: string) => { bad++; console.log('FAIL ' + m); };
const cut = (t: string, from: string, to: string) => {
  const a = t.indexOf(from), b = t.indexOf(to, a + 1);
  if (a < 0 || b < 0) throw new Error(`anchor missing: ${a < 0 ? from : to}`);
  return t.slice(a, b);
};

// every path asks the hold at the place where it still can refuse
const wired = (s: Src): string[] => {
  const miss: string[] = [];
  const body = (f: string, from: string, to: string, parts: string[]) => {
    let at = -1; const t = cut(s[f], from, to);
    for (const p of parts) { const n = t.indexOf(p, at + 1); if (n < 0) { miss.push(`${f} ${from}: ${p}`); return; } at = n; }
  };
  body('CloudedRecloud.cs', 'static string RcObjectsRefusal(', 'static List<ulong> RcNativeOnly(', ['string warp = CbWarpRefusal(lot, false);', 'if (warp != null) return warp;', 'foreach (ulong id in ids)']);
  body('CloudedRecloud.cs', 'CloudedCore.LotFacts rf = RcFacts(lot, vector, RkStoneOnly(rkKept));', 'catch (Exception x)', ['why = RtStay(id, RcRouteClear(lot)) ?? RcObjectsRefusal(lot, rkDrop);']);
  body('CloudedRecloud.cs', 'static void RcWorldLoaded()', 'static bool sRcQuitHold;', ['CbWarpWorldReset();']);
  body('CloudedRecloudTrigger.cs', 'static string RtPreRefusal(', 'static string RtNpcHold(', ['string warp = CbWarpRefusal(lot, false) ?? RcTaskPre(id);', 'return warp != null || p.Movers.Nc.Count == 0 ? warp : RtNcCancelNow(lot, p);']);
  body('CloudedSaveLoad.cs', 'static void CslStage()', 'static string CslCensusDump()', ['if (CbWarpRefusal(lot, true) != null) { warpKept++; continue; }', 'CloudedIc.DeferStage(vac || npc ? 4 : 1', '"named warp " + warpKept']);
  body('CloudedCarry.cs', 'static int CarryWhy(', 'static void CarryTotals()', ['if (go && CbWarpPageIn(id)) return CloudedCarryCore.kWhyWarpLinks;', 'CloudedIc.Carry(0,']);
  return miss;
};
const cases = (s: Src, tag: string): boolean | 'nocompile' => {
  const quiet = tag !== '';
  const p = (n: string) => join(out, `namedwarphold${tag}-${n}`);
  const sp = s['CloudedSpecial.cs'];
  const fields = sp.split('\n').filter(l => /static readonly FieldInfo sSp(CaveLink|WellLink|WellName) /.test(l)).join('\n');
  const glue = cut(sp, '        // a possible named target: its own name is set', '        static bool CbWarpHolds(') + cut(sp, '        // ---- docs/370 §234', '        // mark: one keepkind line');
  writeFileSync(p('glue.cs'), `using System; using System.Collections.Generic; using System.Reflection; using Ts3Fixes;\npublic static partial class Fixes {\nstatic bool sRvQuiet = false;\n${fields}\n${glue}\n}\n`);
  for (const f of ['CloudedSpecialCore.cs', 'CloudedCore.cs']) writeFileSync(p(f), s[f]);
  try {
    execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${p('test.exe')}`, join(import.meta.dirname, 'NamedWarpHoldTest.cs'), p('glue.cs'), p('CloudedSpecialCore.cs'), p('CloudedCore.cs'), join(SRC, 'UnloadDesimCore.cs')], { stdio: quiet ? 'ignore' : 'inherit' });
  } catch { return 'nocompile'; }
  return testPasses(p('test.exe'), tag, 60000);   // a start failure, crash or hang throws: never a kill (tools/selftest/mutant.ts)
};

for (const m of wired(real)) fail('not wired: ' + m);
if (cases(real, '') !== true) fail('cases on the shipped text');
if (!/case kWhyWarpLinks: return "warp-links";/.test(real['CloudedCarryCore.cs'])) fail('carry reason has no name');

const G = 'CloudedSpecial.cs', C = 'CloudedSpecialCore.cs';
const MUTS: [string, string, string, string][] = [
  ['re-cloud job does not ask', 'CloudedRecloud.cs', 'if (warp != null) return warp;', ''],
  ['re-cloud pre-check does not ask', 'CloudedRecloudTrigger.cs', 'return warp != null || p.Movers.Nc.Count == 0 ? warp : RtNcCancelNow(lot, p);', 'return p.Movers.Nc.Count == 0 ? null : RtNcCancelNow(lot, p);'],
  ['save-load list does not ask', 'CloudedSaveLoad.cs', 'if (CbWarpRefusal(lot, true) != null) { warpKept++; continue; }', ''],
  ['carry never pages an unread lot in', 'CloudedCarry.cs', 'if (go && CbWarpPageIn(id)) return CloudedCarryCore.kWhyWarpLinks;', ''],
  ['what was read outlives the world', 'CloudedRecloud.cs', 'CbWarpWorldReset();', ''],
  ['reset keeps the read lots', G, 'sSpLinkSeen.Clear(); ', ''],
  ['reset keeps the ask', G, 'sSpLinkLogged.Clear(); sSpLinkAsked = 0;', 'sSpLinkLogged.Clear();'],
  ['mark flags used after a save load (the old fault)', G, 'CbLinks(g is DiveWell ? CloudedSpecialCore.kLinkWell : CloudedSpecialCore.kLinkCave)', 'CloudedCore.kNo'],
  ['unread lot counts as no link', G, 'sSpLinkSeen.TryGetValue(id, out b) ? b : -1', 'sSpLinkSeen.TryGetValue(id, out b) ? b : 0'],
  ['born / deferred lots forgotten', G, 'CbIndex(id) >= 0 || RcIsOut(id)', 'RcIsOut(id)'],
  ['re-clouded lots forgotten', G, 'CbIndex(id) >= 0 || RcIsOut(id)', 'CbIndex(id) >= 0'],
  ['lot still paging in counts as read', G, 'if (sCbChecks.Exists(ck => ck.Id == id)) outs.Add(-1);', 'if (false) outs.Add(-1);'],
  ['links not noted when a lot leaves', G, 'sSpLinkSeen[lot.LotId] = own;', ';'],
  ['noted without its links', G, 'sSpLinkSeen[lot.LotId] = own;', 'sSpLinkSeen[lot.LotId] = 0;'],
  ['cave and well links mixed up', G, 'g is DiveWell ? CloudedSpecialCore.kLinkWell : CloudedSpecialCore.kLinkCave', 'CloudedSpecialCore.kLinkCave'],
  ['destinations that are no cave missed', G, 'if (d is GameObject && !(d is UnderwaterCave)) objs.Add((GameObject)d);', 'if (d == null) objs.Add(null);'],
  ['wells missed', G, 'if (w != null) objs.Add(w);', 'if (w == null) objs.Add(w);'],
  ['unreadable object lets the lot go', G, 'why = "named warp (links not read yet: " + x.GetType().Name + ")";', 'why = x == null ? "" : null;'],
  ['paths share one counter', G, 'n[save ? kCbWarp + 1 : kCbWarp]++;', 'n[kCbWarp]++;'],
  ['unknown not counted', G, 'if (why != "named warp") n[kCbWarp + 2]++;', ''],
  ['every refusal logged', G, 'sSpLinkLogged[ln] = true; ', ''],
  ['ask never set', G, 'if (r == CloudedCore.kUnknown && !sRvQuiet) sSpLinkAsked |= kind;', ''],
  ['read lots paged in', G, 'if (sSpLinkAsked == 0 || sSpLinkSeen.ContainsKey(id)) return false;', 'if (sSpLinkAsked == 0) return false;'],
  ['page-in not stopped by a found link', G, '(sSpLinkAsked & kind) != 0 && CbLinks(kind) == CloudedCore.kUnknown', '(sSpLinkAsked & kind) != 0'],
  ['household lot not exempt', G, ' || lot.Household == Household.ActiveHousehold;', ';'],
  ['unknown household not exempt', G, 'return Household.ActiveHousehold == null || lot == null', 'return lot == null'],
  ['core: unknown links let go', C, 'links != CloudedCore.kNo, named', 'links == CloudedCore.kYes, named'],
  ['core: no link still holds', C, 'links != CloudedCore.kNo, named', 'true, named'],
  ['core: kinds ignored', C, '(b & kind) != 0) return CloudedCore.kYes;', 'b != 0) return CloudedCore.kYes;'],
  ['core: live link ignored', C, 'if (liveLinked) return CloudedCore.kYes;', ''],
];
let killed = 0, n = 0;
for (const [name, file, from, to] of MUTS) {
  n++;
  let s: Src;
  try { s = { ...real, [file]: once(real[file], from, to) }; } catch (e: any) { fail(`mutant not proven: ${name}: ${e.message}`); continue; }
  if (wired(s).length > 0) { killed++; continue; }
  if (isKilled(name, () => { const r = cases(s, '-mut'); if (r === 'nocompile') throw new Error('mutant does not compile'); return r; })) killed++; else bad++;
}
console.log(`namedwarphold: mutants killed ${killed}/${n}`);
console.log(bad === 0 ? 'namedwarphold: OK' : `namedwarphold: ${bad} FAIL`);
process.exit(bad === 0 ? 0 : 1);
