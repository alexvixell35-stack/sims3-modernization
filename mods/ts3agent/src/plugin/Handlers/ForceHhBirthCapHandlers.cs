using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // hhbirthcap_force (repro hhbirthcap-force, docs/3803): EA's Household.GetAllowableNumChildren for twins in a household of
    // 8 members with one of them pregnant, counted the way Pregnancy.HaveBabyHome counts them (GetNumberOfSimsAndPets with the
    // pregnancy: 6 humans incl. the baby to come, 3 pets).
    //   {op: "setup"}   picks a human description (the selected Sim's).
    //   {op: "trigger"} calls EA's GetAllowableNumChildren(desc, 2, 6, 3) with counters around it.
    //   {op: "read"}    "hhbirthcap force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = 1 baby (would 36430 up),
    //                   FIXED = 2 babies (fixed 36431 up).
    //   {op: "undo"}    nothing to put back (no game state changed).
    public static partial class Handlers
    {
        static void RegisterForceHhBirthCap() { Dispatcher.Register("hhbirthcap_force", ForceHhBirthCap); }

        static SimDescription sHbfDesc;
        static int[] sHbfBase, sHbfAfter;
        static int sHbfGot = -1;
        const int kHbfWould = 36430, kHbfFixed = 36431, kHbfErr = 36432;

        static int[] HbfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHbfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceHhBirthCap(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim s = PlumbBob.SelectedActor;
                sHbfDesc = s != null ? s.SimDescription : null;
                if (sHbfDesc == null || !sHbfDesc.IsHuman) throw new McpException("hhbirthcap_force: need a selected human Sim");
                sHbfBase = (int[])HbfCounters().Clone(); sHbfAfter = null; sHbfGot = -1;
                Dictionary<string, object> r = Util.Obj(); r["sim"] = sHbfDesc.FullName; return r;
            }
            if (op == "undo") { sHbfDesc = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (sHbfDesc == null || sHbfBase == null) throw new McpException("hhbirthcap_force: run op setup first");
            if (op == "trigger")
            {
                sHbfBase = (int[])HbfCounters().Clone();
                sHbfGot = Household.GetAllowableNumChildren(sHbfDesc, 2, 6, 3);
                sHbfAfter = (int[])HbfCounters().Clone();
                Dictionary<string, object> t = Util.Obj(); t["babies"] = sHbfGot; return t;
            }
            if (op != "read") throw new McpException("hhbirthcap_force: op setup|trigger|read|undo");
            if (sHbfAfter == null) throw new McpException("hhbirthcap_force: run op trigger before read");
            int would = sHbfAfter[kHbfWould] - sHbfBase[kHbfWould], fixd = sHbfAfter[kHbfFixed] - sHbfBase[kHbfFixed], err = sHbfAfter[kHbfErr] - sHbfBase[kHbfErr];
            bool? on = ModOn("hhbirthcap");
            string verdict = err > 0 ? "NOBUG" : sHbfGot == 1 && would > 0 && fixd == 0 ? "BROKEN" : sHbfGot == 2 && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "hhbirthcap force (switch " + (on == true ? "on" : "off") + "): twins wanted, household of 8 with one pregnant (counts 6 humans + 3 pets): babies "
                + sHbfGot + "; cut below the cap " + would + ", given the cap " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_36430"] = would; res["fixed_36431"] = fixd; res["errors_36432"] = err;
            return res;
        }
    }
}
