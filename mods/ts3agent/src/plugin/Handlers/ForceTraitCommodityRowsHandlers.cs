using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;

namespace Ts3Agent
{
    // traitcommodityrows_force (repros petloverdraw-force and culturedraw-force, docs/2907): the AnimalLover / CatPerson / DogPerson
    // and CultureEgypt / CultureFrance trait rows have no CommodityName, so EA's AddElement creates no trait motive and the tuned ITUN
    // advertisers of TraitCatPerson ... score nothing.
    //   {op: "setup", which: "pet"|"culture"}  Ts3Fixes.Fixes.TraitCommodityRowsSync() first (the dictionary rows follow the runtime
    //                   switch: off = EA's empty row, on = EA's commodity), then picks an NPC Sim (not selectable, not in the active
    //                   household) that lacks the trait (CatPerson, or the hidden CultureEgypt) and its motive. Remembers the counters.
    //   {op: "trigger"} EA's own TraitManager.AddElement for that trait (hidden for the culture trait); a Sim whose trait list is full
    //                   or conflicts is skipped for the next one.
    //   {op: "read"}    line "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = trait added, no motive,
    //                   would counted; FIXED = trait added with EA's motive and the row set by the fix.
    //   {op: "undo"}    EA's RemoveElement of the trait this handler added.
    public static partial class Handlers
    {
        static void RegisterForceTraitCommodityRows() { Dispatcher.Register("traitcommodityrows_force", ForceTraitCommodityRows); }

        static Sim sTcfSim;
        static bool sTcfAdded, sTcfPet, sTcfTriggered;
        static int[] sTcfBase;

        static TraitNames TcfTrait() { return sTcfPet ? TraitNames.CatPerson : TraitNames.CultureEgypt; }
        static CommodityKind TcfKind() { return sTcfPet ? CommodityKind.TraitCatPerson : CommodityKind.TraitEgyptianCulture; }
        static int TcfSlot() { return sTcfPet ? 30610 : 30614; }

        static int[] TcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 30617) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object TcfFixesCall(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type fx = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = fx == null ? null : fx.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (m != null) return m.Invoke(null, null);
            }
            throw new McpException("traitcommodityrows_force: Ts3Fixes.Fixes." + name + " not found (older ts3fixes package)");
        }

        static object ForceTraitCommodityRows(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                TcfUndo();
                sTcfPet = a.Str("which", "pet") != "culture";
                sTcfBase = (int[])TcfCounters().Clone();
                TcfFixesCall("TraitCommodityRowsSync");
                sTcfSim = null; sTcfTriggered = false;
                Dictionary<string, object> r = Util.Obj();
                r["which"] = sTcfPet ? "pet" : "culture";
                return r;
            }
            if (op == "undo") { bool had = sTcfAdded; TcfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sTcfBase == null) throw new McpException("traitcommodityrows_force: run op setup first");
            if (op == "trigger")
            {
                TraitNames trait = TcfTrait();
                CommodityKind kind = TcfKind();
                int tried = 0;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.ChildOrAbove || s.TraitManager == null || s.Motives == null || s.TraitManager.HasElement(trait) || s.Motives.HasMotive(kind)) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    if (++tried > 60) break;
                    if (s.TraitManager.AddElement(trait, !sTcfPet)) { sTcfSim = s; sTcfAdded = true; break; } // EA's AddElement (hidden for the culture trait)
                }
                if (sTcfSim == null) throw new McpException("traitcommodityrows_force: EA's AddElement refused " + trait + " for every NPC tried (" + tried + ")");
                sTcfTriggered = true;
                Dictionary<string, object> t = Util.Obj();
                t["sim"] = sTcfSim.FullName; t["trait_added"] = trait.ToString();
                return t;
            }
            if (op != "read") throw new McpException("traitcommodityrows_force: op setup|trigger|read|undo");
            if (!sTcfTriggered) throw new McpException("traitcommodityrows_force: run op trigger before read");
            int[] c = TcfCounters();
            int b = TcfSlot();
            int rows = c[b] - sTcfBase[b], would = c[b + 2] - sTcfBase[b + 2], err = c[b + 3] - sTcfBase[b + 3];
            bool motive = sTcfSim.Motives != null && sTcfSim.Motives.HasMotive(TcfKind());
            string sw = sTcfPet ? "petloverdraw" : "culturedraw";
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : !motive && would > 0 && rows == 0 ? "BROKEN" : motive && rows > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sTcfSim.FullName + " got " + TcfTrait() + " from EA's AddElement; motive "
                + TcfKind() + " " + (motive ? "created" : "absent") + "; rows set " + rows + ", would " + would + ", errors " + err + "; verdict: " + verdict;
            res["would"] = would; res["rows"] = rows; res["errors"] = err;
            return res;
        }

        static void TcfUndo()
        {
            if (sTcfAdded && sTcfSim != null && !sTcfSim.HasBeenDestroyed && sTcfSim.TraitManager != null && sTcfSim.TraitManager.HasElement(TcfTrait()))
                sTcfSim.TraitManager.RemoveElement(TcfTrait());
            sTcfAdded = false;
        }
    }
}
