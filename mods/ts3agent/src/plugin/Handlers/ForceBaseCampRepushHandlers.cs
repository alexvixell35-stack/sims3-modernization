using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // basecamprepush_force (repro basecamprepush-force, docs/2583): makes EA's FutureHobo.SimulateRole night branch run twice
    // on one NPC in any world. Test set-up only, with EA's own objects: a commercial lot far from the Sim is tagged as the
    // future base camp (Lot.mCommercialSubType, restored by op cleanup), and a FutureHobo role object for the NPC is made
    // active (mSim, mIsActive set; not started, not given to the RoleManager, no trait added). op setup calls EA's
    // SimulateRole once (EA pushes VisitCommunityLot A to the camp), op trigger calls it again (EA's next role tick), op read
    // says whether A is still the Sim's trip. Needs the clock between 22:00 and 06:00 (EA's night window).
    public static partial class Handlers
    {
        static void RegisterForceBaseCampRepush() { Dispatcher.Register("basecamprepush_force", ForceBaseCampRepush); }

        const int kBcfKept = 13630, kBcfErrors = 13632, kBcfWould = 14520;
        static Lot sBcfCamp;
        static CommercialLotSubType sBcfOldType;
        static FutureHobo sBcfRole;
        static Sim sBcfSim;
        static InteractionInstance sBcfTrip;
        static readonly List<ulong> sBcfUsed = new List<ulong>();
        static int[] sBcfBase = new int[3];

        static int[] BcfCounters() { return AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[]; }
        static int BcfAt(int slot) { int[] c = BcfCounters(); return c != null && c.Length > slot ? c[slot] : 0; }
        static readonly FieldInfo sBcfSubType = typeof(Lot).GetField("mCommercialSubType", BindingFlags.Instance | BindingFlags.NonPublic);

        static List<InteractionInstance> BcfTrips()
        {
            List<InteractionInstance> list = new List<InteractionInstance>();
            if (sBcfSim == null || sBcfSim.InteractionQueue == null) return list;
            foreach (InteractionInstance ii in sBcfSim.InteractionQueue.InteractionList)
            {
                VisitCommunityLot v = ii as VisitCommunityLot;
                if (v != null && v.Target == sBcfCamp) list.Add(ii);
            }
            return list;
        }

        static void BcfRestore()
        {
            if (sBcfSim != null && sBcfSim.InteractionQueue != null)
                foreach (InteractionInstance ii in BcfTrips()) sBcfSim.InteractionQueue.CancelInteraction(ii.Id, ExitReason.CanceledByScript);
            if (sBcfCamp != null && sBcfSubType != null) sBcfSubType.SetValue(sBcfCamp, sBcfOldType);
            sBcfCamp = null; sBcfRole = null; sBcfSim = null; sBcfTrip = null;
        }

        // basecamprepush_force {op: "setup" | "trigger" | "read" | "cleanup"}
        static object ForceBaseCampRepush(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "cleanup") { BcfRestore(); sBcfUsed.Clear(); r["line"] = "basecamprepush force: cleaned up"; return r; }
            bool? on = ModOn("basecamprepush");
            if (on == null) throw new McpException("basecamprepush_force: ts3fixes is not loaded");
            if (op == "setup")
            {
                BcfRestore();
                if (sBcfSubType == null) throw new McpException("basecamprepush_force: Lot.mCommercialSubType not found");
                if (!SimClock.IsTimeBetweenTimes(SimClock.Hours24, 22f, 6f))
                    throw new McpException("basecamprepush_force: the clock must be between 22:00 and 06:00 (EA's night window), now " + SimClock.Hours24);
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    SimDescription sd = s.SimDescription;
                    if (sd == null || !s.InWorld || s.HasBeenDestroyed || !sd.IsHuman || sd.ChildOrBelow || sd.Household == null
                        || sd.Household == Household.ActiveHousehold || s.IsPerformingAService || s.LotCurrent == null
                        || sBcfUsed.Contains(sd.SimDescriptionId) || s.InteractionQueue == null) continue;
                    pick = s;
                    break;
                }
                if (pick == null) throw new McpException("basecamprepush_force: no NPC (teen or older, not the active household, on a lot) in the world");
                Lot camp = null;
                foreach (Lot l in LotManager.AllLots)
                    if (l != null && l.CommercialLotSubType == CommercialLotSubType.kEP11_BaseCampFuture) { camp = l; break; }  // EA's own pick
                if (camp == null)
                {
                    float best = -1f;
                    foreach (Lot l in LotManager.AllLots)
                    {
                        if (l == null || l.IsWorldLot || l.LotType != LotType.Commercial || l == pick.LotCurrent) continue;
                        float d = (l.GetCenterPosition() - pick.Position).Length();
                        if (d > best) { best = d; camp = l; }
                    }
                    if (camp == null) throw new McpException("basecamprepush_force: no commercial lot to tag as the base camp");
                    sBcfOldType = (CommercialLotSubType)sBcfSubType.GetValue(camp);
                    sBcfSubType.SetValue(camp, CommercialLotSubType.kEP11_BaseCampFuture);
                }
                else sBcfOldType = CommercialLotSubType.kEP11_BaseCampFuture;
                if (pick.LotCurrent == camp) throw new McpException("basecamprepush_force: " + pick.FullName + " is already on the camp lot");
                sBcfCamp = camp;
                sBcfSim = pick;
                sBcfUsed.Add(pick.SimDescription.SimDescriptionId);
                pick.InteractionQueue.CancelAllInteractions();
                sBcfRole = new FutureHobo();
                FieldInfo fSim = typeof(Role).GetField("mSim", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo fActive = typeof(Role).GetField("mIsActive", BindingFlags.Instance | BindingFlags.NonPublic);
                if (fSim == null || fActive == null) throw new McpException("basecamprepush_force: Role.mSim / mIsActive not found");
                fSim.SetValue(sBcfRole, pick.SimDescription);
                fActive.SetValue(sBcfRole, true);
                sBcfBase[0] = BcfAt(kBcfWould); sBcfBase[1] = BcfAt(kBcfKept); sBcfBase[2] = BcfAt(kBcfErrors);
                sBcfRole.SimulateRole(30f);  // EA's first night tick: cancel + push the trip
                List<InteractionInstance> trips = BcfTrips();
                if (trips.Count == 0) throw new McpException("basecamprepush_force: EA's SimulateRole queued no VisitCommunityLot for " + pick.FullName);
                sBcfTrip = trips[0];
                r["line"] = "basecamprepush force setup (switch " + (on.Value ? "on" : "off") + "): " + pick.FullName + " on " + pick.LotCurrent.Name
                    + ", camp " + camp.Name + " (" + (int)(camp.GetCenterPosition() - pick.Position).Length() + " m), trip queued";
                return r;
            }
            if (sBcfRole == null || sBcfSim == null) throw new McpException("basecamprepush_force: run op setup first");
            if (op == "trigger")
            {
                sBcfRole.SimulateRole(30f);  // EA's next role tick (RoleManagerTask, every ~30 sim-min)
                r["line"] = "basecamprepush force trigger (switch " + (on.Value ? "on" : "off") + "): second SimulateRole done";
                return r;
            }
            if (op != "read") throw new McpException("basecamprepush_force: op must be setup, trigger, read or cleanup");
            List<InteractionInstance> now = BcfTrips();
            bool kept = now.Contains(sBcfTrip);
            int others = now.Count - (kept ? 1 : 0);
            int dWould = BcfAt(kBcfWould) - sBcfBase[0], dKept = BcfAt(kBcfKept) - sBcfBase[1], dErr = BcfAt(kBcfErrors) - sBcfBase[2];
            string verdict = kept && others == 0 ? "FIXED" : !kept ? "BROKEN" : "NOBUG";
            r["line"] = "basecamprepush force (switch " + (on.Value ? "on" : "off") + "): " + sBcfSim.FullName + " first trip "
                + (kept ? "kept" : "cancelled") + ", other trips " + others + ", would +" + dWould + ", fixed +" + dKept + ", errors +" + dErr
                + "; verdict: " + verdict;
            r["would"] = dWould; r["fixed"] = dKept; r["errors"] = dErr;
            return r;
        }
    }
}
