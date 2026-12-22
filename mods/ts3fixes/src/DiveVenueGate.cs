using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // divevenuegate (tuning kDiveVenueGate, ON by default, restores EA intent; docs/3020).
    //
    // [verified, decompiled Sims3.Gameplay.Autonomy.MetaAutonomyManager, Sims3.Gameplay.Actors.Sim] A Sim's preferred venues
    // (Autonomy.PreferredVenues, the venue score bonus of MetaAutonomyTuning) come from Sim.HasReasonToGoToVenue. Its
    // IMetaObject overload holds EA's dive-lot rule first (a dive lot: never a child or younger; a selectable Sim only with
    // the lot's scuba level), then asks the MetaAutonomyTuning overload. UpdatePreferredVenuesForSim (trait, skill, career
    // changes, Sim.OnStartup) uses the IMetaObject overload; MetaAutonomyManager.Initialize (AutonomyManager.Startup at world
    // load, and RabbitHole.Dispose at any time) loops venues x LotManager.Actors with the tuning overload only and adds, so it
    // puts dive lots back into children's and unskilled selectable Sims' preferred venues until their next trait or skill change.
    // UpdateForMetaObject has the same shape but its one caller passes a rabbit hole proxy, never a Lot: no dive lot reaches it.
    // Fix: after EA's Initialize, every dive lot among the public meta objects is tested with EA's own IMetaObject overload for
    // each Sim that has it, and removed where EA's rule says no (what UpdatePreferredVenuesForSim would leave). No dive lot in
    // the world (every world but Isla Paradiso): one pass over the public meta objects, nothing else.
    //
    // Counters: [31760] would (a dive lot EA's rule refuses left in place, runtime switch off), [31761] fixed (removed),
    // [31762] errors. Check: DiveVenueGateChecks.cs.
    public static partial class Fixes
    {
        const int kDvgWould = 31760, kDvgFixed = 31761, kDvgErrors = 31762;
        static MethodInfo sDvgReason;  // Sim.HasReasonToGoToVenue(IMetaObject) (internal)

        static void ApplyDiveVenueGate()
        {
            if (!ShortcutOn("divevenuegate")) return;
            sDvgReason = typeof(Sim).GetMethod("HasReasonToGoToVenue", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(IMetaObject) }, null);
            if (sDvgReason == null) { AppliedLog().Add("DiveVenueGate: Sim.HasReasonToGoToVenue(IMetaObject) not found, not patched"); return; }
            Patch(typeof(MetaAutonomyManager), "Initialize", Type.EmptyTypes, typeof(DvgHook), "InitHook", "InitOrig");
        }

        // EA's own dive-lot rule plus venue reason for this Sim and lot.
        static bool DvgReason(Sim s, IMetaObject venue)
        {
            return (bool)sDvgReason.Invoke(s, new object[] { venue });
        }

        // Pure (also used by the check): is a dive lot that EA's rule refuses left in place? Only with the switch off.
        internal static bool DvgKeep(bool eaRuleSaysYes, bool on)
        {
            return eaRuleSaysYes || !on;
        }

        // The pass after EA's Initialize; returns the entries EA's rule refuses (removed when on).
        static int DvgSweep(bool on, int[] c)
        {
            int refused = 0;
            List<Sim> drop = null;
            foreach (IMetaObject v in Sims3.Gameplay.Autonomy.Autonomy.PublicMetaObjects)
            {
                Lot lot = v as Lot;
                if (lot == null || !lot.IsDivingLot) continue;
                foreach (Sim a in LotManager.Actors)
                {
                    if (a == null || a.HasBeenDestroyed || a.Autonomy == null || !a.Autonomy.PreferredVenues.ContainsKey(v)) continue;
                    bool yes = DvgReason(a, v);
                    if (yes) continue;
                    refused++;
                    if (DvgKeep(yes, on)) { if (c != null) c[kDvgWould]++; continue; }
                    if (drop == null) drop = new List<Sim>();
                    drop.Add(a);
                }
                if (drop == null) continue;
                foreach (Sim a in drop)
                {
                    a.Autonomy.PreferredVenues.Remove(v);  // EA's RemoveSimFromVenue
                    if (c != null) c[kDvgFixed]++;
                }
                drop.Clear();
            }
            return refused;
        }

        public class DvgHook
        {
            public static void InitHook()
            {
                InitOrig();
                if (sDvgReason == null || OnWorker()) return;
                int[] c = PatchCounters();
                try { DvgSweep(ShortcutOn("divevenuegate"), c); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kDvgErrors]++; }
            }
            public static void InitOrig() { } // receives MetaAutonomyManager.Initialize's original body
        }
    }
}
