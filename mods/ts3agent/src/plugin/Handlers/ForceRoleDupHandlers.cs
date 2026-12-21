using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Roles;

namespace Ts3Agent
{
    // roledup_force (repro roledupslot-force, docs/2241): a role giver whose CurrentRole slot was emptied under its live Role (what
    // EA's Role.RemoveSimFromRole does when a stale Role naming the giver is removed). EA's next role pass fills the empty slot
    // with a second Sim; nothing in EA's verify gives the slot back.
    //   {op: "setup"}   picks a Role in RoleManager.mRoles whose giver is in the world and holds it (CurrentRole == the Role), the
    //                   Role's Sim not in the active household.
    //   {op: "trigger"} takes the counters, empties the giver's slot, calls EA's RoleManager.VerifyRoleGivingObjectRoles once (the
    //                   role pass start; the fix runs in front of it), notes whether the slot holds the Role again, takes the
    //                   counters again, then puts the Role back into a still empty slot at once (so no role pass sees it empty).
    //   {op: "read"}    line "roledupslot force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = the slot stayed empty (would up, fixed 0); FIXED = the slot holds the Role again (fixed up).
    //   {op: "undo"}    the Role back into the giver's slot if it is still empty.
    public static partial class Handlers
    {
        const int kRdsWould = 12386, kRdsFixed = 12381, kRdsErr = 12385;
        static Role sRdsRole;
        static IRoleGiver sRdsGiver;
        static string sRdsFacts, sRdsSlot;
        static int[] sRdsBase, sRdsAfter;

        static void RegisterForceRoleDup() { Dispatcher.Register("roledup_force", ForceRoleDup); }

        static int[] RdsCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRdsWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without the roledupslot would counter)");
            return c;
        }

        static Sims3.Gameplay.Actors.Sim RdsSim(Role r)
        {
            try { return r.SimInRole; } catch (NullReferenceException) { return null; }  // EA reads mSim.CreatedSim
        }

        static bool RdsPutBack()
        {
            if (sRdsGiver == null || sRdsRole == null || sRdsGiver.HasBeenDestroyed || sRdsGiver.CurrentRole != null) return false;
            sRdsGiver.CurrentRole = sRdsRole;
            return true;
        }

        static object ForceRoleDup(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { Dictionary<string, object> u = Util.Obj(); u["undone"] = RdsPutBack(); return u; }
            if (op == "setup")
            {
                RoleManager rm = RoleManager.sRoleManager;
                if (rm == null || rm.mRoles == null) throw new McpException("roledup_force: no RoleManager");
                sRdsRole = null; sRdsGiver = null;
                foreach (KeyValuePair<Role.RoleType, List<Role>> kv in rm.mRoles)
                {
                    if (kv.Value == null) continue;
                    foreach (Role r in kv.Value)
                    {
                        IRoleGiver g = r != null ? r.RoleGivingObject : null;
                        if (g == null || g.HasBeenDestroyed || g.CurrentRole != r) continue;
                        Sims3.Gameplay.Actors.Sim si = RdsSim(r);
                        if (si == null) continue;  // the role's Sim instantiated: the slot case EA's next pass would refill
                        SimDescription d = si.SimDescription;
                        if (d != null && d.Household != null && d.Household.IsActive) continue;
                        int same = 0;
                        foreach (List<Role> l in rm.mRoles.Values) if (l != null) foreach (Role o in l) if (o != null && o.RoleGivingObject == g) same++;
                        if (same != 1) continue;  // one Role names this giver: the slot case alone
                        sRdsRole = r; sRdsGiver = g; break;
                    }
                    if (sRdsRole != null) break;
                }
                if (sRdsRole == null) throw new McpException("roledup_force: no role giver in the world holding its one Role (no shop, bar or stage role filled yet)");
                sRdsFacts = "giver " + sRdsGiver.GetType().Name + " (" + sRdsRole.Type + "), role Sim " + RdsSim(sRdsRole).FullName;
                sRdsBase = null; sRdsAfter = null; sRdsSlot = null;
                Dictionary<string, object> r0 = Util.Obj();
                r0["facts"] = sRdsFacts;
                return r0;
            }
            if (sRdsRole == null || sRdsGiver == null || sRdsGiver.HasBeenDestroyed) throw new McpException("roledup_force: run op setup first");
            if (op == "trigger")
            {
                RoleManager rm = RoleManager.sRoleManager;
                sRdsBase = (int[])RdsCounters().Clone();
                sRdsGiver.CurrentRole = null;  // EA's RemoveSimFromRole of a stale Role naming this giver leaves exactly this
                try { rm.VerifyRoleGivingObjectRoles(); }
                finally
                {
                    sRdsSlot = sRdsGiver.CurrentRole == sRdsRole ? "holds the Role again" : sRdsGiver.CurrentRole == null ? "empty" : "holds another Role";
                    sRdsAfter = (int[])RdsCounters().Clone();
                    RdsPutBack();
                }
                Dictionary<string, object> t = Util.Obj();
                t["slot_after_verify"] = sRdsSlot;
                return t;
            }
            if (op != "read") throw new McpException("roledup_force: op setup|trigger|read|undo");
            if (sRdsAfter == null) throw new McpException("roledup_force: run op trigger before read");
            int would = sRdsAfter[kRdsWould] - sRdsBase[kRdsWould], fixd = sRdsAfter[kRdsFixed] - sRdsBase[kRdsFixed], err = sRdsAfter[kRdsErr] - sRdsBase[kRdsErr];
            bool? on = ModOn("roledupslot");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sRdsSlot == "empty" ? "BROKEN" : fixd > 0 && would == 0 && sRdsSlot == "holds the Role again" ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "roledupslot force (switch " + (on == true ? "on" : "off") + "): " + sRdsFacts + ", slot emptied under the live Role, after EA's verify the slot " + sRdsSlot
                + "; case seen and EA's code ran " + would + ", fix acted " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kRdsWould] = would; res["fixed_" + kRdsFixed] = fixd; res["errors_" + kRdsErr] = err;
            return res;
        }
    }
}
