using System;
using System.Collections.Generic;
using Sims3.Gameplay.Roles;

namespace Ts3Agent
{
    // rolelazylists_force (repro rolelazylists-force, docs/3007): role passes with and without a role to fill.
    //   {op: "mark"}   takes the counters (the arm's start).
    //   {op: "force"}  sets EA's RoleManager.sForceSimulate: the role task starts a pass after its current 30-minute sleep.
    //   {op: "vacate"} ends one in-world role that EA refills from residents or townies (Role.RemoveSimFromRole, EA's own end
    //                  path; the next pass fills it again through FillInWorldRole), then forces a pass.
    //   {op: "read"}   line "rolelazylists force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" over the counters since mark:
    //                  BROKEN = a pass built both lists and filled nothing (would 31648); FIXED = a pass built none (fixed
    //                  31649), every late build compared equal with EA's pass-top lists (compares 31652 = late 31651, mismatches 0).
    public static partial class Handlers
    {
        static void RegisterForceRoleLazyLists() { Dispatcher.Register("rolelazylists_force", ForceRoleLazyLists); }

        static int[] sRlfBase;
        static string sRlfVacated;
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
            if (op == "mark") { sRlfBase = (int[])RlfCounters().Clone(); sRlfVacated = null; r["passes"] = sRlfBase[kRlfPasses]; return r; }
            if (op == "force") { RoleManager.sForceSimulate = true; r["forced"] = true; return r; }
            if (op == "vacate")
            {
                if (RoleManager.sRoleManager == null) throw new McpException("rolelazylists_force: no role manager");
                Role pick = null;
                foreach (List<Role> l in RoleManager.sRoleManager.mRoles.Values)
                {
                    if (l == null) continue;
                    foreach (Role x in l)
                    {
                        if (x == null || x.Data == null || x.SimInRole == null || !x.Data.IsValidTimeForRole()) continue;
                        if (x.Data.FillRoleFrom != Role.RoleFillFrom.Residents && x.Data.FillRoleFrom != Role.RoleFillFrom.Townies) continue;
                        pick = x; break;
                    }
                    if (pick != null) break;
                }
                if (pick == null) throw new McpException("rolelazylists_force: no active in-world role filled from residents or townies");
                sRlfVacated = pick.Type + " (" + pick.SimInRole.FullName + ")";
                pick.RemoveSimFromRole();
                RoleManager.sForceSimulate = true;
                r["vacated"] = sRlfVacated;
                return r;
            }
            if (op != "read") throw new McpException("rolelazylists_force: op mark|force|vacate|read");
            if (sRlfBase == null) throw new McpException("rolelazylists_force: run op mark first");
            int[] c = RlfCounters();
            int would = c[kRlfWould] - sRlfBase[kRlfWould], fix = c[kRlfFixed] - sRlfBase[kRlfFixed], err = c[kRlfErr] - sRlfBase[kRlfErr];
            int late = c[kRlfLate] - sRlfBase[kRlfLate], cmp = c[kRlfCmp] - sRlfBase[kRlfCmp], mis = c[kRlfMis] - sRlfBase[kRlfMis], passes = c[kRlfPasses] - sRlfBase[kRlfPasses];
            bool? on = ModOn("rolelazylists");
            string verdict = err > 0 || mis > 0 ? "NOBUG" : would > 0 && fix == 0 && late == 0 ? "BROKEN" : fix > 0 && would == 0 && cmp == late ? "FIXED" : "NOBUG";
            r["line"] = "rolelazylists force (switch " + (on == true ? "on" : "off") + "): passes " + passes + ", vacated " + (sRlfVacated ?? "none") + "; built and unused "
                + would + ", skipped " + fix + ", built late " + late + " (compared " + cmp + ", mismatches " + mis + "), errors " + err + "; verdict: " + verdict;
            r["would_31648"] = would; r["fixed_31649"] = fix; r["late_31651"] = late; r["mismatches_31653"] = mis;
            return r;
        }
    }
}
