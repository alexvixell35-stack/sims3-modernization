// Offline self-check of the ChildPlaceholder repair (docs/clouded-mutations-objtime.md §4.4): the real
// mods/ts3fixes/src/ChildPlaceholderAlarm.cs, with the real CloudedAlarmCarry.cs, runs on the model world of
// tools/selftest/alarmcarryshell, then source mutants that must FAIL. Windows (.NET Framework csc).
//   node tools/selftest/childplaceholder/run.ts [--self-check]
import { join } from 'node:path';
import { modelTest, type Mutant } from '../alarmcarryshell/modeltest.ts';

const mutants: Mutant[] = [
  // reflection
  ['alarm field name', 'GetField("mAlarm"', 'GetField("mAlarmX"'],
  ['start method name', 'GetMethod("StartAlarm"', 'GetMethod("StopAlarm"'],
  ['check method name', 'GetMethod("CheckForCaregiver"', 'GetMethod("Other"'],
  ['start method not checked', 'sCphStart != null && ', ''],
  ['check method not checked', 'sCphCheck != null && ', ''],
  ['alarm reflection not checked', ' && AcReflect();', ';'],
  // rearm
  ['rearm with the switch off', 'if (!AcOn()) return;\n', '\n'],
  ['rearm without reflection', ' reflect-failed"); return; }', ' reflect-failed"); }'],
  ['reflection failure not logged', 'DiagLine("childplaceholder: " + why + " reflect-failed"); ', ''],
  ['empty entry', 'if (p == null || p.HasBeenDestroyed) continue;', 'if (p.HasBeenDestroyed) continue;'],
  ['destroyed entry', 'if (p == null || p.HasBeenDestroyed) continue;', 'if (p == null) continue;'],
  ['seen not counted', 'seen++;', ''],
  ['no lot', 'p.LotCurrent != null && p.LotCurrent.AlarmManager != null', 'p.LotCurrent.AlarmManager != null'],
  ['lot without a manager', 'p.LotCurrent != null && p.LotCurrent.AlarmManager != null', 'p.LotCurrent != null'],
  ['live alarm on the lot not seen', 'AcArmed(p.LotCurrent.AlarmManager, p, sCphCheck)', 'false'],
  ['no Global manager', 'AlarmManager.Global != null && ', ''],
  ['live alarm on Global not seen', 'AcArmed(AlarmManager.Global, p, sCphCheck)', 'false'],
  ['placeholder without description', 'PlaceholderRearm(d == null, ', 'PlaceholderRearm(false, '],
  ['body of no description', 'd != null && d.CreatedSim != null, live', 'd.CreatedSim != null, live'],
  ['child with a body', 'd != null && d.CreatedSim != null, live', 'false, live'],
  ['live alarm ignored', 'd.CreatedSim != null, live)', 'd.CreatedSim != null, false)'],
  ['every placeholder rearmed', 'if (!CloudedAlarmCarryCore.PlaceholderRearm(', 'if (d == null && !CloudedAlarmCarryCore.PlaceholderRearm('],
  ['old handle kept', 'sCphAlarm.SetValue(p, AlarmHandle.kInvalidHandle);', ''],
  ['alarm not started', 'sCphStart.Invoke(p, null);', ''],
  ['alarms back not counted', 'back++;', ''],
  ['alarm back not logged', 'DiagLine("childplaceholder: alarm back sim="', 'string.Concat("childplaceholder: alarm back sim="'],
  ['line of a placeholder on no lot', '(p.LotCurrent == null ? 0UL : p.LotCurrent.LotId)', 'p.LotCurrent.LotId'],
  ['line when none is there', 'if (seen > 0) DiagLine', 'DiagLine'],
  ['count line missing', 'if (seen > 0) DiagLine', 'if (false) DiagLine'],
  // entries
  ['notes outlive the world', 'sCphKids.Clear();', ''],
  ['world start does nothing', 'CphRearm(Sims3.Gameplay.Queries.GetObjects<CaregiverRoutingMonitor.ChildPlaceholder>(), "world-start");', ''],
  ['page-in without a lot', 'if (lot != null) CphRearm', 'CphRearm'],
  ['page-in walks every lot', 'CphRearm(lot.GetObjects<CaregiverRoutingMonitor.ChildPlaceholder>(), why)', 'CphRearm(Sims3.Gameplay.Queries.GetObjects<CaregiverRoutingMonitor.ChildPlaceholder>(), why)'],
  // note
  ['older note kept', 'sCphKids.Remove(id);\n            if (!AcOn()', 'if (!AcOn()'],
  ['note with the switch off', 'if (!AcOn() || !AcScopeOk(lot)) return;', 'if (!AcScopeOk(lot)) return;'],
  ['note out of scope', 'if (!AcOn() || !AcScopeOk(lot)) return;', 'if (!AcOn()) return;'],
  ['note: other objects', 'if (p != null && p.SimDescription != null', 'if (p.SimDescription != null'],
  ['note: two placeholders of one child', ' && !l.Contains(p.SimDescription)) l', ') l'],
  ['note: placeholders ignored', 'l.Add(p.SimDescription);', '{ }'],
  ['note: claim without description', 'if (r.D != null && r.D.ToddlerOrBelow', 'if (r.D.ToddlerOrBelow'],
  ['note: older children', 'r.D.ToddlerOrBelow && ', ''],
  ['note: other homes', 'KoLivesAt(r.D, lot) && ', ''],
  ['note: claim and placeholder of one child', ' && !l.Contains(r.D)) l', ') l'],
  ['note: claims ignored', 'l.Add(r.D);', '{ }'],
  ['note: player children', 'l.RemoveAll(d => IsPlayerDesc(d));', ''],
  ['note: empty note kept', 'if (l.Count > 0) sCphKids[id] = l;', 'sCphKids[id] = l;'],
  ['note not kept', 'if (l.Count > 0) sCphKids[id] = l;', ''],
  // check
  ['check without a note', 'if (!sCphKids.TryGetValue(id, out l)) return;', 'sCphKids.TryGetValue(id, out l);'],
  ['note used twice', 'sCphKids.Remove(id);\n            foreach', 'foreach'],
  ['placeholder not seen', 'if (p.SimDescription == d) held = true;', '{ }'],
  ['any placeholder counts', 'if (p.SimDescription == d) held = true;', 'held = true;'],
  ['the last placeholder decides', 'if (p.SimDescription == d) held = true;', 'held = p.SimDescription == d;'],
  ['placeholder on any lot counts', 'in lot.GetObjects<CaregiverRoutingMonitor.ChildPlaceholder>()', 'in Sims3.Gameplay.Queries.GetObjects<CaregiverRoutingMonitor.ChildPlaceholder>()'],
  ['invalid description', 'd.IsValidDescription && ', ''],
  ['dead child', '!d.IsDead && ', ''],
  ['child who moved out', ' && KoLivesAt(d, lot), d.CreatedSim', ', d.CreatedSim'],
  ['body ignored', 'lot), d.CreatedSim != null, held', 'lot), false, held'],
  ['placeholder ignored', 'd.CreatedSim != null, held, ', 'd.CreatedSim != null, false, '],
  ['claim ignored', 'sDs.ContainsKey(sid)', 'false'],
  ['any claim counts', 'sDs.ContainsKey(sid)', 'sDs.Count > 0'],
  ['reinstate-later ignored', 'sUdRsLater.Exists(e => e.Key == d) || ', ''],
  ['retry ignored', ' || sUdRsRetry.Exists(e => e.Key == d)', ''],
  ['any reinstate-later entry counts', 'sUdRsLater.Exists(e => e.Key == d)', 'sUdRsLater.Count > 0'],
  ['any retry entry counts', 'sUdRsRetry.Exists(e => e.Key == d)', 'sUdRsRetry.Count > 0'],
  ['far record ignored', 'sFt4.Has(sid)', 'false'],
  ['away ignored', 'UdAway(d, lot)', 'false'],
  ['lost child not logged', 'DiagLine("childplaceholder: resident child', 'string.Concat("childplaceholder: resident child'],
];
// same behaviour because of the code around them: printed, not run
const equivalent: [string, string][] = [
  ['CphReflect without sCphAlarm != null', 'a null field is looked up again, and the model always has it'],
  ['CphNote without p.SimDescription != null', 'IsPlayerDesc takes null as a player and removes it'],
];
modelTest('childplaceholder', 'ChildPlaceholderAlarm.cs', ['CloudedAlarmCarry.cs'], join(import.meta.dirname, 'ChildPlaceholderTest.cs'), mutants, equivalent);
