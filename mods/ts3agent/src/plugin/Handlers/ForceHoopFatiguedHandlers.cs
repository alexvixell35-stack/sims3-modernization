using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // hoopfatigued_force (repro hoopfatigued-force, docs/2137): the Store hoop's contest partner list
    // (BBallHoop+ChallengePlayer+Definition.FindPossiblePlayer2s) does not test the Fatigued moodlet, although the contest
    // fails at once for a fatigued Sim.
    //   {op: "setup"}   picks a lot with two human Sims where EA's own list for Sim A holds Sim B (NPCs first), and gives B
    //                   the Fatigued moodlet with EA's BuffManager.AddElement ("undo" removes it). Remembers the counters.
    //   {op: "trigger"} calls EA's FindPossiblePlayer2s(A, lot, free-throw) (the call the contest's Test and Run make; no
    //                   hoop object is needed for it). The counters are taken right before this synchronous call.
    //   {op: "read"}    line "hoopfatigued force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = the fatigued Sim is in the list (would up); FIXED = it is not (fixed up).
    //   {op: "undo"}    removes the Fatigued moodlet setup added.
    public static partial class Handlers
    {
        static void RegisterForceHoopFatigued() { Dispatcher.Register("hoopfatigued_force", ForceHoopFatigued); }

        static Sim sHffA, sHffB;
        static bool sHffAdded, sHffListed;
        static int[] sHffBase, sHffAfter;
        const int kHffWould = 28604, kHffFixed = 28605, kHffErr = 28606;

        static int[] HffCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHffErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static MethodInfo HffFind()
        {
            Type hoop = Type.GetType("Sims3.Store.Objects.BBallHoop, Sims3StoreObjects");
            Type ch = hoop == null ? null : hoop.GetNestedType("ChallengePlayer", BindingFlags.NonPublic | BindingFlags.Public);
            Type def = ch == null ? null : ch.GetNestedType("Definition", BindingFlags.NonPublic | BindingFlags.Public);
            MethodInfo m = def == null ? null : def.GetMethod("FindPossiblePlayer2s", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (m == null) throw new McpException("hoopfatigued_force: BBallHoop+ChallengePlayer+Definition.FindPossiblePlayer2s not found");
            return m;
        }

        static List<SimDescription> HffList(Sim a)
        {
            return (List<SimDescription>)HffFind().Invoke(null, new object[] { a, a.LotCurrent, false });
        }

        static bool HffOk(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.ChildOrAbove
                && s.BuffManager != null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot;
        }

        static object ForceHoopFatigued(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sHffAdded; HffUndo(); Dictionary<string, object> u = Util.Obj(); u["fatigued_removed"] = had; return u; }
            if (op == "setup")
            {
                HffUndo();
                sHffA = sHffB = null;
                for (int pass = 0; pass < 2 && sHffB == null; pass++)  // pass 0: NPC pairs only
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (!HffOk(s) || (pass == 0 && (s.IsSelectable || s.Household == Household.ActiveHousehold))) continue;
                        List<SimDescription> list = HffList(s);
                        if (list == null) continue;
                        foreach (SimDescription d in list)
                        {
                            Sim b = d == null ? null : d.CreatedSim;
                            if (!HffOk(b) || b == s || b.BuffManager.HasElement(BuffNames.Fatigued)) continue;
                            if (pass == 0 && (b.IsSelectable || b.Household == Household.ActiveHousehold)) continue;
                            sHffA = s; sHffB = b; break;
                        }
                        if (sHffB != null) break;
                    }
                if (sHffB == null) throw new McpException("hoopfatigued_force: no lot with two human Sims where EA's partner list for one holds the other");
                sHffB.BuffManager.AddElement(BuffNames.Fatigued, Origin.None);
                if (!sHffB.BuffManager.HasElement(BuffNames.Fatigued)) throw new McpException("hoopfatigued_force: " + sHffB.FullName + " did not take the Fatigued moodlet");
                sHffAdded = true;
                sHffBase = (int[])HffCounters().Clone();
                sHffAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sHffA.FullName; r["partner"] = sHffB.FullName; r["lot"] = sHffA.LotCurrent.Name;
                return r;
            }
            if (sHffA == null || sHffB == null || sHffBase == null) throw new McpException("hoopfatigued_force: run op setup first");
            if (op == "trigger")
            {
                if (!HffOk(sHffA) || !HffOk(sHffB) || sHffA.LotCurrent != sHffB.LotCurrent || !sHffB.BuffManager.HasElement(BuffNames.Fatigued))
                    throw new McpException("hoopfatigued_force: the setup no longer holds (run op setup again)");
                sHffBase = (int[])HffCounters().Clone();  // deltas of this one synchronous call only
                List<SimDescription> list = HffList(sHffA);
                sHffAfter = (int[])HffCounters().Clone();
                sHffListed = list != null && list.Contains(sHffB.SimDescription);
                Dictionary<string, object> t = Util.Obj();
                t["listed"] = sHffListed; t["partners"] = list == null ? 0 : list.Count;
                return t;
            }
            if (op != "read") throw new McpException("hoopfatigued_force: op setup|trigger|read|undo");
            if (sHffAfter == null) throw new McpException("hoopfatigued_force: run op trigger before read");
            int would = sHffAfter[kHffWould] - sHffBase[kHffWould], fix = sHffAfter[kHffFixed] - sHffBase[kHffFixed], err = sHffAfter[kHffErr] - sHffBase[kHffErr];
            bool? on = ModOn("hoopfatigued");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && sHffListed ? "BROKEN" : fix > 0 && would == 0 && !sHffListed ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "hoopfatigued force (switch " + (on == true ? "on" : "off") + "): EA's contest partner list for " + sHffA.FullName + " with "
                + sHffB.FullName + " Fatigued: partner listed " + (sHffListed ? "yes" : "no") + ", fatigued partner kept " + would + ", taken out " + fix
                + ", errors " + err + "; verdict: " + verdict;
            res["would_28604"] = would; res["fixed_28605"] = fix; res["errors_28606"] = err; res["listed"] = sHffListed;
            return res;
        }

        static void HffUndo()
        {
            try { if (sHffAdded && sHffB != null && !sHffB.HasBeenDestroyed && sHffB.BuffManager != null) sHffB.BuffManager.RemoveElement(BuffNames.Fatigued); } catch (Exception) { }
            sHffAdded = false;
        }
    }
}
