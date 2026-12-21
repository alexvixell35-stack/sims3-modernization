using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // barbrawlexit_force {op: setup|trigger|read|cleanup} (repro barbrawlexit-force, docs/2566). Test set-up only.
    // setup: two free grown human NPCs (no service, not selectable, no brawl); the target is moved 1 m in front of the
    //   initiator so EA's jig fits between them; both queues cancelled.
    // trigger: EA's BarBrawlSituation.Create(initiator, target, ...) (state BarBrawlStateLoop, the two StartBrawl pushed), then
    //   the target's StartBrawl (SingletonB) cancelled at once: the master's StartSync finds no linked interaction and Run
    //   returns false; StartBrawl.Cleanup (hooked by barbrawlexit when on at load) destroys the jig.
    // read: line "barbrawlexit force (switch off|on): ...; verdict: BROKEN (brawl live, jig gone) | FIXED (brawl exited)".
    // cleanup: EA's Exit on a brawl of ours still live.
    public static partial class Handlers
    {
        static void RegisterForceBarBrawlExit() { Dispatcher.Register("barbrawlexit_force", ForceBarBrawlExit); }

        static Sim sBbfA, sBbfB;
        static BarBrawlSituation sBbfSit;
        static int[] sBbfC0;
        static readonly List<BarBrawlSituation> sBbfMade = new List<BarBrawlSituation>();

        static object ForceBarBrawlExit(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            if (op == "setup") return BbfSetup();
            if (op == "cleanup")
            {
                int n = 0;
                foreach (BarBrawlSituation b in sBbfMade)
                    if (b != null && !b.SituationExited) { b.Exit(); n++; }
                sBbfMade.Clear();
                return "barbrawlexit_force cleanup: exited " + n;
            }
            if (sBbfA == null) throw new McpException("barbrawlexit_force: run op setup first");
            if (op == "trigger") return BbfTrigger();
            if (op != "read") throw new McpException("op: setup, trigger, read or cleanup");
            if (sBbfSit == null) throw new McpException("barbrawlexit_force: run op trigger first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            bool on = ModOn("barbrawlexit") == true;
            bool listed = Situation.sAllSituations.Contains(sBbfSit);
            bool jigGone = sBbfSit.Jig == null || sBbfSit.Jig.HasBeenDestroyed;
            string state = sBbfSit.Child == null ? "none" : sBbfSit.Child.ToString();
            string verdict = sBbfSit.SituationExited && !listed ? "FIXED" : !sBbfSit.SituationExited && listed && jigGone ? "BROKEN" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "barbrawlexit force (switch " + (on ? "on" : "off") + "): brawl of " + sBbfA.FullName + " and " + sBbfB.FullName
                + ", exited " + sBbfSit.SituationExited + ", listed " + listed + ", state " + state + ", jig gone " + jigGone + "; verdict: " + verdict;
            r["would"] = BbfDelta(c, 14420); r["fixed"] = BbfDelta(c, 13560) + BbfDelta(c, 13561); r["errors"] = BbfDelta(c, 13562);
            return r;
        }

        static int BbfDelta(int[] c, int i) { return c == null || sBbfC0 == null || c.Length <= i ? -1 : c[i] - sBbfC0[i]; }

        static bool BbfFree(Sim s, Sim active)
        {
            if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.IsSelectable || s.Service != null || s.SimDescription == null) return false;
            if (!s.SimDescription.YoungAdultOrAdult || (active != null && s.Household == active.Household) || s.LotCurrent == null) return false;
            foreach (BarBrawlSituation b in Situation.GetSituations<BarBrawlSituation>())
                if (b.IsInvolved(s)) return false;
            return true;
        }

        static object BbfSetup()
        {
            sBbfA = null; sBbfB = null; sBbfSit = null;
            Sim active = Util.ActiveSim();
            Sim x = null, y = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!BbfFree(s, active)) continue;
                if (x == null) x = s; else { y = s; break; }
            }
            if (y == null) throw new McpException("need two free young adult / adult NPCs (no service, not selectable, in no brawl)");
            x.InteractionQueue.CancelAllInteractions();
            y.InteractionQueue.CancelAllInteractions();
            Vector3 fwd = x.ForwardVector;
            y.SetPosition(x.Position + fwd);
            y.SetForward(-fwd);
            sBbfA = x; sBbfB = y;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            sBbfC0 = c == null ? null : (int[])c.Clone();
            return "initiator " + x.FullName + " on " + x.LotCurrent.Name + ", target " + y.FullName + " moved in front";
        }

        static object BbfTrigger()
        {
            Type startT = typeof(BarBrawlSituation).GetNestedType("StartBrawl", BindingFlags.NonPublic);
            FieldInfo defB = startT == null ? null : startT.GetField("SingletonB", BindingFlags.Public | BindingFlags.Static);
            if (defB == null) throw new McpException("BarBrawlSituation+StartBrawl.SingletonB not found");
            List<BarBrawlSituation> before = new List<BarBrawlSituation>(Situation.GetSituations<BarBrawlSituation>());
            BarBrawlSituation.Create(sBbfA, sBbfB, new InteractionPriority(InteractionPriorityLevel.High), false, false);
            BarBrawlSituation sit = null;
            foreach (BarBrawlSituation b in Situation.GetSituations<BarBrawlSituation>())
                if (!before.Contains(b) && b.Initiator == sBbfA) { sit = b; break; }
            if (sit == null) throw new McpException("EA's BarBrawlSituation.Create made no brawl (no jig fits between " + sBbfA.FullName + " and " + sBbfB.FullName + ")");
            sBbfMade.Add(sit); sBbfSit = sit;
            sBbfB.InteractionQueue.CancelAllInteractionsByType((InteractionDefinition)defB.GetValue(null));
            return "brawl made (state " + (sit.Child == null ? "none" : sit.Child.ToString()) + "), the target's StartBrawl cancelled before sync";
        }
    }
}
