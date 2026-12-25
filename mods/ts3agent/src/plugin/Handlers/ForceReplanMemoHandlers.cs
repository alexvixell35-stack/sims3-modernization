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
    // replanmemo_force {who: "npc"|"hh", people: bool}, one command: a teen+ human Sim who is not walking (npc: non-active household,
    //   not selectable; hh: the active household, the selected Sim first) gets a new route (BlockedByPeople = people, the stand-and-wait's
    //   flag) to a point far outside the world, which fails; then Replan twice with no yield between: the first is a real plan the
    //   memo remembers, the second the repeat EA plans again (off) or the memo answers (on). Nobody moves within one command, so
    //   Sims near by do not matter, and the Sim's own orders are not touched.
    //   "line" = "<simblockmemo|replanmemo> force (switch off|on): hh off|on, (<who>) ...; verdict: BROKEN|FIXED|NOBUG".
    //   A household Sim with the household switch off is a control, not an arm: "force control: ...; answer: EXEMPT", no verdict.
    public static partial class Handlers
    {
        static void RegisterForceReplanMemo() { Dispatcher.Register("replanmemo_force", ForceReplanMemo); }

        static int[] FrmCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 6578) throw new McpException("replanmemo_force: ts3fixes counters 6540-6578 missing (ts3fixes without simblockmemo loaded?)");
            return c;
        }

        static Sim FrmPick(bool hh)
        {
            List<Sim> all = new List<Sim>(LotManager.Actors);
            if (hh && Sim.ActiveActor != null) all.Insert(0, Sim.ActiveActor);
            Sim busy = null;
            foreach (Sim x in all)
            {
                if (x == null || x.HasBeenDestroyed || !x.InWorld || x.SimDescription == null || !x.SimDescription.IsHuman || !x.SimDescription.TeenOrAbove
                    || x.Household == null || x.IsRouting || (hh ? x.Household != Household.ActiveHousehold : !BoatGoneNpc(x))) continue;
                if (x.Posture == x.Standing) return x;
                if (busy == null) busy = x;
            }
            return busy;
        }

        static object ForceReplanMemo(Args a)
        {
            RequireLive();
            int[] c = FrmCounters();
            bool hh = a.Str("who", "npc") == "hh", people = a.Bool("people", false);
            Sim s = FrmPick(hh);
            if (s == null) throw new McpException("replanmemo_force: no teen+ human " + (hh ? "household" : "NPC") + " Sim in the world who is not walking");
            Route route = s.CreateRoute();
            if (route == null) throw new McpException("replanmemo_force: the test Sim has no route");
            int[] c0 = (int[])c.Clone();
            route.SetOption(Route.RouteOption.BlockedByPeople, people);
            RoutePlanResult p0 = route.PlanToPoint(new Vector3(-5000f, 0f, -5000f));
            if (p0.Succeeded()) throw new McpException("replanmemo_force: the far point planned (expected a failure)");
            RoutePlanResult p1 = route.Replan();
            RoutePlanResult p2 = route.Replan();
            int would = people ? 6543 : 6567, fixd = people ? 6542 : 6566, err = people ? 6547 : 6578, ex = people ? 6548 : 6573, asks = people ? 6540 : 6564;
            int dW = c[would] - c0[would], dF = c[fixd] - c0[fixd], dE = c[err] - c0[err], dX = c[ex] - c0[ex], dA = c[asks] - c0[asks];
            string sw = people ? "simblockmemo" : "replanmemo";
            bool on = ModOn(sw) == true, hhOn = ModOn(sw + "hh") == true;
            string facts = "(" + (hh ? "household" : "npc") + ") people " + (people ? "yes" : "no") + ": replan 1 " + p1.mType + ", replan 2 " + p2.mType
                + ", counters would +" + dW + " fixed +" + dF + " exempt +" + dX + " errors +" + dE + " asks +" + dA;
            string line = hh && on && !hhOn
                ? sw + " force control: hh off, " + facts + "; answer: " + (dX == 1 && dF == 0 && dW == 0 ? "EXEMPT" : "WRONG")
                // BROKEN: EA planned the repeat again; FIXED: answered from the memo
                : sw + " force (switch " + (on ? "on" : "off") + "): hh " + (hhOn ? "on" : "off") + ", " + facts + "; verdict: " + (dA == 0 ? "NOBUG" : dF > 0 ? "FIXED" : dW > 0 ? "BROKEN" : "NOBUG");
            DiagLine(line);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = line; r["would"] = dW; r["fixed"] = dF; r["exempt"] = dX; r["errors"] = dE; r["asks"] = dA;
            return r;
        }
    }
}
