using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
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
    //                 floor of a third lot (an apartment building first), unseen; that room must have a way out for him
    //  "push arrive"  his marked plan to the workplace counts as cut (the search itself runs as always), then EA's own
    //                 PushRoleStartingInteraction. "push none" = the same and no arrival place is found
    //  "arrive"       verdict of the first way: BROKEN = cut and still in the room, FIXED = placed at the workplace's lot
    //  "again"        verdict of the second way after two "push none": BROKEN = the second plan was cut too, FIXED = it had the
    //                 longer limit
    //  "bars"         professional bars with a bartender on duty, and those whose bartender is on another lot
    //  "result"       counters since "setup"; "undo" ends the forcing
    public static partial class Fixes
    {
        static Sim sRlcSim;
        static Lot sRlcHome, sRlcWorkLot;
        static int[] sRlcBase;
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
            if (what == "undo") { sRlcForce = 0; sRlcForceNone = false; sRlcSim = null; return "done"; }
            if (what == "setup") return RlcSetup();
            if (sRlcSim == null || sRlcSim.HasBeenDestroyed || sRlcBase == null) return "N/A (run setup first)";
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
            int[] c = PatchCounters();
            int[] d = new int[13];
            for (int i = 0; i < d.Length; i++) d[i] = c[kRlc + i] - sRlcBase[i];
            int cuts = c[306] - sRlcBaseCuts;
            string facts = "arrive " + (ShortcutOn("rolecutarrive") ? "on" : "off") + ", again " + (ShortcutOn("rolecutagain") ? "on" : "off") + "; " + sRlcSim.FullName + " on "
                + (sRlcSim.LotCurrent == sRlcWorkLot ? "the workplace's lot" : sRlcSim.LotCurrent == sRlcHome ? "the lot he started on" : "another lot")
                + "; asked " + d[0] + " would " + d[1] + " outdoors " + d[2] + " room " + d[3] + " hand-off " + d[4] + " none " + d[5] + " placed " + d[6]
                + ", remembered " + d[7] + " would " + d[8] + " longer " + d[9] + " ok " + d[10] + " failed " + d[11] + ", errors " + d[12] + ", cuts of all Sims " + cuts;
            if (what == "arrive")
                return facts + "; verdict: " + (d[12] > 0 ? "NOBUG" : d[6] > 0 ? "FIXED" : d[1] > 0 && sRlcSim.LotCurrent == sRlcHome ? "BROKEN" : "NOBUG");
            if (what == "again")
                return facts + "; verdict: " + (d[12] > 0 ? "NOBUG" : d[9] > 0 ? "FIXED" : d[8] > 1 && sRlcSim.LotCurrent == sRlcHome ? "BROKEN" : "NOBUG");
            return facts;
        }

        static string RlcSetup()
        {
            sRlcForce = 0; sRlcForceNone = false; sRlcSim = null; sRlcMemo.Clear();
            Sim best = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.IsHuman || !IsNpcSim(s) || s.Posture != s.Standing) continue;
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
            best.InteractionQueue.CancelAllInteractions();
            PlaceSim(best, spot, best.ForwardVector, "rolecut repro");
            sRlcSim = best; sRlcHome = home; sRlcWorkLot = work;
            sRlcBase = new int[13];
            Array.Copy(PatchCounters(), kRlc, sRlcBase, 0, 13);
            sRlcBaseCuts = PatchCounters()[306];
            Role r = best.SimDescription.AssignedRole as Role;
            return "ready: " + best.FullName + " (" + r.Type + ") upstairs, " + (home.IsApartmentLot ? "apartment building" : "house") + ", workplace " + (int)(work.Position - spot).Length() + " m away";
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
