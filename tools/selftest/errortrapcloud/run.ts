// Offline self-check of the ErrorTrap + clouding guard (mods/ts3fixes/src/ErrorTrapCloudCore.cs, docs/370 sec. 229) and its
// call sites. No NRaas code. Windows (.NET Framework csc).
//   node tools/selftest/errortrapcloud/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest', 'errortrapcloud');
mkdirSync(out, { recursive: true });
const exe = join(out, 'errortrapcloud-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'ErrorTrapCloudTest.cs'),
  join(SRC, 'ErrorTrapCloudCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

const WIRING: [string, string][] = [
  ['ErrorTrapDerefDiag.cs', 'if (perform && EtcKeep(obj, false)) return false;'],
  ['ErrorTrapDerefDiag.cs', 'return free && (perform || !EtcKeep(obj, true));'],
  ['ErrorTrapCloud.cs', 'if (why == null) ProcessOrig(list, log);'],
  ['ErrorTrapCloud.cs', 'if (sEtcSeen.ContainsKey(obj)) return;'],
  ['ErrorTrapCloud.cs', 'if (!log) EtcSummary(why);'],
  ['CloudedReadSlice.cs', 'finally { EtcReadEnd(etc, CloudedSlicedCore.ReadDone(sRsCur)); sCdOwn--; sRsBusy = false; }'],
  ['CloudedReadSlice.cs', 'try { ReadObjectsOrig(); } finally { EtcReadEnd(etc, true); }'],
  ['ErrorTrapCloud.cs', 'if (!scan && !sEtcScanDone) return false;'],
  ['ErrorTrapCloud.cs', 'if (scan && !complete) return;'],
  ['ErrorTrapCloud.cs', '(id == 0 || r.Dropped.Contains(id))'],
  ['ErrorTrapCloud.cs', 'sEtcRead = sEtcScanDone; sEtcScanDone = false;'],
  ['ErrorTrapCloud.cs', 'sEtcScanDone = false; sEtcFresh = null; sEtcSeen.Clear();'],
  ['CloudedBorn.cs', 'EtcWorldLoaded(n);'],
  ['CloudedBorn.cs', 'EtcWorldQuit();'],
];
const missing = WIRING.filter(([f, text]) => !readFileSync(join(SRC, f), 'utf8').includes(text));
for (const [f, text] of missing) console.log(`FAIL wiring: ${f}: ${text}`);
if (missing.length) process.exit(1);
console.log(`errortrapcloud wiring: ${WIRING.length} call sites`);
