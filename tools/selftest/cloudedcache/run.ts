// Offline random-equivalence check of the docs/389 cost-lane caches (test audit 12-08, part C): S2 service request / verdict
// cache (CloudedCensus.cs), S1a spawn-gate verdict per Type (CloudedSpawnGate.cs), S3 row 16 RcRefFieldByName
// (CloudedRecloud.cs) and S3 row 14 CiWalkTypeOf (CloudedIdentity.cs), pasted from the sources into CacheTest.cs and compared
// with the full computation they replaced over 300 random rounds each. Windows (.NET csc).
//   node tools/selftest/cloudedcache/run.ts            equivalence (two compiles: EA's field shape and a bool-valued one)
//   node tools/selftest/cloudedcache/run.ts --mutate   each mutation must FAIL; prints killed / total per lane
// Native caches (N1 lot memo, pair index, S2 memo slot check): clouded-test.h TestClCacheRandom; mutants: native-mutate.ts.
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'latin1').replace(/\r\n/g, '\n');
const census = rd('CloudedCensus.cs'), gate = rd('CloudedSpawnGate.cs'), rc = rd('CloudedRecloud.cs'), ci = rd('CloudedIdentity.cs');

// from the line matching `start` to the end of the first member closed at 8-space indent after it
function pick(src: string, start: string, what: string): string {
  const k = src.indexOf(start);
  if (k < 0) throw new Error(`${what} not found`);
  const end = src.indexOf('\n        }\n', k);
  if (end < 0) throw new Error(`${what}: no end`);
  return src.slice(src.lastIndexOf('\n', k) + 1, end + 11);
}
const P = {
  svcReq: pick(census, 'static System.Reflection.FieldInfo sCldLotsReq;', 'CldExplicitRequest'),
  svcRefers: pick(census, 'static readonly Dictionary<Type, bool> sCldSvcIgnored', 'CldServiceRefers'),
  sgVerdict: pick(gate, 'static readonly Dictionary<Type, CloudedSpawnGateCore.Verdict> sSgVerdict', 'SgVerdict'),
  sgChain: pick(gate, 'static List<string> SgChain(GameObject g)', 'SgChain'),
  rcRefFields: pick(rc, 'static readonly Dictionary<Type, List<FieldInfo>> sRcRefMemo', 'RcRefFields'),
  rcByName: pick(rc, 'static readonly Dictionary<Type, Dictionary<string, FieldInfo>> sRcRefByName', 'RcRefFieldByName'),
  ciWalk: pick(ci, 'sealed class CiWalkType {', 'CiWalkTypeOf'),
};
type Parts = typeof P;
const cores = ['CloudedCore.cs', 'UnloadDesimCore.cs', 'CloudedSpawnGateCore.cs', 'RecloudCore.cs', 'CloudedIdentityCore.cs'].map((f) => join(SRC, f));

function run(p: Parts, tag: string): boolean {
  const c = join(out, `cloudedcache-host${tag}.cs`);
  writeFileSync(c, `using System;\nusing System.Collections.Generic;\nusing System.Reflection;\nnamespace Ts3Fixes {\n    static partial class Host {\n${Object.values(p).join('\n')}\n    }\n}\n`);
  for (const shape of ['', 'BOOLSHAPE']) {
    const exe = join(out, `cloudedcache-test${tag}${shape ? '-b' : ''}.exe`);
    // a compile error, start failure, crash or hang throws: never a kill (tools/selftest/mutant.ts)
    execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', '/nowarn:0649,0169,0414', ...(shape ? [`/define:${shape}`] : []), `/out:${exe}`,
      join(import.meta.dirname, 'CacheTest.cs'), c, ...cores], { stdio: tag ? 'ignore' : 'inherit' });
    if (!testPasses(exe, tag, 60000)) return false;
  }
  return true;
}

let bad = 0;
if (!run(P, '')) bad++;

if (process.argv.includes('--mutate')) {
  const m = (k: keyof Parts, from: string, to: string): Parts => {
    return { ...P, [k]: once(P[k], from, to) };
  };
  // left out as equivalent: the by-key lookup never taken (walk only, same answers) and the BCL verdict without arrays (an
  // array type has no instance fields, so its keys are never used)
  const muts: [string, string, Parts][] = [
    ['S2', 'by-key lookup taken for any Dictionary<ulong, _> (bool values too)', m('svcReq', ' && ga[1].IsValueType && ga[1] != typeof(bool)', '')],
    ['S2', 'walk accepts a false bool value', m('svcReq', 'if (match && !(e.Value is bool && !(bool)e.Value)) return true;', 'if (match) return true;')],
    ['S2', 'verdict cached with explicit false', m('svcRefers', 'CloudedCore.ServiceCounts(chain.ToArray(), true, false);', 'CloudedCore.ServiceCounts(chain.ToArray(), false, true);')],
    ['S2', 'verdict chain stops at the first type', m('svcRefers', 'for (Type t = st; t != null && t != typeof(object); t = t.BaseType) chain.Add(t.Name);', 'chain.Add(st.Name);')],
    ['S2', 'answer read only when it decides', m('svcRefers', 'bool expl = CldExplicitRequest(s, lot), answer = s.IsServiceRequested(lot);', 'bool expl = CldExplicitRequest(s, lot), answer = !ignored && s.IsServiceRequested(lot);')],
    ['S2', 'a switched-off entry counts as a request', m('svcRefers', 'ignored ? expl && answer : answer', 'ignored ? expl : answer')],
    ['S2', 'verdict cache keyed by the base type', m('svcRefers', 'Type st = s.GetType();', 'Type st = s.GetType().BaseType ?? s.GetType();')],
    ['S1a', 'OneShot verdict from Excluded', m('sgVerdict', 'if (!sSgVerdict.TryGetValue(t, out v)) sSgVerdict[t] = v = CloudedSpawnGateCore.Of(SgChain(g));',
      'if (!sSgVerdict.TryGetValue(t, out v)) { sSgVerdict[t] = v = CloudedSpawnGateCore.Of(SgChain(g)); v.OneShot = v.Excluded; }')],
    ['S1a', 'verdict cached for the base type', m('sgVerdict', 'Type t = g.GetType();', 'Type t = g.GetType().BaseType;')],
    ['S1a', 'one verdict for every type', m('sgVerdict', 'Type t = g.GetType();', 'Type t = typeof(object);')],
    ['S3-r2', 'field by name: the last match wins', m('rcByName', 'if (!m.ContainsKey(n)) m[n] = x;', 'm[n] = x;')],
    ['S3-r2', 'field by name keyed without the declaring type', m('rcByName', 'string n = x.DeclaringType.Name + "." + x.Name;', 'string n = t.Name + "." + x.Name;')],
    ['S3-r2', 'field map cached for the base type', m('rcByName', 'if (sRcRefByName.TryGetValue(t, out m)) return m;', 'if (sRcRefByName.TryGetValue(t.BaseType ?? t, out m)) return m;')],
    ['S3-r1', 'walk skips object-typed fields', m('ciWalk', 'if (!CloudedIdentityCore.LeafOnlyField(f.FieldType)) fs.Add(f);', 'if (!CloudedIdentityCore.LeafOnlyField(f.FieldType) && f.FieldType != typeof(object)) fs.Add(f);')],
    ['S3-r1', 'walk keys from the object type', m('ciWalk', 'w.Keys[k] = w.Fields[k].DeclaringType.Name + "." + w.Fields[k].Name;', 'w.Keys[k] = t.Name + "." + w.Fields[k].Name;')],
    ['S3-r1', 'walk fields reordered', m('ciWalk', 'w.Fields = fs.ToArray();', 'fs.Reverse(); w.Fields = fs.ToArray();')],
  ];
  const tally: Record<string, [number, number]> = {};
  let survived = 0;
  muts.forEach(([lane, n, p], i) => {
    const t = (tally[lane] ??= [0, 0]);
    t[1]++;
    if (isKilled(`${lane} ${n}`, () => run(p, `-m${i}`))) t[0]++; else survived++;
  });
  for (const [lane, [k, n]] of Object.entries(tally)) console.log(`cloudedcache: ${lane} mutations killed ${k}/${n}`);
  if (survived) bad++;
}
console.log(bad ? `cloudedcache: ${bad} FAIL` : 'cloudedcache: ok');
process.exit(bad ? 1 : 0);
