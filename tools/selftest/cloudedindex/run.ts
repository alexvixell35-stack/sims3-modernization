// Offline self-check of docs/389 N1 (clouded index): CloudedBorn.cs CbIndex and CloudedCreate.cs CdClouded, pasted from the
// sources into IndexTest.cs's fake native, must answer as the old Count + Id loop (and CdClouded as set membership, also when
// a page-in and a re-cloud keep the count). Plus source shape: wrappers, stub rows, the native icalls. Windows (.NET csc).
//   node tools/selftest/cloudedindex/run.ts            equivalence + shape
//   node tools/selftest/cloudedindex/run.ts --mutate   each mutation must FAIL (prints which survived)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const NAT = join(ROOT, 'native', 'ts3native');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8').replace(/\r\n/g, '\n');
const create = readFileSync(join(SRC, 'CloudedCreate.cs'), 'utf8').replace(/\r\n/g, '\n');
const cpp = readFileSync(join(NAT, 'clouded.cpp'), 'utf8').replace(/\r\n/g, '\n');   // CRLF checkouts (core.autocrlf)
const stubs = readFileSync(join(NAT, 'clouded-stubs.inl'), 'utf8').replace(/\r\n/g, '\n');

function pick(src: string, start: RegExp, what: string): string {
  const m = start.exec(src);
  if (!m) throw new Error(`${what} not found`);
  const end = src.indexOf('\n        }\n', m.index);
  if (end < 0) throw new Error(`${what}: no end`);
  return src.slice(m.index, end + 11);
}
const cbIndex = pick(born, /        static int CbIndex\(ulong id\)\n/, 'CbIndex');
const cdClouded = pick(create, /        static uint sCdBornGen;\n/, 'CdClouded');

function run(a: string, b: string, tag: string): boolean {
  const c = join(out, `cloudedindex-host${tag}.cs`), exe = join(out, `cloudedindex-test${tag}.exe`);
  writeFileSync(c, `using System;\nusing System.Collections.Generic;\nnamespace Ts3Fixes {\n    static partial class Host {\n${a}\n${b}\n    }\n}\n`);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'IndexTest.cs'), c],
    { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 60000);   // a compile error, start failure, crash or hang throws: never a kill
}

const shape: [string, boolean][] = [
  ['CbIndex: clouding off answers -1 before any icall', /static int CbIndex\(ulong id\)\n\s*\{\n\s*if \(!CbLive\(\)\) return -1;/.test(cbIndex)],
  ['CbIndex: ic version 8 = one IndexOf', /if \(CloudedIc\.IcV8\(\)\) return CloudedIc\.IndexOf\(Lo\(id\), Hi\(id\)\);/.test(cbIndex)],
  ['wrappers: IndexOf -1, Gen 0, LotObjects -1 behind CbLive + IcV8', /public static int IndexOf\(uint lo, uint hi\) \{ return Fixes\.CbLive\(\) && IcV8\(\) \? CloudedNative\.IndexOf\(lo, hi\) : -1; \}/.test(born)
    && /public static uint Gen\(\) \{ return Fixes\.CbLive\(\) && IcV8\(\) \? CloudedNative\.Gen\(\) : 0; \}/.test(born)
    && /public static int LotObjects\(uint lo, uint hi, ulong\[\] buf\) \{ return Fixes\.CbLive\(\) && IcV8\(\) && buf != null \? CloudedNative\.LotObjects\(lo, hi, buf\) : -1; \}/.test(born)],
  ['IcV8 caches only after CbLive said yes', /sIcV8 = Fixes\.CbLive\(\) \? \(CloudedNative\.Version\(\) >= 8 \? 1 : -1\) : 0;/.test(born)],
  ['native: CL_IC_VERSION >= 9', /CL_IC_VERSION = (9|[1-9][0-9]),/.test(cpp)],
  ['native: IndexOf = ClFind over g_clSet (the first row, as ClIcId + the loop)', /static int __cdecl ClIcIndexOf\(DWORD lo, DWORD hi\) \{\n\s*if \(!g_clLive\) return -1;[\s\S]{0,80}const int k = ClFind\(g_clSet, g_clSetN, ClU\(lo, hi\)\);/.test(cpp)],
  ['native: every g_clSet add / remove / reset bumps g_clGen', (cpp.match(/g_clSet\[g_clSetN\+\+\][^\n]*g_clGen\+\+|g_clSet\[g_clSetN\+\+\];\n[^\n]*\bg_clGen\+\+|g_clSetN\+\+, g_clGen\+\+|g_clSet\[--g_clSetN\], g_clGen\+\+|g_clSetN = 0,[^\n]*g_clGen\+\+/g) || []).length === 6
    && (cpp.match(/g_clSet\[g_clSetN\+\+\]|g_clSetN\+\+,|--g_clSetN|g_clSetN = 0,/g) || []).length === 6],
  ['native: the three icalls registered', /"Ts3Fixes\.CloudedNative::IndexOf", \(const void\*\)ClIcIndexOf\}, \{"Ts3Fixes\.CloudedNative::Gen", \(const void\*\)ClIcGen\}/.test(cpp)
    && /"Ts3Fixes\.CloudedNative::LotObjects", \(const void\*\)ClIcLotObjects\}/.test(cpp)],
  ['stubs: IndexOf -1, Gen 0, LotObjects -1', /CL_STUB\(IndexOf, -1\),\s+CL_STUB\(Gen, 0\),\s+CL_STUB\(LotObjects, -1\)/.test(stubs)],
  ['native: OutWrite\'s "left the tree" check walks (never the memo)', /if \(ClFindLotWalk\(id\) != lot\) return ClOutAbortImpl\(\), -25;/.test(cpp)],
  ['native: lot memo gated by clouding live', /if \(!g_clLive \|\| !id\) return ClFindIn\(b, e, id\);/.test(cpp)],
  ['native: quit drops the memo and logs the cost summary', /ClCostLog\(true\);[^\n]*\n(?:\s*g_clSwap = ClSrcSwap\{\}[^\n]*\n)?\s*g_clSetN = 0,[^\n]*g_clGen\+\+;\n(?:[^\n]*\n){0,6}?\s*ClLmDrop\(\);/.test(cpp)],
];

let bad = 0;
for (const [what, ok] of shape) if (!ok) bad++, console.log(`FAIL shape: ${what}`);
if (!run(cbIndex, cdClouded, '')) bad++;

if (process.argv.includes('--mutate')) {
  const muts: [string, string, string][] = [
    ['IndexOf skipped', once(cbIndex, 'if (CloudedIc.IcV8()) return CloudedIc.IndexOf(Lo(id), Hi(id));', 'if (CloudedIc.IcV8()) return -1;'), cdClouded],
    ['CdClouded keyed on count only', cbIndex, once(cdClouded, ' || gen != sCdBornGen', '')],
    // test audit 12-08 (random rounds in IndexTest.cs)
    ['IndexOf with the low word twice', once(cbIndex, 'CloudedIc.IndexOf(Lo(id), Hi(id))', 'CloudedIc.IndexOf(Lo(id), Lo(id))'), cdClouded],
    ['v6 loop answers the last twin', once(cbIndex, 'for (int i = 0; i < n; i++) if (CloudedIc.Id(i) == id) return i;', 'for (int i = n - 1; i >= 0; i--) if (CloudedIc.Id(i) == id) return i;'), cdClouded],
    ['CdClouded rebuild keeps old ids', cbIndex, once(cdClouded, 'sCdBorn.Clear();', '')],
    ['CdClouded count not stored', cbIndex, once(cdClouded, 'sCdBornN = n;', 'sCdBornN = 0;')],
  ];
  let survived = 0;
  muts.forEach(([n, a, b], i) => { if (!isKilled(n, () => run(a, b, `-m${i}`))) survived++; });
  if (survived) bad++;
  else console.log(`cloudedindex: ${muts.length} mutations killed`);
}
console.log(bad ? `cloudedindex: ${bad} FAIL` : `cloudedindex: shape ${shape.length} ok`);
process.exit(bad ? 1 : 0);
