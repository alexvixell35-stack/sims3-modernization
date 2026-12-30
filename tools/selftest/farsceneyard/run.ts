// Offline self-check of the game-independent rules of farsceneyard (mods/ts3fixes/src/FarSceneYardCore.cs; F12 home-lot scenes of
// the far-Sim liveness design 2026-12-18) plus source pins of the game side. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/farsceneyard/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import assert from 'node:assert/strict';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsceneyard-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FarSceneYardTest.cs'), src('FarSceneYardCore.cs'), src('FarSceneCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// game side, pinned by text
const y = readFileSync(src('FarSceneYard.cs'), 'utf8').replace(/\s+/g, ' ');
const fx = readFileSync(src('Fixes.cs'), 'utf8'), ins = readFileSync(src('Instantiator.cs'), 'utf8');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
assert.ok(y.includes('static bool YrdOn() { return ShortcutOn("farsceneyard") && ScnOn(); }'), 'farsceneyard needs farscene (and so farview and the live far driver)');
assert.ok(fx.includes('case "farsceneyard": return Instantiator.kFarSceneYard;') && /public static bool kFarSceneYard = true;/.test(ins), 'farsceneyard is ON in code');
assert.ok(bf.includes('<kFarSceneYard value="True" />'), 'the bool tunable is in TUNING_XML');
// homes: residential, never out (nothing asked, nothing paged in), never the active household's, residents only
assert.ok(y.includes('if (l == null || !l.IsResidentialLot || l.IsWorldLot || CbOut(l)) continue;'), 'homes in view: residential, not out');
assert.ok(y.includes('act != null && (l == act.LotHome || h == act)'), 'never the active household\'s home');
assert.ok(!/\bCbPageIn\(|\bSpiWantLot\(|\bUdReinstateLater\(|\bDrOne\(|\bFt4Wake\(/.test(y), 'no page-in, the return list and FS-16 are read only');
assert.ok(y.includes('if (d == null || DsHome(d) != lot) continue;') && y.includes('|| d == null || DsHome(d) != lot) continue;'), 'residents only (both lists)');
assert.ok(y.includes('YC.Resident(DsHome(d) == lot, d.CreatedSim != null, IsPlayerDesc(d), Ft4AgeOk(d), FsgOdd(d) || FsgRole(d), taken)'), 'pick: scope, age, no role or service');
// one make site, hidden in the same step, scope after the make, F2's budget, F2's path afterwards
assert.equal(y.split('EcMake(').length - 1, 1, 'one make site');
assert.ok(y.indexOf('s.SetOpacity(0f, 0f); // the same step as the build') > y.indexOf('Sim s = EcMake(d, true, spot);'), 'hidden in the same step as the build');
assert.ok(y.includes('if (IsPlayerSim(s)) { sYrd.K[YC.Player]++; return; }'), 'household scope after the make is never hidden');
assert.ok(y.includes('if (!sLg.BudgetOk(sLgFrame))') && y.includes('sLg.Spent(sLgFrame);') && y.includes('sScn.Cast(us);'), 'the floor\'s build budget and farscene\'s gap');
assert.ok(y.includes('ScnHhCm(pos)') && y.includes('if (!FarSceneCore.Rule2(inView, true)) continue;'), 'the move asks the 3 m household rule and go-live rule 2');
assert.ok(!/InteractionQueue\.Add|PushSimToLot|FsvPush|LaPush|\.PushInteraction/.test(y), 'nothing is pushed (go-live rule 3)');
assert.ok(y.includes('if (!gone && IsPlayerSim(s)) { sYrdL.RemoveAt(i); s.SetOpacity(1f, 0f);'), 'a handed Sim that turns household scope is shown at once');
// hooks into lanes 1 and 2 (the only edits there)
const fv = readFileSync(src('FarView.cs'), 'utf8').replace(/\s+/g, ' '), sc = readFileSync(src('FarScene.cs'), 'utf8').replace(/\s+/g, ' ');
assert.ok(fv.includes('ScnFrame(sampled); YrdFrame(sampled);') && fv.includes('ScnFrame(false); YrdFrame(false);'), 'farview runs the yard after farscene');
assert.ok(sc.includes('List<LivenessCore.Cand> c = new List<LivenessCore.Cand>(); YrdVisitors(lot, c);'), 'visitors back to their lot first (F12 bullet 2)');
assert.ok(/static void ScnSaveFlush\(\) \{ ResetException reset = null;[^\n]*?try \{ YrdFlushHanded\("save"\); \} catch \(ResetException e\) \{ reset = e; \} if \(sScnL\.Count != 0\)/.test(sc), 'handed Sims are flushed with the scene flush; its reset waits for the scene records');
assert.ok(/catch \(ResetException e\) \{ reset = e; ScnShow\(s\); \}[\s\S]{0,200}?if \(reset != null\) throw reset;/.test(readFileSync(new URL('../../../mods/ts3fixes/src/FarSceneYard.cs', import.meta.url), 'utf8')), 'yard flush: every handed Sim first, then the reset');
const ds = readFileSync(src('DisposeSpread.cs'), 'utf8');
assert.ok(!ds.includes('Yrd'), 'the save hook body stays as it is');
console.log('farsceneyard: source pins ok');
