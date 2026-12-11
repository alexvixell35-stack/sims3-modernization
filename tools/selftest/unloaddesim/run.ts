// Offline self-check of the Sim-blocked unload stub (mods/ts3fixes/src/UnloadDesimCore.cs + UnloadDesim.cs, docs/370 §42).
// Windows (.NET Framework csc).
//   node tools/selftest/unloaddesim/run.ts            rules + source shape
//   node tools/selftest/unloaddesim/run.ts --mutate   each mutation must FAIL (prints which survived)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

function run(core: string, cloud: string, tag: string): boolean {
  const c = join(out, `unloaddesim-core${tag}.cs`), k = join(out, `unloaddesim-cloud${tag}.cs`), exe = join(out, `unloaddesim-test${tag}.exe`);
  writeFileSync(c, core); writeFileSync(k, cloud);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'UnloadDesimTest.cs'), c, k], { stdio: tag ? 'ignore' : 'inherit' });
  try { execFileSync(exe, [], { stdio: tag ? 'ignore' : 'inherit' }); return true; } catch { return false; }
}

const core = readFileSync(join(SRC, 'UnloadDesimCore.cs'), 'utf8');
const cloud = readFileSync(join(SRC, 'CloudedCore.cs'), 'latin1');

// game side: pinned by text (the game DLLs are not loadable here)
const ud = readFileSync(join(SRC, 'UnloadDesim.cs'), 'utf8');
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'latin1');
const shape: [string, boolean][] = [
  ['switch gate unloaddesim + cloudedborn', /ShortcutOn\("unloaddesim"\) && ShortcutOn\("cloudedborn"\)/.test(ud)],
  ['household rule IsPlayerSim (unknown = household: null description)', /s == null \|\| s\.SimDescription == null \|\| IsPlayerSim\(s\)/.test(ud)],
  ['cancel before walk-off or fade', ud.indexOf('CancelAllInteractions()') >= 0 && ud.indexOf('CancelAllInteractions()') < ud.indexOf('Terrain.GoHere')],
  ['EA fade-and-destroy (FadeOut destroyObject)', /FadeOut\(false, true\)/.test(ud)],
  ['off-screen spot from EA', /Service\.GetPositionInRandomLot\(lot\)/.test(ud)],
  ['walkoff log line', /clouded-desim: walkoff sim=.*ms=.*result=/.test(ud)],
  ['lot log line', /clouded-desim: lot=0x.*sims=.*walkoff=.*refs=/.test(ud)],
  ['pagein-for log line', /clouded-desim: pagein-for sim=/.test(ud)],
  ['destination hooks', ['"Instantiate"', '"InstantiateOffScreen"', '"MakeSimGoHome"'].every(s => ud.includes(s))],
  ['page-in before EA body', /BeforeEnter\(lot, "instantiate"[^]{0,200}return InstOrig/.test(ud)],
  ['mark lifts with the switch', /if \(UdOn\(\)\) f\.DesimClear = CloudedCore\.kYes;/.test(born)],
  ['live scan calls UdLive', /UdLive\(lot, f, vac, r\)/.test(born)],
  ['walk-offs polled each frame', /UdTick\(\);/.test(born)],
  // §42.1 gap closures (2026-12-05)
  ['D2/D13 EA reset before the fade (DaycareSituation pattern), state kept first', /int st = UdKeepState\(s\);[^]{0,500}?s\.SetObjectToReset\(\);[^\n]*\n\s*s\.FadeOut\(false, true\);/.test(ud)],
  ['D2 bed owner released (EA RelinquishOwnership)', /b\.RelinquishOwnership\(s, s\.Household\)/.test(ud)],
  ['D13 inventory to family inventory and back', /fam\.TryToAdd\(o\)\) moved\.Add\(o\)/.test(ud) && /if \(s != null && sUdStash\.Count > 0\) UdRestore\(s\);/.test(ud)],
  ['area held until the touched Sims are gone (fade alarm)', /refs \+= "desim in flight " \+ held; return false;/.test(ud) && /if \(w\.Fade\) \{ if \(alive\) continue;/.test(ud)],
  ['D7 odd Sims keep the area (carried, carriers, role, statue, genie, imaginary)', /s\.Parent != null \|\| carriers\.ContainsKey\(s\) \|\| d\.AssignedRole != null \|\| d\.IsGenie \|\| d\.IsImaginaryFriend/.test(ud) && /player = UdPlayer\(s\) \|\| \(\(onLot \|\| heading\) && UdOdd\(s, carriers\)\)/.test(ud)],
  ['D7 babies and toddlers fade (no Go Here)', /if \(small \|\| TownieUnseen\(s, null\)\) \{ w\.Fade = true; UdFade\(s\);/.test(ud)],
  ['D4 base Instantiate(Vector3, ResourceKey, bool, bool) hooked, page-in by point', /typeof\(Vector3\), typeof\(ResourceKey\), typeof\(bool\), typeof\(bool\) \}, typeof\(UdDescHook\), "PosHook", "PosOrig"/.test(ud) && /BeforeEnter\(LotManager\.GetLotAtPoint\(position\)/.test(ud)],
  ['heading includes a target that is the lot itself', /t == lot \|\| t\.LotCurrent == lot/.test(ud)],
];
let bad = 0;
for (const [n, ok] of shape) if (!ok) { console.log(`FAIL source shape: ${n}`); bad++; }

if (process.argv.includes('--mutate')) {
  const muts: [string, string, string, 'core' | 'cloud'][] = [
    ['household kept', 'if (player || !scopeKnown) return kKeep;', 'if (player) return kKeep;', 'core'],
    ['unknown scope = household', 'if (player || !scopeKnown) return kKeep;', 'if (!scopeKnown && player) return kKeep;', 'core'],
    ['seen walks off (no wait/destroy in view)', 'return seen ? kWalkOff : kDestroy;', 'return kDestroy;', 'core'],
    ['destination page-in', 'if (heading && clouded) return kPageIn;', '', 'core'],
    ['ceiling', 'if (walkFailed || elapsedMs >= kCeilingMs) return kDoneFade;', 'if (walkFailed) return kDoneFade;', 'core'],
    ['page-in holds lot', 'if (a == kKeep || a == kPageIn) return false;', 'if (a == kKeep) return false;', 'core'],
    ['lift gated by DesimClear', 'if (f.DesimClear == kYes && UnloadDesimCore.Lifts(rule[i])) continue;   // docs', 'if (UnloadDesimCore.Lifts(rule[i])) continue;   // docs', 'cloud'],
  ];
  let survived = 0;
  muts.forEach(([n, a, b, where], i) => {
    const c2 = where === 'core' ? core.replace(a, b) : core, k2 = where === 'cloud' ? cloud.replace(a, b) : cloud;
    if (c2 === core && k2 === cloud) { console.log(`FAIL mutation anchor missing: ${n}`); survived++; return; }
    const ok = run(c2, k2, `-m${i}`);
    console.log(`${ok ? 'SURVIVED' : 'killed'} mutation: ${n}`);
    if (ok) survived++;
  });
  process.exit(survived ? 1 : 0);
}

if (!run(core, cloud, '') || bad) process.exit(1);
console.log(`unloaddesim source shape ok (${shape.length} checks)`);
