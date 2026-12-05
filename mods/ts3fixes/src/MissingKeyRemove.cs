using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // missingkeyremove (docs/929 §2, leads of docs/926 DICTINDEX): removals that read a dictionary with a plain indexer
    // and throw KeyNotFoundException when the entry is already gone. [verified, decompiled]
    //
    //   Relationship.RemoveRelationship(r): sAllRelationships[A].Remove(B) then sAllRelationships[B].Remove(A); throws
    //     when either Sim has no table (the same indexer relremovesafe guards in RemoveSimDescriptionRelationships), and
    //     a throw on A's side leaves B's entry. Guard (relremovesafe's mechanism): when a side has no table, the hook
    //     removes the pair from the side(s) that have one and returns; with both tables present EA's method runs.
    //   DaycareWorkdaySituation.RemovePerson(sim): mChildMonitors[id].Dispose() throws for a child removed twice (or
    //     never given a monitor), after base.RemovePerson and the scoring have run, and skips EA's last step: the
    //     situation exits when no child is left. Catch-and-resume at that line: with the id absent before the call and
    //     KeyNotFoundException from it, the hook runs that last step (Exit when no monitor is left and not yet exited).
    //   Service.OnAssignmentFinished(assignment): for each Sim whose finished assignment it was, EA removes the
    //     assignment, then reads mCreatedSims[desc]; a Sim already dropped from mCreatedSims throws, and every Sim after
    //     it in the list keeps its stale assignment. Guard (fixing the input): such entries are removed from
    //     mSituationsAssignedToSims before EA's method runs (EA's own first step for them; its other steps act on a Sim
    //     that is not there), so EA's loop meets only Sims it can handle.
    //   SimDescriptionCore.RemoveSpecialOutfit: not a bug, EA tests HasSpecialOutfit(key) (ContainsKey) first.
    //
    // No household variant: each guard replaces an exception with EA's own end state and starts no Sim action.
    // Counters [7605] relationship pairs removed with a side missing, [7606] daycare double removals resumed, [7607] service
    // assignments of Sims no longer created dropped before EA's loop, [7608] cases seen with the switch off, [7609] errors.
    public static partial class Fixes
    {
        static readonly FieldInfo sMkDaycare = typeof(DaycareWorkdaySituation).GetField("mChildMonitors", kInstAll);
        static readonly FieldInfo sMkAssigned = typeof(Service).GetField("mSituationsAssignedToSims", kInstAll);
        static readonly FieldInfo sMkCreated = typeof(Service).GetField("mCreatedSims", kInstAll);
        static string sMkMissing = "";

        static void ApplyMissingKeyRemove()
        {
            Patch(typeof(Relationship), "RemoveRelationship", new Type[] { typeof(Relationship) }, typeof(MkRelHook), "RemoveHook", "RemoveOrig");
            if (sMkDaycare == null) sMkMissing += "DaycareWorkdaySituation.mChildMonitors ";
            else Patch(typeof(DaycareWorkdaySituation), "RemovePerson", new Type[] { typeof(Sim) }, typeof(MkDaycareHook), "RemoveHook", "RemoveOrig");
            if (sMkAssigned == null || sMkCreated == null) sMkMissing += "Service.mSituationsAssignedToSims/mCreatedSims";
            else Patch(typeof(Service), "OnAssignmentFinished", new Type[] { typeof(Situation) }, typeof(MkServiceHook), "FinishedHook", "FinishedOrig");
            sMkMissing = sMkMissing.Trim();
            if (sMkMissing.Length > 0) AppliedLog().Add("missingkeyremove: not found: " + sMkMissing);
        }

        public class MkRelHook
        {
            public static void RemoveHook(Relationship r)
            {
                Dictionary<SimDescription, Dictionary<SimDescription, Relationship>> all = Relationship.sAllRelationships;
                bool done = false;
                try
                {
                    if (r != null && all != null)
                    {
                        SimDescription a = r.SimDescriptionA, b = r.SimDescriptionB;
                        Dictionary<SimDescription, Relationship> ta = null, tb = null;
                        bool missing = a == null || b == null || !all.TryGetValue(a, out ta) | !all.TryGetValue(b, out tb);
                        if (MissingEntryCore.Guard(ShortcutOn("missingkeyremove"), missing))
                        {
                            if (ta != null && b != null) ta.Remove(b);
                            if (tb != null && a != null) tb.Remove(a);
                            PatchCounters()[7605]++;
                            done = true;
                        }
                        else if (missing) PatchCounters()[7608]++;
                    }
                }
                catch (Exception) { PatchCounters()[7609]++; done = false; }
                if (!done) RemoveOrig(r);
            }
            public static void RemoveOrig(Relationship r) { } // receives Relationship.RemoveRelationship
        }

        public class MkDaycareHook
        {
            public void RemoveHook(Sim sim)
            {
                DaycareWorkdaySituation me = (object)this as DaycareWorkdaySituation;
                System.Collections.IDictionary mon = null;  // Dictionary<ulong, DaycareChildMonitor> (the value type is internal)
                bool absent = false;
                try
                {
                    mon = sMkDaycare.GetValue(me) as System.Collections.IDictionary;
                    absent = mon != null && sim != null && sim.SimDescription != null && !mon.Contains(sim.SimDescription.SimDescriptionId);
                }
                catch (Exception) { PatchCounters()[7609]++; absent = false; }
                try { RemoveOrig(sim); }
                catch (KeyNotFoundException)
                {
                    if (!absent) throw;
                    if (!MissingEntryCore.Guard(ShortcutOn("missingkeyremove"), true)) { PatchCounters()[7608]++; throw; }
                    PatchCounters()[7606]++;
                    if (mon.Count == 0 && !me.SituationExited) me.Exit();  // EA's last step, skipped by the throw
                }
            }
            public void RemoveOrig(Sim sim) { } // receives DaycareWorkdaySituation.RemovePerson
        }

        public class MkServiceHook
        {
            public void FinishedHook(Situation assignment)
            {
                try
                {
                    Dictionary<SimDescription, ServiceSituation> assigned = sMkAssigned.GetValue(this) as Dictionary<SimDescription, ServiceSituation>;
                    Dictionary<SimDescription, Sim> created = sMkCreated.GetValue(this) as Dictionary<SimDescription, Sim>;
                    if (assigned != null && created != null)
                    {
                        List<SimDescription> gone = null;
                        foreach (KeyValuePair<SimDescription, ServiceSituation> kv in assigned)
                            if (kv.Value == assignment && kv.Value != null && !kv.Value.IsSocializing && !created.ContainsKey(kv.Key))
                                (gone ?? (gone = new List<SimDescription>())).Add(kv.Key);
                        if (gone != null)
                        {
                            if (MissingEntryCore.Guard(ShortcutOn("missingkeyremove"), true))
                            {
                                foreach (SimDescription d in gone) assigned.Remove(d);
                                PatchCounters()[7607] += gone.Count;
                            }
                            else PatchCounters()[7608]++;
                        }
                    }
                }
                catch (Exception) { PatchCounters()[7609]++; }
                FinishedOrig(assignment);
            }
            public void FinishedOrig(Situation assignment) { } // receives Service.OnAssignmentFinished
        }
    }
}
