using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Forced repro and soak reading of rolecutarrive / rolecutagain (docs/12130), agent reflect_call Ts3Fixes.Fixes.RoleCutCheck.
    //  "setup"        an NPC on duty (bartender first) whose workplace is on another, unseen lot is put in a room above the ground
    //                 floor of a third lot (an apartment building first), unseen; that room must have a way out for him. Asked
    //                 again until "ready": his old interactions are cancelled first and he is moved only when he does nothing
    //  "setup same"   the same Sim, room and workplace again, for the second arm
    //  "push arrive"  his marked plan to the workplace counts as cut (the search itself runs as always), then EA's own
    //                 PushRoleStartingInteraction. The usual hand-off point on the straight line is left out for him: with one
    //                 the bug does not show. "push none" = the same and no arrival place is found either
    //  "arrive"       verdict of the first way: BROKEN = cut and still in the room, FIXED = placed at the workplace's lot
    //  "again"        verdict of the second way after two "push none": BROKEN = the second plan was cut too, FIXED = it had the
    //                 longer limit
    //  "bars"         professional bars with a bartender on duty, and those whose bartender is on another lot
    //  "result"       counters of this Sim alone since "setup" (other Sims on duty are recovered all the time)
    //  "unforce"      ends the forcing; "undo" also puts the Sim back where he was
    public static partial class Fixes
    {
        static Sim sRlcSim;
        static Lot sRlcHome, sRlcWorkLot;
        static SimDescription sRlcDesc;       // the Sim of both arms
        static Vector3 sRlcSpot, sRlcWas;     // the room upstairs; where he stood before
        static bool sRlcMoved, sRlcReady;
        static int sRlcTries;
        static string sRlcDoing = "nothing";
        static readonly List<ulong> sRlcSkip = new List<ulong>();
        static int sRlcBaseCuts;

        public static string RoleCutCheck(string what)
        {
            string line = "rolecut " + what + ": " + RlcCheck(what);
            DiagLine(line);
            return line;
        }

        static string RlcCheck(string what)
        {
            if (what == "bars") return RlcBars();
            if (what == "undo") return RlcUndo();
            if (what == "unforce") { sRlcForce = 0; sRlcForceNone = false; return "done"; }
            if (what == "setup" || what == "setup same") return RlcSetup(what == "setup same");
            if (sRlcSim == null || !sRlcReady) return "N/A (run setup first)";
            if (sRlcSim.HasBeenDestroyed) return "N/A (the game took the Sim out of the world after setup; last seen doing " + sRlcDoing + ")";
            sRlcDoing = RlcDoing(sRlcSim);
            if (what == "push arrive" || what == "push none")
            {
                Role role = sRlcSim.SimDescription.AssignedRole as Role;
                if (role == null || role.RoleGivingObject == null) return "N/A (the role is gone)";
                sRlcForceNone = what == "push none";
                sRlcForce = sRlcSim.ObjectId.Value;
                sRlcSim.InteractionQueue.CancelAllInteractions();
                role.RoleGivingObject.PushRoleStartingInteraction(sRlcSim);
                return sRlcSim.FullName + ", unseen " + (UfWhy(sRlcSim) == 0) + ", queue " + sRlcSim.InteractionQueue.Count;
            }
            int[] d = sRlcOwn;
            int cuts = PatchCounters()[306] - sRlcBaseCuts;
            string facts = "arrive " + (ShortcutOn("rolecutarrive") ? "on" : "off") + ", again " + (ShortcutOn("rolecutagain") ? "on" : "off") + "; " + sRlcSim.FullName + " on "
                + (sRlcSim.LotCurrent == sRlcWorkLot ? "the workplace's lot" : sRlcSim.LotCurrent == sRlcHome ? "the lot he started on" : "another lot")
                + "; asked " + d[0] + " would " + d[1] + " outdoors " + d[2] + " room " + d[3] + " hand-off " + d[4] + " none " + d[5] + " placed " + d[6]
                + ", remembered " + d[7] + " would " + d[8] + " longer " + d[9] + " ok " + d[10] + " failed " + d[11] + ", errors " + d[12] + ", his plans cut " + sRlcOwnCuts + ", doing " + sRlcDoing + ", cuts of all Sims " + cuts;
            if (what == "arrive")
                return facts + "; verdict: " + (d[12] > 0 ? "NOBUG" : d[6] > 0 ? "FIXED" : d[1] > 0 && sRlcSim.LotCurrent == sRlcHome ? "BROKEN" : "NOBUG");
            if (what == "again")
                return facts + "; verdict: " + (d[12] > 0 ? "NOBUG" : d[9] > 0 ? "FIXED" : d[8] > 1 && sRlcSim.LotCurrent == sRlcHome ? "BROKEN" : "NOBUG");
            return facts;
        }

        static string RlcDoing(Sim s) { return s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name; }

        // on his way out of the world: EA destroys the Sim at the end of it
        static bool RlcLeaving(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && (i.GetType().Name.Contains("VirtualHome") || i.GetType().Name == "GoHome")) return true;
            return false;
        }

        static void RlcForget()
        {
            sRlcSim = null; sRlcDesc = null; sRlcHome = null; sRlcWorkLot = null; sRlcMoved = false; sRlcReady = false; sRlcTries = 0; sRlcSkip.Clear();
        }

        static string RlcUndo()
        {
            sRlcForce = 0; sRlcForceNone = false;
            Sim s = sRlcDesc != null ? sRlcDesc.CreatedSim : null;
            string line = "done";
            if (sRlcMoved)
            {
                if (s == null || s.HasBeenDestroyed) line = "done, he is no longer in the world";
                else if (UfWhy(s) != 0 || !UfGoalUnseen(sRlcWas)) line = "done, not put back (in view)";
                else
                {
                    s.InteractionQueue.CancelAllInteractions();
                    PlaceSim(s, sRlcWas, s.ForwardVector, "rolecut repro, back");
                    line = "done, " + s.FullName + " is back where he was";
                }
            }
            RlcForget();
            return line;
        }

        static string RlcSetup(bool same)
        {
            sRlcForce = 0; sRlcForceNone = false; sRlcReady = false; sRlcMemo.Clear();
            if (sRlcDesc == null)
            {
                if (same) return "N/A (no Sim from the first arm)";
                string no = RlcPick();
                if (no != null) return no;
            }
            string who = sRlcDesc.FullName, bad = null;
            Sim s = sRlcDesc.CreatedSim;
            Role role = sRlcDesc.AssignedRole as Role;
            if (s == null || s.HasBeenDestroyed) bad = "is no longer in the world";
            else if (role == null || !role.IsActive || role.RoleGivingObject == null || role.RoleGivingObject.LotCurrent != sRlcWorkLot) bad = "is no longer on duty there";
            else if (RlcLeaving(s)) bad = "is leaving the world";
            else if (UfWhy(s) != 0 || UfLotSeen(sRlcWorkLot) || UfLotSeen(sRlcHome) || !UfGoalUnseen(sRlcSpot)) bad = "or one of the two lots is in view";
            else if (s.CurrentInteraction != null || s.InteractionQueue.Count > 0)
            {
                string doing = RlcDoing(s);
                s.InteractionQueue.CancelAllInteractions();
                if (same || ++sRlcTries < 15) return "waiting: " + who + " still does " + doing;
                bad = "never stops: " + doing;
            }
            if (bad != null)
            {
                if (!same) { sRlcSkip.Add(sRlcDesc.SimDescriptionId); sRlcDesc = null; sRlcTries = 0; }
                return "N/A (" + who + " " + bad + ")";
            }
            if (!sRlcMoved) { sRlcWas = s.Position; sRlcMoved = true; }
            PlaceSim(s, sRlcSpot, s.ForwardVector, "rolecut repro");
            sRlcSim = s; sRlcDoing = "nothing"; sRlcReady = true;
            Array.Clear(sRlcOwn, 0, sRlcOwn.Length); sRlcOwnCuts = 0;
            sRlcBaseCuts = PatchCounters()[306];
            return "ready: " + who + " (" + role.Type + ") upstairs, " + (sRlcHome.IsApartmentLot ? "apartment building" : "house") + ", workplace " + (int)(sRlcWorkLot.Position - sRlcSpot).Length() + " m away";
        }

        // the Sim, his workplace and the room for both arms; null = found
        static string RlcPick()
        {
            Sim best = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.IsHuman || !IsNpcSim(s) || s.Posture != s.Standing) continue;
                if (sRlcSkip.Contains(s.SimDescription.SimDescriptionId) || RlcLeaving(s)) continue;
                Role role = s.SimDescription.AssignedRole as Role;
                if (role == null || !role.IsActive || role.RoleGivingObject == null || !role.RoleGivingObject.InWorld) continue;
                Lot at = role.RoleGivingObject.LotCurrent;
                if (at == null || at.IsWorldLot || UfLotSeen(at) || !HouseboatOk(at) || UfWhy(s) != 0) continue;
                if (best == null || (role.Type == Role.RoleType.Bartender && (best.SimDescription.AssignedRole as Role).Type != Role.RoleType.Bartender)) best = s;
            }
            if (best == null) return "N/A (no unseen Sim on duty with an unseen workplace)";
            Lot work = (best.SimDescription.AssignedRole as Role).RoleGivingObject.LotCurrent, home = null;
            Vector3 spot = Vector3.Invalid;
            for (int pass = 0; pass < 2 && home == null; pass++)
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot.IsWorldLot || lot == work || UfLotSeen(lot) || lot.IsApartmentLot != (pass == 0)) continue;
                    foreach (Bed b in lot.GetObjects<Bed>())
                    {
                        int n;
                        if (b == null || !b.InWorld || b.Level < 1 || lot.IsRoomHidden(b.RoomId) || HrReachesOutside(lot, b.RoomId, best, out n) != true) continue;
                        Vector3 v = AlSpotIn(best, b.Position, b.RoomId);
                        if (v == Vector3.Invalid || World.GetRoomId(v) != b.RoomId || !UfGoalUnseen(v)) continue;
                        spot = v; home = lot;
                        break;
                    }
                    if (home != null) break;
                }
            if (home == null) return "N/A (no unseen upstairs room with a way out)";
            sRlcDesc = best.SimDescription; sRlcHome = home; sRlcWorkLot = work; sRlcSpot = spot;
            return null;
        }

        static string RlcBars()
        {
            int bars = 0, onDuty = 0, away = 0, still = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || !lot.IsCommunityLot) continue;
                foreach (BarAdvanced b in lot.GetObjects<BarAdvanced>())
                {
                    if (b == null || !b.InWorld) continue;
                    bars++;
                    Role role = b.CurrentRole;
                    if (role == null || !role.IsActive) continue;
                    onDuty++;
                    Sim s = role.SimInRole;
                    if (s != null && s.LotCurrent == lot) continue;
                    away++;
                    if (s != null && !s.HasBeenDestroyed && s.CurrentInteraction == null) still++;
                }
            }
            return "hour " + SimClock.CurrentTime().Hour + ": bars " + bars + ", bartender on duty " + onDuty + ", bars without their bartender " + away + " (of those standing idle " + still + "), placed "
                + PatchCounters()[kRlc + 6] + ", none found " + PatchCounters()[kRlc + 5] + ", longer limit " + PatchCounters()[kRlc + 9] + " ok " + PatchCounters()[kRlc + 10];
        }
    }
}
