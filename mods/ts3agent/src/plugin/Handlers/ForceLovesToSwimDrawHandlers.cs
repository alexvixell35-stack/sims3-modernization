using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;

namespace Ts3Agent
{
    // lovestoswimdraw_force (repro lovestoswimdraw-force, docs/2908): TraitLovesToSwim has no motive tuning, so EA's AddElement(LovesToSwim)
    // creates no motive and the six swim advertisers of TraitLovesToSwim score nothing.
    //   {op: "setup"}   Ts3Fixes.Fixes.LovesToSwimDrawSync() first (the tuning table follows the runtime switch: off = EA's table without
    //                   the entry, on = the copy of EA's TraitAngler tuning). Remembers the counters.
    //   {op: "trigger"} EA's own TraitManager.AddElement(LovesToSwim) for an NPC (not selectable, not in the active household) without the
    //                   trait or the motive; a Sim whose trait list is full or conflicts (Hydrophobic) is skipped for the next one.
    //   {op: "read"}    line "lovestoswimdraw force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = trait added, no motive,
    //                   would counted; FIXED = trait added with EA's motive and the tuning registered by the fix.
    //   {op: "undo"}    EA's RemoveElement of the trait this handler added.
    public static partial class Handlers
    {
        static void RegisterForceLovesToSwimDraw() { Dispatcher.Register("lovestoswimdraw_force", ForceLovesToSwimDraw); }

        static Sim sLsfqSim;
        static bool sLsfqAdded, sLsfqTriggered;
        static int[] sLsfqBase;
        const int kLsfqFixed = 30630, kLsfqWould = 30632, kLsfqErr = 30633;

        static int[] LsfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kLsfqErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void LsfqSync()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type fx = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = fx == null ? null : fx.GetMethod("LovesToSwimDrawSync", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (m != null) { m.Invoke(null, null); return; }
            }
            throw new McpException("lovestoswimdraw_force: Ts3Fixes.Fixes.LovesToSwimDrawSync not found (older ts3fixes package)");
        }

        static object ForceLovesToSwimDraw(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                LsfqUndo();
                sLsfqBase = (int[])LsfqCounters().Clone();
                LsfqSync();
                sLsfqSim = null; sLsfqTriggered = false;
                Dictionary<string, object> r = Util.Obj();
                r["synced"] = true;
                return r;
            }
            if (op == "undo") { bool had = sLsfqAdded; LsfqUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sLsfqBase == null) throw new McpException("lovestoswimdraw_force: run op setup first");
            if (op == "trigger")
            {
                int tried = 0;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.ChildOrAbove || s.TraitManager == null || s.Motives == null || s.TraitManager.HasElement(TraitNames.LovesToSwim)
                        || s.Motives.HasMotive(CommodityKind.TraitLovesToSwim)) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    if (++tried > 60) break;
                    if (s.TraitManager.AddElement(TraitNames.LovesToSwim)) { sLsfqSim = s; sLsfqAdded = true; break; } // EA's AddElement
                }
                if (sLsfqSim == null) throw new McpException("lovestoswimdraw_force: EA's AddElement refused LovesToSwim for every NPC tried (" + tried + ")");
                sLsfqTriggered = true;
                Dictionary<string, object> t = Util.Obj();
                t["sim"] = sLsfqSim.FullName;
                return t;
            }
            if (op != "read") throw new McpException("lovestoswimdraw_force: op setup|trigger|read|undo");
            if (!sLsfqTriggered) throw new McpException("lovestoswimdraw_force: run op trigger before read");
            int[] c = LsfqCounters();
            int fx2 = c[kLsfqFixed] - sLsfqBase[kLsfqFixed], would = c[kLsfqWould] - sLsfqBase[kLsfqWould], err = c[kLsfqErr] - sLsfqBase[kLsfqErr];
            bool motive = sLsfqSim.Motives != null && sLsfqSim.Motives.HasMotive(CommodityKind.TraitLovesToSwim);
            bool? on = ModOn("lovestoswimdraw");
            string verdict = err > 0 ? "NOBUG" : !motive && would > 0 && fx2 == 0 ? "BROKEN" : motive && fx2 > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "lovestoswimdraw force (switch " + (on == true ? "on" : "off") + "): " + sLsfqSim.FullName + " got LovesToSwim from EA's AddElement; motive TraitLovesToSwim "
                + (motive ? "created" : "absent") + "; tunings registered " + fx2 + ", would " + would + ", errors " + err + "; verdict: " + verdict;
            res["would_30632"] = would; res["fixed_30630"] = fx2; res["errors_30633"] = err;
            return res;
        }

        static void LsfqUndo()
        {
            if (sLsfqAdded && sLsfqSim != null && !sLsfqSim.HasBeenDestroyed && sLsfqSim.TraitManager != null && sLsfqSim.TraitManager.HasElement(TraitNames.LovesToSwim))
                sLsfqSim.TraitManager.RemoveElement(TraitNames.LovesToSwim);
            sLsfqAdded = false;
        }
    }
}
