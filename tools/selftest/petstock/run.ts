// Offline self-check of the pet look order (mods/ts3fixes/src/PetStockCore.cs). Windows (.NET Framework csc).
//   node tools/selftest/petstock/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), out = join(ROOT, 'build', 'selftest'), exe = join(out, 'petstock-test.exe');
mkdirSync(out, { recursive: true });
execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'PetStockTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'PetStockCore.cs')], { stdio: 'inherit' });
// a part key goes to the engine only through DsCc, which drops the layer
const raw = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'PetStock.cs'), 'utf8').split('\n').filter((l) => l.includes('IsCustomContent('));
if (raw.length !== 1 || !raw[0].includes('PetStockCore.BaseGroup(')) throw new Error(`petstock: FAIL raw CC test on a part key: ${raw.length} call(s)`);
execFileSync(exe, [], { stdio: 'inherit', timeout: 300000 });
