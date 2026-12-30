// savedstacks' remap (SavedStacks.cs SsRemap, pure core SsRemapCore.cs): a saved frame of a hook body that a release changed lands on
// the released body kept unused as <Method>_v<release> (docs/1021-old-hook-bodies.md).
//   node tools/selftest/ssremap/run.ts                          compile and run the core; fixture builds give real IL checksums
//   node tools/selftest/ssremap/run.ts --dll <new Ts3Fixes.dll> --old <old Ts3Fixes.dll> [--tag v035]   also the built mods: every kept
//        <M>_v<tag> of the new DLL has the checksum the old DLL's <M> has, and no other method of the new DLL has it
// Needs a C# compiler (Windows csc, or TS3_CSC with DOTNET_ROOT on Linux: tools/selftest/csc-shim.ts).
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import assert from 'node:assert/strict';
import { methodSums } from '../../il-checksum.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const OUT = join(ROOT, 'build', 'selftest', 'ssremap');
mkdirSync(OUT, { recursive: true });
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const hex = (n: number) => n.toString(16);

// 1. source: SsRemap goes through the core, and every method of our assembly is a candidate (no mark needed for a kept body)
const ss = readFileSync(join(SRC, 'SavedStacks.cs'), 'utf8').replace(/\r\n/g, '\n');
export function srcCheck(s: string): string[] {
  const bad: string[] = [];
  if (!/foreach \(MethodBase s in sStubs\) SsAddSum\(s, c, false\);\s*(\/\/[^\n]*\n\s*)*sStubBySum\.SealStubs\(\);/.test(s)) bad.push('stubs first, then SealStubs');
  if (!/foreach \(Type t in typeof\(Fixes\)\.Assembly\.GetTypes\(\)\)\s*\{\s*if \(t\.IsGenericType\) continue;\s*foreach \(MethodInfo m in t\.GetMethods\(kSsAll\)\)\s*\{\s*if \(m\.IsAbstract \|\| m\.IsGenericMethod\) continue;\s*SsAddSum\(m, c, true\);/.test(s)) bad.push('every method of our assembly is a candidate');
  if (!/const BindingFlags kSsAll = BindingFlags\.Instance \| BindingFlags\.Static \| BindingFlags\.Public \| BindingFlags\.NonPublic \| BindingFlags\.DeclaredOnly;/.test(s)) bad.push('kSsAll: private, static and instance methods');
  if (!/if \(own\) sStubBySum\.AddOwn\(sum, h\.Value\); else sStubBySum\.AddStub\(sum, h\.Value\);/.test(s)) bad.push('SsAddSum: own or stub');
  if (!/IntPtr to = sStubBySum\.Find\(\(uint\)sSsSum\.GetValue\(e\)\);\s*if \(to == IntPtr\.Zero\) \{ c\[761\]\+\+; continue; \}\s*sSsHandle\.SetValue\(e, sSsHandles\[to\]\);/.test(s)) bad.push('a dropped entry takes the method Find gives');
  if (!/if \(\(\(RuntimeMethodHandle\)sSsHandle\.GetValue\(e\)\)\.Value != IntPtr\.Zero\) continue;/.test(s)) bad.push('only dropped entries are remapped');
  return bad;
}
assert.deepEqual(srcCheck(ss), []);
const MUT: [string, string, string][] = [
  ['own methods not read', 'SsAddSum(m, c, true);', ';'],
  ['own methods as stubs', 'SsAddSum(m, c, true);', 'SsAddSum(m, c, false);'],
  ['no seal', 'sStubBySum.SealStubs();', ';'],
  ['public methods only', 'BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;', 'BindingFlags.Public | BindingFlags.DeclaredOnly;'],
  ['resolved entries remapped too', 'if (((RuntimeMethodHandle)sSsHandle.GetValue(e)).Value != IntPtr.Zero) continue;', ''],
  ['refused sum taken', 'if (to == IntPtr.Zero) { c[761]++; continue; }', ''],
];
for (const [n, a, b] of MUT) { assert(ss.includes(a), `mutant text gone: ${n}`); assert(srcCheck(ss.replace(a, () => b)).length > 0, `mutant lives: ${n}`); }

// 2. fixture builds: v1 released PlanHook, v2 changed it and kept v1's body as PlanHook_v1 (source copied, name changed)
const lib = (name: string, body: string, other = '') => {
  const cs = join(OUT, name + '.cs'), dll = join(OUT, name + '.dll');
  writeFileSync(cs, `namespace Fx { public class Route { public int Plan() { return 1; } }\n  public class RouteBackoffHook : Route {\n    static int sN;\n    static int Work(int k) { return k + sN; }\n    static void Log(string s) { sN += s.Length; }\n${body}\n  }\n  public class Other { static int Work2(int k) { return k; } static void Log2(string s) { }\n${other}\n  }\n}\n`);
  execFileSync(CSC, ['/nologo', '/optimize+', '/langversion:5', '/target:library', `/out:${dll}`, cs], { stdio: 'inherit' });
  return methodSums(dll, name);
};
const V1 = `    public int PlanHook() { int r = Work(0); if (r > 2) Log("far"); Log("plan"); return r; }
    public int PlanOrig() { return 0; }`;
const KEPT = `    public int PlanHook_v1() { int r = Work(0); if (r > 2) Log("far"); Log("plan"); return r; }`;
const V2 = `    public int PlanHook() { Log("pre"); int r = Work(0); if (r > 3) Log("far"); Log("plan"); return r; }
${KEPT}
    public int PlanOrig() { return 0; }`;
const old = lib('ssremap-v1', V1), now = lib('ssremap-v2', V2), bare = lib('ssremap-v2-bare', V2.replace(KEPT, ''));
const twin = lib('ssremap-v2-twin', V2 + KEPT.replace('PlanHook_v1', 'PlanHook_v1b'));
const sum = (l: typeof old, t: string, m: string) => { const r = l.filter(x => x.type.endsWith(t) && x.method === m); assert.equal(r.length, 1, `${t}.${m}`); return r[0].sum; };
const saved = sum(old, 'RouteBackoffHook', 'PlanHook');  // the checksum a save by v1 holds for a Sim asleep in PlanHook
assert.equal(sum(now, 'RouteBackoffHook', 'PlanHook_v1'), saved, 'the kept copy has the released IL checksum');
assert.notEqual(sum(now, 'RouteBackoffHook', 'PlanHook'), saved, 'the changed body has another checksum (the frame is dropped by name)');
// a method of another class whose IL differs from the kept body only in tokens (other callees, other strings) has its checksum:
// SsRemap then refuses that sum (the four v0.3.4 Sw*Hook.InitHook bodies are such a set)
const tok = lib('ssremap-v2-tok', V2, `    public int Copy() { int r = Work2(0); if (r > 2) Log2("near"); Log2("other"); return r; }`);
assert.equal(sum(tok, 'Other', 'Copy'), saved, 'tokens are not in the checksum');

// 3. the core on those sums: stubs (the game's IL; here PlanOrig stands in), then every method of the new build
const core = join(OUT, 'ssremap-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${core}`, join(import.meta.dirname, 'SsRemapTest.cs'), join(SRC, 'SsRemapCore.cs')], { stdio: 'inherit' });
const run = (lines: string[]) => String(execFileSync(core, [], { input: lines.join('\n') + '\n', encoding: 'utf8' })).trim().split(/\r?\n/).map(Number);
const table = (l: typeof old, stubs: number[] = []) => [...stubs.map((s, i) => `stub ${900 + i} ${hex(s)}`), 'seal', ...l.map((m, i) => `own ${i + 1} ${hex(m.sum)}`)];
const idOf = (l: typeof old, t: string, m: string) => l.findIndex(x => x.type.endsWith(t) && x.method === m) + 1;
assert.deepEqual(run([...table(now), `find ${hex(saved)}`]), [idOf(now, 'RouteBackoffHook', 'PlanHook_v1')], 'a frame with the old checksum lands on the kept body');
assert.deepEqual(run([...table(bare), `find ${hex(saved)}`]), [0], 'without the kept body the frame is lost');
assert.deepEqual(run([...table(twin), `find ${hex(saved)}`]), [0], 'two kept copies with one checksum: refused');
assert.deepEqual(run([...table(now, [saved]), `find ${hex(saved)}`]), [900], 'a stub with that checksum wins over our own method');
assert.deepEqual(run([...table(tok), `find ${hex(saved)}`]), [0], 'a token-only twin in another class: refused');
assert.deepEqual(run(['stub 5 1', 'stub 5 1', 'seal', 'own 5 1', 'find 1']), [5], 'one method listed twice is no twin');
assert.deepEqual(run(['own 1 7', 'own 2 7', 'find 7', 'find 8']), [0, 0], 'own twins refused, unknown sum none');
for (const s of ['08d81b80', '3cd0d8bd', '4add9a7c', '799c82e1']) {
  assert.deepEqual(run(['seal', `own 1 ${s}`, `find ${s}`]), [0], `released sum ${s} of another method: dropped`);
  assert.deepEqual(run([`stub 2 ${s}`, 'seal', `own 1 ${s}`, `find ${s}`]), [2], 'a stub (the game\'s IL) is not refused');
}
console.log(`ssremap: source ok (${MUT.length} mutants caught), kept body PlanHook_v1 has the released checksum 0x${hex(saved)} and the core lands the frame there`);

// 4. built mods (Windows, or any machine with both DLLs): every kept <M>_v<tag> matches the old <M> and is unique in the new DLL
const list = (k: string) => { const a = process.argv.slice(2), i = a.indexOf(k); return i < 0 ? undefined : a[i + 1]; };
const nd = list('--dll'), od = list('--old'), tag = list('--tag');  // --tag v035: only the _v035 bodies against the v0.3.5 DLL; other tags are checked by their own --old run
assert(!tag || /^v\d+$/.test(tag), '--tag is v<digits>');
if (nd || od) {
  assert(nd && od, '--dll and --old go together');
  const n = methodSums(nd, 'Ts3Fixes'), o = methodSums(od, 'Ts3Fixes');
  const kept = n.filter(m => (tag ? m.method.endsWith('_' + tag) : /_v\d+$/.test(m.method)));
  assert(kept.length > 0, `${nd}: no kept <Method>_${tag ?? 'v<release>'} body`);
  // Rodney 2026-12-26: a v0.3.5 save asleep in these two restarts once. Exact id and both checksums, so any other change is red again.
  const RESTART = ['InstHook', 'OffHook'].map(h => `Ts3Fixes.Fixes+UdDescHook::${h}_v035(Sims3.Gameplay.Core.Lot,Sims3.SimIFace.ResourceKey) 3dd3dfd 38a80b1`);
  const accepted = new Set<string>();
  const bad: string[] = [];  // every failing body is listed, not only the first
  for (const k of kept) {
   try {
    const was = o.filter(m => m.type === k.type && m.method === k.method.replace(/_v\d+$/, '') && m.id.slice(m.id.indexOf('(')) === k.id.slice(k.id.indexOf('(')));
    assert.equal(was.length, 1, `${k.id}: no single released method in ${od}`);
    const row = `${k.id} ${hex(k.sum)} ${hex(was[0].sum)}`;
    if (RESTART.includes(row)) { accepted.add(row); continue; }
    assert.equal(k.sum, was[0].sum, `${k.id}: checksum 0x${hex(k.sum)}, ${od} wrote 0x${hex(was[0].sum)}`);
    const dup = n.filter(m => m.sum === k.sum);
    assert.equal(dup.length, 1, `${k.id}: checksum shared by ${dup.map(m => m.id).join(', ')} (SsRemap refuses it)`);
   } catch (e) { bad.push((e as Error).message); }
  }
  for (const b of bad) console.error(b.length > 260 ? b.slice(0, 260) + " ..." : b);
  assert.equal(bad.length, 0, `${bad.length} of ${kept.length} kept bodies fail`);
  if (tag === 'v035') assert.equal(accepted.size, RESTART.length, 'a restart-once row no longer fails: remove it');
  console.log(`ssremap: ${kept.length - accepted.size} kept bodies in ${nd} match ${od} and are unique, ${accepted.size} restart once (accepted)`);
}
