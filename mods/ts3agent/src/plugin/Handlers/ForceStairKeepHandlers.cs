using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Routing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro of ts3fixes stairkeep / stairkeephh (repro stairkeep-force, docs/696): a replan request arrives while a
    // Sim walks the last steps to a straight flight's lane start. Test set-up only.
    // stairkeep_force {op: "trigger", who: "npc"|"hh"}: picks a teen+ human Sim (npc: idle, not in the active household, not
    //   selectable; hh: the active household, whose autonomy goes off and whose Sim's queue is cancelled) and a straight flight
    //   (ends a level apart, active lot first) with a routable spot 2-4 m in front of its bottom end, from which the game's own
    //   plan to 1.5 m past the top end takes that flight. A task then waits up to 20 s until the Sim is free, puts it on the
    //   spot (test teleport, as setup_sims), sends it up with Go Here and watches (as portal_replan, post/staircombo-1205).
    //   The first frame the Sim's current route action is that flight's PortalAnimateThroughAction, before its animation and
    //   within 1.2 m (flat, same level) of the lane start, it calls EA's RoutingComponent.OnRoutingDataChanged()
    //   (ForceRouteReplan(false) -> the action's ForceReplan(false), the hooked method) once. It ends after 120 s wall-clock.
    // {op: "release"}: the household's autonomy on again (cleanup).
    // {op: "read"}: "done" once the request was decided (would, or kept and handed back) or the watcher ended;
    //   "line" = "stairkeep force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG|WAIT" + counter deltas
    //   (BROKEN: EA's ForceReplan stopped the walk, would +1 or exempt +1; FIXED: kept and handed back after the stairs).
    public static partial class Handlers
    {
        static void RegisterForceStairKeep() { Dispatcher.Register("stairkeep_force", ForceStairKeep); }

        const int kFskMaxPlans = 40;
        static int[] sFskC0;
        static int sFskGen;
        static bool sFskFired, sFskEnded;
        static string sFskWho = "", sFskFacts = "", sFskFire = "";

        static int[] FskCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 7843) throw new McpException("stairkeep_force: ts3fixes counters 7840-7843 missing (ts3fixes without stairkeep loaded?)");
            return c;
        }

        static bool FskFits(Sim x)
        {
            return x != null && !x.HasBeenDestroyed && x.InWorld && x.SimDescription != null && x.SimDescription.IsHuman
                && x.SimDescription.TeenOrAbove && x.Household != null && x.InteractionQueue != null && x.RoutingComponent != null;
        }

        static bool FskIdle(Sim x)
        {
            return FskFits(x) && x.Posture == x.Standing && x.InteractionQueue.GetHeadInteraction() == null;
        }

        // the game's own plan from the spot to the goal takes this flight
        static bool FskPlanUses(Sim sim, Stairs st, Vector3 from, Vector3 goal)
        {
            Route r = sim.CreateRoute();
            r.DoRouteFail = false;
            r.PlanToPointFromPoint(from, goal);
            if (!r.PlanResult.Succeeded()) return false;
            uint n = r.GetNumPaths();
            for (uint i = 0; i < n && i < 64u; i++)
            {
                PathData p = r.GetPathData(i);
                if (p.PathType == PathType.PortalPath && p.ObjectId == st.ObjectId) return true;
            }
            return false;
        }

        static void FskAutonomy(bool on)
        {
            Dictionary<string, object> aa = new Dictionary<string, object>();
            aa["enabled"] = on;
            if (!on) aa["sim"] = "household";
            AutonomyCmd(new Args(aa));
        }

        static object ForceStairKeep(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = FskCounters();
            Dictionary<string, object> r = Util.Obj();
            if (op == "release")
            {
                FskAutonomy(true);
                r["released"] = true;
                return r;
            }
            if (op == "trigger")
            {
                bool hh = a.Str("who", "npc") == "hh";
                Sim pick = null;
                int best = 0;
                foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!FskFits(x)) continue;
                    bool inHh = x.Household == Household.ActiveHousehold;
                    if (hh ? !inHh : (inHh || x.IsSelectable)) continue;
                    // a household Sim may be busy (its queue is cancelled below); an idle one first, then a standing one
                    int rank = FskIdle(x) ? 3 : !hh ? 0 : x.Posture == x.Standing ? 2 : 1;
                    if (rank > best) { best = rank; pick = x; }
                    if (best == 3) break;
                }
                if (pick == null) throw new McpException("stairkeep_force trigger: no " + (hh ? "teen+ human household" : "idle teen+ human NPC") + " Sim in the world");
                CASAgeGenderFlags ags = pick.SimDescription.AgeGenderSpecies;
                Stairs st = null;
                Vector3 spot = Vector3.Zero, fwd = Vector3.Zero, goal = Vector3.Zero;
                int plans = 0;
                for (int pass = 0; pass < 2 && st == null; pass++)  // the active lot first
                    foreach (Stairs o in Sims3.Gameplay.Queries.GetObjects<Stairs>())
                    {
                        if (o == null || o.HasBeenDestroyed || !o.InWorld || !(o.PortalComponent is Stairs.StairsPortalComponent)) continue;
                        Vector3 b = o.GetPositionOfSlot(Stairs.RoutingSlots.Stairs_Bottom0, ags, false), t = o.GetPositionOfSlot(Stairs.RoutingSlots.Stairs_Top0, ags, false);
                        if (t.y - b.y < 2f) continue;
                        Vector3 d = new Vector3(t.x - b.x, 0f, t.z - b.z);
                        float h = (float)Math.Sqrt(d.x * d.x + d.z * d.z);
                        if (h < 0.1f) continue;
                        d = new Vector3(d.x / h, 0f, d.z / h);
                        Lot lot = LotManager.GetLotAtPoint(b);
                        if (lot == null || lot.IsWorldLot || (lot == LotManager.ActiveLot) != (pass == 0)) continue;
                        Vector3 g = new Vector3(t.x + d.x * 1.5f, t.y, t.z + d.z * 1.5f);
                        foreach (float back in new float[] { 2.5f, 2f, 3f, 4f })
                        {
                            Vector3 p = new Vector3(b.x - d.x * back, b.y, b.z - d.z * back);
                            if (LotManager.GetLotAtPoint(p) != lot || !pick.IsPointInLotSafelyRoutable(lot, p)) continue;
                            if (++plans > kFskMaxPlans) break;
                            if (FskPlanUses(pick, o, p, g)) { st = o; spot = p; fwd = d; goal = g; break; }
                        }
                        if (st != null || plans > kFskMaxPlans) break;
                    }
                if (st == null) throw new McpException("stairkeep_force trigger: no straight flight on a lot that the planned route from its bottom end to its top end takes (" + Math.Min(plans, kFskMaxPlans) + " plans)");
                if (hh)
                {
                    FskAutonomy(false);
                    pick.InteractionQueue.CancelAllInteractions();
                }
                sFskWho = hh ? "household" : "npc";
                sFskC0 = (int[])c.Clone(); sFskFire = ""; sFskFired = false; sFskEnded = false;
                sFskFacts = "a Sim (" + sFskWho + ") sent up flight " + st.ObjectId.Value;
                int gen = ++sFskGen;
                Simulator.AddObject(new OneShotFunctionTask(delegate { FskWalk(gen, pick, st, spot, fwd, goal); }));
                r["facts"] = sFskFacts; r["plans"] = plans;
                return r;
            }
            if (sFskC0 == null) throw new McpException("stairkeep_force read: run trigger first");
            int dKept = c[7840] - sFskC0[7840], dWould = c[7841] - sFskC0[7841], dBack = c[7842] - sFskC0[7842], dSeen = c[7843] - sFskC0[7843];
            int dExempt = c[7242] - sFskC0[7242], dErr = c[7247] - sFskC0[7247];
            bool on = ModOn("stairkeep") == true;
            bool done = dWould > 0 || dExempt > 0 || dBack > 0 || sFskEnded;
            string verdict = !done ? "WAIT" : !sFskFired || dSeen == 0 ? "NOBUG" : (dWould > 0 || dExempt > 0) ? "BROKEN" : (dKept > 0 && dBack > 0) ? "FIXED" : "NOBUG";
            string line = "stairkeep force (switch " + (on ? "on" : "off") + "): hh " + (ModOn("stairkeephh") == true ? "on" : "off") + ", " + (sFskFacts.Length > 0 ? sFskFacts : "not triggered")
                + ", " + (sFskFired ? "replan sent " + sFskFire : "no replan sent" + (sFskFire.Length > 0 ? " (" + sFskFire + ")" : ""))
                + ", counters would +" + dWould + " fixed +" + dKept + " handed back +" + dBack + " exempt +" + dExempt + " decided +" + dSeen + " errors +" + dErr + "; verdict: " + verdict;
            if (done) DiagLine(line);
            r["line"] = line; r["done"] = done;
            r["would"] = dWould; r["fixed"] = dKept; r["back"] = dBack; r["exempt"] = dExempt; r["errors"] = dErr;
            return r;
        }

        // the task: wait until the Sim is free, put it on the spot, send it up, watch
        static void FskWalk(int gen, Sim s, Stairs st, Vector3 spot, Vector3 fwd, Vector3 goal)
        {
            try
            {
                int t0 = System.Environment.TickCount;
                while (gen == sFskGen && !FskIdle(s) && System.Environment.TickCount - t0 < 20000) Simulator.Sleep(0);
                if (gen != sFskGen) return;
                if (!FskIdle(s) || st.HasBeenDestroyed) { sFskFire = "the Sim did not get free in 20 s, or the flight is gone"; return; }
                s.SetPosition(spot);
                s.SetForward(fwd);
                Dictionary<string, object> ga = new Dictionary<string, object>();
                ga["sim"] = Util.Id(s.SimDescription.SimDescriptionId); ga["x"] = (double)goal.x; ga["y"] = (double)goal.y; ga["z"] = (double)goal.z; ga["exact"] = true;
                GoHere(new Args(ga));
                t0 = System.Environment.TickCount;
                while (gen == sFskGen && !sFskFired && System.Environment.TickCount - t0 < 120000)
                {
                    FskScan(s, st);
                    Simulator.Sleep(0);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { if (gen == sFskGen) sFskFire = "watcher error " + e.GetType().Name; }
            finally { if (gen == sFskGen) sFskEnded = true; }
        }

        // one frame of the watcher: the Sim's own walk to this flight's lane start, before the animation, within 1.2 m
        static void FskScan(Sim sim, Stairs st)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.RoutingComponent == null) return;
            PortalAnimateThroughAction act = sim.RoutingComponent.GetCurrentRouteAction() as PortalAnimateThroughAction;
            if (act == null || act.AnimationStarted || act.PortalObject != st) return;
            PortalComponent.LaneInfo lane;
            if (!st.PortalComponent.GetLaneInfo(sim, out lane) || lane.mLaneSlots == null || lane.mLaneSlots.Length < 2) return;
            Vector3 d = sim.Position - st.GetPositionOfSlot(lane.mLaneSlots[0]);
            if (d.y > 1.5f || d.y < -1.5f || d.x * d.x + d.z * d.z > 1.2f * 1.2f) return;
            Route route = sim.RoutingComponent.GetCurrentRoute();
            if (route != null && !route.ReplanAllowed) { sFskFire = "route without replan"; return; }
            sFskFired = true;
            sFskFire = Math.Sqrt(d.x * d.x + d.z * d.z).ToString("0.00") + " m from the lane start";
            sim.RoutingComponent.OnRoutingDataChanged();  // EA's own entry: ForceRouteReplan(false) on the current follow action
        }
    }
}
