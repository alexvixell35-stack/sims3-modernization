using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros of docs/2061 (InventingFix1215.cs), one NPC Sim each (the fixes cover NPCs with the main switch alone):
    // timemachinepast_force (repro timemachinepast-force):
    //   {op: "setup"}   picks an NPC Sim that is not a ghost (EA's RemoveGhost returns false for it) and remembers the counters.
    //   {op: "trigger"} sets the fix's test seam Fixes.Inv15PastRollForTest = 0 (LoseGhost) and calls EA's private
    //                   TimeMachine.ExecutePastEvent on a TimeMachine (one in the world, else a script object never placed;
    //                   RemoveGhost touches the machine only on success).
    //   {op: "read"}    line "timemachinepast force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = outcome LoseGhost (0) returned for a Sim with no ghost (would up); FIXED = None (6), fixed up.
    // sculptscraporphan_force (repro sculptscraporphan-force):
    //   {op: "setup"}   picks an NPC Sim with an inventory, makes 2 scrap piles ("scrapPile", EP2) in it, and builds EA's private
    //                   SculptingStation.CreateSculpture with that Sim as actor and the 2 scraps in mListOfScrapInUse.
    //   {op: "trigger"} takes the scraps out with EA's Inventory.RemoveByForce (CreateSculpture's metal path) and runs the
    //                   interaction's Cleanup (the hooked method).
    //   {op: "read"}    BROKEN = the scraps are still alive out of the inventory after Cleanup (would up); FIXED = destroyed.
    //   {op: "undo"}    destroys any scrap setup made that is still alive.
    public static partial class Handlers
    {
        static void RegisterForceInventing1215()
        {
            Dispatcher.Register("timemachinepast_force", ForceTimeMachinePast);
            Dispatcher.Register("sculptscraporphan_force", ForceSculptScrapOrphan);
        }

        static int[] Inv15Counters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 24451) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Sim Inv15Npc(bool needInventory)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman) continue;
                if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                if (s.SimDescription.IsGhost) continue;
                if (needInventory && s.Inventory == null) continue;
                return s;
            }
            throw new McpException("no NPC Sim (not a ghost, not in the active household) instantiated in the world");
        }

        static string Inv15Verdict(int err, int would, int fixedN, bool brokenSeen, bool fixedSeen)
        {
            if (err > 0) return "NOBUG";
            if (brokenSeen && would > 0 && fixedN == 0) return "BROKEN";
            if (fixedSeen && fixedN > 0 && would == 0) return "FIXED";
            return "NOBUG";
        }

        // ---- timemachinepast ----
        static Sim sTmpSim;
        static int[] sTmpBase, sTmpAfter;
        static int sTmpOutcome = -1;

        static object ForceTimeMachinePast(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sTmpSim = Inv15Npc(false);
                sTmpBase = (int[])Inv15Counters().Clone();
                sTmpAfter = null; sTmpOutcome = -1;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sTmpSim.FullName;
                return r;
            }
            if (sTmpSim == null || sTmpBase == null) throw new McpException("timemachinepast_force: run op setup first");
            if (op == "trigger")
            {
                TimeMachine tm = null;
                foreach (TimeMachine t in Sims3.Gameplay.Queries.GetObjects<TimeMachine>()) { if (t != null && !t.HasBeenDestroyed) { tm = t; break; } }
                if (tm == null) tm = Activator.CreateInstance(typeof(TimeMachine), true) as TimeMachine;
                MethodInfo m = typeof(TimeMachine).GetMethod("ExecutePastEvent", BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(Sim) }, null);
                FieldInfo seam = null;
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type ft = asm.GetType("Ts3Fixes.Fixes", false);
                    if (ft != null) { seam = ft.GetField("Inv15PastRollForTest", BindingFlags.Public | BindingFlags.Static); if (seam != null) break; }
                }
                if (tm == null || m == null || seam == null) throw new McpException("timemachinepast_force: TimeMachine, ExecutePastEvent or Fixes.Inv15PastRollForTest not found");
                seam.SetValue(null, 0); // LoseGhost
                sTmpBase = (int[])Inv15Counters().Clone(); // deltas of this one synchronous call only
                // EA's return type is a private enum, so the delegate type is built here: Converter<Sim, TravelOutcomesPast>. Its own
                // Invoke is called through reflection (target = the delegate, not the swapped method), then runs EA's method natively.
                Type pastFnT = typeof(Converter<,>).MakeGenericType(typeof(Sim), m.ReturnType);
                Delegate past = Delegate.CreateDelegate(pastFnT, tm, m);  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                try { sTmpOutcome = Convert.ToInt32(pastFnT.GetMethod("Invoke").Invoke(past, new object[] { sTmpSim })); }
                finally { seam.SetValue(null, -1); }
                sTmpAfter = (int[])Inv15Counters().Clone();
                Dictionary<string, object> t2 = Util.Obj();
                t2["outcome"] = sTmpOutcome;
                return t2;
            }
            if (op != "read") throw new McpException("timemachinepast_force: op setup|trigger|read");
            if (sTmpAfter == null) throw new McpException("timemachinepast_force: run op trigger before read");
            int[] c = sTmpAfter, b = sTmpBase;
            int would = c[24444] - b[24444], fixedN = c[24445] - b[24445] + c[24446] - b[24446], err = c[24447] - b[24447];
            bool? on = ModOn("timemachinepast");
            string verdict = Inv15Verdict(err, would, fixedN, sTmpOutcome == 0, sTmpOutcome == 6);
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "timemachinepast force (switch " + (on == true ? "on" : "off") + "): " + sTmpSim.FullName + " (no ghost), forced roll LoseGhost, ExecutePastEvent outcome "
                + sTmpOutcome + " (0 LoseGhost, 6 None); failed event kept " + would + ", dropped " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_24444"] = would; res["fixed_24445_24446"] = fixedN; res["errors_24447"] = err;
            return res;
        }

        // ---- sculptscraporphan ----
        static Sim sSsoSim;
        static InteractionInstance sSsoInst;
        static List<Scrap> sSsoScraps = new List<Scrap>();
        static int[] sSsoBase, sSsoAfter;

        static object ForceSculptScrapOrphan(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                SsoUndo();
                Sim s = Inv15Npc(true);
                Type ct = typeof(SculptingStation).GetNestedType("CreateSculpture", BindingFlags.NonPublic);
                FieldInfo lf = ct == null ? null : ct.GetField("mListOfScrapInUse", BindingFlags.Instance | BindingFlags.NonPublic);
                if (lf == null) throw new McpException("sculptscraporphan_force: SculptingStation.CreateSculpture.mListOfScrapInUse not found");
                InteractionInstance ii = Activator.CreateInstance(ct, true) as InteractionInstance;
                List<Scrap> list = ii == null ? null : lf.GetValue(ii) as List<Scrap>;
                if (list == null) throw new McpException("sculptscraporphan_force: could not build a CreateSculpture instance");
                ii.IInstanceActor = s;
                // CreateSculpture.Cleanup's own body reads the generic Actor field (Actor.Inventory.SetNotInUse per scrap), which
                // only Init sets: without it the 12-21d trigger threw NullReferenceException in the original body.
                InteractionInstance<Sim, SculptingStation> gi = ii as InteractionInstance<Sim, SculptingStation>;
                if (gi == null) throw new McpException("sculptscraporphan_force: CreateSculpture is not an InteractionInstance<Sim, SculptingStation>");
                gi.Actor = s;
                // EA's InteractionInstance.Cleanup reads Target (InteractionObjectPair.Target) in RemoveFromLine: a bare
                // Activator instance has no pair, which threw NullReferenceException in the 12-21 trigger. The pair is EA's
                // own definition with no target (RemoveFromLine and the StandardExit test skip a null target; no station is used).
                FieldInfo sf = ct.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                InteractionDefinition def = sf == null ? null : sf.GetValue(null) as InteractionDefinition;
                if (def == null) throw new McpException("sculptscraporphan_force: CreateSculpture.Singleton not found");
                ii.InteractionObjectPair = new InteractionObjectPair(def, null);
                for (int i = 0; i < 2; i++)
                {
                    Scrap sc = GlobalFunctions.CreateObjectOutOfWorld("scrapPile", ProductVersion.EP2) as Scrap;
                    if (sc == null) { SsoUndo(); throw new McpException("sculptscraporphan_force: scrapPile (EP2) could not be made (Ambitions not loaded?)"); }
                    sSsoScraps.Add(sc);
                    // EA's TryToAdd purges what it puts in an NPC's inventory (it answers true but the scrap is destroyed: the 12-21d
                    // rerun read 0 left, 2 destroyed in the off arm); TryToAddTemporary keeps it, and Contains checks that it stayed
                    if (!s.Inventory.TryToAddTemporary(sc) || sc.HasBeenDestroyed || !s.Inventory.Contains(sc)) { SsoUndo(); throw new McpException("sculptscraporphan_force: " + s.FullName + "'s inventory did not keep the scrap"); }
                    list.Add(sc);
                }
                sSsoSim = s; sSsoInst = ii;
                sSsoBase = (int[])Inv15Counters().Clone();
                sSsoAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["scraps"] = sSsoScraps.Count;
                return r;
            }
            if (op == "undo") { int n = SsoUndo(); Dictionary<string, object> u = Util.Obj(); u["destroyed"] = n; return u; }
            if (sSsoInst == null || sSsoBase == null) throw new McpException("sculptscraporphan_force: run op setup first");
            if (op == "trigger")
            {
                foreach (Scrap sc in sSsoScraps) sSsoSim.Inventory.RemoveByForce(sc); // CreateSculpture's metal take (adds it to the scene)
                sSsoBase = (int[])Inv15Counters().Clone();
                sSsoInst.Cleanup();
                sSsoAfter = (int[])Inv15Counters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["cleanup"] = true;
                return t;
            }
            if (op != "read") throw new McpException("sculptscraporphan_force: op setup|trigger|read|undo");
            if (sSsoAfter == null) throw new McpException("sculptscraporphan_force: run op trigger before read");
            int alive = 0, gone = 0;
            foreach (Scrap sc in sSsoScraps)
            {
                if (sc == null || sc.HasBeenDestroyed) gone++;
                else if (!sSsoSim.Inventory.Contains(sc)) alive++;
            }
            int[] c = sSsoAfter, b = sSsoBase;
            int would = c[24448] - b[24448], fixedN = c[24449] - b[24449] + c[24450] - b[24450], err = c[24451] - b[24451];
            bool? on = ModOn("sculptscraporphan");
            string verdict = Inv15Verdict(err, would, fixedN, alive > 0, gone == sSsoScraps.Count && alive == 0);
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "sculptscraporphan force (switch " + (on == true ? "on" : "off") + "): " + sSsoSim.FullName + ", " + sSsoScraps.Count
                + " scraps taken with RemoveByForce, after CreateSculpture.Cleanup: left in the scene " + alive + ", destroyed " + gone
                + "; scrap left " + would + ", destroyed by the fix " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_24448"] = would; res["fixed_24449_24450"] = fixedN; res["errors_24451"] = err;
            return res;
        }

        static int SsoUndo()
        {
            int n = 0;
            foreach (Scrap sc in sSsoScraps)
            {
                if (sc == null || sc.HasBeenDestroyed) continue;
                try { if (sSsoSim != null && sSsoSim.Inventory != null && sSsoSim.Inventory.Contains(sc)) sSsoSim.Inventory.TryToRemove(sc); sc.Destroy(); n++; }
                catch (Exception) { }
            }
            sSsoScraps.Clear();
            sSsoInst = null;
            return n;
        }
    }
}
