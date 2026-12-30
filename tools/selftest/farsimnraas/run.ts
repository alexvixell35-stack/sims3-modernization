// Offline self-check of FS-14's NRaas StoryProgression precedence (mods/ts3fixes/src/FarSimNraasCore.cs, docs/355 §8.6),
// against fake StoryProgression assemblies built here (type names only, no NRaas code). Windows (.NET Framework csc).
//   node tools/selftest/farsimnraas/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest', 'farsimnraas');
const fake = join(import.meta.dirname, 'FakeStoryProgression.cs');
const dlls = [join(out, 'full'), join(out, 'part'), join(out, 'other')];
dlls.forEach((d) => mkdirSync(d, { recursive: true }));
const lib = (o: string, extra: string[]) =>
  execFileSync(CSC, ['/nologo', '/target:library', '/langversion:5', ...extra, `/out:${o}`, fake], { stdio: 'inherit' });
lib(join(dlls[0], 'NRaasStoryProgression.dll'), []);
lib(join(dlls[1], 'NRaasStoryProgression.dll'), ['/define:PARTIAL']);
lib(join(dlls[2], 'NRaasOverwatch.dll'), []);
const exe = join(out, 'farsimnraas-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'FarSimNraasTest.cs'),
  join(SRC, 'FarSimNraasCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [join(dlls[0], 'NRaasStoryProgression.dll'), join(dlls[1], 'NRaasStoryProgression.dll'), join(dlls[2], 'NRaasOverwatch.dll')], { stdio: 'inherit' });
// proof line: a wake reaches the log without the ds trace (docs/handoff/proof-lines-far-1231.md)
if (!/DiagLine\(l \+ " \(farsimnraas n=" \+ sFsnWoke/.test(readFileSync(join(SRC, 'FarSimNraas.cs'), 'utf8'))) { console.error('FAIL farsimnraas: FarSimNraas.cs wake proof line'); process.exit(1); }
