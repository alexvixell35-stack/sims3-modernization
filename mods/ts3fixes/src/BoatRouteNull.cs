using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // boatroutenull (tuning kBoatRouteNull, off by default). Boat.RouteBoatToLandOnWayToPosition starts with
    // boat.CreateRoute() and calls route.SetOption2 on the result at once. CreateRoute is GameObject.CreateRoute, which returns
    // RoutingComponent?.CreateRoute(), so a boat with no RoutingComponent gives a null route and a NullReferenceException.
    // EA's other boat code treats that state as a plain failure (BoardBoat / GetOutOfBoat tests: "routingComponent == null"
    // returns false), and GetOutOfBoat.Run reads a false from this call as "no way to land". [Isla Paradiso 2026-11-17: NRE
    // in RouteBoatToLandOnWayToPosition from GetOutOfBoat.Run for a household Sim; the missing RoutingComponent is inferred,
    // it is the only null that method meets after GetOutOfBoat.Run has checked the posture and the boat.]
    // Fix: with a null RoutingComponent the call returns false, EA's own failure result, for every Sim (an exception becomes
    // the result EA chose for a failed plan). Counters [3982] returned false, [3983] seen with the switch off, [3984] errors.
    // 2026-12-11 (combo1211f-all-ip, switch off): the 7th hit since 12-02, all the same state (NPC driver, destroyed True,
    // inWorld True), none a regression (no change to this path since v0.3.4). The body calls boat.CreateRoute() a second
    // time after the two plans, and a plan can yield (jobyield, async plans), so the boat can also be disposed inside the
    // call: with the switch on, a NullReferenceException out of the body while the Sim's boat has lost its RoutingComponent
    // is the same failed plan and returns false; any other exception goes on as before.
    public static partial class Fixes
    {
        public class BoatRouteNullHook
        {
            public bool RouteHook(Sim a, Vector3 pos)
            {
                try
                {
                    Boat b = a != null && a.Posture != null ? a.Posture.Container as Boat : null;
                    if (b != null && b.RoutingComponent == null)
                    {
                        bool on = ShortcutOn("boatroutenull");
                        // detector (2026-11-27, first natural hit: Atlas IP job, NPC GoHome): names the boat state on every hit, both arms
                        VlLog("boatroutenull", "boatroutenull: " + a.FullName + " (" + (IsPlayerSim(a) ? "household" : "npc") + ") seated in " + b.GetType().Name
                            + " " + b.ObjectId.Value.ToString("X16") + " with no RoutingComponent: destroyed " + b.HasBeenDestroyed + ", inWorld " + b.InWorld
                            + ", driver " + (b.Driver == null ? "none" : b.Driver == a ? "self" : "other") + ", interaction " + (a.CurrentInteraction != null ? a.CurrentInteraction.GetType().Name : "none")
                            + ", switch " + (on ? "on: returned false" : "off: EA throws"));
                        if (!on) PatchCounters()[3983]++;
                        else { PatchCounters()[3982]++; return false; }
                    }
                }
                catch (Exception) { PatchCounters()[3984]++; }
                if (!ShortcutOn("boatroutenull"))
                {
                    // off: EA's body runs as before; a null reference out of it while the boat is gone (disposed during the
                    // call) is the case the switch answers, so it is counted as seen with the switch off and rethrown as it was
                    try { return RouteOrig(a, pos); }
                    catch (NullReferenceException) { if (BrnBoatGone(a)) PatchCounters()[3983]++; throw; }
                }
                try { return RouteOrig(a, pos); }
                catch (NullReferenceException)
                {
                    if (!BrnBoatGone(a)) throw;
                    PatchCounters()[3982]++;
                    VlLog("boatroutenull", "boatroutenull: " + (a != null ? a.FullName : "?") + " lost the boat's RoutingComponent during the plan: returned false");
                    return false;
                }
            }

            // RouteHook as released in v0.3.7, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public bool RouteHook_v037(Sim a, Vector3 pos)
            {
                try
                {
                    Boat b = a != null && a.Posture != null ? a.Posture.Container as Boat : null;
                    if (b != null && b.RoutingComponent == null)
                    {
                        bool on = ShortcutOn("boatroutenull");
                        // detector (2026-11-27, first natural hit: Atlas IP job, NPC GoHome): names the boat state on every hit, both arms
                        VlLog("boatroutenull", "boatroutenull: " + a.FullName + " (" + (IsPlayerSim(a) ? "household" : "npc") + ") seated in " + b.GetType().Name
                            + " " + b.ObjectId.Value.ToString("X16") + " with no RoutingComponent: destroyed " + b.HasBeenDestroyed + ", inWorld " + b.InWorld
                            + ", driver " + (b.Driver == null ? "none" : b.Driver == a ? "self" : "other") + ", interaction " + (a.CurrentInteraction != null ? a.CurrentInteraction.GetType().Name : "none")
                            + ", switch " + (on ? "on: returned false" : "off: EA throws"));
                        if (!on) PatchCounters()[3983]++;
                        else { PatchCounters()[3982]++; return false; }
                    }
                }
                catch (Exception) { PatchCounters()[3984]++; }
                return RouteOrig(a, pos);
            }
            // the Sim still sits in a boat that has no RoutingComponent (disposed)
            static bool BrnBoatGone(Sim a)
            {
                try
                {
                    Boat b = a != null && a.Posture != null ? a.Posture.Container as Boat : null;
                    return b != null && b.RoutingComponent == null;
                }
                catch (Exception) { return false; }
            }
            public bool RouteOrig(Sim a, Vector3 pos) { return false; } // receives Boat.RouteBoatToLandOnWayToPosition's original body
        }

        // 'result': one line "boatroutenull result (switch on|off): would 3983=<n>, fixed 3982=<n>, errors 3984=<n>", also to ts3native.log
        // (repro boatroutenull-force: [3983] seen with the switch off, [3982] returned false, [3984] errors).
        public static string BoatRouteNullCheck(string op)
        {
            if (op != "result") return "boatroutenull <result>";
            int[] c = PatchCounters();
            string line = "boatroutenull result (switch " + (ShortcutOn("boatroutenull") ? "on" : "off") + "): would 3983=" + c[3983] + ", fixed 3982=" + c[3982] + ", errors 3984=" + c[3984];
            DiagLine(line);
            return line;
        }
    }
}
