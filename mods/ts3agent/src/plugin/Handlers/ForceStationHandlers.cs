using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Agent
{
    // Forced repros for docs/7701 (one agent step per switch; ops setup|trigger|over|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   subwaydestgone_force:   a subway station is asked where a Sim without a planned second station goes (the far station is gone); BROKEN =
    //                           nowhere, the value EA's boarding code then reads.
    //   stationunsub_force:     a Sim walks to a station (EA's line hook) and the walk fails; BROKEN = the handler stays on the Sim.
    //   subwaywait_force:       a "Travel with" of two NPCs, one of whom has not come for 200 minutes; BROKEN = the ride still waits.
    //   stationcheckfast_force: EA's station check 200 times for a walk of the selected Sim on one lot. BROKEN = the full check ran; the line
    //                           has the time. The walk is planned in a task of its own (a plan sleeps until its job is done): poll op over.
    // Bridgeport has subway stations. undo takes the handler and the exit reason off.
    public static partial class Handlers
    {
        static void RegisterForceStation()
        {
            Dispatcher.Register("subwaydestgone_force", delegate (Args a) { return WstRun(a, 0); });
            Dispatcher.Register("stationunsub_force", delegate (Args a) { return WstRun(a, 1); });
            Dispatcher.Register("subwaywait_force", delegate (Args a) { return WstRun(a, 2); });
            Dispatcher.Register("stationcheckfast_force", delegate (Args a) { return WstRun(a, 3); });
        }

        static readonly string[] kWstSwitch = { "subwaydestgone", "stationunsub", "subwaywait", "stationcheckfast" };
        static readonly int[] kWstWould = { 66020, 66023, 66029, 66032 };
        const BindingFlags kWstAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWstBase;
        static bool sWstSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WstPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T WstObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWstMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWstMade = new List<GameObject>();
        delegate void WstVoidFn();
        static object WstGet(object o, Type t, string f) { return t.GetField(f, kWstAll).GetValue(o); }
        static void WstSet(object o, Type t, string f, object v) { t.GetField(f, kWstAll).SetValue(o, v); }
        static Delegate WstFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWstAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WstMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWstAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sWstSim, sWstB;
        static Subway sWstSub;
        static InteractionInstance sWstTrip;
        static object sWstInfo;
        static bool sWstBug, sWstBusy;
        static string sWstError;
        static string sWstWhat;
        delegate Subway WstDestFn(Sim s);
        delegate void WstEndFn(GameObject o, bool ok);
        delegate void WstLoopFn(StateMachineClient smc, InteractionInstance.LoopData ld);
        delegate void WstCheckFn(Route r);

        // Handlers of this station that are on the Sim.
        static int WstHandlers()
        {
            Delegate all = (Delegate)WstGet(sWstSim.RoutingComponent, typeof(RoutingComponent), "OnRouteActionsFinished");
            int n = 0;
            if (all != null) foreach (Delegate d in all.GetInvocationList()) if (d.Target == sWstSub.SubwayPortal) n++;
            return n;
        }

        static object WstRun(Args a, int part)
        {
            RequireLive();
            string sw = kWstSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WstUndo(); sWstSet = true; WstSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWstSet; WstUndo(); return r; }
            if (!sWstSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 66034) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWstBase = (int[])c.Clone(); WstTrigger(part, r); return r; }
            if (op != "read" && op != "over") throw new McpException(sw + "_force: op setup|trigger|over|read|undo");
            if (sWstBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (op == "over") { r["over"] = !sWstBusy; return r; }
            if (sWstBusy) throw new McpException(sw + "_force: the walk is still being planned");
            if (sWstError != null) throw new McpException(sw + "_force: " + sWstError);
            int ws = kWstWould[part];
            int would = c[ws] - sWstBase[ws], fixd = c[ws + 1] - sWstBase[ws + 1], err = c[ws + 2] - sWstBase[ws + 2];
            bool bug;
            string detail = WstRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WstSetup(int part, Dictionary<string, object> r)
        {
            foreach (Subway s in Sims3.Gameplay.Queries.GetObjects<Subway>()) if (s != null && s.SubwayPortal != null) { sWstSub = s; break; }
            if (sWstSub == null && part != 3) throw new McpException("no subway station in this world");
            sWstSim = part == 3 ? PlumbBob.SelectedActor : WstPick();
            if (sWstSim == null) throw new McpException("no selected Sim");
            r["sim"] = sWstSim.FullName;
            if (part != 2) return;
            sWstB = WstPick(sWstSim);
            Type travel = typeof(Subway).GetNestedType("TravelTo", kWstAll), item = travel.GetNestedType("ItemDefinition", kWstAll), info = typeof(Subway).GetNestedType("TravelInfo", kWstAll);
            List<Sim> with = new List<Sim>();
            with.Add(sWstB);
            sWstInfo = info.GetConstructor(kWstAll, null, new Type[] { typeof(Sim), typeof(List<Sim>) }, null).Invoke(new object[] { sWstSim, with });
            ((Dictionary<ObjectGuid, bool>)WstGet(sWstInfo, info, "SimsArrivalState"))[sWstSim.ObjectId] = true;
            InteractionDefinition def = (InteractionDefinition)Activator.CreateInstance(item, true);
            WstSet(def, item, "mDestination", sWstSub);
            WstSet(def, item, "mTravelInfo", sWstInfo);
            sWstTrip = def.CreateInstance(sWstSub, sWstSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static void WstTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                Subway to = ((WstDestFn)WstFn(typeof(WstDestFn), sWstSub.SubwayPortal, typeof(Subway.SubwayPortalComponent), "GetDestinationSubwayForSimWithPlannedRoute"))(sWstSim);
                sWstBug = to == null;
                sWstWhat = "far station gone, the ride goes " + (to == null ? "nowhere" : to == sWstSub ? "back to the start" : "to another station");
            }
            else if (part == 1)
            {
                bool lane = false;
                sWstSub.SubwayPortal.GetStartSlotsForApproachingSim(sWstSim, sWstSub.GetPositionOfSlot(sWstSub.RouteEnterBeginSlot), ref lane);
                int before = WstHandlers();
                if (before == 0) throw new McpException("stationunsub_force: the station put no handler on the Sim");
                ((WstEndFn)WstFn(typeof(WstEndFn), sWstSub.SubwayPortal, typeof(Subway.SubwayPortalComponent), "OnSubwayApproachCancelledAndFinished"))(sWstSim, false);
                int after = WstHandlers();
                sWstBug = after > 0;
                sWstWhat = "handlers of the station on the Sim: " + before + " before the failed walk, " + after + " after";
            }
            else if (part == 2)
            {
                InteractionInstance.LoopData ld = new InteractionInstance.LoopData();
                ld.mLifeTime = 200f;
                ((WstLoopFn)WstFn(typeof(WstLoopFn), sWstTrip, sWstTrip.GetType(), "WaitForFellowTravellersLoop"))(null, ld);
                string st = WstGet(sWstInfo, sWstInfo.GetType(), "Status").ToString();
                sWstBug = st == "Arriving";
                sWstWhat = "200 minutes without the second traveller, ride " + (sWstBug ? "still waits" : "has left");
            }
            else
            {
                Sim s = sWstSim;
                WstCheckFn check = (WstCheckFn)WstFn(typeof(WstCheckFn), null, typeof(Sims3.Gameplay.Actors.SimRoutingComponent), "CheckAndUpdateRouteForStations");
                sWstBusy = true; sWstError = null;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try
                    {
                        Route w = s.CreateRoute();
                        w.PlanToPoint(s.Position + 1.5f * s.ForwardVector);
                        if (!w.PlanResult.Succeeded()) { sWstError = "no walk planned (no free floor in front of the Sim)"; return; }
                        uint paths = w.GetNumPaths();
                        sWstBase = (int[])((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters")).Clone();  // without the plan's own check
                        DateTime t = DateTime.UtcNow;
                        for (int i = 0; i < 200; i++) check(w);
                        double ms = (DateTime.UtcNow - t).TotalMilliseconds;
                        sWstBug = ModOn("stationcheckfast") != true;
                        sWstWhat = "200 checks of a walk on one lot: " + ms.ToString("0") + " ms, route unchanged " + (w.GetNumPaths() == paths && w.PlanResult.Succeeded());
                    }
                    catch (ResetException) { throw; }
                    catch (Exception e) { sWstError = e.GetType().Name + ": " + e.Message; }
                    finally { sWstBusy = false; }
                }));
            }
        }

        static string WstRead(int part, out bool bug)
        {
            bug = sWstBug;
            return sWstWhat;
        }

        static void WstUndo()
        {
            if (sWstSim != null && !sWstSim.HasBeenDestroyed)
            {
                if (sWstSub != null && sWstSim.RoutingComponent != null)
                {
                    Delegate all = (Delegate)WstGet(sWstSim.RoutingComponent, typeof(RoutingComponent), "OnRouteActionsFinished");
                    if (all != null) foreach (Delegate d in all.GetInvocationList()) if (d.Target == sWstSub.SubwayPortal) sWstSim.RoutingComponent.OnRouteActionsFinished -= (RoutingComponent.RouteActionsFinishedDelegate)d;
                }
                if (sWstTrip != null) sWstSim.RemoveExitReason(ExitReason.StageComplete);
            }
            sWstSim = null; sWstB = null; sWstSub = null; sWstTrip = null; sWstInfo = null; sWstBug = false; sWstWhat = null; sWstError = null;
            sWstSet = false; sWstBase = null;
        }
    }
}
