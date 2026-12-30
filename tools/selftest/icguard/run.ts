// Static self-check (docs/67 §51): native/ts3native/icguard.inl has one stub row for every Ts3Fixes.AutShadowNative extern,
// and exactly the names AsRegisterIcs registers (so a stub never covers a name the real set lacks, and no real name goes bare).
//   node tools/selftest/icguard/run.ts [--self-test]
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

export function externs(cs: string): string[] {
  return [...cs.matchAll(/InternalCall\)\]\s*(?:public|internal)?\s*static\s+extern\s+[\w\[\]<>.]+\s+(\w+)\s*\(/g)].map(m => m[1]);
}
export function stubRows(inl: string): string[] { return [...inl.matchAll(/IC_AS\((\w+)\)/g)].map(m => m[1]).filter(n => n !== 'n'); }
export function realRows(run: string): string[] { return [...run.matchAll(/\{"Ts3Fixes\.AutShadowNative::(\w+)"/g)].map(m => m[1]); }
export function diff(a: string[], b: string[], an: string, bn: string): string[] {
  const bad: string[] = [];
  for (const n of new Set(a)) if (!b.includes(n)) bad.push(`${n} in ${an}, missing from ${bn}`);
  for (const n of new Set(b)) if (!a.includes(n)) bad.push(`${n} in ${bn}, missing from ${an}`);
  if (new Set(a).size !== a.length) bad.push(`${an} lists a name twice`);
  if (new Set(b).size !== b.length) bad.push(`${bn} lists a name twice`);
  return bad;
}
function selfTest(): number {
  const cs = '[MethodImpl(MethodImplOptions.InternalCall)] public static extern int Version();\n[MethodImpl(MethodImplOptions.InternalCall)] public static extern void Log(string s);';
  const cases: [string[], number][] = [
    [diff(externs(cs), stubRows('IC_AS(Version), IC_AS(Log),'), 'cs', 'stubs'), 0],
    [diff(externs(cs), stubRows('IC_AS(Version),'), 'cs', 'stubs'), 1],
    [diff(externs(cs), stubRows('IC_AS(Version), IC_AS(Log), IC_AS(Gone),'), 'cs', 'stubs'), 1],
    [diff(externs(cs), stubRows('IC_AS(Version), IC_AS(Log), IC_AS(Log),'), 'cs', 'stubs'), 1],
    [diff(realRows('{"Ts3Fixes.AutShadowNative::Version", x}, {"Ts3Fixes.AutShadowNative::Log", y}'), ['Version', 'Log'], 'real', 'stubs'), 0],
  ];
  let fail = 0;
  cases.forEach(([bad, want], i) => { if (bad.length !== want) { fail++; console.log(`FAIL case ${i}: want ${want} got ${bad.length}`); } });
  console.log(`icguard self-test: ${cases.length - fail}/${cases.length} cases`);
  return fail;
}
const ROOT = resolve(import.meta.dirname, '..', '..', '..');
let fail = process.argv.includes('--self-test') ? selfTest() : 0;
const cs = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'AutShadow.cs'), 'utf8');
const inl = stubRows(readFileSync(join(ROOT, 'native', 'ts3native', 'icguard.inl'), 'utf8'));
const run = realRows(readFileSync(join(ROOT, 'native', 'ts3native', 'autshadow-run.cpp'), 'utf8'));
// every ts3fixes extern outside AutShadow/Clouded must have a trap row (new extern group fails here)
import { readdirSync } from 'node:fs';
const src = join(ROOT, 'mods', 'ts3fixes', 'src');
const other: string[] = [];
for (const f of readdirSync(src).filter(f => f.endsWith('.cs'))) {
  const tx = readFileSync(join(src, f), 'utf8');
  for (const m of tx.matchAll(/class\s+(\w+Native)\b[^{]*\{([\s\S]*?)\n    \}/g)) if (m[1] !== 'AutShadowNative' && m[1] !== 'CloudedNative') for (const n of externs(m[2])) other.push(m[1] + '::' + n);
}
const inlText = readFileSync(join(ROOT, 'native', 'ts3native', 'icguard.inl'), 'utf8');
const traps = [...inlText.matchAll(/"Ts3Fixes\.(\w+::\w+)"/g)].map(m => m[1]);
const bad = [...diff(other, traps, 'ts3fixes externs', 'icguard.inl traps'), ...diff(externs(cs), inl, 'AutShadow.cs', 'icguard.inl'), ...diff(run, inl, 'AsRegisterIcs', 'icguard.inl')];
// docs/67 §51.4: the EA app game host is Sims3Launcher.exe (a TS3* only name test never registered there) and a load-time call site exists
if (!/L"Sims3Launcher\.exe"/.test(inlText)) bad.push('icguard.inl host test lacks Sims3Launcher.exe (EA app host)');
if (!/SimLoopAdd\(IcGuardTick/.test(inlText)) bad.push('icguard.inl has no load-time SimLoopAdd call site');
if (!/ApplyIcGuard\(\);/.test(readFileSync(join(ROOT, 'native', 'ts3native', 'ts3native.cpp'), 'utf8'))) bad.push('ts3native.cpp does not call ApplyIcGuard()');
if (other.length !== 9) bad.push(`expected 9 non-Clouded/AutShadow externs, found ${other.length}`);
for (const b of bad) console.log(`FAIL ${b}`);
fail += bad.length;
console.log(`icguard: ${inl.length} stub rows, ${externs(cs).length} externs, ${run.length} real icalls, ${bad.length} mismatches`);
process.exit(fail ? 1 : 0);
