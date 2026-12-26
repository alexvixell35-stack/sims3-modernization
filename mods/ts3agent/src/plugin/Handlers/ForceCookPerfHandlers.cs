using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // cookperf_force (repros canmakefacts-force / cleanupwasher-force, docs/5702): EA's per-recipe and per-dish tests repeat
    // the same lot scans on every call.
    //   {op: "setup", fix: "canmakefacts"|"cleanupwasher"}  canmakefacts: picks the first recipe with a single serving;
    //                   cleanupwasher: makes a single serving next to the active Sim (destroyed in undo); with or without a
    //                   washer on the lot (the memo holds either answer).
    //   {op: "trigger"} 20 calls in one sim tick: EA's Food.CanMake (10 args, tech check on) with the active Sim on its lot, or
    //                   EA's Clean Up Test (InteractionDefinition.Test, player call) on the dish; every answer must be the same.
    //   {op: "read"}    line "<fix> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = EA's scans on every call (would 20, memo 0); FIXED = scans once, memo for the rest.
    //   {op: "undo"}    destroys the test dish.
    public static partial class Handlers
    {
        static void RegisterForceCookPerf() { Dispatcher.Register("cookperf_force", ForceCookPerf); }

        static string sCpfFix;
        static Sim sCpfMe;
        static Recipe sCpfRecipe;
        static ServingContainer sCpfDish;
        static bool sCpfSame, sCpfDone;
        static string sCpfAnswer;
        static int[] sCpfBase, sCpfAfter;
        const int kCpfN = 20;

        static int[] CpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 47843) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceCookPerf(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { CpfUndo(); return Util.Obj(); }
            if (op == "setup")
            {
                CpfUndo();
                string fix = a.Str("fix", "canmakefacts");
                if (fix != "canmakefacts" && fix != "cleanupwasher") throw new McpException("cookperf_force: fix canmakefacts|cleanupwasher");
                Sim me = Util.ActiveSim();
                if (me == null || me.LotCurrent == null) throw new McpException("cookperf_force: no active Sim on a lot");
                Recipe recipe = null;
                foreach (Recipe c in Recipe.Recipes)
                    if (c != null && c.CanMakeSingleServing && !Recipe.Snacks.Contains(c)) { recipe = c; break; }
                if (recipe == null) throw new McpException("cookperf_force: no single-serving recipe");
                sCpfFix = fix; sCpfMe = me; sCpfRecipe = recipe; sCpfDone = false;
                Dictionary<string, object> r = Util.Obj();
                r["fix"] = fix; r["recipe"] = recipe.Key; r["active"] = me.FullName;
                if (fix == "cleanupwasher")
                {
                    ServingContainer dish = recipe.CreateFinishedFood(Recipe.MealQuantity.Single, Quality.Nice) as ServingContainer;
                    if (dish == null) throw new McpException("cookperf_force: recipe " + recipe.Key + " made no serving");
                    dish.SetPosition(me.Position + me.ForwardVector);
                    dish.SetForward(Vector3.UnitZ);
                    dish.AddToWorld();
                    sCpfDish = dish;
                    r["dish"] = dish.ObjectId.Value;
                }
                return r;
            }
            if (sCpfMe == null || sCpfFix == null) throw new McpException("cookperf_force: run op setup first");
            if (op == "trigger")
            {
                sCpfBase = (int[])CpfCounters().Clone();
                sCpfSame = true; sCpfAnswer = null;
                for (int i = 0; i < kCpfN; i++)
                {
                    string ans;
                    if (sCpfFix == "canmakefacts")
                        ans = Food.CanMake(sCpfRecipe, true, true, Food.GetCurrentMealTime(), Recipe.MealRepetition.MakeOne, sCpfMe.LotCurrent, sCpfMe,
                            Recipe.MealQuantity.Single, 0, null).ToString();
                    else
                    {
                        if (sCpfDish == null || sCpfDish.HasBeenDestroyed) throw new McpException("cookperf_force: test dish gone");
                        InteractionObjectPair iop = new InteractionObjectPair(ServingContainer.ServingContainer_CleanUp.Singleton, sCpfDish);
                        InteractionInstanceParameters p = new InteractionInstanceParameters(iop, sCpfMe, new InteractionPriority(InteractionPriorityLevel.UserDirected),
                            AutonomySearchType.None, InteractionFlags.UserDirected, new GameObjectHit(), null, false);
                        GreyedOutTooltipCallback cb = null;
                        ans = ServingContainer.ServingContainer_CleanUp.Singleton.Test(ref p, ref cb).ToString();
                    }
                    if (sCpfAnswer == null) sCpfAnswer = ans; else if (ans != sCpfAnswer) sCpfSame = false;
                }
                sCpfAfter = (int[])CpfCounters().Clone();
                sCpfDone = true;
                Dictionary<string, object> t = Util.Obj();
                t["answer"] = sCpfAnswer; t["same"] = sCpfSame; t["calls"] = kCpfN;
                return t;
            }
            if (op != "read") throw new McpException("cookperf_force: op setup|trigger|read|undo");
            if (!sCpfDone) throw new McpException("cookperf_force: run op trigger before read");
            bool cmf = sCpfFix == "canmakefacts";
            int iw = cmf ? 47830 : 47840, im = cmf ? 47832 : 47841, ifl = cmf ? 47833 : 47842, ie = cmf ? 47834 : 47843;
            int would = sCpfAfter[iw] - sCpfBase[iw], memo = sCpfAfter[im] - sCpfBase[im], fills = sCpfAfter[ifl] - sCpfBase[ifl], err = sCpfAfter[ie] - sCpfBase[ie];
            bool? on = ModOn(sCpfFix);
            string verdict = err > 0 || !sCpfSame ? "NOBUG" : would >= kCpfN && memo == 0 ? "BROKEN" : would == 0 && fills >= 1 && memo >= kCpfN - fills ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sCpfFix + " force (switch " + (on == true ? "on" : "off") + "): " + kCpfN + " calls in one tick, answer " + sCpfAnswer + " every time " + sCpfSame
                + "; EA scans (would) " + would + ", memo " + memo + ", fills " + fills + ", errors " + err + "; verdict: " + verdict;
            res["would"] = would; res["memo"] = memo; res["fills"] = fills; res["errors"] = err;
            return res;
        }

        static void CpfUndo()
        {
            try { if (sCpfDish != null && !sCpfDish.HasBeenDestroyed) sCpfDish.Destroy(); } catch (Exception) { }
            sCpfDish = null; sCpfMe = null; sCpfRecipe = null; sCpfFix = null; sCpfDone = false;
        }
    }
}
