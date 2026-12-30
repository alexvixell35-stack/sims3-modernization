// Offline self-check of the game-independent rules of farscenelease (F4) and farscenegroup (F5)
// (mods/ts3fixes/src/FarLeaseCore.cs, docs/handoff/farsim-liveness-design-1218.md). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/farlease/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import assert from 'node:assert/strict';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farlease-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FarLeaseTest.cs'), src('FarLeaseCore.cs'), src('FarSceneCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// game side, pinned by text: switches on by default, the frame is called, the hook points, scope checked before every
// lease, take and member build, one build site, nothing pushed
const one = (f: string) => readFileSync(src(f), 'utf8').replace(/\/\/.*$/gm, '').replace(/\s+/g, ' ');   // code only, comments cut
const fl = one('FarLease.cs'), fg = one('FarGroup.cs'), sc = one('FarScene.cs');
const ins = readFileSync(src('Instantiator.cs'), 'utf8'), fx = readFileSync(src('Fixes.cs'), 'utf8');
assert.ok(/public static bool kFarSceneLease = true;/.test(ins) && /public static bool kFarSceneGroup = true;/.test(ins), 'both switches default ON');
assert.ok(fx.includes('case "farscenelease": return Instantiator.kFarSceneLease;') && fx.includes('case "farscenegroup": return Instantiator.kFarSceneGroup;'), 'switch map');
assert.ok(/FwkFrame\(now\); FlsFrame\(now\);/.test(one('Liveness.cs')), 'LgFrame calls the lease frame after the walk frame');
assert.ok(fl.includes('ShortcutOn("farscenelease")') && fg.includes('ShortcutOn("farscenegroup") && ScnOn()'), 'switch names; groups need farscene');
assert.ok(sc.includes('sScnL.RemoveAt(i); FlsLease(s, r.D, r.L, false);'), 'F2 hands a faded Sim to the lease');
assert.ok(sc.includes('!sScn.MayCast(us, sScnL.Count) || !FlsRoom()'), 'cap counts leases');
assert.ok(sc.includes('ScnLog("cast", r); FsgLead(r, us);'), 'a cast asks for its group');
assert.ok(sc.includes('SimDescription back = FlsBack(lot); if (back != null) return back;'), 'pick rule 2 first');
assert.ok(sc.includes('if (!Ft4AgeOk(d)) return FsgTakeAway(s, d);'), 'young and elder members go back through the desim claim');
assert.ok(one('FarWalk.cs').includes('if (ok) FlsLease(s, d, lot, true);'), 'walkers are leased');
assert.ok(one('FarSimLive.cs').includes('FlsClicked(s);'), 'a click drops the lease');
assert.ok(fl.includes('int hh = ScnHoldCm(s);') && sc.includes('static int ScnHoldCm(Sim s) { return UhHoldStays(s) ? ScnHhCm(s.Position) : 0; }'), 'the lease clock reads F4\'s hold through the helper F2 shares');
assert.ok(fl.includes('player = !gone && IsPlayerSim(s)') && fl.includes('s.HasBeenDestroyed || IsPlayerSim(s)) return;'), 'scope at the check and the lease');
assert.equal(fg.split('EcMake(').length - 1, 1, 'one build site');
assert.ok(/Sim s = EcMake\(d, true, spot\); .{0,200}if \(IsPlayerSim\(s\)\) \{ sFsg\.K\[FarGroupCore\.Player\]\+\+; return; \}/.test(fg), 'IsPlayerSim right after the build, before any hide');
assert.ok(fg.indexOf('IsPlayerSim(s)) { sFsg.K[FarGroupCore.Player]++; return; }') < fg.indexOf('s.SetOpacity(0f, 0f);'), 'scope before the hide');
assert.ok(!/FsvPush\(|SaveHook|\.Save\(/.test(fl + fg), 'nothing pushed, nothing saved');
console.log('farlease: source pins ok');
