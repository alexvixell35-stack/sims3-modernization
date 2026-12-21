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
    // stairkeep_force {op: "setup", who: "npc"|"hh"}: picks an idle teen+ human Sim (npc: not in the active household, not
    //   selectable; hh: the active household) and a straight flight (ends a level apart) with a routable spot 2-4 m in front
    //   of its bottom end; puts the Sim there (test teleport, as setup_sims) and snapshots the counters.
    // {op: "trigger"}: starts a watcher task (as portal_replan, post/staircombo-1205) and sends the Sim up the flight with
    //   Go Here to 1.5 m past the top end. The first frame the Sim's current route action is that flight's
    //   PortalAnimateThroughAction, before its animation and within 1.2 m (flat, same level) of the lane start, the
    //   watcher calls EA's RoutingComponent.OnRoutingDataChanged() (ForceRouteReplan(false) -> the action's ForceReplan(false),
    //   the hooked method) once. The watcher ends after 120 s wall-clock.
    // {op: "read"}: "done" once the request was decided (would, or kept and handed back) or the watcher ended;
    //   "line" = "stairkeep force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG|WAIT" + counter deltas
    //   (BROKEN: EA's ForceReplan stopped the walk, would +1 or exempt +1; FIXED: kept and handed back after the stairs).
    public static partial class Handlers
    {
        static void RegisterForceStairKeep() { Dispatcher.Register("stairkeep_force", ForceStairKeep); }

        static Sim sFskSim;
        static Stairs sFskStairs;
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

        static bool FskIdle(Sim x)
        {
            return x != null && !x.HasBeenDestroyed && x.InWorld && x.SimDescription != null && x.SimDescription.IsHuman
                && x.SimDescription.TeenOrAbove && x.Household != null && x.Posture == x.Standing
                && x.InteractionQueue != null && x.InteractionQueue.GetHeadInteraction() == null;
        }

        static object ForceStairKeep(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = FskCounters();
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                bool hh = a.Str("who", "npc") == "hh";
                Sim pick = null;
                foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!FskIdle(x)) continue;
                    bool inHh = x.Household == Household.ActiveHousehold;
                    if (hh ? inHh : (!inHh && !x.IsSelectable)) { pick = x; break; }
                }
                if (pick == null) throw new McpException("stairkeep_force setup: no idle teen+ human " + (hh ? "household" : "NPC") + " Sim in the world");
                CASAgeGenderFlags ags = pick.SimDescription.AgeGenderSpecies;
                Stairs st = null;
                Vector3 spot = Vector3.Zero, fwd = Vector3.Zero;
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
                    if (lot == null || lot.IsWorldLot) continue;
                    foreach (float back in new float[] { 2.5f, 2f, 3f, 4f })
                    {
                        Vector3 p = new Vector3(b.x - d.x * back, b.y, b.z - d.z * back);
                        if (LotManager.GetLotAtPoint(p) == lot && pick.IsPointInLotSafelyRoutable(lot, p)) { st = o; spot = p; fwd = d; break; }
                    }
                    if (st != null) break;
                }
                if (st == null) throw new McpException("stairkeep_force setup: no straight flight on a lot with a routable spot in front of its bottom end");
                pick.SetPosition(spot);
                pick.SetForward(fwd);
                sFskSim = pick; sFskStairs = st; sFskWho = hh ? "household" : "npc";
                sFskC0 = (int[])c.Clone(); sFskFacts = ""; sFskFire = ""; sFskFired = false; sFskEnded = false;
                sFskGen++;
                r["sim"] = pick.FullName; r["who"] = sFskWho; r["stairs"] = st.ObjectId.Value;
                return r;
            }
            if (op == "trigger")
            {
                Sim s = sFskSim;
                Stairs st = sFskStairs;
                if (s == null || st == null || !FskIdle(s) || st.HasBeenDestroyed) throw new McpException("stairkeep_force trigger: run setup first (Sim gone or busy, or the flight gone)");
                CASAgeGenderFlags ags = s.SimDescription.AgeGenderSpecies;
                Vector3 b = st.GetPositionOfSlot(Stairs.RoutingSlots.Stairs_Bottom0, ags, false), t = st.GetPositionOfSlot(Stairs.RoutingSlots.Stairs_Top0, ags, false);
                Vector3 d = new Vector3(t.x - b.x, 0f, t.z - b.z);
                float h = (float)Math.Sqrt(d.x * d.x + d.z * d.z);
                Vector3 goal = new Vector3(t.x + d.x / h * 1.5f, t.y, t.z + d.z / h * 1.5f);
                int gen = sFskGen;
                int t0 = System.Environment.TickCount;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    while (gen == sFskGen && !sFskFired && System.Environment.TickCount - t0 < 120000)
                    {
                        try { FskScan(s, st); } catch (ResetException) { throw; } catch (Exception e) { sFskFire = "watcher error " + e.GetType().Name; }
                        Simulator.Sleep(0);
                    }
                    if (gen == sFskGen) sFskEnded = true;
                }));
                Dictionary<string, object> ga = new Dictionary<string, object>();
                ga["sim"] = s.FullName; ga["x"] = (double)goal.x; ga["y"] = (double)goal.y; ga["z"] = (double)goal.z; ga["exact"] = true;
                GoHere(new Args(ga));
                sFskFacts = s.FullName + " (" + sFskWho + ") sent up flight " + st.ObjectId.Value;
                r["facts"] = sFskFacts;
                return r;
            }
            if (sFskC0 == null) throw new McpException("stairkeep_force read: run setup and trigger first");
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
