using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Roles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // roledupslot / roledupslothh (tunings kRoleDupSlot / kRoleDupSlotHh, off by default; docs/2241). EA gives each
    // role-giving object (shop and consignment register, bar, stage, velvet rope...) one Role in its single CurrentRole slot:
    // RoleManagerTask.FillRoleGiverObjects fills only a giver whose CurrentRole is null [verified, decompiled].
    // Two EA gaps let a giver end up with more Sims than that, for good:
    //  1. Role.RemoveSimFromRole clears RoleGivingObject.CurrentRole and mSim.AssignedRole without checking that they still
    //     hold this Role. Removing a stale Role that names a giver (its slot holding a newer Role) empties the slot under the
    //     live Role; the next pass fills it with another Sim and the live Role becomes a duplicate.
    //  2. Nothing checks a Role whose giver's slot holds another Role: VerifyRoleGivingObjectRoles looks only at destroyed
    //     LocationMerchant givers, UpdateAndGetRolesThatNeedPeople counts only Roles without a giver. The duplicate keeps its
    //     daily start / end alarms and SimulateRole sends it back to the giver's lot, so it tends the same register forever;
    //     when EA does remove it (its Sim out of the world in shift time), (1) makes the next duplicate.
    // A stale Role can come from save data written by a role mod that is no longer installed, or (Oasis Landing) from
    // FillInWorldRole's servobot pick, which clears AssignedRole of a bot whose Role is only off shift.
    // Fix: before EA's verify (start of each role pass), the Roles in RoleManager.mRoles are grouped by giver. The slot's own
    // Role keeps it; a slot that is empty or holds a Role the manager no longer has gets back a live Role naming it (no new
    // Sim). Every other Role naming that giver is released with EA's RemoveSimFromRole, the slot put back afterwards, and its
    // Sim, if out in the world and away from home, sent home with EA's Sim.MakeSimGoHome (an ordinary walk). A Sim in the
    // active household or selected is never touched; a Sim of a played household only with roledupslothh. No Sim is deleted.
    // Counters [12380] duplicates released, [12381] slots given back to a live Role, [12382] skipped (active, selected, or
    // played without hh), [12383] skipped (its Sim holds another Role), [12384] released Sims sent home, [12385] errors,
    // [12386] would (switch off: a giver whose slot does not hold its one Role, left to EA; the grouping is read-only and the
    // same on and off). RoleDupSlotCheck("result") logs one line; forced repro roledupslot-force (agent step roledup_force).
    public static partial class Fixes
    {
        static void RoleDupSlot(Dictionary<Role.RoleType, List<Role>> roles, bool apply)
        {
            if (roles == null || sRuSim == null) return;
            Dictionary<ObjectGuid, List<Role>> byGiver = null;
            foreach (List<Role> list in roles.Values)
            {
                if (list == null) continue;
                foreach (Role r in list)
                {
                    IRoleGiver g = r != null ? r.RoleGivingObject : null;
                    if (g == null || g.HasBeenDestroyed) continue;  // a gone giver stays EA's (verify, UpdateAndGetRolesThatNeedPeople)
                    if (byGiver == null) byGiver = new Dictionary<ObjectGuid, List<Role>>();
                    List<Role> same;
                    if (!byGiver.TryGetValue(g.ObjectId, out same)) { same = new List<Role>(1); byGiver.Add(g.ObjectId, same); }
                    same.Add(r);
                }
            }
            if (byGiver == null) return;
            foreach (List<Role> same in byGiver.Values)
            {
                IRoleGiver g = same[0].RoleGivingObject;
                if (same.Count == 1 && g.CurrentRole == same[0]) continue;  // the normal case
                if (!apply) { PatchCounters()[12386]++; continue; }  // switch off: EA's next pass fills the slot with another Sim
                RoleDupSlotGiver(g, same);
            }
        }

        // Agent check: one line, also to ts3native.log.
        public static string RoleDupSlotCheck(string op)
        {
            if (op != "result") return "roledupslot <result>";
            int[] c = PatchCounters();
            string line = "roledupslot result (switch " + (ShortcutOn("roledupslot") ? "on" : "off") + "): would 12386=" + c[12386] + ", fixed 12381=" + c[12381]
                + ", errors 12385=" + c[12385] + ", released 12380=" + c[12380] + ", skipped 12382=" + c[12382] + "/12383=" + c[12383] + ", sent home 12384=" + c[12384];
            DiagLine(line);
            return line;
        }

        static void RoleDupSlotGiver(IRoleGiver g, List<Role> same)
        {
            int[] c = PatchCounters();
            int n = same.Count;
            SimDescription[] sd = new SimDescription[n];
            bool[] inSlot = new bool[n], onLot = new bool[n];
            for (int i = 0; i < n; i++)
            {
                sd[i] = sRuSim.GetValue(same[i]) as SimDescription;
                Sim s = sd[i] != null ? sd[i].CreatedSim : null;
                inSlot[i] = same[i] == g.CurrentRole;
                onLot[i] = s != null && s.LotCurrent != null && s.LotCurrent == g.LotCurrent;
            }
            int k = RoleDupSlotCore.Keeper(inSlot, onLot);
            if (!inSlot[k])
            {
                g.CurrentRole = same[k];  // undo a slot cleared (or left stale) under a live Role: EA would fill it with a new Sim
                c[12381]++;
            }
            bool hh = ShortcutOn("roledupslothh");
            Sim selected = PlumbBob.SelectedActor;
            for (int i = 0; i < n; i++)
            {
                SimDescription d = sd[i];
                Sim s = d != null ? d.CreatedSim : null;
                bool mine = d != null && ((d.Household != null && d.Household.IsActive) || (s != null && (s == selected || s.IsSelectable)));
                bool played = d != null && HouseholdPlayed(d.Household);
                bool other = d != null && d.AssignedRole != null && d.AssignedRole != same[i];
                int act = RoleDupSlotCore.Act(i == k, mine, played, hh, other);
                if (act == RoleDupSlotCore.kSkipProtected) { c[12382]++; continue; }
                if (act == RoleDupSlotCore.kSkipOtherRole) { c[12383]++; continue; }
                if (act != RoleDupSlotCore.kRelease) continue;
                Role keep = g.CurrentRole;
                same[i].RemoveSimFromRole();
                g.CurrentRole = keep;  // EA's RemoveSimFromRole empties the slot even when it holds another Role (gap 1)
                c[12380]++;
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.LotCurrent != null && s.LotCurrent != s.LotHome && Sim.MakeSimGoHome(s, false)) c[12384]++;
            }
            DiagLine("roledupslot: giver " + g.RoleType + ", " + n + " roles, released " + c[12380] + " in all");
        }
    }
}
