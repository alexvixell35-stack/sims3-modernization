using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // ceventstale (kCEventStale, default off; docs/969). [verified, decompiled] EA bug fix, state only; no Sim is moved.
    // CareerEventManager keeps two alarms on the Sim: the day's rolled event (mAlarmHandle -> RunEventDelegate) and the
    // sure-shot event (SureShotEventAlarmHandle -> SureShotEventDelegate). They are removed at the end of the work day, on
    // a level change and when the Sim stops being selectable. Career.LeaveJobNow (quit, fired, retired, transferred,
    // graduated, school changed) removes neither and sets CareerLoc to null. When such an alarm fires,
    // IsValidToTriggerCareerEvent reads `Career.CareerLoc.Owner.RabbitHoleProxy` as soon as Career.IsAtWork is true, which
    // it still is for a career left without FinishWorking (School.LeaveJob runs LeaveJobNow at once, also in class): a
    // NullReferenceException in the alarm callback. In every other case the callback belongs to a career the Sim no
    // longer holds and only EA's IsAtWork test keeps its event (a reward, a choice dialog, an opportunity offer) away.
    // Fix: before EA's body, an alarm of a career that is no longer the Sim's occupation or school, or that has no place
    // of work, is dropped together with the manager's other event alarm and its selection. A held career with a place of
    // work runs EA's body unchanged. No chance, reward or timing changes for a career the Sim holds.
    // Hooks are installed only when the package has kCEventStale True. Neither delegate body is changed for held careers.
    // Counters: [7040] stale alarms dropped, [7041] would (switch off), [7042] errors, [7043] event alarm handles cleared with it.
    // Check: CEventStaleCheck run|census|result (result also writes "ceventstale result (switch on|off): would 7041=n, fixed 7040=n,
    // errors 7042=n, ..." to the log). Forced repro ceventstale-force (agent step ceventstale_force).
    public static partial class Fixes
    {
        const int kCesDropped = 7040, kCesWould = 7041, kCesErrors = 7042, kCesOther = 7043;
        static FieldInfo sCesAlarm, sCesSelected, sCesSelectedGuid;

        static string CesMissing()
        {
            Type t = typeof(CareerEventManager);
            sCesAlarm = t.GetField("mAlarmHandle", kInstAll);
            sCesSelected = t.GetField("mSelectedEvent", kInstAll);
            sCesSelectedGuid = t.GetField("mSelectedEventGuid", kInstAll);
            string m = "";
            if (sCesAlarm == null) m += " mAlarmHandle";
            if (sCesSelected == null) m += " mSelectedEvent";
            if (sCesSelectedGuid == null) m += " mSelectedEventGuid";
            return m.Length == 0 ? "" : "CareerEventManager:" + m;
        }

        static void ApplyCEventStale()
        {
            if (!Instantiator.kCEventStale) return;  // installed only when the package turns it on
            string missing = CesMissing();
            if (missing.Length != 0) { AppliedLog().Add("ceventstale: " + missing + " not found, not patched"); return; }
            Patch(typeof(CareerEventManager), "RunEventDelegate", Type.EmptyTypes, typeof(CesRunHook), "Hook", "Orig");
            Patch(typeof(CareerEventManager), "SureShotEventDelegate", Type.EmptyTypes, typeof(CesSureHook), "Hook", "Orig");
        }

        public class CesRunHook
        {
            public void Hook()
            {
                bool drop = false;
                try { drop = CesBefore((CareerEventManager)(object)this); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kCesErrors]++; }
                if (!drop) Orig();
            }
            public void Orig() { }  // receives CareerEventManager.RunEventDelegate's original body
        }

        public class CesSureHook
        {
            public void Hook()
            {
                bool drop = false;
                try { drop = CesBefore((CareerEventManager)(object)this); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kCesErrors]++; }
                if (!drop) Orig();
            }
            public void Orig() { }  // receives CareerEventManager.SureShotEventDelegate's original body
        }

        // The inputs of CEventStaleCore.Fire for one manager.
        static int CesWhat(CareerEventManager m, bool on)
        {
            Career career = m.Career;
            SimDescription d = career == null ? null : career.OwnerDescription;
            CareerManager cm = d == null ? null : d.CareerManager;
            bool held = cm != null && (object.ReferenceEquals(cm.Occupation, career) || object.ReferenceEquals(cm.School, career));
            CareerLocation loc = career == null ? null : career.CareerLoc;
            return CEventStaleCore.Fire(on, career != null, d != null, held, loc != null, loc != null && loc.Owner != null);
        }

        // True when the alarm is stale and was dropped (EA's body must not run).
        static bool CesBefore(CareerEventManager m)
        {
            if (sCesAlarm == null || sCesSelected == null || sCesSelectedGuid == null) return false;
            int what = CesWhat(m, ShortcutOn("ceventstale"));
            if (what == CEventStaleCore.kRun) return false;
            if (what == CEventStaleCore.kWould) { PatchCounters()[kCesWould]++; return false; }
            Career career = m.Career;
            SimDescription d = career == null ? null : career.OwnerDescription;
            Sim sim = d == null ? null : d.CreatedSim;
            AlarmHandle day = (AlarmHandle)sCesAlarm.GetValue(m), sure = m.SureShotEventAlarmHandle;
            if (sim != null)
            {
                // the alarm that is firing is already off the queue; removing its handle again is a no-op in AlarmManager
                if (day != AlarmHandle.kInvalidHandle) { sim.RemoveAlarm(day); PatchCounters()[kCesOther]++; }
                if (sure != AlarmHandle.kInvalidHandle) { sim.RemoveAlarm(sure); PatchCounters()[kCesOther]++; }
            }
            sCesAlarm.SetValue(m, AlarmHandle.kInvalidHandle);
            m.SureShotEventAlarmHandle = AlarmHandle.kInvalidHandle;
            sCesSelected.SetValue(m, null);                                // what EA's SelectedEvent = null does
            sCesSelectedGuid.SetValue(m, Career.CareerEventType.None);
            PatchCounters()[kCesDropped]++;
            return true;
        }

        // CEventStaleCheck run: the rule on stand-in values. census: read-only count, in the loaded world, of event managers
        // whose career is no longer held or has no place of work while an event alarm handle is still set.
        public static object CEventStaleCheck(string what)
        {
            int[] c = PatchCounters();
            string missing = CesMissing();
            string live = Instantiator.kCEventStale ? EpJoin(EpLive(typeof(CesRunHook), 1), EpLive(typeof(CesSureHook), 1)) : "hooks not installed (package has kCEventStale False)";
            string counters = "ceventstale: dropped 7040=" + c[kCesDropped] + ", would 7041=" + c[kCesWould] + ", errors 7042=" + c[kCesErrors] + ", alarm handles cleared 7043=" + c[kCesOther]
                + (missing.Length != 0 ? "; MISSING " + missing : "") + (live.Length != 0 ? "; " + live : "");
            if (what == "result")
            {
                // one log line per ask (queue logRequire reads ts3native.log): "would" = a stale alarm fired with the switch off (EA's body
                // ran), "fixed" = a stale alarm dropped with the manager's other event alarm
                string line = "ceventstale result (switch " + (ShortcutOn("ceventstale") ? "on" : "off") + "): would " + kCesWould + "=" + c[kCesWould]
                    + ", fixed " + kCesDropped + "=" + c[kCesDropped] + ", errors " + kCesErrors + "=" + c[kCesErrors] + ", alarm handles cleared " + kCesOther + "=" + c[kCesOther]
                    + (missing.Length != 0 ? "; MISSING " + missing : "") + (live.Length != 0 ? "; " + live : "");
                DiagLine(line);
                return line;
            }
            if (what == "census")
            {
                if (missing.Length != 0) return counters;
                int managers = 0, stale = 0, withAlarm = 0;
                string first = "";
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null) continue;
                    foreach (SimDescription d in h.SimDescriptions)
                    {
                        CareerManager cm = d == null ? null : d.CareerManager;
                        if (cm == null) continue;
                        // held careers and the careers the Sim left (EA keeps them in QuitCareers)
                        Career job = cm.Occupation as Career;
                        if (job != null && job.CareerEventManager != null) { managers++; if (CesWhat(job.CareerEventManager, true) != CEventStaleCore.kRun) stale++; }
                        if (cm.School != null && cm.School.CareerEventManager != null) { managers++; if (CesWhat(cm.School.CareerEventManager, true) != CEventStaleCore.kRun) stale++; }
                        if (cm.QuitCareers == null) continue;
                        foreach (Occupation o in cm.QuitCareers.Values)
                        {
                            Career left = o as Career;
                            if (left == null || left.CareerEventManager == null) continue;
                            managers++;
                            if (CesWhat(left.CareerEventManager, true) == CEventStaleCore.kRun) continue;
                            stale++;
                            bool alarm = (AlarmHandle)sCesAlarm.GetValue(left.CareerEventManager) != AlarmHandle.kInvalidHandle || left.CareerEventManager.SureShotEventAlarmHandle != AlarmHandle.kInvalidHandle;
                            if (alarm) { withAlarm++; if (first.Length == 0) first = d.FullName; }
                        }
                    }
                }
                return "ceventstale census: event managers " + managers + ", of a career not held or without a place of work " + stale + ", of them with an event alarm handle still set " + withAlarm
                    + (first.Length != 0 ? " (first: " + first + ")" : "") + "; " + counters;
            }
            if (what != "run") return "ceventstale <run|census|result>";
            bool on = ShortcutOn("ceventstale");
            // the bug: left career (not held, no place of work); EA's body would run and can throw
            bool ok = CEventStaleCore.Fire(on, true, true, false, false, false) == CEventStaleCore.kDrop && CEventStaleCore.Fire(on, true, true, true, false, false) == CEventStaleCore.kDrop;
            bool ctl = CEventStaleCore.Fire(on, true, true, true, true, true) == CEventStaleCore.kRun;
            return "ceventstale check (switch " + (on ? "on" : "off") + "): stale event alarm dropped=" + ok + "; held career runs EA's body=" + ctl
                + "; verdict: " + GlVerdict(on, ok, ctl, missing.Length == 0) + "; " + counters;
        }
    }
}
