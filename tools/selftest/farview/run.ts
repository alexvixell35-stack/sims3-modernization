// Offline self-check of the game-independent rules of farview / farscene (mods/ts3fixes/src/FarViewCore.cs, FarSceneCore.cs;
// F1 and F2 of the far-Sim liveness design 2026-12-18). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/farview/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import assert from 'node:assert/strict';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farview-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, '/define:SCENE',
  join(import.meta.dirname, 'FarViewTest.cs'), join(import.meta.dirname, 'Rule2Test.cs'), join(import.meta.dirname, 'TakeTest.cs'), src('FarViewCore.cs'), src('FarSceneCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// game side, pinned by text: reads only, the frustum query is ts3native's code 41, household Sims are never counted
const fv = readFileSync(src('FarView.cs'), 'utf8').replace(/\s+/g, ' ');
assert.ok(fv.includes('static bool VwOn() { return ShortcutOn("farview") && sFs != null; }'), 'switch');
assert.ok(fv.includes('kVwInView = 41') && fv.includes('UfCamAsk(5, c.z) && UfCamAsk(kVwInView, r)'), 'in view = ts3native code 41 after the centre');
assert.ok(fv.includes('if (s == null || s.HasBeenDestroyed || IsPlayerSim(s)'), 'household, selected, unknown scope never counted as NPCs');
assert.ok(fv.includes('if (l == null || !l.IsCommunityLot || l.IsWorldLot || CbOut(l)) continue;'), 'only loaded community lots');
assert.ok(!/SetPosition|SetOpacity|Instantiate|EcMake|PushSimToLot|FsvPush/.test(fv), 'farview reads only');
const fx = readFileSync(src('Fixes.cs'), 'utf8'), ins = readFileSync(src('Instantiator.cs'), 'utf8');
assert.ok(fx.includes('case "farview": return Instantiator.kFarView;') && /public static bool kFarView = true;/.test(ins), 'farview is ON in code');
const sh = readFileSync(src('FarSimShadow.cs'), 'utf8');
assert.ok(sh.indexOf('VwFrame(now);') > sh.indexOf('Ft4Frame(now);') && sh.indexOf('VwFrame(now);') < sh.indexOf('LgFrame(now);'), 'the view is read before the floor runs');
const nat = readFileSync(join(ROOT, 'native', 'ts3native', 'unseenfb.cpp'), 'utf8').replace(/\s+/g, ' ');
assert.ok(nat.includes('if (code == 41) {') && nat.includes('return UfSphereInView(g_ufQ);'), 'ts3native answers code 41 with the frustum alone');
// farscene (F2): household scope at every step, one make site, nothing pushed, the save flush, the switch
const sc = readFileSync(src('FarScene.cs'), 'utf8').replace(/^\s*\/\/ mutant: .*$/gm, '').replace(/\s+/g, ' ');   // marker lines never satisfy a pin
assert.ok(sc.includes('static bool ScnOn() { return ShortcutOn("farscene") && VwOn() && FsoLive(); }'), 'farscene needs farview and the live far driver');
assert.ok(fx.includes('case "farscene": return Instantiator.kFarScene;') && /public static bool kFarScene = true;/.test(ins), 'farscene is ON in code');
assert.equal(sc.split('EcMake(').length - 1, 1, 'one make site');
assert.ok(sc.includes('Sim s = EcMake(d, true, spot);') && sc.indexOf('s.SetOpacity(0f, 0f); // the same step as the build') > sc.indexOf('Sim s = EcMake(d, true, spot);'), 'hidden in the same step as the build');
assert.ok(sc.includes('if (!EcSpot(sScnAt, out spot) || !UfPosUnseen(spot, kUfSimRadiusM))'), 'built at a hidden spot');
assert.ok(sc.includes('!IsPlayerDesc(d) && Ft4AgeOk(d) && !FsgOdd(d) && !FsgRole(d)'), 'pick: scope, age, no odd state, role or service');
assert.ok(sc.includes('if (IsPlayerSim(s)) { sScnL.RemoveAt(i); s.SetOpacity(1f, 0f);'), 'a Sim that turns household scope is shown at once');
assert.ok(sc.includes('|| IsPlayerSim(s) || IsPlayerDesc(d)) return false;'), 'the take refuses household scope');
assert.ok(sc.includes('ScnHhCm(pos)') && sc.includes('if (!FarSceneCore.Rule2(inView, true)) continue;'), 'the move asks the 3 m household rule and go-live rule 2');
assert.ok(!/InteractionQueue\.Add|PushSimToLot|FsvPush|LaPush|\.PushInteraction/.test(sc), 'nothing is pushed (go-live rule 3)');
assert.ok(sc.includes('if (!sLg.BudgetOk(sLgFrame))') && sc.includes('sLg.Spent(sLgFrame);'), 'the docs/325 build budget is the floor\'s');
// facts 1 and 2 (PR #3 Reads 1 and 2): the fade test's signals, the social flag read safely, held outfits re-set only for Sims we hold
assert.ok(sc.includes('FarSceneCore.OnTarget(true, trans, routing, ScnApproachDone(ii), ii.StandardEntryCalled, ii.StandardExitCalled, settled)'), 'fade test: Read 1 signals in order');
assert.ok(sc.includes('t.GetField("mbApproachRoute", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly)') && sc.includes('sScnApproachMissing = true; return false;'), 'approach flag by reflection, cached, missing = not yet');
assert.ok(sc.includes('if (a is Sims3.Gameplay.Socializing.SocialInteractionB) a = ii.LinkedInteractionInstance as Sims3.Gameplay.Socializing.SocialInteraction;'), 'B side reads its A side');
assert.ok(/if \(r != null && sOdPending\.Count != 0 && sOdPending\.ContainsKey\(id\)\) \{ r\.Key = CASUtils\.GetOutfitInGameObject\(s\.ObjectId\);[^}]*if \(OdPrebuild\(id\)\)/.test(sc), 'a held outfit is re-set only for a held scene Sim');
assert.equal(sc.split('OdPrebuild(').length - 1, 1, 'one re-set site');
assert.ok(sc.includes('return FarSceneCore.OutfitLoaded(s.IsOutfitPending(), held, landed);'), 'outfit: spin swap, hold, landed');
assert.ok(sc.indexOf('if (CameraController.IsMapViewModeEnabled()) {') < sc.indexOf('s.SetOpacity(0f, 0f); ScnLowLod(s);'), 'map view gives a hidden Sim up (its tag ignores opacity)');
assert.ok(sc.includes('ScnLowLod(s); s.SetOpacityTransition(0f, 1f, 1f);'), 'EA\'s low-detail flag cleared before the fade');
// PR #3 question 6 (Rodney 2026-12-18): the give-up uses F4's hold, with its maximum; map view and household scope are not held
assert.ok(sc.includes('static int ScnHoldCm(Sim s) { return UhHoldStays(s) ? ScnHhCm(s.Position) : 0; }'), 'F4\'s hold value: the wake distance, then the 80 m household rule');
assert.ok(sc.includes('int h = FarSceneCore.Hold(ScnHoldCm(r.S), r.HoldUs < 0 ? 0 : us - r.HoldUs);') && sc.includes('sScn.K[FarSceneCore.Held]++;'), 'the give-up asks the hold, with its maximum, and counts it');
assert.ok(sc.includes('if (st == FarSceneCore.GiveUp) { if (ScnHeld(r, us)) return;'), 'only the no-activity give-up is held');
assert.ok(sc.indexOf('if (IsPlayerSim(s)) { sScnL.RemoveAt(i);') < sc.indexOf('if (ScnHeld(r, us)) return;') && sc.indexOf('IsMapViewModeEnabled()) { sScnL.RemoveAt(i);') < sc.indexOf('if (ScnHeld(r, us)) return;'), 'household scope and the map view come first, never held');
assert.ok(!/ScnHeld\(/.test(sc.slice(sc.indexOf('static void ScnSaveFlush()'))), 'the save flush is never held');
// PR #3 7949041439 item 1 (2026-12-22): the take far runs its steps through FarSceneCore.Take (record right after the destroy,
// repair on a throw: kept = undone, gone = held or claimed); scope checks stay first; the repair counters are not mirrored
const tk = sc.slice(sc.indexOf('static bool ScnTake(ScnRec r)'), sc.indexOf('static void ScnSaveFlush()'));
const tkScope = tk.indexOf('d.CreatedSim != s || IsPlayerSim(s) || IsPlayerDesc(d)) return false;');
assert.ok(tkScope >= 0 && tkScope < tk.indexOf('sScn.Take('), 'take: household, selected and unknown scope refused before any step');
assert.ok(/int k = sScn\.Take\( delegate \{ Sims3\.Gameplay\.Objects\.Vehicles\.Vehicle car = s\.GetReservedVehicle\(\);.*UdKeepState\(s\); if \(sFpCore != null && Fp\.Parked\(id\)\) \{ Fp\.Drop\(id, FpOpsFor\(s\)\); sFpSims\.Remove\(id\); \}[^}]*FchAtTake\(d\); FbpAtTake\(d\);[^}]*\}, delegate \{ s\.Destroy\(\); \}, delegate \{ sFt4Desc\[id\] = d; sFt4Pos\[id\] = r\.Spot; sUhNoPh\[id\] = true; sFt4\.Held\(id, SimClock\.CurrentTicks\); \}, delegate \{ sFsSims\.Remove\(id\); FsOffHhLot\(id\); sFs\.Gone\(id\); Ft4Counters\(\); \}, delegate \{ return s\.HasBeenDestroyed \|\| d\.CreatedSim != s \|\| DsDoomed\(d\); \}, delegate \{ ScnUndo\(s, d, id\); \}, delegate \{ ScnClaim\(d, r\.Spot\); \}, delegate\(Exception e\) \{ return e is ResetException; \}\);/.test(tk), 'take: give, destroy, record, model; gone, undo, claim, reset rethrown');
assert.ok(sc.includes('DsClaim(d, null); DsRec c = sDs[d.SimDescriptionId]; c.Lost = true; c.HasAt = true; c.At = at;'), 'a claimed Sim with no home is still rebuilt at save');
// a returning leased Sim (FlsBack) is checked by EcMay, which holds every FsgOdd / FsgRole term
const ecm = readFileSync(src('EventCrowd.cs'), 'utf8');
for (const t of ['!d.IsValidDescription', 'd.IsDead', 'd.IsGhost', 'd.IsPregnant', 'd.IsGenie', 'd.IsImaginaryFriend', 'd.AssignedRole != null', 'd.HasActiveRole', 'd.CreatedByService != null'])
  assert.ok(ecm.slice(ecm.indexOf('static bool EcMay('), ecm.indexOf('HomePagesIn(', ecm.indexOf('static bool EcMay('))).includes(t), 'EcMay: ' + t);
assert.ok(readFileSync(src('FarLease.cs'), 'utf8').includes('|| !EcMay(d)) continue;'), 'FlsBack asks EcMay');
assert.ok(tk.includes('return k != FarSceneCore.TkUndone;'), 'take: only an undone take counts as refused (a gone Sim is never shown or kept)');
assert.ok(!/s\.Destroy\(\)/.test(tk.replace('delegate { s.Destroy(); }', '')), 'take: one destroy, inside the core');
assert.ok(sc.includes('KMirror(sScn.K, kScnSlots, FarSceneCore.kSlots);'), 'mirror: the 22 reserved slots only (119153+ is farwalk\'s)');
const ds = readFileSync(src('DisposeSpread.cs'), 'utf8'), fp = readFileSync(src('FarSimPark.cs'), 'utf8');
assert.ok(!ds.includes('ScnSaveFlush'), 'the save hook body stays as it is (a Sim asleep in it restarts on load)');
assert.ok(/static void FpSaveFlush\(\) \{ try \{ ScnSaveFlush\(\); \} catch \(Exception\) \{ \}[^\n]*Ft4Flush\(true\);/.test(fp), 'the scene flush runs first in FpSaveFlush, before FS-16 and before EA writes');
assert.ok(ds.indexOf('FpSaveFlush();') > 0 && ds.indexOf('FpSaveFlush();') < ds.indexOf('saved = SaveOrig(synchronous'), 'FpSaveFlush runs before EA writes');
// rule-review fixes 2026-12-23 (docs/handoff/farsimlive duet): text pins, game side
const code = (n: string) => readFileSync(src(n), 'utf8').replace(/^\s*\/\/ mutant: .*$/gm, '').replace(/(^|\s)\/\/.*$/gm, '$1').replace(/\s+/g, ' ');
const sim = code('FarScene.cs'), gr = code('FarGroup.cs'), yd = code('FarSceneYard.cs'), lv = code('FarSimLive.cs'), sw = code('FarSimShadow.cs');
assert.ok(lv.includes('static void FslTravel() { try { ScnTravelShow(); } catch (Exception) { } try { ScnSaveFlush(); } catch (Exception) { } try { FsbSaveFlush(); } catch (Exception) { } if (sFpCore == null || Fp.Count == 0) return;'), 'travel: scene and bus flush before the early return');
assert.ok(sim.includes('static bool ScnMayTake(Sim s, SimDescription d) { if (UhTaken(s)) return false; foreach (UdWalk w in sUdWalks) if (w.S == s) return false; return LgTakeExcl(s, d) == FM.XNone && !DhKeeps(s); }'), 'take rules: unload take, walk, exclusion, situation');
assert.ok(sim.includes('if (sFt4.Has(id)) return false; if (!Ft4On() || !ScnMayTake(s, d) || !FbpCareerOk(d, true)) return false;'), 'take: farsimt4, take rules, career before any step');
assert.ok(sim.includes('sFchTaken.Remove(id); sFbpTaken.Remove(id);'), 'undo: the take marks go');
assert.ok(gr.includes('|| UdPlayer(s) || !ScnMayTake(s, d)) return false;'), 'group take away: the same rules');
assert.ok(gr.includes('catch (ResetException) { throw; } catch (Exception x) { UdUndo(s, "farscenegroup take threw '), 'group take away: a throw is undone');
assert.ok(sim.includes('static void ScnShow(Sim s) { try { if (s != null && !s.HasBeenDestroyed) s.SetOpacity(1f, 0f); } catch (Exception) { } }'), 'show: never throws, skips a destroyed Sim');
for (const [n, c] of [['cast', sim], ['member', gr], ['yard', yd]] as const)
  assert.ok(/bool kept = false; (ScnRec r; )?try \{ s\.SetOpacity\(0f, 0f\);.*?ScnGiveUp\([^;]*\); kept = true; return; \} sScnL\.Add\([rm]\); kept = true; \} finally \{ if \(!kept\) ScnShow\(s\); \}/.test(c), n + ': a throw from the hide to the list shows the Sim');
assert.ok(sim.includes('done = true; ScnLog("kept why=" + why, r); } finally { if (!done) ScnShow(r.S); }') && sim.includes('if (ScnTake(r)) { done = true;'), 'give up: a throw shows the Sim, a taken one is left fading');
assert.ok(sim.includes('catch (ResetException e) { reset = e; ScnShow(r.S); } catch (Exception) { sScn.K[FarSceneCore.Errors]++; ScnShow(r.S); }'), 'save flush: a throw shows the Sim');
assert.ok(sim.indexOf('if (reset != null) throw reset;') > sim.indexOf('sScnL.Clear(); ScnLog(sScn.Line("flush", 0));'), 'save flush: a reset is thrown after every record');
assert.ok(gr.includes('return !d.IsValidDescription || d.IsDead || d.IsGhost || d.IsPregnant || d.IsGenie || d.IsImaginaryFriend; }') && gr.includes('return d.AssignedRole != null || d.HasActiveRole || d.CreatedByService != null; }'), 'odd states and roles');
assert.ok(gr.includes('bool odd = FsgOdd(d);') && gr.includes('d.IsEP11Bot, FsgRole(d),') && yd.includes('Ft4AgeOk(d), FsgOdd(d) || FsgRole(d), taken);'), 'group and yard ask them');
assert.ok(sw.includes('if (sFs != null && !GameStates.IsGameShuttingDown && !GameStates.IsWorldShuttingDown) try { ScnSaveFlush(); } catch (Exception) { } if (sFs != null && !GameStates.IsGameShuttingDown && !GameStates.IsWorldShuttingDown) try { FsbSaveFlush(); } catch (Exception) { } if (sFs != null) { sFs.Reset();'), 'switch off: scene flush while sFs is set, not on a quit');
// no take without the save hook; the barrier flushes scene and bus before it makes the taken Sims again
assert.ok(sim.includes('static bool ScnTake(ScnRec r) { Sim s = r.S; SimDescription d = r.D; if (!sCbSaveHooked) return false;'), 'take: refused without the save hook, group take away too');
assert.ok(code('FarTake.cs').includes('sFs.StoodDown ? 12 : !sCbSaveHooked ? 13 : 0;') && code('FarTake.cs').includes('"stood down", "save hook" };'), 'unload takes and load holds: gate closed without the save hook');
assert.ok(code('CloudedSaveBarrier.cs').includes('try { ScnSaveFlush(); } catch (Exception) { } try { FsbSaveFlush(); } catch (Exception) { } try { FpSaveFlush(); } catch (Exception) { } try { sDsInSave = true; noSim = DsBeforeSave(travel, kind); }'), 'direct save: both flushes right before DsBeforeSave');
assert.ok(code('FarLease.cs').includes('if (kFsgSlots >= 0 && FsgOn()) KMirror('), 'group counters mirrored only while on');
console.log('farview: source pins ok');
