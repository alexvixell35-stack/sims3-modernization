using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;

namespace Ts3Agent
{
    // invfindall_force (repro invfindallfast-force, docs/3702): EA's Inventory.FindAll(checkInUse: true) hides every free copy of
    // a stack once one copy is in use, and pays k*k item visits per stack for its in-use scan.
    //   {op: "setup"}   a household Sim gets 12 apples (EA's Ingredient.Create + Inventory.TryToAdd, one stack); EA's
    //                   Inventory.SetInUse marks one of them in use. Undoes an earlier setup first.
    //   {op: "trigger"} EA's sim.Inventory.FindAll<Ingredient>(checkInUse: true, test = "one of these 12") once; counters are
    //                   taken right before and after.
    //   {op: "read"}    "invfindallfast force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = 0 of the 11 free
    //                   apples found and the would counters went up; FIXED = 11 found by the walk done in ts3fixes.
    //   {op: "undo"}    the 12 apples are taken out and destroyed.
    public static partial class Handlers
    {
        static void RegisterForceInvFindAll() { Dispatcher.Register("invfindall_force", ForceInvFindAll); }

        static Sim sIfafSim;
        static List<Ingredient> sIfafItems = new List<Ingredient>();
        static int[] sIfafBase, sIfafAfter;
        static int sIfafFound = -1;
        const int kIfafWould = 35816, kIfafFixed = 35817, kIfafErr = 35819, kIfafItemWould = 35820, kIfafItemFixed = 35821;

        static int[] IfafCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kIfafItemFixed) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool IfafMine(IGameObject o, object data) { return o is Ingredient && sIfafItems.Contains((Ingredient)o); }

        static object ForceInvFindAll(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sIfafSim != null; IfafUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                IfafUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null && Household.ActiveHousehold != null)
                    foreach (Sim s in Household.ActiveHousehold.Sims) if (s != null && !s.HasBeenDestroyed && s.Inventory != null) { sim = s; break; }
                if (sim == null || sim.Inventory == null || sim.IsNPC) throw new McpException("invfindall_force: no household Sim with an inventory");
                IngredientData d;
                if (!IngredientData.NameToDataMap.TryGetValue("Apple", out d) || d == null) throw new McpException("invfindall_force: no ingredient data 'Apple'");
                sIfafSim = sim;
                for (int i = 0; i < 12; i++)
                {
                    Ingredient ing = Ingredient.Create(d);
                    if (ing == null) continue;
                    sIfafItems.Add(ing);
                    if (!sim.Inventory.TryToAdd(ing)) { IfafUndo(); throw new McpException("invfindall_force: the Sim's inventory refused an apple"); }
                }
                uint n0 = sim.Inventory.GetStackNumber(sIfafItems[0]);
                int same = 0;
                foreach (Ingredient ing in sIfafItems) if (sim.Inventory.GetStackNumber(ing) == n0) same++;
                if (!sim.Inventory.SetInUse(sIfafItems[0])) { IfafUndo(); throw new McpException("invfindall_force: SetInUse refused"); }
                sIfafBase = null; sIfafAfter = null; sIfafFound = -1;
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sim.FullName; r0["apples"] = sIfafItems.Count; r0["in_first_stack"] = same;
                return r0;
            }
            if (sIfafSim == null || sIfafItems.Count == 0) throw new McpException("invfindall_force: run op setup first");
            if (op == "trigger")
            {
                sIfafBase = (int[])IfafCounters().Clone();
                sIfafFound = sIfafSim.Inventory.FindAll<Ingredient>(true, IfafMine, null).Count;
                sIfafAfter = (int[])IfafCounters().Clone();
                Dictionary<string, object> tr = Util.Obj();
                tr["found"] = sIfafFound;
                return tr;
            }
            if (op != "read") throw new McpException("invfindall_force: op setup|trigger|read|undo");
            if (sIfafAfter == null) throw new McpException("invfindall_force: run op trigger before read");
            int would = sIfafAfter[kIfafWould] - sIfafBase[kIfafWould], fx = sIfafAfter[kIfafFixed] - sIfafBase[kIfafFixed], err = sIfafAfter[kIfafErr] - sIfafBase[kIfafErr],
                iw = sIfafAfter[kIfafItemWould] - sIfafBase[kIfafItemWould], ifx = sIfafAfter[kIfafItemFixed] - sIfafBase[kIfafItemFixed];
            bool? on = ModOn("invfindallfast");
            int free = sIfafItems.Count - 1;
            string verdict = err > 0 ? "NOBUG" : sIfafFound == 0 && would > 0 && iw >= free ? "BROKEN" : sIfafFound == free && fx > 0 && ifx >= free ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "invfindallfast force (switch " + (on == true ? "on" : "off") + ", invfindallitem " + (ModOn("invfindallitem") == true ? "on" : "off") + "): " + sIfafSim.FullName
                + ", " + sIfafItems.Count + " apples in one stack, one in use; FindAll(checkInUse) found " + sIfafFound + " of " + free + " free; would " + would + ", fixed " + fx
                + ", item would " + iw + ", item fixed " + ifx + ", errors " + err + "; verdict: " + verdict;
            res["would_35816"] = would; res["fixed_35817"] = fx; res["errors_35819"] = err; res["item_would_35820"] = iw; res["item_fixed_35821"] = ifx;
            return res;
        }

        static void IfafUndo()
        {
            Sim sim = sIfafSim;
            foreach (Ingredient ing in sIfafItems)
            {
                if (ing == null || ing.HasBeenDestroyed) continue;
                if (sim != null && sim.Inventory != null) { sim.Inventory.SetNotInUse(ing); sim.Inventory.TryToRemove(ing); }
                ing.Destroy();
            }
            sIfafItems.Clear();
            sIfafSim = null; sIfafBase = null; sIfafAfter = null; sIfafFound = -1;
        }
    }
}
