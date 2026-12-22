using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // oppreject5d (tuning kOppReject5d, ON by default: restores EA's tuned 5-day memory; docs/3500).
    //
    // [verified, decompiled OpportunityHistory.AddRejectedOpportunity / UpdateRejectedOpportunities] a refused opportunity is
    // stamped with SimClock.CurrentTicks, and the prune drops it once (CurrentTicks - stamp) >= kSimDaysToRememberUserRejection
    // * 1440: ticks against minutes. At 37.5 ticks per sim-minute the 7,200 limit is about 192 sim-minutes, not 5 sim-days.
    // GetRandomOpportunityForSim cuts a remembered refusal's phone weight to x0.25, so the cut almost never applies (calls come
    // 1-3 days apart). Fix: a swap of UpdateRejectedOpportunities that compares against ConvertToTicks(5 days). Also an exact
    // speedup: an empty table returns at once (EA allocates a list per call, and the prune runs on every UpdateOpportunities of
    // every selectable Sim), and the drop list is made only when something expires.
    //
    // Counters: [34600] would (an entry EA drops before 5 days, runtime switch off), [34601] kept (an entry past EA's 192-minute
    // limit kept, once per entry), [34602] dropped after 5 days, [34603] errors. 34604-34607 spare. Check: OppReject5dChecks.cs.
    public static partial class Fixes
    {
        const int kOrjWould = 34600, kOrjKept = 34601, kOrjDropped = 34602, kOrjErrors = 34603;
        static FieldInfo sOrjField;
        static readonly Dictionary<ulong, bool> sOrjCounted = new Dictionary<ulong, bool>();  // kept entries already counted (history hash ^ guid)

        static void ApplyOppReject5d()
        {
            if (!ShortcutOn("oppreject5d")) return;
            sOrjField = typeof(OpportunityHistory).GetField("mUserRejectedOpportunities", BindingFlags.Instance | BindingFlags.NonPublic);
            if (sOrjField == null) { PatchCounters()[kOrjErrors]++; AppliedLog().Add("OpportunityHistory.mUserRejectedOpportunities: not found, oppreject5d not installed"); return; }
            Patch(typeof(OpportunityHistory), "UpdateRejectedOpportunities", Type.EmptyTypes, typeof(OrjHook), "UpdateHook", "UpdateOrig");
        }

        // Pure (also used by the check): EA's limit (the tuned days read as minutes, compared with ticks) and the intended one.
        internal static float OrjEaLimit(int days) { return (float)days * 1440f; }
        internal static float OrjLimit(int days) { return (float)SimClock.ConvertToTicks((float)days, TimeUnit.Days); }

        // Pure: 0 = keep, 1 = drop (past the limit). Same float arithmetic as EA's prune.
        internal static bool OrjExpired(float now, float stamp, float limit) { return now - stamp >= limit; }

        public class OrjHook
        {
            public void UpdateHook()
            {
                object self = this;
                Dictionary<ulong, float> d = null;
                try { d = sOrjField.GetValue(self) as Dictionary<ulong, float>; }
                catch (Exception) { PatchCounters()[kOrjErrors]++; }
                if (d == null) { UpdateOrig(); return; }
                if (d.Count == 0) return;  // exact: EA's prune walks nothing
                int[] c = PatchCounters();
                int days = OpportunityHistory.kSimDaysToRememberUserRejection;
                float now = (float)SimClock.CurrentTicks, ea = OrjEaLimit(days);
                if (!ShortcutOn("oppreject5d"))
                {
                    float lim = OrjLimit(days);
                    foreach (KeyValuePair<ulong, float> kv in d)
                        if (OrjExpired(now, kv.Value, ea) && !OrjExpired(now, kv.Value, lim)) c[kOrjWould]++;
                    UpdateOrig();
                    return;
                }
                try
                {
                    float lim = OrjLimit(days);
                    ulong h = (ulong)(uint)System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(self) << 32;
                    List<ulong> drop = null;
                    foreach (KeyValuePair<ulong, float> kv in d)
                    {
                        if (OrjExpired(now, kv.Value, lim)) { if (drop == null) drop = new List<ulong>(); drop.Add(kv.Key); }
                        else if (OrjExpired(now, kv.Value, ea) && !sOrjCounted.ContainsKey(h ^ kv.Key)) { sOrjCounted[h ^ kv.Key] = true; c[kOrjKept]++; }
                    }
                    if (drop == null) return;
                    foreach (ulong k in drop) { d.Remove(k); sOrjCounted.Remove(h ^ k); c[kOrjDropped]++; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kOrjErrors]++; }
            }
            public void UpdateOrig() { } // receives OpportunityHistory.UpdateRejectedOpportunities's body
        }
    }
}
