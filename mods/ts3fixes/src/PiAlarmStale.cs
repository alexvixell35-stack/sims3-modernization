using System;
using System.Collections;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // pialarmstale (tuning kPiAlarmStale, ON by default, restores EA intent; docs/4813). The Private Eye's case phone-call
    // chain restarts when its alarm died with the Sim object, instead of stopping for good.
    //
    // [verified, decompiled PrivateEye / GameObject / AlarmManager] ScheduleOpportunityCall adds the case-call alarm on the
    // Sim object (OwnerSim.AddAlarm: AlarmManager.Global with the Sim as owner, AlwaysPersisted) and keeps its handle in
    // mOpportunitiesAlarmHandle (persisted on the career). Both re-arm points, OnStartup and OnSetupWorkDayAlarms (also run
    // from OnOwnerBecameSelectable), re-arm only when the handle == kInvalidHandle. AlarmManager.OnDispose drops every alarm
    // of a destroyed Sim object but nothing resets the career's handle, so when the Sim object is destroyed and made again
    // [inferred: travel and return, out of the world and back] the stale handle blocks every re-arm and no case call comes
    // again. PlaceOpportunityCall (the alarm itself) is the only other place that clears the handle.
    // Fix: at both re-arm points, a handle whose alarm no longer exists in AlarmManager.Global counts as invalid, so EA's own
    // ScheduleOpportunityCall runs. A live alarm is never touched.
    //
    // Counters: [42530] would: switch off, a re-arm point saw a dead handle (and the pure probe, off), [42531] fixed: dead
    // handles cleared so EA re-armed (and the pure probe, on), [42532] errors.
    // Check: PiAlarmStaleChecks.cs.
    public static partial class Fixes
    {
        const int kPiaWould = 42530, kPiaFixed = 42531, kPiaErrors = 42532;
        const BindingFlags kPiaInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sPiaHandle = typeof(PrivateEye).GetField("mOpportunitiesAlarmHandle", kPiaInst);
        static readonly FieldInfo sPiaTimers = typeof(AlarmManager).GetField("mTimers", kPiaInst);

        static void ApplyPiAlarmStale()
        {
            if (!ShortcutOn("pialarmstale")) return;
            if (sPiaHandle == null || sPiaTimers == null) { AppliedLog().Add("tuned: kPiAlarmStale on: PrivateEye / AlarmManager fields MISSING"); return; }
            bool a = Patch(typeof(PrivateEye), "OnStartup", Type.EmptyTypes, typeof(PiaHook), "StartupHook", "StartupOrig");
            bool b = Patch(typeof(PrivateEye), "OnSetupWorkDayAlarms", new Type[] { typeof(bool) }, typeof(PiaHook), "SetupHook", "SetupOrig");
            AppliedLog().Add("tuned: kPiAlarmStale on: PrivateEye.OnStartup, PrivateEye.OnSetupWorkDayAlarms " + (a && b ? "patched" : "MISSING"));
        }

        // The fixed test (hooks and probe): a set handle whose alarm AlarmManager.Global no longer holds.
        internal static bool PiaStale(PrivateEye pe)
        {
            AlarmHandle h = (AlarmHandle)sPiaHandle.GetValue(pe);
            if (h == AlarmHandle.kInvalidHandle) return false;
            IDictionary timers = sPiaTimers.GetValue(AlarmManager.Global) as IDictionary;
            return timers != null && !timers.Contains(h);
        }

        // Before EA's re-arm test: clear a dead handle (on), or count it (off).
        static void PiaBefore(PrivateEye pe)
        {
            int[] c = PatchCounters();
            try
            {
                if (pe == null || sPiaHandle == null || sPiaTimers == null || !PiaStale(pe)) return;
                if (!ShortcutOn("pialarmstale")) { c[kPiaWould]++; return; }
                sPiaHandle.SetValue(pe, AlarmHandle.kInvalidHandle);
                c[kPiaFixed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPiaErrors]++; }
        }

        public class PiaHook
        {
            public void StartupHook() { PiaBefore((PrivateEye)(object)this); StartupOrig(); }
            public void StartupOrig() { } // the original
            public void SetupHook(bool removeJobCreationAlarms) { PiaBefore((PrivateEye)(object)this); SetupOrig(removeJobCreationAlarms); }
            public void SetupOrig(bool removeJobCreationAlarms) { } // the original
        }

        // Pure probe (repro pialarmstale-force): a constructed Private Eye career holding the handle of an alarm that is gone (added
        // to AlarmManager.Global and removed, as AlarmManager.OnDispose does for a destroyed Sim). EA's re-arm test (handle ==
        // kInvalidHandle) says no re-arm; the fixed test says the handle is dead, so EA re-arms.
        static string PiaProbe(bool on)
        {
            PrivateEye pe = (PrivateEye)FormatterServices.GetUninitializedObject(typeof(PrivateEye));
            AlarmHandle h = AlarmManager.Global.AddAlarm(1f, TimeUnit.Hours, delegate () { }, "pialarmstale probe", AlarmType.NeverPersisted, null);
            AlarmManager.Global.RemoveAlarm(h);
            sPiaHandle.SetValue(pe, h);
            bool eaRearms = h == AlarmHandle.kInvalidHandle;
            bool fixedRearms = PiaStale(pe);
            bool bug = !eaRearms && fixedRearms;
            int[] c = PatchCounters();
            if (bug) c[on ? kPiaFixed : kPiaWould]++;
            return "pialarmstale probe (switch " + (on ? "on" : "off") + "): Private Eye with the handle of a removed case-call alarm; EA re-arms " + eaRearms
                + ", fixed re-arms " + fixedRearms + "; verdict: " + (!bug ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
