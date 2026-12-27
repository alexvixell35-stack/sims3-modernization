using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // cancelindexguard_force (repro cancelindexguard-force, docs/4402): EA's InteractionQueue.CancelAllInteractions indexes
    // past the end when cancelling one entry removes another entry of the same queue.
    //   {op: "setup"}   picks an NPC (not selectable, not in the active household), clears its queue, queues three Go Here
    //                   orders to spots next to it (user-directed, as the trigger battery does) and links the last two
    //                   (InteractionInstance.LinkedInteractionInstance, the link EA's CleanupInteraction cancels with an
    //                   entry; in play the same shrink comes from OnFailure callbacks and cross-queue links).
    //   {op: "trigger"} EA's own CancelAllInteractions on that queue. Counters around this one call; an exception is caught.
    //   {op: "read"}    line "cancelindexguard force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = it threw ArgumentOutOfRangeException and the would counter rose (entries left behind);
    //                   FIXED = no throw, every entry gone or the head ending, the fixed counter rose.
    //   {op: "undo"}    cancels whatever is left in that Sim's queue.
    public static partial class Handlers
    {
        static void RegisterForceCancelIndexGuard() { Dispatcher.Register("cancelindexguard_force", ForceCancelIndexGuard); }

        static Sim sCifSim;
        static int[] sCifBase, sCifAfter;
        static string sCifThrew;
        static int sCifBefore = -1, sCifLeft = -1;
        const int kCifFixed = 40020, kCifHh = 40021, kCifErr = 40022, kCifWould = 40023;

        static int[] CifCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCifWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static InteractionInstance CifGoHere(Sim s, Vector3 goal)
        {
            InteractionInstance ii = Terrain.GoHere.GetSingleton(s, goal).CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            Terrain.GoHere gh = ii as Terrain.GoHere;
            if (gh != null) gh.SetDestination(goal, false);
            SetClickHit(ii, goal);
            return ii;
        }

        // Three orders, the last one linked to the one before it. Made again in the trigger: the Sim works them off between two steps.
        static void CifFill(Sim pick)
        {
            List<InteractionInstance> made = new List<InteractionInstance>();
            List<InteractionInstance> list = pick.InteractionQueue.InteractionList as List<InteractionInstance>;
            for (int i = 1; i <= 3; i++)
            {
                InteractionInstance ii = CifGoHere(pick, pick.Position + pick.ForwardVector * (0.5f * i));
                if (ii == null || list == null) continue;
                list.Add(ii);  // straight into the list: through the queue one Go Here replaces the last one
                made.Add(ii);
            }
            if (made.Count < 3) throw new McpException("cancelindexguard_force: only " + made.Count + " of 3 Go Here orders queued");
            made[2].LinkedInteractionInstance = made[1];
        }

        static object ForceCancelIndexGuard(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                CifUndo();
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.InteractionQueue == null || s.SimDescription == null || !s.SimDescription.IsHuman) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    pick = s; break;
                }
                if (pick == null) throw new McpException("cancelindexguard_force: no NPC Sim in the world");
                pick.InteractionQueue.CancelAllInteractions();
                CifFill(pick);
                sCifSim = pick; sCifAfter = null; sCifThrew = null; sCifBefore = pick.InteractionQueue.Count; sCifLeft = -1;
                sCifBase = (int[])CifCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["queue"] = sCifBefore;
                return r;
            }
            if (op == "undo") { CifUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (sCifSim == null || sCifBase == null) throw new McpException("cancelindexguard_force: run op setup first");
            if (op == "trigger")
            {
                sCifSim.InteractionQueue.CancelAllInteractions();
                CifFill(sCifSim);
                sCifBefore = sCifSim.InteractionQueue.Count;
                sCifBase = (int[])CifCounters().Clone();
                try { sCifSim.InteractionQueue.CancelAllInteractions(); }
                catch (Exception e) { sCifThrew = e.GetType().Name; }
                sCifAfter = (int[])CifCounters().Clone();
                sCifLeft = sCifSim.InteractionQueue.Count;
                Dictionary<string, object> t = Util.Obj();
                t["threw"] = sCifThrew; t["left"] = sCifLeft;
                return t;
            }
            if (op != "read") throw new McpException("cancelindexguard_force: op setup|trigger|read|undo");
            if (sCifAfter == null) throw new McpException("cancelindexguard_force: run op trigger before read");
            int[] c = sCifAfter;
            int would = c[kCifWould] - sCifBase[kCifWould], fx = c[kCifFixed] - sCifBase[kCifFixed] + c[kCifHh] - sCifBase[kCifHh], err = c[kCifErr] - sCifBase[kCifErr];
            bool? on = ModOn("cancelindexguard");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fx == 0 && sCifThrew != null ? "BROKEN" : fx > 0 && would == 0 && sCifThrew == null && sCifLeft <= 1 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "cancelindexguard force (switch " + (on == true ? "on" : "off") + "): " + sCifSim.FullName + " queue " + sCifBefore + " -> " + sCifLeft
                + (sCifThrew != null ? ", threw " + sCifThrew : ", no throw") + "; stale index thrown " + would + ", skipped " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_40023"] = would; res["fixed_40020_40021"] = fx; res["errors_40022"] = err;
            return res;
        }

        static void CifUndo()
        {
            if (sCifSim != null && !sCifSim.HasBeenDestroyed && sCifSim.InteractionQueue != null)
            {
                foreach (InteractionInstance ii in sCifSim.InteractionQueue.InteractionList) if (ii != null) ii.LinkedInteractionInstance = null;
                try { sCifSim.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
            }
            sCifSim = null;
        }
    }
}
