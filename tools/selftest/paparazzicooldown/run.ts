// Offline self-check of paparazzicooldown (mods/ts3fixes/src/PaparazziCooldownCore.cs, docs/648): route-check stretch,
// due exits, new follows, the re-follow cooldown and the bounded tables.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/paparazzicooldown/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'paparazzicooldown-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'PaparazziCooldownTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'PaparazziCooldownCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
const read = (name: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', name), 'utf8');
if (!read('Instantiator.cs').includes('Fixes.PaparazziCooldownWorldLoad()') || !read('PaparazziCooldown.cs').includes('sPpc.Clear(); }'))
  throw new Error('paparazzicooldown: not cleared at world load');
