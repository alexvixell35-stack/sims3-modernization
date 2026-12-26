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

        static Sim sHftA, sHftB;
        static bool sHftAdded, sHftListed;
        static int[] sHftBase, sHftAfter;
        const int kHftWould = 28604, kHftFixed = 28605, kHftErr = 28606;

        static int[] HftCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHftErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static MethodInfo HftFind()
        {
            Type hoop = Type.GetType("Sims3.Store.Objects.BBallHoop, Sims3StoreObjects");
            Type ch = hoop == null ? null : hoop.GetNestedType("ChallengePlayer", BindingFlags.NonPublic | BindingFlags.Public);
            Type def = ch == null ? null : ch.GetNestedType("Definition", BindingFlags.NonPublic | BindingFlags.Public);
            MethodInfo m = def == null ? null : def.GetMethod("FindPossiblePlayer2s", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (m == null) throw new McpException("hoopfatigued_force: BBallHoop+ChallengePlayer+Definition.FindPossiblePlayer2s not found");
            return m;
        }

        static List<SimDescription> HftList(Sim a)
        {
            return (List<SimDescription>)HftFind().Invoke(null, new object[] { a, a.LotCurrent, false });
        }

        static bool HftOk(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.ChildOrAbove
                && s.BuffManager != null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot;
        }

        static object ForceHoopFatigued(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sHftAdded; HftUndo(); Dictionary<string, object> u = Util.Obj(); u["fatigued_removed"] = had; return u; }
            if (op == "setup")
            {
                HftUndo();
                sHftA = sHftB = null;
                int refused = 0;
                for (int pass = 0; pass < 2 && sHftB == null; pass++)  // pass 0: NPC pairs only
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (!HftOk(s) || (pass == 0 && (s.IsSelectable || s.Household == Household.ActiveHousehold))) continue;
                        List<SimDescription> list = HftList(s);
                        if (list == null) continue;
                        foreach (SimDescription d in list)
                        {
                            Sim b = d == null ? null : d.CreatedSim;
                            if (!HftOk(b) || b == s || b.BuffManager.HasElement(BuffNames.Fatigued)) continue;
                            if (pass == 0 && (b.IsSelectable || b.Household == Household.ActiveHousehold)) continue;
                            // some Sims cannot have the moodlet (EA's AddElement refuses it by trait or occult): on to the next one
                            b.BuffManager.AddElement(BuffNames.Fatigued, Origin.None);
                            if (!b.BuffManager.HasElement(BuffNames.Fatigued)) { refused++; continue; }
                            sHftA = s; sHftB = b; break;
                        }
                        if (sHftB != null) break;
                    }
                if (sHftB == null) throw new McpException("hoopfatigued_force: no lot with two human Sims where EA's partner list for one holds the other and takes the Fatigued moodlet (" + refused + " refused it)");
                sHftAdded = true;
                sHftBase = (int[])HftCounters().Clone();
                sHftAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sHftA.FullName; r["partner"] = sHftB.FullName; r["lot"] = sHftA.LotCurrent.Name;
                return r;
            }
            if (sHftA == null || sHftB == null || sHftBase == null) throw new McpException("hoopfatigued_force: run op setup first");
            if (op == "trigger")
            {
                if (!HftOk(sHftA) || !HftOk(sHftB) || sHftA.LotCurrent != sHftB.LotCurrent || !sHftB.BuffManager.HasElement(BuffNames.Fatigued))
                    throw new McpException("hoopfatigued_force: the setup no longer holds (run op setup again)");
                sHftBase = (int[])HftCounters().Clone();  // deltas of this one synchronous call only
                List<SimDescription> list = HftList(sHftA);
                sHftAfter = (int[])HftCounters().Clone();
                sHftListed = list != null && list.Contains(sHftB.SimDescription);
                Dictionary<string, object> t = Util.Obj();
                t["listed"] = sHftListed; t["partners"] = list == null ? 0 : list.Count;
                return t;
            }
            if (op != "read") throw new McpException("hoopfatigued_force: op setup|trigger|read|undo");
            if (sHftAfter == null) throw new McpException("hoopfatigued_force: run op trigger before read");
            int would = sHftAfter[kHftWould] - sHftBase[kHftWould], fix = sHftAfter[kHftFixed] - sHftBase[kHftFixed], err = sHftAfter[kHftErr] - sHftBase[kHftErr];
            bool? on = ModOn("hoopfatigued");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && sHftListed ? "BROKEN" : fix > 0 && would == 0 && !sHftListed ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "hoopfatigued force (switch " + (on == true ? "on" : "off") + "): EA's contest partner list for " + sHftA.FullName + " with "
                + sHftB.FullName + " Fatigued: partner listed " + (sHftListed ? "yes" : "no") + ", fatigued partner kept " + would + ", taken out " + fix
                + ", errors " + err + "; verdict: " + verdict;
            res["would_28604"] = would; res["fixed_28605"] = fix; res["errors_28606"] = err; res["listed"] = sHftListed;
            return res;
        }

        static void HftUndo()
        {
            try { if (sHftAdded && sHftB != null && !sHftB.HasBeenDestroyed && sHftB.BuffManager != null) sHftB.BuffManager.RemoveElement(BuffNames.Fatigued); } catch (Exception) { }
            sHftAdded = false;
        }
    }
}
