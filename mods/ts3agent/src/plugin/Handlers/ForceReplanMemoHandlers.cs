using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro of ts3fixes simblockmemo / replanmemo and their hh variants (repros simblockmemo-force, replanmemo-force,
    // docs/977 §2, §7): a failed route of a Sim asked again (Route.Replan) with nothing changed. Test set-up only.
    // replanmemo_force {op: "setup", who: "npc"|"hh", people: bool}: picks an idle teen+ human Sim (npc: non-active household,
    //   not selectable; hh: the active household) with no other Sim within 6 m (the memo's scene radius), snapshots counters.
    // {op: "trigger"}: a new route of that Sim (BlockedByPeople = people, the stand-and-wait's flag) planned to a point far
    //   outside the world (fails), then Replan twice in a row, no yield between: the first is a real plan the memo remembers,
    //   the second the repeat EA plans again (off) or the memo answers (on).
    // {op: "read"}: "line" = "<simblockmemo|replanmemo> force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + deltas.
    public static partial class Handlers
    {
        static void RegisterForceReplanMemo() { Dispatcher.Register("replanmemo_force", ForceReplanMemo); }

        static Sim sFrmSim;
        static bool sFrmPeople;
        static int[] sFrmC0;
        static string sFrmWho = "", sFrmFacts = "";

        static int[] FrmCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 6578) throw new McpException("replanmemo_force: ts3fixes counters 6540-6578 missing (ts3fixes without simblockmemo loaded?)");
            return c;
        }

        static bool FrmIdleAlone(Sim x)
        {
            if (x == null || x.HasBeenDestroyed || !x.InWorld || x.SimDescription == null || !x.SimDescription.IsHuman || !x.SimDescription.TeenOrAbove
                || x.Household == null || x.Posture != x.Standing || x.InteractionQueue == null || x.InteractionQueue.GetHeadInteraction() != null) return false;
            foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>(x.Position, 6.5f)) if (o != x) return false;
            return true;
        }

        static object ForceReplanMemo(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = FrmCounters();
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                bool hh = a.Str("who", "npc") == "hh";
                Sim pick = null;
                foreach (Sim x in new List<Sim>(LotManager.Actors))
                {
                    if (!FrmIdleAlone(x)) continue;
                    if (hh ? x.Household == Household.ActiveHousehold : BoatGoneNpc(x)) { pick = x; break; }
                }
                if (pick == null) throw new McpException("replanmemo_force setup: no idle teen+ human " + (hh ? "household" : "NPC") + " Sim with nobody within 6 m");
                sFrmSim = pick; sFrmWho = hh ? "household" : "npc"; sFrmPeople = a.Bool("people", false);
                sFrmC0 = (int[])c.Clone(); sFrmFacts = "";
                r["sim"] = pick.FullName; r["who"] = sFrmWho; r["people"] = sFrmPeople;
                return r;
            }
            if (op == "trigger")
            {
                Sim s = sFrmSim;
                if (s == null || !FrmIdleAlone(s)) throw new McpException("replanmemo_force trigger: run setup first (the picked Sim is gone, busy or no longer alone)");
                Route route = s.CreateRoute();
                if (route == null) throw new McpException("replanmemo_force trigger: the Sim has no route");
                route.SetOption(Route.RouteOption.BlockedByPeople, sFrmPeople);
                RoutePlanResult p0 = route.PlanToPoint(new Vector3(-5000f, 0f, -5000f));
                if (p0.Succeeded()) throw new McpException("replanmemo_force trigger: the far point planned (expected a failure)");
                RoutePlanResult p1 = route.Replan();
                RoutePlanResult p2 = route.Replan();
                sFrmFacts = s.FullName + " (" + sFrmWho + ") people " + (sFrmPeople ? "yes" : "no") + ": replan 1 " + p1.mType + ", replan 2 " + p2.mType;
                r["facts"] = sFrmFacts;
                return r;
            }
            if (sFrmC0 == null) throw new McpException("replanmemo_force read: run setup and trigger first");
            int would = sFrmPeople ? 6543 : 6567, fixd = sFrmPeople ? 6542 : 6566, err = sFrmPeople ? 6547 : 6578, ex = sFrmPeople ? 6548 : 6573, asks = sFrmPeople ? 6540 : 6564;
            int dW = c[would] - sFrmC0[would], dF = c[fixd] - sFrmC0[fixd], dE = c[err] - sFrmC0[err], dX = c[ex] - sFrmC0[ex], dA = c[asks] - sFrmC0[asks];
            string sw = sFrmPeople ? "simblockmemo" : "replanmemo";
            // BROKEN: the repeat ask was planned again by EA (seen: would or exempt); FIXED: answered from the memo
            string verdict = sFrmFacts.Length == 0 || dA == 0 ? "NOBUG" : dF > 0 ? "FIXED" : (dW > 0 || dX > 0) ? "BROKEN" : "NOBUG";
            string line = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): hh " + (ModOn(sw + "hh") == true ? "on" : "off") + ", "
                + (sFrmFacts.Length > 0 ? sFrmFacts : "not triggered") + ", counters would +" + dW + " fixed +" + dF + " exempt +" + dX + " errors +" + dE + " asks +" + dA + "; verdict: " + verdict;
            DiagLine(line);
            r["line"] = line; r["would"] = dW; r["fixed"] = dF; r["exempt"] = dX; r["errors"] = dE; r["asks"] = dA;
            return r;
        }
    }
}
