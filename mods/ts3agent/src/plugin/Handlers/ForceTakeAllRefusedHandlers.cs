using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.UI;

namespace Ts3Agent
{
    // takeallrefused_force (repro takeallrefused-force, docs/3701): EA's Take All removes each stack from the container and
    // ignores a refused add to the Sim's inventory, so the refused stack is lost from both.
    //   {op: "setup"}   one apple (EA's Ingredient.Create) goes into the household's family inventory, and Sim is taken off
    //                   its ItemComponent's valid inventories (EA's RemoveTypeFromValidInventories), a stand-in for the
    //                   items the Sim inventory refuses (bunk beds, group stations in a chest). The Sim inventory must refuse it.
    //   {op: "trigger"} the HUD InventoryPanel's secondary inventory is pointed at the family inventory's UI model, its Sim
    //                   inventory at the Sim's, and EA's OnTakeAllButtonClick runs once; both fields are restored after.
    //   {op: "read"}    "takeallrefused force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = the apple is in
    //                   neither inventory and would went up; FIXED = still in the family inventory and fixed went up.
    //   {op: "undo"}    the apple is taken out wherever it is and destroyed.
    public static partial class Handlers
    {
        delegate void TarClickFn(WindowBase sender, UIButtonClickEventArgs eventArgs);
        static void RegisterForceTakeAllRefused() { Dispatcher.Register("takeallrefused_force", ForceTakeAllRefused); }

        static Sim sTarSim;
        static Ingredient sTarApple;
        static Inventory sTarFam;
        static int[] sTarBase, sTarAfter;
        static bool sTarInFam, sTarInSim;
        const int kTarfWould = 35808, kTarfFixed = 35809, kTarfErr = 35811;

        static int[] TarfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kTarfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceTakeAllRefused(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sTarApple != null; TarfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                TarfUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.Inventory == null || sim.IsNPC || sim.Household == null) throw new McpException("takeallrefused_force: no active household Sim");
                SharedFamilyInventory sfi = sim.Household.SharedFamilyInventory;
                if (sfi == null || sfi.Inventory == null) throw new McpException("takeallrefused_force: no family inventory");
                IngredientData d;
                if (!IngredientData.NameToDataMap.TryGetValue("Apple", out d) || d == null) throw new McpException("takeallrefused_force: no ingredient data 'Apple'");
                sTarSim = sim; sTarFam = sfi.Inventory;
                sTarApple = Ingredient.Create(d);
                if (sTarApple == null) throw new McpException("takeallrefused_force: Ingredient.Create failed");
                if (!sTarFam.TryToAdd(sTarApple)) { TarfUndo(); throw new McpException("takeallrefused_force: the family inventory refused the apple"); }
                sTarApple.ItemComp.RemoveTypeFromValidInventories(typeof(Sim));
                if (sim.Inventory.CanAdd(sTarApple)) { TarfUndo(); throw new McpException("takeallrefused_force: the Sim inventory still takes the apple"); }
                sTarBase = null; sTarAfter = null;
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sim.FullName; r0["family_items"] = sTarFam.NumItemsStored;
                return r0;
            }
            if (sTarApple == null) throw new McpException("takeallrefused_force: run op setup first");
            if (op == "trigger")
            {
                const BindingFlags f = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
                Type pt = typeof(WindowBase).Assembly.GetType("Sims3.UI.Hud.InventoryPanel");  // internal class of UI.dll
                FieldInfo fi = pt == null ? null : pt.GetField("sInstance", f);
                object panel = fi == null ? null : fi.GetValue(null);
                if (panel == null) throw new McpException("takeallrefused_force: no HUD inventory panel");
                FieldInfo fs = pt.GetField("mCurrentSimInventory", f), fc = pt.GetField("mSecondaryInventory", f);
                MethodInfo m = pt.GetMethod("OnTakeAllButtonClick", f, null, new Type[] { typeof(WindowBase), typeof(UIButtonClickEventArgs) }, null);
                if (fs == null || fc == null || m == null) throw new McpException("takeallrefused_force: InventoryPanel members not found");
                object oldS = fs.GetValue(panel), oldC = fc.GetValue(panel);
                sTarBase = (int[])TarfCounters().Clone();
                try
                {
                    fs.SetValue(panel, sTarSim.InventoryComp.InventoryUIModel);
                    fc.SetValue(panel, sTarFam.Owner.InventoryComp.InventoryUIModel);
                    ((TarClickFn)Delegate.CreateDelegate(typeof(TarClickFn), panel, m))(null, null);  // bind-ok: EA's concrete InventoryPanel.OnTakeAllButtonClick; Invoke on the hooked method threw TargetException (12-22 load)
                }
                finally { fs.SetValue(panel, oldS); fc.SetValue(panel, oldC); }
                sTarAfter = (int[])TarfCounters().Clone();
                sTarInFam = sTarFam.Contains(sTarApple); sTarInSim = sTarSim.Inventory.Contains(sTarApple);
                Dictionary<string, object> tr = Util.Obj();
                tr["in_family"] = sTarInFam; tr["in_sim"] = sTarInSim;
                return tr;
            }
            if (op != "read") throw new McpException("takeallrefused_force: op setup|trigger|read|undo");
            if (sTarAfter == null) throw new McpException("takeallrefused_force: run op trigger before read");
            int would = sTarAfter[kTarfWould] - sTarBase[kTarfWould], fx = sTarAfter[kTarfFixed] - sTarBase[kTarfFixed], err = sTarAfter[kTarfErr] - sTarBase[kTarfErr];
            bool? on = ModOn("takeallrefused");
            string verdict = err > 0 ? "NOBUG" : !sTarInFam && !sTarInSim && would > 0 ? "BROKEN" : sTarInFam && fx > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "takeallrefused force (switch " + (on == true ? "on" : "off") + "): " + sTarSim.FullName + ", Take All on a family inventory with an apple the Sim refuses; in family "
                + sTarInFam + ", in Sim " + sTarInSim + "; would " + would + ", fixed " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_35808"] = would; res["fixed_35809"] = fx; res["errors_35811"] = err;
            return res;
        }

        static void TarfUndo()
        {
            Ingredient i = sTarApple;
            if (i != null && !i.HasBeenDestroyed)
            {
                if (sTarFam != null && sTarFam.Contains(i)) sTarFam.TryToRemove(i);
                if (sTarSim != null && sTarSim.Inventory != null && sTarSim.Inventory.Contains(i)) sTarSim.Inventory.TryToRemove(i);
                i.Destroy();
            }
            sTarApple = null; sTarSim = null; sTarFam = null; sTarBase = null; sTarAfter = null; sTarInFam = false; sTarInSim = false;
        }
    }
}
