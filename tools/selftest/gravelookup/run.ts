// Offline self-check of the grave lookup while a lot is out (mods/ts3fixes/src/GraveLookupCore.cs, docs/370 sec. 229.2) and its
// call sites. No EA or NRaas code. Windows (.NET Framework csc).
//   node tools/selftest/gravelookup/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest', 'gravelookup');
mkdirSync(out, { recursive: true });
const exe = join(out, 'gravelookup-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'GraveLookupTest.cs'),
  join(SRC, 'GraveLookupCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

const WIRING: [string, string][] = [
  ['Fixes.cs', 'ApplyGraveLookup();'],
  ['CloudedBorn.cs', 'GlWorldLoaded();'],
  ['GraveLookup.cs', 'return GlCreate(corpse, out u) ? u : CreateOrig(corpse, createHeartBrokenBroadcaster, forcePlayerMoveable, forCASGhost);'],
  ['GraveLookup.cs', 'GraveLookupCore.CreateAsks(s != null, s != null && s.CreatedSim != null) && GlReal(s, out u)'],
  ['GraveLookup.cs', 'return loaded == null && GlReal(s, out u) ? u : loaded;'],
  ['GraveLookup.cs', 'if (u != null) u.Init(true);'],
  ['GraveLookup.cs', 'if (its) sGlGot[sim] = u;'],
  ['GraveLookup.cs', 'NotPatchable(t, "FindGhostsGrave", a) ?? NotPatchable(t, "PrivateCreateGrave", a)'],
  ['GraveLookup.cs', 'finally { sGlBusy = false; sGlInit = 0;'],
  ['CloudedIdentityUrn.cs', 'Urnstone u = CiUrnLive(e.UrnId);'],
];
const missing = WIRING.filter(([f, text]) => !readFileSync(join(SRC, f), 'utf8').includes(text));
for (const [f, text] of missing) console.log(`FAIL wiring: ${f}: ${text}`);
// every NRaas hook class: both bodies through the shared rules
const slots = readFileSync(join(SRC, 'GraveLookup.cs'), 'utf8').split('\n').filter((l) => /^\s*public class GlNr\d+ /.test(l));
const bad = slots.filter((l) => !l.includes('return GlFind(s, FindOrig(s));') || !l.includes('return GlCreate(s, out u) ? u : NewOrig(s);'));
for (const l of bad) console.log(`FAIL wiring: ${l.trim().slice(0, 40)}`);
if (missing.length || bad.length || slots.length !== 20) process.exit(1);
console.log(`gravelookup wiring: ${WIRING.length} call sites, ${slots.length} NRaas hook classes`);
