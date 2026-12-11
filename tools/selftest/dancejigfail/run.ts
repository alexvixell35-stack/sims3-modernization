// Offline self-check of dancejigfail / dancejigfailhh (mods/ts3fixes/src/DanceJigCore.cs, docs/385 §2), with hand mutants,
// and the default-off check of both switches in build-fixes.ts's tuning XML and Instantiator.cs.
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/dancejigfail/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const tuning = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
const inst = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'Instantiator.cs'), 'utf8');
for (const k of ['kDanceJigFail', 'kDanceJigFailHh']) {
  const xml = [...tuning.matchAll(new RegExp(`<${k} value="(\\w+)" />`, 'g'))].map(m => m[1]);
  const cs = [...inst.matchAll(new RegExp(`\\[Tunable\\] public static bool ${k} = (\\w+);`, 'g'))].map(m => m[1]);
  if (xml.length !== 1 || xml[0] !== 'False') throw new Error(`build-fixes.ts tuning ${k}: ${JSON.stringify(xml)}, want one "False"`);
  if (cs.length !== 1 || cs[0] !== 'false') throw new Error(`Instantiator.cs ${k}: ${JSON.stringify(cs)}, want one "false"`);
}
console.log('dancejigfail defaults: off in build-fixes.ts and Instantiator.cs');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'dancejigfail-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'DanceJigTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'DanceJigCore.cs'),
  join(ROOT, 'mods', 'ts3fixes', 'src', 'HhSharedCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
