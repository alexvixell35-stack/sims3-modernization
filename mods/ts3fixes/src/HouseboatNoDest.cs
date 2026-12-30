using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // houseboatnodest (docs/2006, tuning kHouseboatNoDest, default off): LOGGING ONLY. Moves nothing, plans nothing,
    // changes no result. Case (docs/2005 §1, unseenlotobj PR): the two Dregg Sims on the Atlantis houseboat (Isla Paradiso) end every plan with
    // FailedBecauseNoDestinationSpecified in 0 ms whatever the goal, with 0 native plans run, while unstuck's 3-10 m ring plan
    // from the same spot succeeds; the logs never said why. When a Sim's plans from one spot end with no destination
    // kMinPlans times in a row for kMinTargets different goals (HouseboatNoDestCore), three "houseboatnodest:" lines record:
    //   who:   the Sim, its interaction and goal, its spot, level and room, LotCurrent against the lot World.GetLotLocation
    //          gives for that spot (a stale Lot reference or a Sim off its lot), RoutingComponent owner, and the failed
    //          route itself (plan start, start / Sim spot / goal routable for that route, gangway state, water and boat
    //          options, objects ignored);
    //   lot:   when LotCurrent or the goal's lot is a houseboat lot: EA's flag, the native flag, the lot's parent against
    //          the houseboat object, the houseboat's own lot id, status, gangway, jig, the display position of the Sim's
    //          spot, and EA's static houseboat route depth (SimRoutingComponent.CheckAndUpdateForHouseboats skips every
    //          houseboat rewrite once Houseboat.sHouseboatStackDepth passes 10; EA raises and lowers it with no finally);
    //   goal:  the goal object's position, its lot, room and level, routable for the route, its RoutingSlot_0.
    // Called from RouteFailLog.RflPlan (every plan through the plan hooks); one dictionary test when the switch is off.
    // Counters 119204-119211 (HouseboatNoDestCore.kC*).
    public static partial class Fixes
    {
        sealed class HbndRec
        {
            public Vector3 Spot;
            public int Plans;
            public readonly ulong[] Goals = new ulong[HouseboatNoDestCore.kMaxTargets];
            public long LastDump;
        }

        static readonly Dictionary<ulong, HbndRec> sHbndRecs = new Dictionary<ulong, HbndRec>();
        static readonly LineCapCore sHbndCap = new LineCapCore(4, 60000, 60);  // dumps (3 lines each) per minute / per session

        static void HbndPlan(ScriptCore.Route r, Sim sim, RoutePlanResult res)
        {
            if (sim == null) return;
            bool noDest = res.mType == RoutePlanResultType.FailedBecauseNoDestinationSpecified;
            if (!noDest) { if (sHbndRecs.Count != 0) sHbndRecs.Remove(sim.ObjectId.Value); return; }
            if (!ShortcutOn("houseboatnodest")) return;
            int[] c = PatchCounters();
            const int s = HouseboatNoDestCore.kSlot;
            try
            {
                if (sim.HasBeenDestroyed || sim.SimDescription == null) return;
                c[s + HouseboatNoDestCore.kCNoDest]++;
                ulong id = sim.ObjectId.Value;
                HbndRec rec;
                if (!sHbndRecs.TryGetValue(id, out rec))
                {
                    if (sHbndRecs.Count >= HouseboatNoDestCore.kMaxRecs) sHbndRecs.Clear();
                    rec = new HbndRec();
                    rec.Spot = sim.Position;
                    sHbndRecs[id] = rec;
                }
                Vector3 at = sim.Position;
                if (!HouseboatNoDestCore.SameSpot(BuFlat(at, rec.Spot), at.y - rec.Spot.y))
                {
                    rec.Spot = at; rec.Plans = 0; Array.Clear(rec.Goals, 0, rec.Goals.Length);
                }
                rec.Plans++;
                GameObject goal = HbndGoal(r, sim);
                int goals = HouseboatNoDestCore.AddTarget(rec.Goals, goal != null ? goal.ObjectId.Value : HbndCell(r));
                long now = SimClock.CurrentTicks;
                bool cooling = HouseboatNoDestCore.Cooling(now, rec.LastDump, SimClock.ConvertToTicks(HouseboatNoDestCore.kCooldownMinutes, TimeUnit.Minutes));
                if (!HouseboatNoDestCore.Due(rec.Plans, goals, cooling)) return;
                int plans = rec.Plans;
                rec.LastDump = now; rec.Plans = 0; Array.Clear(rec.Goals, 0, rec.Goals.Length);
                if (!sHbndCap.Take(System.Environment.TickCount)) { c[s + HouseboatNoDestCore.kCCapped]++; return; }
                HbndDump(r, sim, goal, plans, goals, c);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[s + HouseboatNoDestCore.kCErrors]++; }
        }

        // The route's destination object, else the interaction's target object.
        static GameObject HbndGoal(ScriptCore.Route r, Sim sim)
        {
            GameObject g = r.DestObj as GameObject;
            if (g != null) return g;
            InteractionInstance ia = sim.CurrentInteraction;
            return ia != null ? ia.Target as GameObject : null;
        }

        // A goal with no object: its 1 m cell (never 0).
        static ulong HbndCell(ScriptCore.Route r)
        {
            Vector3 p = r.GetApproximateOriginalDestination();
            if (!BuValid(p)) return 1UL;
            unchecked { return ((ulong)(uint)(int)Math.Floor(p.x) << 32) ^ (uint)(int)Math.Floor(p.z) ^ 0x8000000000000000UL; }
        }

        static void HbndDump(ScriptCore.Route r, Sim sim, GameObject goal, int plans, int goals, int[] c)
        {
            const int s = HouseboatNoDestCore.kSlot;
            c[s + HouseboatNoDestCore.kCDump]++;
            Vector3 at = sim.Position;
            Lot cur = sim.LotCurrent;
            LotLocation loc = LotLocation.Invalid;
            ulong lotAt = World.GetLotLocation(at, ref loc);
            bool stale = cur != null && !cur.IsWorldLot ? cur.LotId != lotAt : lotAt != 0;
            if (stale) c[s + HouseboatNoDestCore.kCLotStale]++;
            Vector3 start = r.GetPlanStartPoint();
            bool startOk = BuValid(start) && r.IsPointRoutable(start);
            if (BuValid(start) && !startOk) c[s + HouseboatNoDestCore.kCStartBad]++;  // a failed Plan leaves no plan start (Infinity): not counted
            Vector3 dest = r.GetApproximateOriginalDestination();
            bool destOk = BuValid(dest) && r.IsPointRoutable(dest);
            if (BuValid(dest) && !destOk) c[s + HouseboatNoDestCore.kCGoalBad]++;
            LotLocation dloc = LotLocation.Invalid;
            ulong destLot = BuValid(dest) ? World.GetLotLocation(dest, ref dloc) : 0UL;
            ObjectGuid[] ign = r.GetObjectsToIgnoreForRoute();
            RoutingComponent rc = sim.RoutingComponent;
            InteractionInstance ia = sim.CurrentInteraction;
            string head = "houseboatnodest: " + sim.FullName + " 0x" + sim.SimDescription.SimDescriptionId.ToString("X") + " " + BuWho(sim)
                + ", " + (ia != null ? ia.GetType().Name : "no interaction") + " > " + (goal != null ? goal.GetType().Name : "no object") + ", ";
            DiagLine(head + plans + " no-destination plans in a row, " + goals + " goals, at " + V(at) + " level " + sim.Level + " room " + sim.RoomId
                + "; lot current " + HbndLotName(cur) + ", lot at the spot 0x" + lotAt.ToString("X") + " room " + loc.mRoom + " level " + loc.mLevel + (stale ? " (STALE)" : "")
                + "; routing owner " + (rc == null ? "none" : ReferenceEquals(rc.Owner, sim) ? "ok" : "OTHER") + ", route " + r.Handle.ToString("X8")
                + " start " + (BuValid(start) ? V(start) + (startOk ? " routable" : " NOT routable") : "unset") + ", spot " + (r.IsPointRoutable(at) ? "routable" : "NOT routable")
                + ", goal " + V(dest) + " lot 0x" + destLot.ToString("X") + " room " + dloc.mRoom + " level " + dloc.mLevel + (destOk ? " routable" : " NOT routable")
                + ", gangway state " + r.GetGangwayRouteState() + ", water " + (r.GetOption(Route.RouteOption.EnableWaterPlanning) ? 1 : 0)
                + " as boat " + (r.GetOption2(Route.RouteOption2.EnablePlanningAsBoat) ? 1 : 0) + ", ignored " + (ign != null ? ign.Length : 0)
                + ", dest obj " + (r.DestObj != null ? (r.DestObjInvalid ? "invalid" : "set") : "none") + ", " + (UfWhy(sim) != 0 ? "seen" : "unseen"));

            Lot boatLot = cur != null && cur.IsHouseboatLot() ? cur : null;
            if (boatLot == null && destLot != 0) { Lot dl = LotManager.GetLot(destLot); if (dl != null && dl.IsHouseboatLot()) boatLot = dl; }
            if (boatLot != null)
            {
                c[s + HouseboatNoDestCore.kCDumpBoat]++;
                DiagLine(head + "lot " + HbndBoatFacts(boatLot, at));
            }
            if (goal != null)
            {
                Vector3 gp = goal.Position;
                LotLocation gloc = LotLocation.Invalid;
                ulong gLot = World.GetLotLocation(gp, ref gloc);
                Vector3 slot0 = Vector3.Invalid;
                try { slot0 = goal.GetPositionOfSlot(Slot.RoutingSlot_0); }
                catch (ResetException) { throw; }
                catch (Exception) { }
                Lot gcur = goal.LotCurrent;
                DiagLine(head + "goal at " + V(gp) + (goal.InWorld ? "" : " NOT in world") + ", lot current " + (gcur != null ? "0x" + gcur.LotId.ToString("X") : "none")
                    + ", lot at the spot 0x" + gLot.ToString("X") + " room " + gloc.mRoom + " level " + gloc.mLevel + (r.IsPointRoutable(gp) ? " routable" : " NOT routable")
                    + ", RoutingSlot_0 " + (BuValid(slot0) ? V(slot0) + (r.IsPointRoutable(slot0) ? " routable" : " NOT routable") : "none")
                    + ", parent " + (goal.Parent != null ? goal.Parent.GetType().Name : "none") + ", " + BuFlat(gp, at).ToString("0.0") + " m away");
            }
        }

        static string HbndLotName(Lot lot)
        {
            if (lot == null) return "none";
            if (lot.IsWorldLot) return "world lot";
            return "0x" + lot.LotId.ToString("X") + " " + lot.Name + (lot.IsHouseboatLot() ? " (houseboat)" : "");
        }

        static string HbndBoatFacts(Lot lot, Vector3 at)
        {
            ulong id = lot.LotId;
            Houseboat hb = lot.GetHouseboat();
            ObjectGuid parent = World.GetHouseboatParent(id);
            Vector3 disp;
            bool dispOk = World.GetWorldToHouseboatDisplayPosition(id, at, out disp);
            string t = HbndLotName(lot) + ": native houseboat lot " + (World.IsHouseboatLot(id) ? "yes" : "NO") + ", parented " + (lot.IsParentedToHouseboat() ? "yes" : "NO")
                + ", native parent " + (parent.IsValid ? parent.Value.ToString("X") : "none") + ", spot display " + (dispOk ? V(disp) : "none")
                + ", route depth " + Houseboat.sHouseboatStackDepth + "; houseboat ";
            if (hb == null) return t + "NONE";
            Lot own = hb.GetHouseboatLot();
            return t + hb.GetType().Name + " " + hb.ObjectId.Value.ToString("X") + (hb.HasBeenDestroyed ? " DESTROYED" : "") + (hb.InWorld ? "" : " NOT in world")
                + (parent.IsValid && parent != hb.ObjectId ? " (NOT the native parent)" : "") + ", at " + V(hb.Position) + ", " + hb.CurrentStatus
                + ", its lot 0x" + hb.GetHouseboatLotId().ToString("X") + (own == lot ? "" : " (NOT this lot)") + ", gangway " + (hb.GetPortGangway() != null ? "yes" : "no")
                + ", jig " + (hb.GetHouseboatJig() != null ? "yes" : "NO");
        }
    }
}
