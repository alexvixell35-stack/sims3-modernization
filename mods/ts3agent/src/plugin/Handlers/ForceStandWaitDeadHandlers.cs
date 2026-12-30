using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Agent
{
    // standwaitdead_force {who: "npc" | "household"} (repro standwaitdead-force, docs/686 §7b): the fix's blocked-cycle step
    //   (Ts3Fixes.Fixes.SwdCycle, which StandWait.cs runs after EA's cycle handler) on a real route of a real Sim whose plan
    //   gives a dead answer: "no destination", or "no path" with no blocker named. EA's own wait loop is not entered.
    //   A route with no destination at all answers plain Failed (native: no destination container, docs/93 §2.1), so a real
    //   goal is needed. Tried in this order until Plan, Replan with people and Replan without people are all dead: the
    //   centres of solid objects near the Sim, a destination list that was filled and cleared, a point outside the world.
    //   Control: the same cycles with an answer that names a Sim as the blocker must keep waiting.
    //   npc = a townie, household = the active Sim. The route is never followed, the Sim is not touched.
    //   Answer {"line":"standwaitdead force (switch off|on, hh off|on): ...; verdict: BROKEN|FIXED|NOBUG"}: BROKEN = still
    //   waiting after all cycles with would or exempt up; FIXED = the wait ended and ended (8742) is up.
    public static partial class Handlers
    {
        static void RegisterForceStandWaitDead() { Dispatcher.Register("standwaitdead_force", ForceStandWaitDead); }

        const BindingFlags kFswbnnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        const int kFswbnnEnded = 8742, kFswbnnWould = 8744, kFswbnnWouldPlan = 8745, kFswbnnExempt = 8746, kFswbnnErrors = 8750;
        const int kFswbnnMaxPlans = 24, kFswbnnMaxObjects = 12;
        const float kFswbnnRadius = 20f;
        static readonly string[] kFswbnnSolid = { "Fridge", "Stove", "Counter", "Bookshelf", "Bookcase", "Dresser" };

        static bool FswbnnDead(RoutePlanResult r)
        {
            return r.mType == RoutePlanResultType.FailedBecauseNoDestinationSpecified
                || (r.mType == RoutePlanResultType.FailedBecauseNoPathToDestination && r.mBlockerType == RouteBlockerType.None);
        }

        static object FswbnnStatic(Type t, string field)
        {
            FieldInfo f = t == null ? null : t.GetField(field, kFswbnnAll);
            if (f == null) throw new McpException("setup: ts3fixes field " + field + " not found");
            return f.GetValue(null);
        }

        static bool FswbnnUsable(Sim s, MethodInfo held)
        {
            if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimRoutingComponent == null || s.SimDescription == null || s.SimDescription.ToddlerOrBelow) return false;
            InteractionInstance ia = s.InteractionQueue == null ? null : s.InteractionQueue.GetCurrentInteraction() ?? s.InteractionQueue.GetHeadInteraction();
            return !(bool)held.Invoke(null, new object[] { ia });  // a walk to a baby or toddler keeps EA's wait
        }

        // One try. goal null = add a destination and clear the list again. Returns the route when all three plans are dead.
        static Route FswbnnTry(Sim sim, Vector3? goal, string what, ref int plans, List<string> tried)
        {
            Route r = sim.CreateRoute();
            r.SetOption(Route.RouteOption.BlockedByPeople, true);
            PointDestination d = new PointDestination();
            d.mPoint = goal.HasValue ? goal.Value : sim.Position;
            r.AddDestination(d);
            if (!goal.HasValue) r.ClearDestinationList();
            string[] step = { "plan", "replan", "replan without people" };
            for (int i = 0; i < step.Length; i++)
            {
                if (i == 2) r.SetOption(Route.RouteOption.BlockedByPeople, false);
                RoutePlanResult res = i == 0 ? r.Plan() : r.Replan();
                plans++;
                if (i == 2) r.SetOption(Route.RouteOption.BlockedByPeople, true);
                if (FswbnnDead(res)) continue;
                tried.Add(what + ": " + step[i] + " " + res.mType + "/" + res.mBlockerType);
                return null;
            }
            return r;
        }

        static Route FswbnnDeadRoute(Sim sim, out string what)
        {
            List<string> tried = new List<string>();
            int plans = 0, objects = 0;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(sim.Position, kFswbnnRadius))
            {
                if (objects >= kFswbnnMaxObjects || plans > kFswbnnMaxPlans - 9) break;  // the last two goals and this one need up to 9
                if (o == null || o.HasBeenDestroyed || !o.InWorld || o.RoomId != sim.RoomId) continue;
                string n = o.GetType().Name;
                bool solid = false;
                foreach (string k in kFswbnnSolid) if (n.IndexOf(k, StringComparison.Ordinal) >= 0) solid = true;
                if (!solid) continue;
                objects++;
                what = "centre of a " + n;
                Route r = FswbnnTry(sim, o.Position, what, ref plans, tried);
                if (r != null) return r;
            }
            what = "cleared destination list";
            Route c = FswbnnTry(sim, null, what, ref plans, tried);
            if (c != null) return c;
            what = "point outside the world";
            c = FswbnnTry(sim, new Vector3(-10000f, sim.Position.y, -10000f), what, ref plans, tried);
            if (c != null) return c;
            throw new McpException("setup: no goal gave a dead answer in " + plans + " plans: " + string.Join("; ", tried.ToArray()));
        }

        // Runs the blocked cycles as StandWait.cs does; returns the cycle the wait ended in, 0 = still waiting. fake = the
        // answer to hand in instead of a real replan.
        static int FswbnnCycles(Type stT, MethodInfo cycle, Sim sim, Route r, RoutePlanResult? fake, int cycles, int[] c, out object st, out int how)
        {
            st = Activator.CreateInstance(stT, true);
            stT.GetField("Action", kFswbnnAll).SetValue(st, new object());
            stT.GetField("Start", kFswbnnAll).SetValue(st, SimClock.CurrentTime());
            how = 0;
            for (int i = 1; i <= cycles; i++)
            {
                foreach (string f in new string[] { "Cycles", "Blocked", "RunBlocked" }) stT.GetField(f, kFswbnnAll).SetValue(st, i);
                RoutePlanResult res = fake.HasValue ? fake.Value : r.Replan();
                how = (int)cycle.Invoke(null, new object[] { st, sim, r, res, c });
                if (how != 0) return i;
            }
            return 0;
        }

        static object ForceStandWaitDead(Args a)
        {
            RequireLive();
            string who = a.Str("who", "npc");
            if (who != "npc" && who != "household") throw new McpException("standwaitdead_force: who npc|household");
            Type fx = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) { fx = asm.GetType("Ts3Fixes.Fixes", false); if (fx != null) break; }
            Type stT = fx == null ? null : fx.GetNestedType("SwfState", kFswbnnAll), inst = fx == null ? null : fx.Assembly.GetType("Ts3Fixes.Instantiator", false);
            MethodInfo cycle = fx == null ? null : fx.GetMethod("SwdCycle", kFswbnnAll), held = fx == null ? null : fx.GetMethod("SwdHeld", kFswbnnAll),
                player = fx == null ? null : fx.GetMethod("IsPlayerSim", kFswbnnAll, null, new Type[] { typeof(Sim) }, null);
            if (stT == null || inst == null || cycle == null || held == null || player == null) throw new McpException("setup: ts3fixes with StandWaitDead.cs is not loaded");
            foreach (string f in new string[] { "Action", "Start", "Cycles", "Blocked", "RunBlocked", "Dead", "DeadBy" })
                if (stT.GetField(f, kFswbnnAll) == null) throw new McpException("setup: SwfState." + f + " not found");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFswbnnErrors) throw new McpException("setup: ts3fixes counters missing or too short");
            int deadCycles = (int)FswbnnStatic(inst, "kStandWaitDeadCycles"), cycles = deadCycles + 2;
            if (deadCycles <= 0) throw new McpException("setup: kStandWaitDeadCycles is 0 (never ends a wait)");
            // no clip in this test: the wait starts now, so the clip's grace has not passed
            if ((float)FswbnnStatic(inst, "kClipGraceMinutes") <= 0f) throw new McpException("setup: kClipGraceMinutes is 0, the fix could move the Sim");

            Sim sim = null;
            if (who == "household") { Sim s = Sim.ActiveActor; if (FswbnnUsable(s, held)) sim = s; }
            else foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (FswbnnUsable(s, held) && s.IsHuman && !(bool)player.Invoke(null, new object[] { s })) { sim = s; break; }
            if (sim == null) throw new McpException("setup: no " + who + " Sim with a route");

            string goal;
            Route r = FswbnnDeadRoute(sim, out goal);
            RoutePlanResult seen = r.PlanResult, other = seen;
            other.mType = RoutePlanResultType.FailedBecauseNoPathToDestination;
            other.mBlockerType = RouteBlockerType.Sim;
            object st;
            int how;
            int ctlEnded = FswbnnCycles(stT, cycle, sim, r, other, cycles, c, out st, out how);

            int[] b = (int[])c.Clone();
            int endedAt = FswbnnCycles(stT, cycle, sim, r, null, cycles, c, out st, out how);
            int dEnd = c[kFswbnnEnded] - b[kFswbnnEnded], dWould = c[kFswbnnWould] + c[kFswbnnWouldPlan] - b[kFswbnnWould] - b[kFswbnnWouldPlan],
                dEx = c[kFswbnnExempt] - b[kFswbnnExempt], dErr = c[kFswbnnErrors] - b[kFswbnnErrors];
            bool on = ModOn("standwaitdead") == true, hh = ModOn("standwaitdeadhh") == true;
            string by = (string)stT.GetField("DeadBy", kFswbnnAll).GetValue(st);
            string verdict = ctlEnded != 0 || dErr > 0 ? "NOBUG" : endedAt > 0 && how == 1 && dEnd > 0 ? "FIXED" : endedAt == 0 && (dWould > 0 || dEx > 0) ? "BROKEN" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "standwaitdead force (switch " + (on ? "on" : "off") + ", hh " + (hh ? "on" : "off") + "): one Sim (" + who + "), goal " + goal + ", replan " + seen.mType
                + " blocker " + seen.mBlockerType + ", " + stT.GetField("Dead", kFswbnnAll).GetValue(st) + " dead cycles, "
                + (endedAt > 0 ? "wait ended in cycle " + endedAt : "still waiting after " + cycles + " cycles (EA's wait)") + (string.IsNullOrEmpty(by) ? "" : " (" + by + ")")
                + "; control with a Sim as blocker: " + (ctlEnded == 0 ? "keeps waiting" : "ended in cycle " + ctlEnded)
                + "; would +" + dWould + ", ended +" + dEnd + ", exempt +" + dEx + ", errors +" + dErr + "; verdict: " + verdict;
            return res;
        }
    }
}
