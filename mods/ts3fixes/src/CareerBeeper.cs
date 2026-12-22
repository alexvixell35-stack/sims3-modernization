using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // careerbeeper (tuning kCareerBeeper, default off; local 2026-12-03). EA bug; it completes EA's own end, so it covers every
    // Sim, household included.
    // [verified, decompiled] LawEnforcement.BeeperEventHandler and Medical.BeeperEventHandler (a page or hospital emergency)
    // set the career's Occupation.mIsSpecialWorkTime, which lives on the SimDescription. But they hang their two alarms on
    // OwnerDescription.CreatedSim, the Sim object: "hour after" (sets mPunishForMissingWork) and "END"
    // (EndOfBeeperEventHandler, the only place that clears both flags), both AlarmType.AlwaysPersisted.
    // GameObject.Dispose calls AlarmManager.Global.OnDispose(sim), which deletes every alarm the Sim holds [verified]. So when
    // the Sim object goes before the END alarm fires, the page never ends: mIsSpecialWorkTime and mPunishForMissingWork stay
    // true, and Career.FinishWorking clears neither [verified]. This happens when the Sim object is destroyed and made again
    // (travel, a household leaving the world, a reset that recreates the Sim). Players see the career panel stuck on the page
    // ("work starts in 1 hour"), and Medical.ShouldBeAtWork returns true while mPunishForMissingWork is set [verified].
    // Same diagnosis in Destrospean's FixCareerData (0BSD), which scans every alarm in the world each sim-minute per Sim.
    // Fix: once at world load for every Sim, and when a Sim is instantiated later (kSimInstantiated), a Law Enforcement or
    // Medical career in special work time, not at work, whose Sim holds no EndOfBeeperEventHandler alarm, gets what EA's END
    // handler does to its state: both flags false, then CareerManager.UpdateCareerUI. Only the Sim's own alarms are read
    // (AlarmManager.mGameObjectIndex[sim]), no world scan. A page whose END alarm is still there is left to EA.
    // Not changed: EA's exit-reason step of the END handler (the Sim is not at work here), the weekly page count, and the
    // Law Enforcement report lists.
    // Counters [108009] lost pages ended, [108010] lost page seen with the switch off.
    public static partial class Fixes
    {
        static readonly FieldInfo sCbIndex = typeof(AlarmManager).GetField("mGameObjectIndex", kInstAll);
        static readonly FieldInfo sCbTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);
        static readonly Type sCbTimerType = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.NonPublic);
        static readonly FieldInfo sCbTimerCb = sCbTimerType == null ? null : sCbTimerType.GetField("CallBack", kInstAll);
        static readonly FieldInfo sCbSpecial = typeof(Occupation).GetField("mIsSpecialWorkTime", kInstAll);
        static readonly FieldInfo sCbPunishLe = typeof(LawEnforcement).GetField("mPunishForMissingWork", kInstAll);
        static readonly FieldInfo sCbPunishMed = typeof(Medical).GetField("mPunishForMissingWork", kInstAll);
        static EventListener sCbListener;

        static void ApplyCareerBeeper()
        {
            string miss = (sCbIndex == null ? " AlarmManager.mGameObjectIndex" : "") + (sCbTimers == null ? " AlarmManager.mTimers" : "")
                + (sCbTimerCb == null ? " AlarmManager+Timer.CallBack" : "") + (sCbSpecial == null ? " Occupation.mIsSpecialWorkTime" : "")
                + (sCbPunishLe == null ? " LawEnforcement.mPunishForMissingWork" : "") + (sCbPunishMed == null ? " Medical.mPunishForMissingWork" : "");
            if (miss.Length > 0) { AppliedLog().Add("careerbeeper: not found:" + miss); return; }
            World.OnWorldLoadFinishedEventHandler += delegate { try { CbWorldLoad(); } catch (Exception) { } };
        }

        static void CbWorldLoad()
        {
            if (sCbListener != null) EventTracker.RemoveListener(sCbListener);
            sCbListener = EventTracker.AddListener(EventTypeId.kSimInstantiated, CbOnInstantiated);
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) CbCheckSim(s);
        }

        static ListenerAction CbOnInstantiated(Event e)
        {
            try { CbCheckSim((e.TargetObject as Sim) ?? (e.Actor as Sim)); } catch (Exception) { }
            return ListenerAction.Keep;
        }

        // true: a page in progress that nothing will end (no END alarm left, and the Sim is not at work)
        internal static bool CbLost(bool special, bool atWork, bool endAlarm) { return special && !atWork && !endAlarm; }

        static FieldInfo CbPunish(Occupation o) { return o is LawEnforcement ? sCbPunishLe : o is Medical ? sCbPunishMed : null; }

        // the Sim holds an alarm whose callback is the career's EndOfBeeperEventHandler
        static bool CbHasEndAlarm(Sim s, Occupation o)
        {
            IDictionary idx = sCbIndex.GetValue(AlarmManager.Global) as IDictionary, timers = sCbTimers.GetValue(AlarmManager.Global) as IDictionary;
            if (idx == null || timers == null || !idx.Contains(s)) return false;
            IList hs = idx[s] as IList;
            if (hs == null) return false;
            foreach (object h in hs)
            {
                IList ts = timers.Contains(h) ? timers[h] as IList : null;
                if (ts == null) continue;
                foreach (object t in ts)
                {
                    Delegate cb = sCbTimerCb.GetValue(t) as Delegate;
                    if (cb != null && ReferenceEquals(cb.Target, o) && cb.Method.Name == "EndOfBeeperEventHandler") return true;
                }
            }
            return false;
        }

        // returns true when the Sim had a lost page (ended with the switch on, counted with it off)
        static bool CbCheckSim(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.SimDescription.CareerManager == null || AlarmManager.Global == null) return false;
            Occupation o = s.SimDescription.CareerManager.Occupation;
            FieldInfo punish = CbPunish(o);
            if (punish == null) return false;
            if (!CbLost((bool)sCbSpecial.GetValue(o), o.IsAtWork, CbHasEndAlarm(s, o))) return false;
            if (!ShortcutOn("careerbeeper")) { PatchCounters()[108010]++; return true; }
            sCbSpecial.SetValue(o, false);
            punish.SetValue(o, false);
            s.SimDescription.CareerManager.UpdateCareerUI();
            PatchCounters()[108009]++;
            return true;
        }

        // repro careerbeeper-check: the decision with controls (pure), then the live path on a real Law Enforcement or Medical
        // Sim of this world: its page flag is set with no END alarm, CbCheckSim runs, and the flag is put back to false (the
        // check only picks a Sim whose flag was false, not at work, with no END alarm). Each run adds 1 to [108009] or [108010].
        public static object CareerBeeperCheck(string what)
        {
            bool f = false, c = false;
            string who = "no Law Enforcement or Medical Sim in this world";
            try
            {
                c = !CbLost(false, false, false) && !CbLost(true, true, false) && !CbLost(true, false, true);
                if (what == "run" && sCbSpecial != null)
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        Occupation o = s.SimDescription != null && s.SimDescription.CareerManager != null ? s.SimDescription.CareerManager.Occupation : null;
                        if (CbPunish(o) == null || o.IsAtWork || (bool)sCbSpecial.GetValue(o) || CbHasEndAlarm(s, o)) continue;
                        who = "a " + o.GetType().Name + " Sim";
                        bool p0 = (bool)CbPunish(o).GetValue(o);
                        sCbSpecial.SetValue(o, true);
                        try { CbCheckSim(s); f = CbLost(true, false, false) && !(bool)sCbSpecial.GetValue(o); }
                        finally { sCbSpecial.SetValue(o, false); CbPunish(o).SetValue(o, p0); }
                        break;
                    }
                }
            }
            catch (Exception) { }
            return B12Check(what, "careerbeeper", 108009, new string[] { "lost pages ended", "lost page seen (switch off)" }, CkLive("careerbeeper"),
                "page with no END alarm, not at work (" + who + "): ended", f, "no page, at work, or END alarm pending: EA's state", c);
        }
    }
}
