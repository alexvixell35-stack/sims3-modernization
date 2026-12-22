using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // kleptosteal_force (repro kleptosteal-force, docs/3202).
    //   {op: "npc"}   an NPC (not selectable, human, teen or older, instantiated) that is a Kleptomaniac, or one that takes the
    //                 trait for the call (removed again), runs SwipeSomethingAutonomous.Definition.Test by reflection (autonomous,
    //                 its current lot). Line "kleptonpcswipe force (switch off|on): Sim <name>, test <bool>; would +a, refused +b,
    //                 errors +e; verdict: BROKEN|FIXED|NOBUG". BROKEN = would +1 (EA's test ran for an NPC whose pushed swipe can
    //                 never start); FIXED = test False and refused +1.
    //   {op: "steal"} TraitFunctions.TraitKleptomaniacStealItemFromSchool on the active Sim, timed; every object it adds to the
    //                 family inventory is destroyed again. Line "kleptostealpick force (switch off|on): us <t>, added <k>; drawn +a,
    //                 would +b, errors +e; verdict: ..". BROKEN = would +1 (EA's O(n^2) pick ran); FIXED = drawn +1.
    public static partial class Handlers
    {
        delegate bool KsfTestFn(Sim actor, Lot target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback);
        static void RegisterForceKleptoSteal() { Dispatcher.Register("kleptosteal_force", ForceKleptoSteal); }

        const BindingFlags kKsfAll = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        static int[] KsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 32829) throw new McpException("ts3fixes counters missing or too short");
            return (int[])c.Clone();
        }

        static object ForceKleptoSteal(Args a)
        {
            RequireLive();
            string op = a.Str("op", "npc");
            Dictionary<string, object> r = Util.Obj();
            int[] c0 = KsfCounters();
            if (op == "npc")
            {
                Sim pick = null; bool added = false;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.IsSelectable || !s.InWorld || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove || s.TraitManager == null) continue;
                    if (s.TraitManager.HasElement(TraitNames.Kleptomaniac)) { pick = s; added = false; break; }
                    if (pick == null) pick = s;
                }
                if (pick == null) throw new McpException("kleptosteal_force: no instantiated NPC");
                if (!pick.TraitManager.HasElement(TraitNames.Kleptomaniac))
                {
                    added = pick.TraitManager.AddElement(TraitNames.Kleptomaniac);
                    if (!added) throw new McpException("kleptosteal_force: " + pick.FullName + " did not take the Kleptomaniac trait");
                }
                string res;
                try
                {
                    Type dt = typeof(TraitFunctions).Assembly.GetType("Sims3.Gameplay.Core.SwipeSomethingAutonomous");
                    FieldInfo sf = dt == null ? null : dt.GetField("Singleton", kKsfAll);
                    object def = sf == null ? null : sf.GetValue(null);
                    MethodInfo test = def == null ? null : def.GetType().GetMethod("Test", kKsfAll, null, new Type[] { typeof(Sim), typeof(Lot), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
                    if (test == null) throw new McpException("kleptosteal_force: SwipeSomethingAutonomous.Definition.Test not found");
                    Lot lot = pick.LotCurrent ?? LotManager.GetWorldLot();
                    GreyedOutTooltipCallback tip = null;
                    try { res = ((KsfTestFn)Delegate.CreateDelegate(typeof(KsfTestFn), def, test))(pick, lot, true, ref tip).ToString(); }  // bind-ok: EA's concrete Definition.Test; Invoke on the hooked method threw TargetException (12-22 load)
                    catch (Exception e) { if (e is ResetException) throw; res = "threw " + e.GetType().Name; }
                }
                finally { if (added) pick.TraitManager.RemoveElement(TraitNames.Kleptomaniac); }
                int[] c1 = KsfCounters();
                int w = c1[32824] - c0[32824], f = c1[32825] - c0[32825], e1 = c1[32826] - c0[32826];
                bool? on = ModOn("kleptonpcswipe");
                string v = e1 > 0 ? "NOBUG" : on != true && w == 1 && f == 0 ? "BROKEN" : on == true && f == 1 && w == 0 && res == "False" ? "FIXED" : "NOBUG";
                r["line"] = "kleptonpcswipe force (switch " + (on == true ? "on" : "off") + "): Sim " + pick.FullName + (added ? " (trait added)" : "") + ", test " + res
                    + "; would +" + w + ", refused +" + f + ", errors +" + e1 + "; verdict: " + v;
                return r;
            }
            if (op != "steal") throw new McpException("kleptosteal_force: op npc|steal");
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.Household == null || sim.Household.SharedFamilyInventory == null) throw new McpException("kleptosteal_force: no active Sim with a family inventory");
            Inventory inv = sim.Household.SharedFamilyInventory.Inventory;
            Dictionary<ObjectGuid, bool> before = new Dictionary<ObjectGuid, bool>();
            foreach (GameObject o in inv.FindAll<GameObject>(false)) before[o.ObjectId] = true;
            StopWatch sw = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            sw.Restart();
            string threw = null;
            try { TraitFunctions.TraitKleptomaniacStealItemFromSchool(sim); }
            catch (Exception e) { threw = e.GetType().Name; }
            sw.Stop();
            float us = sw.GetElapsedTimeFloat();
            int removed = 0;
            foreach (GameObject o in inv.FindAll<GameObject>(false))
            {
                if (before.ContainsKey(o.ObjectId)) continue;
                inv.TryToRemove(o); o.Destroy(); removed++;
            }
            int[] c2 = KsfCounters();
            int d = c2[32827] - c0[32827], wd = c2[32828] - c0[32828], e2 = c2[32829] - c0[32829];
            bool? pon = ModOn("kleptostealpick");
            string pv = e2 > 0 || threw != null ? "NOBUG" : pon != true && wd == 1 && d == 0 ? "BROKEN" : pon == true && d == 1 && wd == 0 ? "FIXED" : "NOBUG";
            r["line"] = "kleptostealpick force (switch " + (pon == true ? "on" : "off") + "): us " + us.ToString("F0") + ", added " + removed + (threw != null ? ", threw " + threw : "")
                + "; drawn +" + d + ", would +" + wd + ", errors +" + e2 + "; verdict: " + pv;
            r["us"] = us;
            return r;
        }
    }
}
