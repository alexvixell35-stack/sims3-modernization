// Offline self-check of FS-18 (docs/355 §8.9): build spacing, placeholder career drift and the docs/343 E lines of a demote
// and a restore, with mutation cases. Windows (.NET csc).
//   node tools/selftest/farsimt4life/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsimt4life-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'FarSimT4LifeTest.cs'),
  join(SRC, 'FarSimT4Core.cs'), join(SRC, 'FarSimLiveCore.cs'), join(SRC, 'FarSimModel.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// Order check on the game side (not compiled offline): the demote must take the reserved vehicle off the Sim before the one
// Sim.Destroy, or EA's Sim.Dispose parks or sells it (the sale pays the active household). The two held cars lost on
// 2026-12-05 had no reservation; see the fresh-clear check below.
const t4 = readFileSync(join(SRC, 'FarSimT4.cs'), 'utf8');
// The fresh clear at the restore must take held items that are back in the inventory out before DestroyItems.
const keepOut = t4.indexOf('s.Inventory.TryToRemove(o, false);'), wipe = t4.indexOf('s.Inventory.DestroyItems();');
if (keepOut < 0 || wipe < 0 || keepOut > wipe) {
  console.error('FAIL farsimt4life: the fresh clear must take back-in held items out before s.Inventory.DestroyItems()');
  process.exit(1);
}
const clear = t4.indexOf('s.SetReservedVehicle(null);'), destroy = t4.indexOf('s.Destroy();');
if (clear < 0 || destroy < 0 || clear > destroy || t4.indexOf('s.Destroy();', destroy + 1) >= 0) {
  console.error('FAIL farsimt4life: FarSimT4.cs must clear the reserved vehicle before its single s.Destroy()');
  process.exit(1);
}
