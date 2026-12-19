using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // docs/2163: deflectcooldown (+ deflectcooldownhh), default off. Rule in DeflectCooldownCore.cs.
    //  [verified, ilspycmd CelebrityManager / DeflectScandal / AlarmManager] DeflectScandal.InRabbitHole, on a failed attempt, calls
    //  CelebrityManager.SetDeflectScandalCooldown, which keeps the handle of an AlwaysPersisted OwnerSim.AddAlarm in the saved
    //  field mDeflectScandalCoolDownAlarmHandle. CanDeflectScandal() is "handle == kInvalidHandle", and the alarm's callback
    //  RemoveDeflectScandalCooldown is the only code that resets the handle. The Sim object owns the alarm (AlarmManager.Global
    //  index), AlarmManager.OnDispose drops it with the Sim object, and the CelebrityManager (SimDescription data) outlives it:
    //  GameStates.ImportTravellingHousehold rebuilds the household's Sims on the return from a trip. A trip (or any re-creation of
    //  the Sim object) inside the cooldown leaves the handle set with no alarm, and DeflectScandal.Definition.Test greys
    //  "Deflect Scandal" out with "DeflectScandalCooldownFailed" for every later scandal, for good.
    //  Fix: CanDeflectScandal runs EA's body. When it returns false and no timer kept under the handle in AlarmManager.Global
    //  runs this manager's RemoveDeflectScandalCooldown (handle gone, or reused by another alarm in another world's counter),
    //  the handle is reset to kInvalidHandle and true is returned. The handle is written directly, not through EA's
    //  RemoveDeflectScandalCooldown, which would RemoveAlarm a handle that may now belong to another alarm. Anything unknown
    //  (no owner, no instantiated Sim, a field not found) keeps EA's answer. Read only from the interaction test, never on load.
    //  Counters: [11150] stale cooldowns cleared, [11151] stale cooldowns left (switch off or Sim out of scope), [11152] errors.
    public static partial class Fixes
    {
        static readonly FieldInfo sDfcHandle = typeof(CelebrityManager).GetField("mDeflectScandalCoolDownAlarmHandle", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sDfcTimers = typeof(AlarmManager).GetField("mTimers", BindingFlags.Instance | BindingFlags.NonPublic);
        const string kDfcCallback = "RemoveDeflectScandalCooldown";

        static void ApplyDeflectCooldown()
        {
            if (sDfcHandle == null || sDfcTimers == null || typeof(CelebrityManager).GetMethod(kDfcCallback, BindingFlags.Instance | BindingFlags.NonPublic) == null)
            {
                AppliedLog().Add("deflectcooldown: not found: CelebrityManager cooldown handle, its callback or AlarmManager.mTimers (not patched)");
                return;
            }
            Patch(typeof(CelebrityManager), "CanDeflectScandal", Type.EmptyTypes, typeof(DfcHook), "CanHook", "CanOrig");
        }

        // EA's answer, or true after resetting a cooldown handle that no pending alarm would ever reset.
        static bool DfcCan(CelebrityManager cm, bool eaCan)
        {
            if (eaCan) return true;
            try
            {
                SimDescription d = cm.Owner;
                if (d == null || d.CreatedSim == null) return false;
                AlarmHandle handle = (AlarmHandle)sDfcHandle.GetValue(cm);
                bool set = handle != AlarmHandle.kInvalidHandle;
                List<string> cbs = new List<string>();
                List<bool> mine = new List<bool>();
                bool known = set && DfcTimers(handle, cm, cbs, mine);
                if (!DeflectCooldownCore.Stale(set, known, cbs.ToArray(), mine.ToArray(), kDfcCallback)) return false;
                if (!ShortcutOn("deflectcooldown") || (!ShortcutOn("deflectcooldownhh") && IsPlayerDesc(d)))
                {
                    PatchCounters()[11151]++;
                    return false;
                }
                sDfcHandle.SetValue(cm, AlarmHandle.kInvalidHandle);
                PatchCounters()[11150]++;
                return true;
            }
            catch (Exception) { PatchCounters()[11152]++; return eaCan; }
        }

        // The callbacks of the timers AlarmManager.Global keeps under this handle (none when it is gone). False: not readable.
        static bool DfcTimers(AlarmHandle handle, object owner, List<string> cbs, List<bool> mine)
        {
            AlarmManager m = AlarmManager.Global;
            IDictionary timers = m == null ? null : sDfcTimers.GetValue(m) as IDictionary;
            if (timers == null) return false;
            IList list = timers.Contains(handle) ? timers[handle] as IList : null;
            if (list == null) return true;
            foreach (object t in list)
            {
                FieldInfo cbf = t == null ? null : t.GetType().GetField("CallBack", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                Delegate cb = cbf == null ? null : cbf.GetValue(t) as Delegate;
                if (cb == null) continue;
                cbs.Add(cb.Method.Name);
                mine.Add(object.ReferenceEquals(cb.Target, owner));
            }
            return true;
        }

        public class DfcHook
        {
            public bool CanHook() { return DfcCan((CelebrityManager)(object)this, CanOrig()); }
            public bool CanOrig() { return false; } // receives CelebrityManager.CanDeflectScandal's original body
        }
    }
}
