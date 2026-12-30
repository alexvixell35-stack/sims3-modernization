// Offline self-check of docs/370 §220.5c / §220.5d: CloudedTwinSlot.cs runs on a model lot, and its call sites and the native call site by text.
// The mutants are the `// mutant:` lines of that file (gate-check.ts --run-mutants). Windows (.NET Framework csc).
//   node tools/selftest/cloudedtwinslot/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'cloudedtwinslot-test.exe');
execFileSync(CSC, ['/nologo', '/nowarn:0649,0169,0414', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'TwinSlotTest.cs'), join(SRC, 'CloudedTwinSlot.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit', timeout: 300000 });

const rd = (...p: string[]) => readFileSync(join(ROOT, ...p), 'latin1').replace(/\r\n/g, '\n');
const fx = (f: string) => rd('mods', 'ts3fixes', 'src', f);
// each shape with a text change that must break it
const shape: [string, string, RegExp, string, string][] = [
  ['baseline before a one-call or sliced page-in', fx('CloudedRecloud.cs'), /static void RcBeforePageIn\(ulong id\)\n\s*\{\n\s*HsBeforePageIn\(id\);\n\s*TsBefore\(id\);/, 'TsBefore(id);', ''],
  ['baseline again before the second try loads', fx('CloudedBorn.cs'), /TsBefore\(id\);[^\n]*\n(?:\s*SgRepairSwitch\(id\);\n)?(?:\s*sCbKeepLive\.Remove\(id\);[^\n]*\n)?\s*int rc = CloudedIc\.PageIn\(/, 'TsBefore(id);', ''],
  ['check on a re-clouded lot', fx('CloudedBorn.cs'), /if \(RcIsOut\(id\)\) \{[^\n]*TsAfter\(id\); RcFinish\(/, 'TsAfter(id); RcFinish(', 'RcFinish('],
  ['check on a born lot after the set pieces', fx('CloudedBorn.cs'), /int paired = CbPageInMovieSetPaired\(id, st\);[^\n]*\n[^\n]*\n\s*TsAfter\(id\);/, '            TsAfter(id);   //', '            //'],
  ['baselines go at world load', fx('CloudedBorn.cs'), /sCbMsPar\.Clear\(\); sTsHeld\.Clear\(\);/, 'sCbMsPar.Clear(); sTsHeld.Clear();', 'sCbMsPar.Clear();'],
  ['a throw in the set piece pairing is named', fx('CloudedBorn.cs'), /CbMsThrew\(id, "mark", e\.Key, x\);[^]*CbMsThrew\(id, "kept", kI\[j\], x\);/, 'CbMsThrew(id, "kept", kI[j], x);', ''],
  // the selftest cannot call EA's create 0x939B60: act 2 = the object goes in EA's tail, 1 = a kept placeholder, 0 = a real object
  ['native: only a twin loses its parent row', rd('native', 'ts3native', 'clouded.cpp'), /\n    if \(act && obj\) \{\n        ClFlagObj\(obj\);\n        if \(act == 2\) ClTwinLinkDrop\(CL_RD\(obj \+ 8\)/, 'if (act == 2) ClTwinLinkDrop(', 'ClTwinLinkDrop('],
  ['native: on only with clouding live', rd('native', 'ts3native', 'clouded.cpp'), /g_clTwinLinkOn = g_clLive && GetPrivateProfileIntW\(L"Clouded", L"TwinLinkDrop", 1, ini\) == 1;/, 'g_clTwinLinkOn = g_clLive && ', 'g_clTwinLinkOn = '],
];
const bad = shape.filter(([, t, re, from, to]) => !re.test(t) || !t.includes(from) || re.test(t.replace(from, to)));
for (const [n] of bad) console.log('FAIL shape (or its mutant lives): ' + n);
if (bad.length) process.exit(1);
console.log(`cloudedtwinslot source shape ok (${shape.length} checks, each with its mutant)`);
