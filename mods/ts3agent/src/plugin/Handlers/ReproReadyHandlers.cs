using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Agent
{
    // repro_ready {npcs?: 3}: makes the people a forced repro looks for, when its own set-up found none (test saves only). repro.ts calls it when a
    // *_force step answers "no idle adult NPC on a lot", "nobody awake at home" and the like, and then asks the step again (setup-retry.ts).
    //   1. somebody is selected;
    //   2. one teen or older human of the active household is awake, inside, at home: else one is woken or teleported in;
    //   3. at least `npcs` plain adult NPCs (no service, role, occult body or pregnancy) are awake on a lot: else sleeping ones are woken, and
    //      ones on the street, or ones who are not in the world, come to the ground outside the active home.
    // Waking and moving use SetupSimsAt, the setup_sims steps (EA's Teleport Me Here, motives full). They take a few ticks: `ready` tells when all
    // three hold, so the caller polls. Never needs luck, a time of day or a clock jump.
    public static partial class Handlers
    {
        static void RegisterReproReady() { Dispatcher.Register("repro_ready", ReproReady); }

        static bool RrHome(Sim s)
        {
            return RrUsable(s) && s.IsAtHome && !s.IsSleeping && s.RoomId != 0;
        }

        static bool RrUsable(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription != null && s.SimDescription.TeenOrAbove && s.InteractionQueue != null && !s.SimInRabbitHolePosture;
        }

        static bool RrPlainNpc(SimDescription d)
        {
            return d != null && d.IsValidDescription && d.IsHuman && d.YoungAdultOrAbove && !d.Elder && !d.IsPregnant && !d.IsGhost && !d.IsRobot && !d.IsMummy && !d.IsImaginaryFriend && !d.IsNeverSelectable
                && d.DeathStyle == SimDescription.DeathType.None && d.AssignedRole == null && d.CreatedByService == null && d.Household != null && d.Household != Household.ActiveHousehold && !d.Household.IsSpecialHousehold;
        }

        static bool RrNpcReady(Sim s) { return s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Parent == null; }

        // A spot on the lot where a Sim can stand and from where he can leave: inside a room, or on the ground outside. s: who will stand there, null = nobody
        // yet (the selected Sim's rights are used for the plan).
        static bool RrSpot(Lot lot, Sim s, bool inside, out Vector3 spot)
        {
            Sim by = s ?? PlumbBob.SelectedActor;
            for (int i = 0; i < 60; i++)
            {
                // outside only on floor 0: without a floor EA also answers with a spot in the air above the ground (r22-gc1: a leader 3 m up, no plan of hers worked)
                spot = inside ? lot.GetRandomPosition(true, false, TerrainType.LotFloor) : lot.GetRandomPosition(false, true, TerrainType.LotTerrain, (sbyte)0);
                if (spot == Vector3.Invalid || (World.GetRoomId(spot) != 0) != inside) continue;
                if (!inside && Math.Abs(spot.y - World.GetTerrainHeight(spot.x, spot.z)) > 0.5f) continue;
                if (by != null && by.IsPointInLotSafelyRoutable(lot, spot) && RrLeaves(lot, by, spot)) return true;
            }
            spot = Vector3.Invalid;
            return false;
        }

        // Does a plan from the spot reach the front door or the mailbox of the lot? A lot with neither has only the test above.
        static bool RrLeaves(Lot lot, Sim by, Vector3 spot)
        {
            Route way = by.SimRoutingComponent.CreateRouteAsAdult();
            way.DoRouteFail = false;
            bool any = false;
            foreach (GameObject goal in new GameObject[] { lot.FindFrontDoor(), lot.FindMailbox() })
            {
                if (goal == null) continue;
                any = true;
                RadialRangeDestination d = new RadialRangeDestination();
                d.mCenterPoint = goal.Position;
                d.mfMinRadius = 0f;
                d.mfMaxRadius = 3f;
                way.AddDestination(d);
            }
            if (!any) return true;
            way.PlanFromPoint(spot);
            return way.PlanResult.Succeeded();
        }

        static void RrBring(Sim s, Lot lot, bool inside, List<object> did)
        {
            Vector3 spot;
            if (!RrSpot(lot, s, inside, out spot)) { did.Add(s.FullName + ": no free spot"); return; }
            did.AddRange(SetupSimsAt(new List<Sim>(new Sim[] { s }), lot, spot, true, true, false, true));
        }

        static object ReproReady(Args a)
        {
            RequireLive();
            Household hh = Household.ActiveHousehold;
            if (hh == null || hh.LotHome == null) throw new McpException("repro_ready: no active household with a home lot");
            Lot home = hh.LotHome;
            int want = (int)a.Long("npcs", 3);
            List<object> did = new List<object>();
            Sim at = null, any = null;
            foreach (Sim s in hh.Sims)
            {
                if (!RrUsable(s)) continue;
                if (RrHome(s)) { at = s; break; }
                // somebody already on the way (a teleport asked for by the last call) stays the choice
                if (any == null || s.InteractionQueue.HasInteractionOfType(typeof(Terrain.TeleportMeHere))) any = s;
            }
            if (PlumbBob.SelectedActor == null && (at ?? any) != null) { Util.SelectGuard(at ?? any, a); PlumbBob.ForceSelectActor(at ?? any); did.Add("selected " + (at ?? any).FullName); }
            if (at == null && any != null && !any.InteractionQueue.HasInteractionOfType(typeof(Terrain.TeleportMeHere))) RrBring(any, home, true, did);
            int npcs = 0;
            List<Sim> spare = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!RrUsable(s) || !RrPlainNpc(s.SimDescription) || s.Service != null) continue;
                if (RrNpcReady(s)) npcs++; else if (s.Parent == null) spare.Add(s);
            }
            int moving = 0;
            foreach (Sim s in spare)
            {
                if (npcs + moving >= want) break;
                moving++;
                if (!s.InteractionQueue.HasInteractionOfType(typeof(Terrain.TeleportMeHere))) RrBring(s, home, false, did);
            }
            if (npcs + moving < want)
                foreach (Household h in new List<Household>(Household.sHouseholdList))
                {
                    if (h == null || h.LotHome == null || h.IsPreviousTravelerHousehold) continue;
                    foreach (SimDescription d in new List<SimDescription>(h.SimDescriptions))
                    {
                        Vector3 spot;
                        if (npcs + moving >= want) break;
                        if (!RrPlainNpc(d) || d.CreatedSim != null || !RrSpot(home, null, false, out spot)) continue;
                        if (d.Instantiate(spot) != null) { moving++; did.Add(d.FullName + ": put into the world"); }
                    }
                    if (npcs + moving >= want) break;
                }
            Dictionary<string, object> r = Util.Obj();
            r["ready"] = at != null && npcs >= want;
            r["home"] = at != null ? at.FullName : null;
            r["npcs"] = npcs;
            r["did"] = did;
            return r;
        }
    }
}
