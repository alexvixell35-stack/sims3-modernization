// Offline self-check of tendskip (mods/ts3fixes/src/TendSkipCore.cs, docs/895): scope with the hh gate,
// failures per Sim and run (bounded), skip of remembered objects only, forget on another run or a reached route, bounded
// table; tile keys and hour scope (rakeskip); tendclip's scope, ignorable objects, walk end and steps; choreclip's kinds,
// scope and end bounds; the 18 rule (an occupied lane end may be clipped, a door or privacy lock never).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/tendskip/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');

// Defaults (v0.3.5): tendskip / tendclip are ON, tendskiphh off, tendcliphh ON (clip accepted, Rodney 2026-12-16), in tools/setup/build-fixes.ts's tuning XML and
// Instantiator.cs, exactly once each. Runs everywhere (no csc needed).
const tuning = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
const inst = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'Instantiator.cs'), 'utf8');
for (const k of ['kTendSkip', 'kTendSkipHh', 'kTendClip', 'kTendClipHh']) {
  const on = k !== 'kTendSkipHh';
  const xml = [...tuning.matchAll(new RegExp(`<${k} value="(\\w+)" />`, 'g'))].map(m => m[1]);
  const cs = [...inst.matchAll(new RegExp(`\\[Tunable\\] public static bool ${k} = (\\w+);`, 'g'))].map(m => m[1]);
  if (xml.length !== 1 || xml[0] !== (on ? 'True' : 'False')) throw new Error(`build-fixes.ts tuning ${k}: ${JSON.stringify(xml)}, want one "${on ? 'True' : 'False'}"`);
  if (cs.length !== 1 || cs[0] !== (on ? 'true' : 'false')) throw new Error(`Instantiator.cs ${k}: ${JSON.stringify(cs)}, want one "${on ? 'true' : 'false'}"`);
}
console.log('tendskip defaults: base switches and tendcliphh on, tendskiphh off, in build-fixes.ts and Instantiator.cs');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'tendskip-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'TendSkipTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'TendSkipCore.cs'),
  join(ROOT, 'mods', 'ts3fixes', 'src', 'HhSharedCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ReachUseCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
