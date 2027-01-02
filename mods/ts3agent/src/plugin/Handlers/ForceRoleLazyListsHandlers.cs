using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Roles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // rolelazylists_force (repro rolelazylists-force, docs/3007): a role pass without a role to fill.
    //   {op: "pass"}   SIMULATED, one command: the calls at the top of EA's role pass (RoleManagerTask.Simulate) in EA's order, twice, and
    //                  no role to fill; the second one closes the first, as EA's next pass does. No role changes hands.
    //   {op: "othertask"}  the same two calls from a task that is not EA's role task (NRaas Register): the list must be complete
    //   {op: "read"}   line "rolelazylists force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" over the counters of pass:
    //                  BROKEN = a pass built both lists and filled nothing (would 31648); FIXED = a pass built none (fixed
    //                  31649), every late build compared equal with EA's pass-top lists (compares 31652 = late 31651, mismatches 0).
    public static partial class Handlers
    {
        static void RegisterForceRoleLazyLists() { Dispatcher.Register("rolelazylists_force", ForceRoleLazyLists); }

        static int[] sRlfBase, sRlfEnd;  // the counters after the first pass top and after the second
        static int sRlfGot;  // Sims in the two lists the pass got
        const int kRlfWould = 31648, kRlfFixed = 31649, kRlfErr = 31650, kRlfLate = 31651, kRlfCmp = 31652, kRlfMis = 31653, kRlfPasses = 31654;

        static int[] RlfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRlfPasses) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceRoleLazyLists(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "pass")
            {
                if (RoleManager.sRoleManager == null) throw new McpException("rolelazylists_force: no role manager");
                ObjectGuid task = RoleManager.sRoleManager.mRoleTask;
                RoleManager.sRoleManager.mRoleTask = Simulator.CurrentTask;  // this command stands in for EA's role task; only that one gets the late lists
                try
                {
                    RoleManager.sRoleManager.VerifyRoleGivingObjectRoles();  // also closes and counts the game's own last pass, which ran with the switch as it was then
                    sRlfBase = (int[])RlfCounters().Clone();
                    sRlfGot = Household.AllSimsLivingInWorld().Count + Household.AllTownieSimDescriptions().Count;
                    RoleManager.sRoleManager.VerifyRoleGivingObjectRoles();
                    Household.AllTownieSimDescriptions();  // out of order: ends the second pass top, so that no later call gets its lists
                }
                finally { RoleManager.sRoleManager.mRoleTask = task; }
                sRlfEnd = (int[])RlfCounters().Clone();
                r["listed"] = sRlfGot;
                return r;
            }
            if (op == "othertask")  // as NRaas Register does: a task of its own, which fills roles without EA's FillInWorldRole
            {
                RoleManager.sRoleManager.VerifyRoleGivingObjectRoles();
                int got = Household.AllSimsLivingInWorld().Count;
                Household.AllTownieSimDescriptions();
                int there = Household.AllSimsLivingInWorld().Count;
                r["line"] = "another task asked for the residents after the role check: " + got + " of " + there + "; verdict: " + (got == there && there > 0 ? "FIXED" : "BROKEN");
                return r;
            }
            if (op != "read") throw new McpException("rolelazylists_force: op pass|read|othertask");
            if (sRlfEnd == null) throw new McpException("rolelazylists_force: run op pass first");
            int[] c = sRlfEnd;
            int would = c[kRlfWould] - sRlfBase[kRlfWould], fix = c[kRlfFixed] - sRlfBase[kRlfFixed], err = c[kRlfErr] - sRlfBase[kRlfErr];
            int late = c[kRlfLate] - sRlfBase[kRlfLate], cmp = c[kRlfCmp] - sRlfBase[kRlfCmp], mis = c[kRlfMis] - sRlfBase[kRlfMis], passes = c[kRlfPasses] - sRlfBase[kRlfPasses];
            bool? on = ModOn("rolelazylists");
            string verdict = err > 0 || mis > 0 ? "NOBUG" : would > 0 && fix == 0 && late == 0 && sRlfGot > 0 ? "BROKEN" : fix > 0 && would == 0 && cmp == late && sRlfGot == 0 ? "FIXED" : "NOBUG";
            r["line"] = "rolelazylists force (switch " + (on == true ? "on" : "off") + "): passes " + passes + ", Sims listed " + sRlfGot + "; built and unused "
                + would + ", skipped " + fix + ", built late " + late + " (compared " + cmp + ", mismatches " + mis + "), errors " + err + "; verdict: " + verdict;
            r["would_31648"] = would; r["fixed_31649"] = fix; r["late_31651"] = late; r["mismatches_31653"] = mis;
            return r;
        }
    }
}
