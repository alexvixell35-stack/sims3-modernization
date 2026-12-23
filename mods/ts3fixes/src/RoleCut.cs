using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // rolecutarrive / rolecutagain (docs/12130, both ON). OUR bug, released in v0.3.6: UnseenFallback cuts the route plan of an
    // unseen Sim after 150 ms. A bartender who stands upstairs in another building needs longer, so each of his Tend runs is cut
    // and fails; EA's role pushes Tend again (40-52 sim-minutes), it is cut again, and the bar has nobody who mixes drinks.
    //  rolecutarrive: the recovery after the cut (UfCutRecover) needs a point on the open ground on the straight line 8-15 m before
    //    the goal or exactly the lot's entry point, and gave up without a word when there is none (also in the medium tier when
    //    the Sim stands indoors: no ghost line starts there). For a Sim with an active role whose goal is on its workplace's lot
    //    the lot's arrival places are tried next: a free spot outdoors at the front door, outdoors at the lot entry (mailbox, else
    //    the lot's position, as EA's Lot.EntryPoint), then in the room of the workplace, when the Sim can leave that room on its
    //    own rights. Then the same stand-still hold for the walk time, the same checks after it (neither Sim nor spot seen) and a
    //    real plan for the rest. Nothing found = one line with the reason per place.
    //  rolecutagain: only when that did not work: the role Sim's next plan to the workplace runs once per 6 sim-hours with the
    //    limit of an NPC the player sees (KdSeenNpcCeilMs, 2 s) instead of 150 ms. Never uncut. Cost: up to 2 s of route lock.
    // Never for a Sim of the player's household (UfTierOf, UfWhy 0) and never in view. Roles without a workplace stay as before.
    // Counters: the block comment at kRlc below.
    public static partial class Fixes
    {
        // [109600] arrival places asked, [109601] would (rolecutarrive off), [109602] outdoor spot found, [109603] workplace room
        // spot found, [109604] hand-off point used without a ghost line, [109605] nothing found, [109606] placed;
        // [109607] cuts remembered, [109608] would (rolecutagain off), [109609] plans with the longer limit, [109610] of those
        // succeeded, [109611] of those failed, [109612] errors
        const int kRlc = 109600;
        const float kRlcDoorM = 6f, kRlcEntryM = 15f, kRlcLevelM = 0.5f;  // our search radii; same level as the place asked for
        const int kRlcLogMax = 200;
        static int sRlcLogged;
        static readonly RoleCutMemo sRlcMemo = new RoleCutMemo(SimClock.ConvertToTicks(6f, TimeUnit.Hours));
        static ulong sRlcForce;       // forced repro only (RoleCutCheck): this Sim's marked plan to its workplace counts as cut
        static bool sRlcForceNone;    // forced repro only: no arrival place is found

        static readonly int[] sRlcOwn = new int[13];  // forced repro only: the same counters, of the forced Sim alone
        static int sRlcOwnCuts;                       // forced repro only: his plans that were ended as cut

        static void RlcCount(Sim sim, int i)
        {
            PatchCounters()[kRlc + i]++;
            if (sRlcForce != 0 && sim != null && sim.ObjectId.Value == sRlcForce) sRlcOwn[i]++;
        }

        static void ApplyRoleCut()
        {
            World.OnWorldLoadFinishedEventHandler -= RlcWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += RlcWorldLoaded;
        }
        static void RlcWorldLoaded(object sender, EventArgs e) { sRlcMemo.Clear(); sRlcForce = 0; sRlcForceNone = false; RlcForget(); }

        static void RlcLine(string s) { if (sRlcLogged < kRlcLogMax) { sRlcLogged++; DiagLine(s); } }

        // the workplace of a Sim on duty that is on another lot, when `dest` is on that workplace's lot; else null
        static IRoleGiver RlcWork(Sim sim, Vector3 dest)
        {
            if (sim == null || sim.SimDescription == null || sim.SimDescription.IsPet || IsPlayerSim(sim)) return null;
            Role role = sim.SimDescription.AssignedRole as Role;
            if (role == null || !role.IsActive) return null;
            IRoleGiver g = role.RoleGivingObject;
            if (g == null || !g.InWorld) return null;
            Lot lot = g.LotCurrent;
            if (lot == null || lot.IsWorldLot || lot == sim.LotCurrent || LotManager.GetLotAtPoint(dest) != lot) return null;
            return g;
        }

        // why a found spot is no arrival place, null = it is one
        static string RlcRefuse(Lot lot, Vector3 at, float y, bool outdoors)
        {
            if (LotManager.GetLotAtPoint(at) != lot) return "off the lot";
            if (Math.Abs(at.y - y) > kRlcLevelM) return "other level";
            if (LotManager.RoomIdIsOutside(World.GetRoomId(at)) != outdoors) return outdoors ? "indoors" : "outdoors";
            return UfGoalUnseen(at) ? null : "in view";
        }

        static string RlcSearch(Sim sim, Lot lot, Vector3 near, int room, float radius, out Vector3 at)
        {
            Vector3 fwd;
            at = Vector3.Invalid;
            if (near == Vector3.Invalid || near == Vector3.OutOfWorld) return "none";
            World.FindGoodLocationParams p = new World.FindGoodLocationParams(near);  // EA's defaults: empty tiles, routable
            p.RequiredRoomID = room;
            p.MaximumSearchRadius = radius;
            if (!GlobalFunctions.FindGoodLocation(sim, p, out at, out fwd)) { at = Vector3.Invalid; return "no free spot"; }
            return RlcRefuse(lot, at, near.y, LotManager.RoomIdIsOutside(room));
        }

        static Vector3 RlcLotEntry(Lot lot)
        {
            Mailbox box = lot.FindMailbox();
            if (box != null) return box.GetPositionOfSlot(box.GetAnyRoutingSlot());
            Vector3 v = lot.Position;
            v.y = World.GetTerrainHeight(v.x, v.z);
            return v;
        }

        // the cut plan of a role Sim ended without recovery: its next plan to the workplace may run longer
        static void RlcCut(Sim sim, Vector3 dest)
        {
            try
            {
                IRoleGiver g = RlcWork(sim, dest);
                if (g == null) return;
                if (!ShortcutOn("rolecutagain")) { RlcCount(sim, 8); return; }
                if (sRlcMemo.Cut(sim.ObjectId.Value, g.LotCurrent.LotId, SimClock.CurrentTicks, System.Environment.TickCount)) RlcCount(sim, 7);
            }
            catch (ResetException) { throw; }
            catch (Exception) { RlcCount(sim, 12); }
        }

        // asked with rolecutagain on, for an own-task Route.Plan of an unseen Sim outside the household only
        static bool RlcAgain(Sim sim, Vector3 dest)
        {
            try
            {
                IRoleGiver g = RlcWork(sim, dest);
                if (g == null || !sRlcMemo.Take(sim.ObjectId.Value, g.LotCurrent.LotId, SimClock.CurrentTicks, System.Environment.TickCount)) return false;
                RlcCount(sim, 9);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { RlcCount(sim, 12); return false; }
        }
        static void RlcAgainDone(Sim sim, RoutePlanResult r, int ms)
        {
            bool ok = r.mType == RoutePlanResultType.Succeeded;
            RlcCount(sim, ok ? 10 : 11);
            RlcLine("rolecutagain: " + (sim != null ? sim.FullName : "?") + ", plan to the workplace with the longer limit " + (ok ? "succeeded" : "failed, " + r.mType) + ", " + ms + " ms");
        }

        public partial class RouteBackoffHook
        {
            // handOff = the usual hand-off point when only the ghost line to it was refused, else Invalid
            bool RlcArrive(Sim sim, Vector3 dest, Vector3 handOff, out Vector3 at)
            {
                at = Vector3.Invalid;
                try
                {
                    IRoleGiver g = RlcWork(sim, dest);
                    if (g == null) return false;
                    RlcCount(sim, 0);
                    if (!ShortcutOn("rolecutarrive")) { RlcCount(sim, 1); return false; }
                    if (sRlcForceNone && sRlcForce == sim.ObjectId.Value) { RlcCount(sim, 5); return false; }
                    if (handOff != Vector3.Invalid) { at = handOff; RlcCount(sim, 4); return true; }
                    Lot lot = g.LotCurrent;
                    string door = "-", entry = "-", room = "-", all = !HouseboatOk(lot) ? "boat under way" : UfLotSeen(lot) ? "in view" : null;
                    if (all == null)
                    {
                        Door front = lot.FindFrontDoor();
                        door = front == null ? "no front door" : RlcTry(sim, lot, lot.EntryPoint(), 0, kRlcDoorM, out at);
                        if (door == null) { RlcCount(sim, 2); return true; }
                        entry = RlcTry(sim, lot, RlcLotEntry(lot), 0, kRlcEntryM, out at);
                        if (entry == null) { RlcCount(sim, 2); return true; }
                        int id = g.RoomId, n;
                        bool outside = LotManager.RoomIdIsOutside(id);
                        room = TombRoomManager.IsPointInATombOrHiddenRoom(g.Position) || lot.IsRoomHidden(id) ? "hidden room"
                            : !outside && HrReachesOutside(lot, id, sim, out n) != true ? "no way out for him"
                            : RlcTry(sim, lot, g.Position, id, kRlcEntryM, out at);
                        if (room == null) { RlcCount(sim, outside ? 2 : 3); return true; }
                    }
                    at = Vector3.Invalid;
                    RlcCount(sim, 5);
                    RlcLine("rolecutarrive: " + sim.FullName + " (" + g.GetType().Name + "), no arrival place at " + lot.Name + ": "
                        + (all != null ? "lot " + all : "front door " + door + ", lot entry " + entry + ", workplace " + room));
                }
                catch (ResetException) { throw; }
                catch (Exception e) { at = Vector3.Invalid; RlcCount(sim, 12); RlcLine("rolecutarrive: error " + e.GetType().Name); }
                return false;
            }

            string RlcTry(Sim sim, Lot lot, Vector3 near, int room, float radius, out Vector3 at)
            {
                string no = RlcSearch(sim, lot, near, room, radius, out at);
                return no ?? (IsPointRoutable(at) ? null : "not routable");
            }
        }
    }
}
