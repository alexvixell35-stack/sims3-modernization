using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // snackbowlfunds_force (repro snackbowlfunds-force, docs/2141): "Put out snack bowl" on a professional bar has no
    // funds test, so it is offered to a household that cannot pay and then does nothing.
    //   {op: "setup"}   takes a professional bar (BarAdvanced) without a snack bowl on a Sim's home lot (the active Sim's
    //                   first; the repro buys one there with buy_object), and sets that household's funds below
    //                   SnackBowl.kRefillEmptyCost with EA's Household.SetFamilyFunds ("undo" puts them back).
    //   {op: "trigger"} calls the Test of EA's BarAdvanced+PlaceSnackBowl definition for that Sim and bar (the call the pie
    //                   menu makes). The counters are taken right before this synchronous call.
    //   {op: "read"}    line "snackbowlfunds force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = offered without the funds (would up); FIXED = greyed out with a tooltip (fixed up).
    //   {op: "undo"}    puts the household funds back.
    public static partial class Handlers
    {
        static void RegisterForceSnackBowlFunds() { Dispatcher.Register("snackbowlfunds_force", ForceSnackBowlFunds); }

        static Sim sSffqSim;
        static BarAdvanced sSffqBar;
        static Household sSffqHh;
        static int sSffqFunds = -1;
        static bool sSffqOffered, sSffqTooltip;
        static int[] sSffqBase, sSffqAfter;
        const int kSffqWould = 28612, kSffqFixed = 28613, kSffqErr = 28614;

        static int[] SffqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSffqErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool SffqBarOk(BarAdvanced b) { return b != null && !b.HasBeenDestroyed && b.InWorld && b.CurrentSnackBowl == null && b.LotCurrent != null && !b.LotCurrent.IsWorldLot; }

        static bool SffqSimOk(Sim s, BarAdvanced b)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.Household != null && s.LotHome == b.LotCurrent;
        }

        delegate bool SffqTestFn(Sim a, BarAdvanced target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        static object ForceSnackBowlFunds(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sSffqFunds >= 0; SffqUndo(); Dictionary<string, object> u = Util.Obj(); u["funds_restored"] = had; return u; }
            if (op == "setup")
            {
                SffqUndo();
                sSffqSim = null; sSffqBar = null;
                Sim active = Sim.ActiveActor;
                BarAdvanced[] bars = Sims3.Gameplay.Queries.GetObjects<BarAdvanced>();
                foreach (BarAdvanced b in bars)
                    if (SffqBarOk(b) && active != null && SffqSimOk(active, b)) { sSffqBar = b; sSffqSim = active; break; }
                if (sSffqBar == null)
                    foreach (BarAdvanced b in bars)
                    {
                        if (!SffqBarOk(b)) continue;
                        foreach (Sim s in b.LotCurrent.GetSims())
                            if (SffqSimOk(s, b)) { sSffqBar = b; sSffqSim = s; break; }
                        if (sSffqBar != null) break;
                    }
                if (sSffqBar == null) throw new McpException("snackbowlfunds_force: no professional bar without a snack bowl on the home lot of a Sim who is in the world (" + bars.Length + " bars; did the buy_object step place one?)");
                sSffqHh = sSffqSim.Household;
                sSffqFunds = sSffqHh.FamilyFunds;
                int low = Math.Max(0, SnackBowl.kRefillEmptyCost - 4);
                sSffqHh.SetFamilyFunds(low);
                if (sSffqHh.FamilyFunds >= SnackBowl.kRefillEmptyCost) { SffqUndo(); throw new McpException("snackbowlfunds_force: the household funds did not go below the bowl cost"); }
                sSffqBase = (int[])SffqCounters().Clone();
                sSffqAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sSffqSim.FullName; r["bar"] = sSffqBar.GetType().Name; r["lot"] = sSffqBar.LotCurrent.Name;
                r["funds_before"] = sSffqFunds; r["funds"] = sSffqHh.FamilyFunds; r["bowl_cost"] = SnackBowl.kRefillEmptyCost;
                return r;
            }
            if (sSffqSim == null || sSffqBar == null || sSffqBase == null) throw new McpException("snackbowlfunds_force: run op setup first");
            if (op == "trigger")
            {
                if (!SffqBarOk(sSffqBar) || !SffqSimOk(sSffqSim, sSffqBar) || sSffqSim.FamilyFunds >= SnackBowl.kRefillEmptyCost)
                    throw new McpException("snackbowlfunds_force: the setup no longer holds (run op setup again)");
                const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                Type place = typeof(BarAdvanced).GetNestedType("PlaceSnackBowl", BindingFlags.NonPublic | BindingFlags.Public);
                FieldInfo single = place == null ? null : place.GetField("Singleton", all);
                object def = single == null ? null : single.GetValue(null);
                MethodInfo test = def == null ? null : def.GetType().GetMethod("Test", all, null,
                    new Type[] { typeof(Sim), typeof(BarAdvanced), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
                if (test == null) throw new McpException("snackbowlfunds_force: BarAdvanced+PlaceSnackBowl+Definition.Test not found");
                GreyedOutTooltipCallback tip = null;
                sSffqBase = (int[])SffqCounters().Clone();  // deltas of this one synchronous call only
                sSffqOffered = ((SffqTestFn)Delegate.CreateDelegate(typeof(SffqTestFn), def, test))(sSffqSim, sSffqBar, false, ref tip);  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                sSffqAfter = (int[])SffqCounters().Clone();
                sSffqTooltip = tip != null;
                Dictionary<string, object> t = Util.Obj();
                t["offered"] = sSffqOffered; t["tooltip"] = sSffqTooltip;
                return t;
            }
            if (op != "read") throw new McpException("snackbowlfunds_force: op setup|trigger|read|undo");
            if (sSffqAfter == null) throw new McpException("snackbowlfunds_force: run op trigger before read");
            int would = sSffqAfter[kSffqWould] - sSffqBase[kSffqWould], fix = sSffqAfter[kSffqFixed] - sSffqBase[kSffqFixed], err = sSffqAfter[kSffqErr] - sSffqBase[kSffqErr];
            bool? on = ModOn("snackbowlfunds");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && sSffqOffered ? "BROKEN" : fix > 0 && would == 0 && !sSffqOffered && sSffqTooltip ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "snackbowlfunds force (switch " + (on == true ? "on" : "off") + "): Put out snack bowl for " + sSffqSim.FullName + " on a "
                + sSffqBar.GetType().Name + " with funds " + sSffqSim.FamilyFunds + " below the bowl cost " + SnackBowl.kRefillEmptyCost + ": offered "
                + (sSffqOffered ? "yes" : "no") + ", tooltip " + (sSffqTooltip ? "yes" : "no") + "; offered without funds " + would + ", greyed out " + fix
                + ", errors " + err + "; verdict: " + verdict;
            res["would_28612"] = would; res["fixed_28613"] = fix; res["errors_28614"] = err;
            return res;
        }

        static void SffqUndo()
        {
            try { if (sSffqFunds >= 0 && sSffqHh != null) sSffqHh.SetFamilyFunds(sSffqFunds); } catch (Exception) { }
            sSffqFunds = -1;
        }
    }
}
