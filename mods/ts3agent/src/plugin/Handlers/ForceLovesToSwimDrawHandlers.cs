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

        static Sim sLsfSim;
        static bool sLsfAdded, sLsfTriggered;
        static int[] sLsfBase;
        const int kLsfFixed = 30630, kLsfWould = 30632, kLsfErr = 30633;

        static int[] LsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kLsfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void LsfSync()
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
                LsfUndo();
                sLsfBase = (int[])LsfCounters().Clone();
                LsfSync();
                sLsfSim = null; sLsfTriggered = false;
                Dictionary<string, object> r = Util.Obj();
                r["synced"] = true;
                return r;
            }
            if (op == "undo") { bool had = sLsfAdded; LsfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sLsfBase == null) throw new McpException("lovestoswimdraw_force: run op setup first");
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
                    if (s.TraitManager.AddElement(TraitNames.LovesToSwim)) { sLsfSim = s; sLsfAdded = true; break; } // EA's AddElement
                }
                if (sLsfSim == null) throw new McpException("lovestoswimdraw_force: EA's AddElement refused LovesToSwim for every NPC tried (" + tried + ")");
                sLsfTriggered = true;
                Dictionary<string, object> t = Util.Obj();
                t["sim"] = sLsfSim.FullName;
                return t;
            }
            if (op != "read") throw new McpException("lovestoswimdraw_force: op setup|trigger|read|undo");
            if (!sLsfTriggered) throw new McpException("lovestoswimdraw_force: run op trigger before read");
            int[] c = LsfCounters();
            int fx2 = c[kLsfFixed] - sLsfBase[kLsfFixed], would = c[kLsfWould] - sLsfBase[kLsfWould], err = c[kLsfErr] - sLsfBase[kLsfErr];
            bool motive = sLsfSim.Motives != null && sLsfSim.Motives.HasMotive(CommodityKind.TraitLovesToSwim);
            bool? on = ModOn("lovestoswimdraw");
            string verdict = err > 0 ? "NOBUG" : !motive && would > 0 && fx2 == 0 ? "BROKEN" : motive && fx2 > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "lovestoswimdraw force (switch " + (on == true ? "on" : "off") + "): " + sLsfSim.FullName + " got LovesToSwim from EA's AddElement; motive TraitLovesToSwim "
                + (motive ? "created" : "absent") + "; tunings registered " + fx2 + ", would " + would + ", errors " + err + "; verdict: " + verdict;
            res["would_30632"] = would; res["fixed_30630"] = fx2; res["errors_30633"] = err;
            return res;
        }

        static void LsfUndo()
        {
            if (sLsfAdded && sLsfSim != null && !sLsfSim.HasBeenDestroyed && sLsfSim.TraitManager != null && sLsfSim.TraitManager.HasElement(TraitNames.LovesToSwim))
                sLsfSim.TraitManager.RemoveElement(TraitNames.LovesToSwim);
            sLsfAdded = false;
        }
    }
}
