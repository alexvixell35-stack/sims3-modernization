// Offline self-check of the agent command situation_clear: the real SituationClearHandlers.cs with the real DtScope and the
// real Sim-field readers (cut out of their files by name), against small stand-ins for the game types.
// Windows (.NET Framework csc).   node tools/selftest/situationclear/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const H = join(ROOT, 'mods', 'ts3agent', 'src', 'plugin', 'Handlers');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
// one member at class level (8 spaces), up to its closing brace or its line end
function cut(file: string, head: string): string {
  const s = readFileSync(join(H, file), 'utf8').replace(/\r\n/g, '\n'), at = s.indexOf(`        ${head}`);
  if (at < 0) throw new Error(`${file}: no "${head}"`);
  const line = s.slice(at, s.indexOf('\n', at));
  return line.endsWith(';') ? line : s.slice(at, s.indexOf('\n        }\n', at) + 11);
}
const real = join(out, 'situationclear-real.cs');
writeFileSync(real, ['using System; using System.Collections; using System.Collections.Generic; using System.Reflection;',
  'using Sims3.Gameplay.Actors; using Sims3.Gameplay.CAS;', 'namespace Ts3Agent { public static partial class Handlers {',
  cut('DanceFloorHandlers.cs', 'static string DtScope('),
  ...['static readonly Dictionary<string, FieldInfo> sLcFields', 'static readonly Dictionary<Type, List<FieldInfo>> sLcSimFields', 'const BindingFlags LcAll',
    'static FieldInfo LcF(', 'static List<FieldInfo> LcSimFields(', 'static void LcAddSims('].map(h => cut('LeakCensusHandlers.cs', h)), '} }'].join('\n'));
const exe = join(out, 'situationclear-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', '/nowarn:169,414,649', `/out:${exe}`,
  join(import.meta.dirname, 'SituationClearTest.cs'), join(H, 'SituationClearHandlers.cs'), real], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
