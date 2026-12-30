// node tools/selftest/unloaddesim/covmut.ts [<root>]: branch coverage (condition outcomes seen by the selftests) + mutation check for the reinstate rules (UnloadDesimCore.cs)
// and the tree merge chain (CloudedCore.TreeMergeLeftOut), docs/370 §42.4. Windows (.NET Framework csc). 'break dropped' is an
// equivalent mutant (continue only spends the bounded hops). 'no hop bound' survives too: on the looping chain the unbounded loop
// ends only when hop overflows (about 2^31 hops), so only a time limit sees it, and a hang is no kill. 9/11 is the full score.
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { execFileSync, CSC } from '../csc-shim.ts';   // node's own on Windows; Roslyn + dotnet on Linux with TS3_CSC
import { testPasses, once, killed as isKilled } from '../mutant.ts';
const ROOT = process.argv[2] ?? join(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), T = join(ROOT, 'tools', 'selftest');
const OUT = join(ROOT, 'build', 'selftest', 'covmut'); mkdirSync(OUT, { recursive: true });
const nl = t => t.replace(/\r\n/g, '\n');
const core0 = nl(readFileSync(join(SRC, "UnloadDesimCore.cs"), "utf8")), cloud0 = nl(readFileSync(join(SRC, "CloudedCore.cs"), "latin1"));
const extra = ['CloudedHouseboatsCore.cs', 'CloudedWorldTypesCore.cs', 'CloudedSlicedCore.cs'].map(f => join(SRC, f));
const COV = `namespace Ts3Fixes { public static class Cov {
  static readonly System.Collections.Generic.Dictionary<string, int> s = new System.Collections.Generic.Dictionary<string, int>();
  static Cov() { System.AppDomain.CurrentDomain.ProcessExit += delegate { var l = new System.Collections.Generic.List<string>(); foreach (var e in s) l.Add(e.Key + "=" + e.Value); System.IO.File.WriteAllText(System.Environment.GetEnvironmentVariable("COV_OUT"), string.Join("\\n", l.ToArray())); }; }
  public static bool B(string id, bool v) { int n; string k = id + (v ? ":T" : ":F"); s.TryGetValue(k, out n); s[k] = n + 1; return v; } } }`;

function sub(src, a, b, what) { if (!src.includes(a)) throw new Error('anchor missing: ' + what + ' :: ' + a); return src.replace(a, b); }
// instrumented copies: every decision / condition of the new code wrapped in Cov.B
function instCore(s) {
  for (const c of ['hasSim', 'player', 'homeClouded', 'away', 'dead', 'odd']) s = sub(s, `            if (${c}) return kRs`, `            if (Cov.B("rs.${c}", ${c})) return kRs`, c);
  s = sub(s, 'return r >= 0 && r < sRs.Length ? sRs[r]', 'return Cov.B("rsname.inrange", r >= 0 && r < sRs.Length) ? sRs[r]', 'rsname');
  s = sub(s, 'return stubOn && !newGame && !awayWorld;', 'return Cov.B("arm.stub", stubOn) && !Cov.B("arm.newgame", newGame) && !Cov.B("arm.awayworld", awayWorld);', 'arm');
  s = sub(s, 'if (made) return kRtDone;', 'if (Cov.B("try.made", made)) return kRtDone;', 'made');
  s = sub(s, 'return tries < kRsMaxTries ? kRtRetry', 'return Cov.B("try.under", tries < kRsMaxTries) ? kRtRetry', 'tries');
  s = sub(s, 'return next == kRtRetry ? " failed (retry next frame)" : next == kRtGiveUp ?', 'return Cov.B("tail.retry", next == kRtRetry) ? " failed (retry next frame)" : Cov.B("tail.giveup", next == kRtGiveUp) ?', 'tail');
  return s;
}
function instCloud(s) {
  s = sub(s, 'if (recLot[i] != lot || r.Contains(x) || !saved.Contains(x) || reload.Contains(x)) continue;',
    'if (Cov.B("tm.otherlot", recLot[i] != lot) || Cov.B("tm.dup", r.Contains(x)) || Cov.B("tm.notsaved", !saved.Contains(x)) || Cov.B("tm.alive", reload.Contains(x))) continue;', 'skip');
  s = sub(s, 'for (int hop = 0; hop < n && !reload.Contains(k); hop++)', 'for (int hop = 0; Cov.B("tm.hopbound", hop < n) && Cov.B("tm.keptgone", !reload.Contains(k)); hop++)', 'hop');
  s = sub(s, 'if (recLot[q] == lot && recRemoved[q] == k) j = q;', 'if (Cov.B("tm.hoplot", recLot[q] == lot) && Cov.B("tm.hopremoved", recRemoved[q] == k)) j = q;', 'find');
  s = sub(s, 'if (j < 0) break;', 'if (Cov.B("tm.nohop", j < 0)) break;', 'break');
  s = sub(s, 'if (!reload.Contains(k)) continue;\n                r.Add(x); twins.Add(k);', 'if (Cov.B("tm.noliveend", !reload.Contains(k))) continue;\n                r.Add(x); twins.Add(k);', 'end');
  return s;
}
function build(tag, core, cloud, test, withCov) {
  const c = join(OUT, `core${tag}.cs`), k = join(OUT, `cloud${tag}.cs`), cv = join(OUT, 'cov.cs'), exe = join(OUT, `t${tag}.exe`);
  writeFileSync(c, core); writeFileSync(k, cloud, 'latin1'); writeFileSync(cv, withCov ? COV : 'namespace Ts3Fixes { }');
  const files = test === 'ud' ? [join(T, 'unloaddesim', 'UnloadDesimTest.cs'), c, k] : [join(T, 'cloudedcensus', 'CloudedCensusTest.cs'), k, c, ...extra];
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', '/nowarn:162,168,219,414', `/out:${exe}`, cv, ...files], { windowsHide: true, stdio: 'ignore' });
  return exe;
}
function runs(exe, env) { try { execFileSync(exe, [], { windowsHide: true, stdio: 'ignore', env: { ...process.env, ...env } }); return true; } catch { return false; } }

// coverage: both test programs on the instrumented sources
const ic = instCore(core0), ik = instCloud(cloud0), seen = new Set();
for (const t of ['ud', 'cc']) {
  const f = join(OUT, `cov-${t}.txt`);
  const ok = runs(build(`-cov-${t}`, ic, ik, t, true), { COV_OUT: f });
  if (!ok) { console.log(`instrumented ${t} test FAILED`); process.exit(1); }
  for (const l of readFileSync(f, 'utf8').split('\n')) if (l) seen.add(l.split('=')[0]);
}
const ids = [...new Set([...ic.matchAll(/Cov\.B\("([^"]+)"/g), ...ik.matchAll(/Cov\.B\("([^"]+)"/g)].map(m => m[1]))];
for (const grp of [['reinstate', i => !i.startsWith('tm.')], ['tree chain', i => i.startsWith('tm.')]]) {
  const g = ids.filter(grp[1]); let hit = 0; const miss = [];
  for (const i of g) for (const o of ['T', 'F']) { if (seen.has(`${i}:${o}`)) hit++; else miss.push(`${i}:${o}`); }
  console.log(`coverage ${grp[0]}: ${hit}/${g.length * 2} condition outcomes (${g.length} conditions)${miss.length ? ' missed ' + miss.join(',') : ''}`);
}

// mutations: each must make its test program fail
const mc = [ // [name, file, from, to]
  ['chain: no hop (old rule)', 'k', 'for (int hop = 0; hop < n && !reload.Contains(k); hop++)', 'for (int hop = 0; false; hop++)'],
  ['chain: hop ignores lot', 'k', 'if (recLot[q] == lot && recRemoved[q] == k) j = q;', 'if (recRemoved[q] == k) j = q;'],
  ['chain: no live end accepted', 'k', 'if (!reload.Contains(k)) continue;\n                r.Add(x); twins.Add(k);', 'r.Add(x); twins.Add(k);'],
  ['chain: twin is first kept', 'k', 'r.Add(x); twins.Add(k);', 'r.Add(x); twins.Add(recKept[i]);'],
  ['chain: no hop bound (loop guard)', 'k', 'hop < n && !reload.Contains(k)', 'hop >= 0 && !reload.Contains(k)'],
  ['chain: break dropped', 'k', 'if (j < 0) break;', 'if (j < 0) continue;'],
  ['chain: no-hop guard dropped', 'k', 'if (j < 0) break;', ''],
  ['skip: alive id', 'k', ' || reload.Contains(x)) continue;\n                ulong k', ') continue;\n                ulong k'],
  ['skip: other lot', 'k', 'if (recLot[i] != lot || r.Contains(x)', 'if (r.Contains(x)'],
  ['skip: repeat', 'k', 'if (recLot[i] != lot || r.Contains(x) || ', 'if (recLot[i] != lot || '],
  ['skip: not saved', 'k', ' || !saved.Contains(x) || reload', ' || reload'],
];
// only the test's own FAIL kills; an anchor not found once, a compile error, start failure, crash or hang (the run is bounded) is an
// error, never a kill (tools/selftest/mutant.ts)
let killed = 0, errors = 0;
mc.forEach(([n, w, a, b], i) => {
  let err = false;
  const k = isKilled(n, () => { try { return testPasses(build(`-m${i}`, core0, once(cloud0, a, b), 'cc', false), `-m${i}`, 60000); } catch (e) { err = true; throw e; } });
  if (k) { killed++; console.log(`killed ${n}`); } else if (err) errors++;
});
console.log(`mutations tree chain: ${killed}/${mc.length} killed${errors ? `, ${errors} not proven (error)` : ''}`);
if (errors) process.exit(1);
