using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // lotscanorder_force (repro lotscanorder-force, docs/3405). Puts a finished group meal with no servings left next to the
    // active Sim (Recipe.CreateFinishedFood, as the game makes one), runs Put Away Leftovers' test for the active Sim on it
    // (EA's Definition.Test, or the swap on it), then destroys the meal. An empty platter cannot be put away, so the answer
    // is false in both arms; the counters show whether the lot's fridge query ran first.
    //   Line "lotscanorder force (switch off|on): test false|true; would .., fixed .., errors ..; verdict: ...".
    //   BROKEN = test false and would 34050 +1 (EA queried the lot first); FIXED = test false and fixed 34051 +1.
    public static partial class Handlers
    {
        static void RegisterForceLotScanOrder() { Dispatcher.Register("lotscanorder_force", ForceLotScanOrder); }

        delegate bool LsoTestFn(Sim a, ServingContainer target, bool isAutonomous, ref GreyedOutTooltipCallback cb);

        static int[] LsoCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 34052) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static object ForceLotScanOrder(Args a)
        {
            RequireLive();
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.LotCurrent == null) throw new McpException("lotscanorder_force: no active Sim on a lot");
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type def = typeof(ServingContainer.PutAwayLeftovers).GetNestedType("Definition", BindingFlags.NonPublic | BindingFlags.Public);
            MethodInfo test = def == null ? null : def.GetMethod("Test", all, null, new Type[] { typeof(Sim), typeof(ServingContainer), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
            if (test == null) throw new McpException("lotscanorder_force: PutAwayLeftovers.Definition.Test not found");
            LsoTestFn fn = (LsoTestFn)Delegate.CreateDelegate(typeof(LsoTestFn), ServingContainer.PutAwayLeftovers.Singleton, test); // bind-ok: EA's test (or the swap on it)
            Recipe recipe = null;
            foreach (Recipe c in Recipe.Recipes)
                if (c != null && !string.IsNullOrEmpty(c.GroupServingContainer) && c.SingleServingContainer != "PlateChild" && !Recipe.Snacks.Contains(c)) { recipe = c; break; }
            if (recipe == null) throw new McpException("lotscanorder_force: no group recipe");
            ServingContainerGroup g = recipe.CreateFinishedFood(Recipe.MealQuantity.Group, Quality.Nice) as ServingContainerGroup;
            if (g == null) throw new McpException("lotscanorder_force: recipe " + recipe.Key + " made no group serving");
            FieldInfo left = typeof(ServingContainerGroup).GetField("mNumServingsLeft", all);
            int[] before, aft;
            bool r;
            try
            {
                g.SetPosition(sim.Position + sim.ForwardVector);
                g.AddToWorld();
                if (left != null) left.SetValue(g, 0);
                before = LsoCounters();
                GreyedOutTooltipCallback cb = null;
                r = fn(sim, g, true, ref cb);
                aft = LsoCounters();
            }
            finally { g.Destroy(); }
            int would = aft[34050] - before[34050], fixedN = aft[34051] - before[34051], err = aft[34052] - before[34052];
            bool? on = ModOn("lotscanorder");
            string verdict = r || err > 0 ? "NOBUG" : would == 1 && fixedN == 0 ? "BROKEN" : fixedN == 1 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "lotscanorder force (switch " + (on == true ? "on" : "off") + "): test " + (r ? "true" : "false")
                + "; would " + would + ", fixed " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_34050"] = would; res["fixed_34051"] = fixedN; res["errors_34052"] = err;
            return res;
        }
    }
}
