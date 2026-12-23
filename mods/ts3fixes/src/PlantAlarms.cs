using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        // plantalarmrepair: plants that stopped growing after our mod was removed grow again (CHANGELOG v0.3.5). EA sets the daily growth
        // alarm once, when the plant is made, and nothing removes it; so a plant whose handle no alarm manager knows gets the same
        // alarm again. Household plants too: this only restores EA's game.
        static readonly FieldInfo sPaDaily = typeof(Plant).GetField("mDailyEvaluatePlantGrowthAlarm", kInstAll);
        static readonly FieldInfo sPaLast = typeof(Plant).GetField("mLastEvaluationTime", kInstAll);
        static readonly FieldInfo sPaVariance = typeof(Plant).GetField("kDailyEvaluatePlantGrowthVarianceInSimMinutes", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sPaTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);

        static bool PaMissing(Plant p, List<IDictionary> timers)
        {
            AlarmHandle h = (AlarmHandle)sPaDaily.GetValue(p);
            if (h == AlarmHandle.kInvalidHandle) return false;  // EA never set one
            foreach (IDictionary t in timers) if (t.Contains(h)) return false;
            return true;
        }

        // No alarm manager or no table: no alarms there. False = counted, the rest of the repair goes on.
        static bool PaAdd(List<IDictionary> timers, AlarmManager am)
        {
            IDictionary t = am == null ? null : (IDictionary)sPaTimers.GetValue(am);
            if (t != null) timers.Add(t);
            return t != null;
        }

        public static void PlantAlarmWorldLoad()
        {
            if (!ShortcutOn("plantalarmrepair")) return;
            int repaired = 0, errors = 0, noAlarms = 0;
            List<IDictionary> timers = new List<IDictionary>();  // every lot's: an alarm found on another lot still runs
            if (!PaAdd(timers, AlarmManager.Global)) noAlarms++;
            foreach (Lot l in LotManager.AllLots) if (!PaAdd(timers, l == null ? null : l.AlarmManager)) noAlarms++;
            foreach (Plant p in Sims3.Gameplay.Queries.GetObjects<Plant>())
            {
                try
                {
                    if (p == null || p.HasBeenDestroyed || !PaMissing(p, timers)) continue;
                    // as Plant.OnCreation; the time too, or the first evaluation counts the whole lost time at once
                    AlarmHandle h = p.AddAlarmDay(5f + RandomUtil.GetFloat((float)sPaVariance.GetValue(null) / 60f), DaysOfTheWeek.All, p.EvaluatePlantGrowth, "PlantGrowth: " + p, AlarmType.AlwaysPersisted);
                    sPaDaily.SetValue(p, h);
                    sPaLast.SetValue(p, SimClock.ElapsedTime(TimeUnit.Hours));
                    repaired++;
                }
                catch (Exception) { errors++; }
            }
            if (repaired + errors + noAlarms > 0) ShortcutLog("plantalarmrepair: daily growth alarm set again for " + repaired + " plants, errors=" + errors + (noAlarms > 0 ? ", lots without alarms=" + noAlarms : ""));
        }
    }
}
// tools/selftest/plantalarms/run.ts
// mutant: ["switch ignored","if (!ShortcutOn(\"plantalarmrepair\")) return;",""]
// mutant: ["plant EA never gave an alarm","if (h == AlarmHandle.kInvalidHandle) return false;",""]
// mutant: ["global alarm not seen","if (!PaAdd(timers, AlarmManager.Global)) noAlarms++;",""]
// mutant: ["alarms of the lots not seen","foreach (Lot l in LotManager.AllLots) if (!PaAdd(timers, l == null ? null : l.AlarmManager)) noAlarms++;",""]
// mutant: ["lot without an alarm manager","am == null ? null : (IDictionary)sPaTimers.GetValue(am)","(IDictionary)sPaTimers.GetValue(am)"]
// mutant: ["alarm manager without a table","if (t != null) timers.Add(t);","timers.Add(t);"]
// mutant: ["missing lot","l == null ? null : l.AlarmManager","l.AlarmManager"]
// mutant: ["lots without alarms not counted","l.AlarmManager)) noAlarms++;","l.AlarmManager)) { }"]
// mutant: ["lots without alarms not logged alone","repaired + errors + noAlarms > 0","repaired + errors > 0"]
// mutant: ["empty plant entry","p == null || ",""]
// mutant: ["destroyed plant","p.HasBeenDestroyed || ",""]
// mutant: ["healthy plants too"," || !PaMissing(p, timers)",""]
// mutant: ["handle not kept","sPaDaily.SetValue(p, h);",""]
// mutant: ["lost time counted at once","sPaLast.SetValue(p, SimClock.ElapsedTime(TimeUnit.Hours));",""]
// mutant: ["last evaluation in other units","ElapsedTime(TimeUnit.Hours)","ElapsedTime(TimeUnit.Minutes)"]
// mutant: ["no random part","5f + RandomUtil.GetFloat((float)sPaVariance.GetValue(null) / 60f)","5f"]
// mutant: ["variance taken as hours","sPaVariance.GetValue(null) / 60f","sPaVariance.GetValue(null)"]
// mutant: ["not saved","AlarmType.AlwaysPersisted","AlarmType.NeverPersisted"]
// mutant: ["one bad plant stops the rest","catch (Exception) { errors++; }","catch (Exception) { errors++; break; }"]
// mutant: ["errors not counted","catch (Exception) { errors++; }","catch (Exception) { }"]
// mutant: ["not counted","repaired++;",""]
// mutant: ["a line for healthy saves","if (repaired + errors + noAlarms > 0) ",""]
