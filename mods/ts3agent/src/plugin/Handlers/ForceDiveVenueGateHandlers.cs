using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // divevenuegate_force (repro divevenuegate-force, docs/3020): MetaAutonomyManager.Initialize adds every venue whose tuning
    // gives a Sim a reason, without EA's dive-lot rule (no child; a selectable Sim only with the lot's scuba level).
    //   {op: "setup"}   picks a public, non-dive Lot venue for which the most Sims the dive rule would refuse (children and
    //                   younger, selectable Sims with no scuba skill) have a venue reason by EA's MetaAutonomyTuning overload.
    //   {op: "trigger"} for one synchronous call: marks that lot a dive lot (Lot.mCommercialSubType = kEP10_Diving, raw field,
    //                   no setter side effects), takes it out of every Sim's preferred venues, runs EA's Initialize, notes
    //                   which Sims EA's own dive rule (Sim.HasReasonToGoToVenue(IMetaObject)) refuses yet hold the lot, then
    //                   puts the subtype back and runs Initialize again (the lot is a plain venue again: EA's adds are right).
    //                   The counters are taken right before and after the first Initialize.
    //   {op: "read"}    line "divevenuegate force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceDiveVenueGate() { Dispatcher.Register("divevenuegate_force", ForceDiveVenueGate); }

        static Lot sDvfLot;
        static int sDvfCands, sDvfRefused, sDvfHeld;
        static int[] sDvfBase, sDvfAfter;
        const int kDvfWould = 31760, kDvfFixed = 31761, kDvfErr = 31762;
        static readonly FieldInfo sDvfSub = typeof(Lot).GetField("mCommercialSubType", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo sDvfByTuning = typeof(Sim).GetMethod("HasReasonToGoToVenue", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(MetaAutonomyTuning) }, null);
        static readonly MethodInfo sDvfByVenue = typeof(Sim).GetMethod("HasReasonToGoToVenue", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(IMetaObject) }, null);

        static int[] DvfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kDvfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool DvfLive(Sim s) { return s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.Autonomy != null; }

        // Sims the dive rule refuses on a lot with no scuba buoy (RequiredDivingLevel -1): children and younger, selectable
        // Sims with no scuba skill; and that have a reason for the tuning by EA's tuning overload.
        static int DvfCandidates(MetaAutonomyTuning t)
        {
            int n = 0;
            foreach (Sim s in LotManager.Actors)
            {
                if (!DvfLive(s)) continue;
                bool refused = s.SimDescription.ChildOrBelow || (s.IsSelectable && s.SkillManager != null && s.SkillManager.GetSkillLevel(SkillNames.ScubaDiving) == -1);
                if (refused && (bool)sDvfByTuning.Invoke(s, new object[] { t })) n++;
            }
            return n;
        }

        static object ForceDiveVenueGate(Args a)
        {
            RequireLive();
            if (sDvfSub == null || sDvfByTuning == null || sDvfByVenue == null) throw new McpException("divevenuegate_force: Lot.mCommercialSubType or Sim.HasReasonToGoToVenue not found");
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sDvfLot = null; sDvfCands = 0;
                foreach (IMetaObject v in Sims3.Gameplay.Autonomy.Autonomy.PublicMetaObjects)
                {
                    Lot lot = v as Lot;
                    if (lot == null || lot.IsDivingLot || lot.IsWorldLot) continue;
                    MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(lot.GetMetaAutonomyVenueType());
                    if (t == null) continue;
                    int n = DvfCandidates(t);
                    if (n > sDvfCands) { sDvfCands = n; sDvfLot = lot; }
                }
                if (sDvfLot == null) throw new McpException("divevenuegate_force: no public lot venue that a child or a selectable Sim without scuba skill has a reason for");
                sDvfBase = (int[])DvfCounters().Clone();
                sDvfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["lot"] = sDvfLot.Name; r["lot_id"] = sDvfLot.LotId; r["venue_type"] = sDvfLot.GetMetaAutonomyVenueType().ToString(); r["candidates"] = sDvfCands;
                return r;
            }
            if (sDvfLot == null || sDvfBase == null) throw new McpException("divevenuegate_force: run op setup first");
            if (op == "trigger")
            {
                object old = sDvfSub.GetValue(sDvfLot);
                sDvfRefused = sDvfHeld = 0;
                try
                {
                    sDvfSub.SetValue(sDvfLot, CommercialLotSubType.kEP10_Diving);
                    if (!sDvfLot.IsDivingLot) throw new McpException("divevenuegate_force: the lot did not read as a dive lot");
                    foreach (Sim s in LotManager.Actors) if (DvfLive(s)) s.Autonomy.PreferredVenues.Remove(sDvfLot);
                    sDvfBase = (int[])DvfCounters().Clone();  // deltas of this Initialize only
                    MetaAutonomyManager.Initialize();
                    sDvfAfter = (int[])DvfCounters().Clone();
                    MetaAutonomyTuning tu = MetaAutonomyManager.GetTuning(sDvfLot.GetMetaAutonomyVenueType());
                    foreach (Sim s in LotManager.Actors)
                    {
                        if (!DvfLive(s) || !(bool)sDvfByTuning.Invoke(s, new object[] { tu }) || (bool)sDvfByVenue.Invoke(s, new object[] { sDvfLot })) continue;  // only the dive rule's refusals
                        sDvfRefused++;
                        if (s.Autonomy.PreferredVenues.ContainsKey(sDvfLot)) sDvfHeld++;
                    }
                }
                finally
                {
                    sDvfSub.SetValue(sDvfLot, old);
                }
                MetaAutonomyManager.Initialize();  // the lot is a plain venue again: EA's adds for it are right
                Dictionary<string, object> t = Util.Obj();
                t["refused_by_dive_rule"] = sDvfRefused; t["held_anyway"] = sDvfHeld;
                return t;
            }
            if (op != "read") throw new McpException("divevenuegate_force: op setup|trigger|read");
            if (sDvfAfter == null) throw new McpException("divevenuegate_force: run op trigger before read");
            int would = sDvfAfter[kDvfWould] - sDvfBase[kDvfWould], fix = sDvfAfter[kDvfFixed] - sDvfBase[kDvfFixed], err = sDvfAfter[kDvfErr] - sDvfBase[kDvfErr];
            bool? on = ModOn("divevenuegate");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && sDvfHeld > 0 ? "BROKEN" : fix > 0 && would == 0 && sDvfHeld == 0 && sDvfRefused > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "divevenuegate force (switch " + (on == true ? "on" : "off") + "): lot " + sDvfLot.Name + " made a dive lot for one Initialize: " + sDvfRefused
                + " Sims refused by EA's dive rule, " + sDvfHeld + " of them hold it as a preferred venue; kept " + would + ", removed " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_31760"] = would; res["fixed_31761"] = fix; res["errors_31762"] = err; res["held_anyway"] = sDvfHeld;
            return res;
        }
    }
}
