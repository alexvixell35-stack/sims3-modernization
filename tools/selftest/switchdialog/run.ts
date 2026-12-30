// Offline self-check: the autopilot's "Switch anyway?" rule matches ts3fixes' question and auto_dialog keeps its expect guard.
//   node tools/selftest/switchdialog/run.ts
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const read = (p: string): string => readFileSync(join(ROOT, p), 'utf8');
const agent = read('mods/ts3agent/src/plugin/Handlers/HarnessHandlers.cs');
const question = /Question\(string name\)\s*\{\s*return name \+ "([^"]+)";/.exec(read('mods/ts3fixes/src/CloudedPlayPickCore.cs'))![1].toLowerCase();

const rule = /new\[\] \{ new\[\] \{ "(could not be loaded[^"]*)" \}, new\[\] \{ "no" \} \}/.exec(agent);
assert.ok(rule, 'kDialogRules row missing or its button is not only "no"');
assert.ok(question.includes(rule[1]), 'rule text is not in CloudedPlayPickCore.Question');
assert.ok(question.includes('switch anyway?'));
const guard = agent.indexOf('dialog is not the expected one, nothing clicked');
assert.ok(guard > 0 && guard < agent.indexOf('AnswerLifetimeWish(modal, r)) return r'), 'expect guard must run before every answer path');
// the only dialog of the family switch is the question
assert.ok(!/SimpleMessageDialog|Switch not made/.test(read('mods/ts3fixes/src/CloudedFamilySwitch.cs')), 'second dialog');
// a caller that cannot sleep: queued as a task on EA's own method, before EA's switch, and never re-queued from a task
const fsw = read('mods/ts3fixes/src/CloudedFamilySwitch.cs').replace(/\r\n/g, '\n').replace(/^\s*\/\/ mutant:.*$/gm, '');   // a marker quotes the code
assert.ok(fsw.includes('if (canSleep) sFsDeferred = false;') && fsw.includes('GetMethod("SwitchToClick"') && fsw.includes('new Sims3.Gameplay.OneShotFunctionTask(click)'));
const hook = fsw.indexOf('FsDefer((object)this))) return;');
assert.ok(hook > 0 && hook < fsw.indexOf('try { ClickOrig();'), 'deferred click must return before EA\'s switch');
// EA can yield between our check and ActivateSim: a destroyed or fading Sim is no body, and ActivateSim checks again (our switches only)
const body = (t: string): string[] => [
  t.includes('EaCanBe(DsHasSim(d) && !DsFades(d), d.IsNeverSelectable)') ? '' : 'a fading Sim counts as a body',
  t.includes('if (s == null || !DsHasSim(d) || DsFades(d)) continue;') ? '' : 'a placed body that is gone counts',
  /static bool FsBodyThere\(Lot lot\)\s*\{\s*if \(!FsSettle\(lot\)\) return true;/.test(t) ? '' : 'fades not ended before the body check',
  /kFsDisposeMs\) && FsDying\(lot\)[\s\S]{0,120}CheckYieldingContext\(false\)\) return false;\s*SaveSleep\(0\);/.test(t) ? '' : 'Dispose wait has no ceiling',
  t.includes('sFsGoing != 0 && household.HouseholdId == sFsGoing') && t.includes('return ActOrig(household, lot);') ? '' : 'other ActivateSim callers are not EA\'s, or EA\'s code is skipped',
  /FsBeforeActivate\(household\);\s*Sim old = FsKeepOld\(household\);\s*if \(old != null\) return old;\s*\}\s*return ActOrig/.test(t) ? '' : 'EA gets a family with no body to select',
  t.includes('if (home == null || FsHasBody(home, true)) return null;') && t.includes('old == null || old.HasBeenDestroyed || old.LotHome == null) return null;') && /LotManager\.UnlockActiveLot\(\);\s*return old;/.test(t) ? '' : 'old family kept wrongly, or the new lot stays locked',
  t.includes('"ActivateSim", new Type[] { typeof(Household), typeof(Lot) }') && t.includes('sFsGoing = household;') ? '' : 'ActivateSim not hooked for the Edit Town switch',
  t.includes('if (!done) FsNotSwitching();') && t.includes('IsSwitchingHouseholds = false') ? '' : 'IsSwitchingHouseholds stays set after a throw',
  /const int kFsDisposeTicks = 10;/.test(t) && /const int kFsDisposeMs = 2000;/.test(t) && /for \(int k = 0; \(k < kFsDisposeTicks \|\| unchecked\(System\.Environment\.TickCount - t0\) < kFsDisposeMs\) && FsDying\(lot\); k\+\+\)/.test(t) ? '' : 'the Dispose wait is not 10 ticks and then up to 5 s',
  /static bool FsDying\(Lot lot\)\s*\{\s*foreach \(SimDescription d in lot\.Household\.CurrentMembers\.SimDescriptionList\)\s*if \(DsDoomed\(d\)\) return true;\s*return false;/.test(t) ? '' : 'a dying Sim does not hold the wait',
  /if \(!DsFades\(d\)\) continue;\s*Sim s = d\.CreatedSim;\s*s\.Destroy\(\);\s*AlarmManager\.Global\.OnDispose\(s\);/.test(t) ? '' : 'the fade is not ended, or a Sim that does not fade is destroyed',
  /if \(DsDoomed\(d\)\)\s*\{\s*DsDropBody\(d\);[\s\S]{0,160}FsNotice\(CloudedPlayPickCore\.Dropped\(FsName\(lot\)\)\);/.test(t) ? '' : 'a body EA never disposed is not dropped and told',
  t.includes('catch (Exception x) { ShortcutLog("cloudedborn: family switch fade threw "') ? '' : 'a throw while a fade is ended stops the switch',
  /Lot home = household\.LotHome;[^\n]*\n\s*if \(home != null\) FsBodyThere\(home\);/.test(t) && t.includes('catch (Exception x) { ShortcutLog("cloudedborn: family switch body before activate threw "') ? '' : 'the check before ActivateSim is not the members\' home, or throws into EA',
  /sFsGoing = 0;\s*FsBeforeActivate\(household\);/.test(t) && /finally\s*\{\s*sFsHousehold = 0;\s*sFsGoing = 0;/.test(t) ? '' : 'the going mark is not cleared once used, or after the click',
  t.includes('d.IsNeverSelectable) && (baby || !d.Baby)) return true;') && t.includes('if (FsHasBody(lot, false) || FsPlaceOne(lot, false) || FsHasBody(lot, true) || FsPlaceOne(lot, true)) return true;') ? '' : 'a baby counts before the last resort',
  t.includes('!d.IsValidDescription || (d.IsDead && !d.IsPlayableGhost)') ? '' : 'a dead member is placed, or a playable ghost is not',
  t.includes('l.IsCommunityLot && !HlBorn(l.LotId)) spots.Add(l.EntryPoint());') ? '' : 'a community lot that is out is a spot',
  /s\.AttemptToPutInSafeLocation\(false\);\s*if \(lastResort\) FsNotice\(CloudedPlayPickCore\.LastResortPlaced\(FsName\(lot\)\)\);/.test(t) ? '' : 'a placed Sim is not moved to a safe spot, or the last resort is not told',
  /if \(after != CloudedPlayPickCore\.kGo \|\| !HlBorn\(lot\)\) return;\s*if \(!sFsAccepted\.Contains\(lot\)\) sFsAccepted\.Add\(lot\);\s*SgMarkBad\(lot, true\);/.test(t) ? '' : 'an accepted empty lot is not noted and marked bad, or a stay is',
].filter(Boolean);
assert.deepEqual(body(fsw), []);
for (const [from, to] of [
  ['DsHasSim(d) && !DsFades(d), d.Is', 'd.CreatedSim != null, d.Is'],                 // mutant: EA's test, as before
  ['if (s == null || !DsHasSim(d) || DsFades(d)) continue;', 'if (s == null) continue;'], // mutant: any returned Sim
  ['DsDropBody(d);\n', '\n'],                                                      // mutant: no drop after the ceiling
  ['if (!FsSettle(lot)) return true;', ''],                                              // mutant: no fade end
  [' || unchecked(System.Environment.TickCount - t0) < kFsDisposeMs', ''], // mutant: ticks only, a slow frame drops early
  ['const int kFsDisposeMs = 2000;', 'const int kFsDisposeMs = int.MaxValue;'], // mutant: unbounded wait
  ['k < kFsDisposeTicks || ', ''],                                                       // mutant: unbounded wait
  ['sFsGoing != 0 && household.HouseholdId == sFsGoing', 'true'],                       // mutant: every caller
  ['sFsGoing = household;', ''],                                                        // mutant: hook never armed
  ['if (!done) FsNotSwitching();', ''],                                                  // mutant: flag left set
  ['const int kFsDisposeTicks = 10;', 'const int kFsDisposeTicks = 1000;'], // mutant: limit 10 ticks -> 1000
  ['const int kFsDisposeTicks = 10;', 'const int kFsDisposeTicks = 1;'], // mutant: limit 10 ticks -> 1
  ['const int kFsDisposeTicks = 10;', 'const int kFsDisposeTicks = 0;'], // mutant: limit 10 ticks -> 0
  ['FsDying(lot); k++)', 'FsDying(lot); )'], // mutant: the count does not go up
  ['if (DsDoomed(d)) return true;', 'if (DsDoomed(d)) return false;'], // mutant: a dying Sim does not hold
  ['                    s.Destroy();\n', '\n'], // mutant: no destroy of the fading Sim
  ['AlarmManager.Global.OnDispose(s);', ''], // mutant: the fade alarm stays
  ['if (!DsFades(d)) continue;', ''], // mutant: every Sim is destroyed, fading or not
  ['sFsGoing = 0;\n                    FsBeforeActivate', 'FsBeforeActivate'], // mutant: ActivateSim: the body is checked at every call
  ['catch (Exception x) { ShortcutLog("cloudedborn: family switch fade threw " + x.GetType().Name); }', 'finally { }'], // mutant: a fade throw stops the switch
  ['catch (Exception x) { ShortcutLog("cloudedborn: family switch body before activate threw " + x.GetType().Name); }', 'finally { }'], // mutant: ActivateSim: the body check throws into EA
  ['Lot home = household.LotHome;   // where the members are', 'Lot home = null;   // where the members are'], // mutant: ActivateSim: the lot EA activates is checked
  ['sFsHousehold = 0;\n                    sFsGoing = 0;', 'sFsHousehold = 0;'], // mutant: the click leaves the going mark
  ['(baby || !d.Baby)) return true;', '(true)) return true;'], // mutant: a baby is a body at once
  ['s.AttemptToPutInSafeLocation(false);', ''], // mutant: a placed Sim stays at the raw spot
  ['if (lastResort) FsNotice(CloudedPlayPickCore.LastResortPlaced(FsName(lot)));\n                        else if', 'if'], // mutant: the last resort is not told
  ['SgMarkBad(lot, true);   // its pages', ';   // its pages'], // mutant: a lot accepted empty is not marked bad
  ['if (!sFsAccepted.Contains(lot)) sFsAccepted.Add(lot);', ''], // mutant: a lot accepted empty is not noted
  ['if (after != CloudedPlayPickCore.kGo || !HlBorn(lot)) return;', 'if (!HlBorn(lot)) return;'], // mutant: a stay is noted as accepted
  ['!d.IsValidDescription || (d.IsDead && !d.IsPlayableGhost)', '!d.IsValidDescription'], // mutant: a dead member is placed
  ['(d.IsDead && !d.IsPlayableGhost)', 'd.IsDead'], // mutant: a playable ghost is not placed
  ['&& !HlBorn(l.LotId)) spots.Add', '&& true) spots.Add'], // mutant: community lots that are out are spots
]) { assert.ok(fsw.includes(from), 'mutant anchor ' + from); assert.ok(body(fsw.replace(from, to)).length > 0, 'mutant survived: ' + from); }
assert.equal(read('mods/ts3fixes/src/CloudedPlayPick.cs').split('FsGoing(lot); play();').length - 1, 2, 'picker arms the ActivateSim check');
console.log('switchdialog: OK');
