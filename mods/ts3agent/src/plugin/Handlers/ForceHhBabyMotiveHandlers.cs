using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // hhbabymotive_force (repro hhbabymotive-force, docs/3808): the last toddler leaves a household; does the adult keep the
    // "look after baby or toddler" motive?
    //   {op: "setup"}   makes a household with EA's Household.Create, moves one instantiated NPC adult in (EA RemoveSimKeepHousehold
    //                   from its own household of 2+, Household.Add) and adds a toddler description (SimCreationSpec, never
    //                   instantiated) with EA's Household.Add, which gives the adult the motive.
    //   {op: "trigger"} EA's Household.RemoveSimKeepHousehold of the toddler, counters around it.
    //   {op: "read"}    "hhbabymotive force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = the adult still has the
    //                   motive (would 36480 up); FIXED = removed (fixed 36481 up).
    //   {op: "undo"}    moves the adult back (EA's Add updates its motives), disposes the toddler and the made household.
    public static partial class Handlers
    {
        static void RegisterForceHhBabyMotive() { Dispatcher.Register("hhbabymotive_force", ForceHhBabyMotive); }

        static Household sHbmfTmp, sHbmfHome;
        static Sim sHbmfAdult;
        static SimDescription sHbmfToddler;
        static bool sHbmfBefore, sHbmfAfterHas;
        static int[] sHbmfBase, sHbmfAfter;
        const int kHbmfWould = 36480, kHbmfFixed = 36481, kHbmfErr = 36482;

        static int[] HbmfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHbmfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceHhBabyMotive(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                HbmfUndo();
                Sim npc = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                        && s.SimDescription.YoungAdultOrAbove && s.Household != null && !s.Household.IsSpecialHousehold && s.Household != Household.ActiveHousehold
                        && s.Household.AllSimDescriptions.Count >= 2 && s.Motives != null) { npc = s; break; }
                if (npc == null) throw new McpException("hhbabymotive_force: no NPC adult in a household of 2+ in the world");
                sHbmfTmp = Household.Create();
                sHbmfHome = npc.Household; sHbmfAdult = npc;
                sHbmfHome.RemoveSimKeepHousehold(npc.SimDescription);
                sHbmfTmp.Add(npc.SimDescription);
                SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
                spec.Age = CASAgeGenderFlags.Toddler;
                spec.Normalize();
                sHbmfToddler = spec.Instantiate();
                if (sHbmfToddler == null) throw new McpException("hhbabymotive_force: SimCreationSpec.Instantiate gave null");
                sHbmfTmp.Add(sHbmfToddler);
                sHbmfBefore = npc.Motives.HasMotive(CommodityKind.LookAfterBabyOrToddler);
                sHbmfBase = (int[])HbmfCounters().Clone(); sHbmfAfter = null;
                Dictionary<string, object> r = Util.Obj(); r["adult"] = npc.FullName; r["motive"] = sHbmfBefore; return r;
            }
            if (op == "undo") { bool had = sHbmfTmp != null; HbmfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sHbmfTmp == null || sHbmfBase == null) throw new McpException("hhbabymotive_force: run op setup first");
            if (op == "trigger")
            {
                sHbmfBase = (int[])HbmfCounters().Clone();
                sHbmfTmp.RemoveSimKeepHousehold(sHbmfToddler);
                sHbmfAfter = (int[])HbmfCounters().Clone();
                sHbmfAfterHas = sHbmfAdult.Motives.HasMotive(CommodityKind.LookAfterBabyOrToddler);
                Dictionary<string, object> t = Util.Obj(); t["motive"] = sHbmfAfterHas; return t;
            }
            if (op != "read") throw new McpException("hhbabymotive_force: op setup|trigger|read|undo");
            if (sHbmfAfter == null) throw new McpException("hhbabymotive_force: run op trigger before read");
            int would = sHbmfAfter[kHbmfWould] - sHbmfBase[kHbmfWould], fixd = sHbmfAfter[kHbmfFixed] - sHbmfBase[kHbmfFixed], err = sHbmfAfter[kHbmfErr] - sHbmfBase[kHbmfErr];
            bool? on = ModOn("hhbabymotive");
            string verdict = err > 0 || !sHbmfBefore ? "NOBUG" : sHbmfAfterHas && would > 0 && fixd == 0 ? "BROKEN" : !sHbmfAfterHas && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "hhbabymotive force (switch " + (on == true ? "on" : "off") + "): last toddler removed from " + sHbmfAdult.FullName + "'s household: motive before "
                + sHbmfBefore + ", after " + sHbmfAfterHas + "; left by EA " + would + ", removed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_36480"] = would; res["fixed_36481"] = fixd; res["errors_36482"] = err;
            return res;
        }

        static void HbmfUndo()
        {
            try
            {
                if (sHbmfAdult != null && sHbmfHome != null && sHbmfAdult.SimDescription != null && sHbmfAdult.SimDescription.Household != sHbmfHome)
                {
                    if (sHbmfAdult.SimDescription.Household != null) sHbmfAdult.SimDescription.Household.RemoveSimKeepHousehold(sHbmfAdult.SimDescription);
                    sHbmfHome.Add(sHbmfAdult.SimDescription);
                }
                if (sHbmfToddler != null)
                {
                    if (sHbmfToddler.Household != null) sHbmfToddler.Household.RemoveSimKeepHousehold(sHbmfToddler);
                    sHbmfToddler.Dispose();
                }
                if (sHbmfTmp != null && sHbmfTmp.AllSimDescriptions.Count == 0) sHbmfTmp.Dispose();
            }
            finally { sHbmfTmp = null; sHbmfHome = null; sHbmfAdult = null; sHbmfToddler = null; }
        }
    }
}
