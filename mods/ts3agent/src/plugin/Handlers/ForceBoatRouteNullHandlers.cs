using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // boatroutenull_force (repro boatroutenull-force): Boat.RouteBoatToLandOnWayToPosition starts with boat.CreateRoute(), which is
    // RoutingComponent?.CreateRoute(), and calls SetOption2 on the result at once: a Sim seated in a disposed boat (the natural
    // boatroutenull state, 7 NPC hits 12-02..12-11) throws a NullReferenceException there. The staging is boat_taxi_getout's
    // (BoatTaxiGetOutHandlers.cs): EA's water taxi, two NPCs board, the driver gets out, the taxi is destroyed under the
    // passenger (GameObject.Dispose drops every component, so RoutingComponent is null); it stops at stage "taxi destroyed".
    //   {op: "setup"}   boat_taxi_getout's setup with the stop at "taxi destroyed".
    //   {op: "stage"}   one stage per call (the repro polls it until "taxi destroyed", then until "done").
    //   {op: "trigger"} takes ts3fixes' counters, calls EA's private RouteBoatToLandOnWayToPosition(passenger, land spot) once in a
    //                   one-shot task (the call GetOutOfBoat.Run makes), takes the counters again when it returns or throws.
    //   {op: "read"}    line "boatroutenull force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = the case was seen and EA's body threw (would up, fixed 0); FIXED = the call answered false
    //                   (fixed up, would 0, no throw).
    //   {op: "undo"}    boat_taxi_getout's end: a passenger left in the destroyed taxi's posture gets EA's reset.
    public static partial class Handlers
    {
        const int kBrnFixed = 3982, kBrnWould = 3983, kBrnErr = 3984;
        delegate bool BrnRouteFn(Sim a, Vector3 pos);
        static int[] sBrnBase, sBrnAfter;
        static string sBrnThrew;
        static bool sBrnCalled, sBrnDone, sBrnResult;

        static void RegisterForceBoatRouteNull() { Dispatcher.Register("boatroutenull_force", ForceBoatRouteNull); }

        static int[] BrnCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kBrnErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded)");
            return c;
        }

        static object ForceBoatRouteNull(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { sBrnCalled = false; return BtgEnd(); }
            if (op == "setup")
            {
                sBrnBase = null; sBrnAfter = null; sBrnThrew = null; sBrnCalled = sBrnDone = sBrnResult = false;
                object r0 = BtgSetup();
                sBtgRouteMode = true;
                return r0;
            }
            if (sBtgBoat == null || sBtgPassenger == null) throw new McpException("boatroutenull_force: run op setup first");
            if (op == "stage")
            {
                Dictionary<string, object> st = BtgPoll() as Dictionary<string, object>;
                if (sBrnCalled) st["stage"] = sBrnDone ? "done" : "route called";
                return st;
            }
            if (op == "trigger")
            {
                if (sBtgStage != "taxi destroyed") throw new McpException("boatroutenull_force: stage is " + sBtgStage + ", not taxi destroyed");
                Sim p = sBtgPassenger;
                if (!(p.Posture is SittingInBoat) || p.Posture.Container != sBtgBoat) throw new McpException("boatroutenull_force: the passenger is not seated in the destroyed taxi");
                MethodInfo mi = typeof(Boat).GetMethod("RouteBoatToLandOnWayToPosition", BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(Sim), typeof(Vector3) }, null);
                if (mi == null) throw new McpException("boatroutenull_force: Boat.RouteBoatToLandOnWayToPosition not found");
                BrnRouteFn route = (BrnRouteFn)Delegate.CreateDelegate(typeof(BrnRouteFn), sBtgBoat, mi);  // bind-ok: Boat's private concrete method (not virtual)
                Vector3 land = sBtgLand;
                sBrnBase = (int[])BrnCounters().Clone();
                sBrnCalled = true;
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                {
                    try { sBrnResult = route(p, land); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { sBrnThrew = e.GetType().Name; }
                    finally { sBrnAfter = (int[])BrnCounters().Clone(); sBrnDone = true; }
                }));
                Dictionary<string, object> t = Util.Obj();
                t["called"] = true;
                t["routing_component"] = sBtgBoat.RoutingComponent == null ? "null" : "present";
                return t;
            }
            if (op != "read") throw new McpException("boatroutenull_force: op setup|stage|trigger|read|undo");
            if (!sBrnDone || sBrnAfter == null) throw new McpException("boatroutenull_force: run op trigger (and wait for stage done) before read");
            int would = sBrnAfter[kBrnWould] - sBrnBase[kBrnWould], fixd = sBrnAfter[kBrnFixed] - sBrnBase[kBrnFixed], err = sBrnAfter[kBrnErr] - sBrnBase[kBrnErr];
            bool? on = ModOn("boatroutenull");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sBrnThrew != null ? "BROKEN" : fixd > 0 && would == 0 && sBrnThrew == null ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "boatroutenull force (switch " + (on == true ? "on" : "off") + "): " + sBtgPassenger.FullName + " seated in a destroyed " + sBtgBoat.GetType().Name
                + " (RoutingComponent " + (sBtgBoat.RoutingComponent == null ? "null" : "present") + "), EA's RouteBoatToLandOnWayToPosition " + (sBrnThrew != null ? "threw " + sBrnThrew : "returned " + sBrnResult)
                + "; case seen and EA's code ran " + would + ", fix acted " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kBrnWould] = would; res["fixed_" + kBrnFixed] = fixd; res["errors_" + kBrnErr] = err;
            return res;
        }
    }
}
