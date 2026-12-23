using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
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
    // 2026-12-05: five natural off-arm hits (11-27..12-05, IP and elsewhere; ScriptError in Boat.RouteBoatToLandOnWayToPosition at
    // IL 0x1f = route.SetOption2 on CreateRoute's null) were all NPCs seated in a destroyed boat (ObjectId 0, HasBeenDestroyed).
    // With the switch on such a Sim is now also reset (EA's end state after its NRE), so it does not stay seated in a boat
    // that no longer exists. A boat that still exists keeps the plain false.
    // Forced repro boatroutenull-force (BoatRouteNullCheck below; queue force-pr959-1221): built 2026-12-21 from code, not yet run.
    public static partial class Fixes
    {
        delegate bool BrnRouteFn(Sim a, Vector3 pos);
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
                            + ", switch " + (on ? (b.HasBeenDestroyed ? "on: returned false, Sim reset" : "on: returned false") : "off: EA throws"));
                        if (!on) PatchCounters()[3983]++;
                        else
                        {
                            PatchCounters()[3982]++;
                            // a destroyed boat (all hits so far, ObjectId 0): false alone leaves the Sim seated in it with no way out, and
                            // the next GetOutOfBoat fails the same way. EA's NRE ends in ScriptProxy.Simulate's OnReset (the Sim is reset
                            // off the boat); ask that reset here, without the script error (BoatGetOutDiag.cs does the same for its guard).
                            if (b.HasBeenDestroyed) a.SetObjectToReset();
                            return false;
                        }
                    }
                }
                catch (ResetException) { throw; }  // SetObjectToReset on the Sim's own task: let the reset unwind
                catch (Exception) { PatchCounters()[3984]++; }
                return RouteOrig(a, pos);
            }
            // RouteHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021). Frozen: its code stays as released.
            public bool RouteHook_v036(Sim a, Vector3 pos)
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
            public bool RouteOrig(Sim a, Vector3 pos) { return false; } // receives Boat.RouteBoatToLandOnWayToPosition's original body
        }

        static Sim sBrnSim;
        static Boat sBrnBoat;
        static string sBrnTrig;
        static int[] sBrnBase;

        // repro boatroutenull-force. "force": an NPC is seated (SittingInBoat) in a taxi boat that was made out of world and
        // destroyed (HasBeenDestroyed, no RoutingComponent: the state of all natural hits), then EA's
        // Boat.RouteBoatToLandOnWayToPosition is called for it. Off: EA's body throws the NullReferenceException (the Sim is put
        // back on its old posture by hand, as EA's script-error reset would). On: the hook returns false and resets the Sim.
        // "read" (a few seconds later): BROKEN = it threw, or the Sim still sits in the destroyed boat; FIXED = false, Sim off
        // the boat, fixed counted. "result": the counter line (DiagLine).
        public static object BoatRouteNullCheck(string what)
        {
            int[] c = PatchCounters();
            string arm = "(switch " + (ShortcutOn("boatroutenull") ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "boatroutenull result " + arm + ": would 3983=" + c[3983] + ", fixed 3982=" + c[3982] + ", errors 3984=" + c[3984];
                DiagLine(line);
                return line;
            }
            if (what == "force")
            {
                Sim s = null;
                foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (x != null && x.InWorld && !x.HasBeenDestroyed && !IsPlayerSim(x) && x.SimDescription != null && x.SimDescription.IsHuman
                        && x.SimDescription.TeenOrAbove && !(x.Posture is SittingInBoat) && x != sBrnSim) { s = x; break; }
                if (s == null) return "boatroutenull force " + arm + ": setup failed: no NPC Sim in the world";
                Boat b = GlobalFunctions.CreateObjectOutOfWorld("BoatTaxiBoat", ProductVersion.EP10) as Boat;
                if (b == null) return "boatroutenull force " + arm + ": setup failed: no BoatTaxiBoat (Island Paradise needed)";
                b.Destroy();
                if (!b.HasBeenDestroyed || b.RoutingComponent != null) return "boatroutenull force " + arm + ": setup failed: the destroyed boat keeps its RoutingComponent";
                MethodInfo m = typeof(Boat).GetMethod("RouteBoatToLandOnWayToPosition", BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(Sim), typeof(Vector3) }, null);
                if (m == null) return "boatroutenull force " + arm + ": setup failed: RouteBoatToLandOnWayToPosition missing";
                sBrnBase = (int[])c.Clone();
                sBrnSim = s;
                sBrnBoat = b;
                Posture prev = s.Posture;
                s.Posture = new SittingInBoat(b, s, Slot.None, "");
                try { sBrnTrig = "returned " + ((BrnRouteFn)Bind(typeof(BrnRouteFn), b, m))(s, s.Position); }  // not Invoke: the hook above and #1070 swap it
                catch (Exception e) { sBrnTrig = "threw " + e.GetType().Name; }
                if (sBrnTrig.StartsWith("threw") && s.Posture != null && s.Posture.Container == b) s.Posture = prev;  // EA's script error would reset it
                return "boatroutenull force " + arm + ": " + s.FullName + " seated in a destroyed BoatTaxiBoat; RouteBoatToLandOnWayToPosition " + sBrnTrig + "; read after a few seconds";
            }
            if (what != "read") return "boatroutenull <force|read|result>";
            if (sBrnSim == null || sBrnBase == null) return "boatroutenull force " + arm + ": force first";
            bool seated = sBrnSim.Posture != null && sBrnSim.Posture.Container == sBrnBoat;
            int would = c[3983] - sBrnBase[3983], fixedN = c[3982] - sBrnBase[3982], err = c[3984] - sBrnBase[3984];
            bool threw = sBrnTrig.StartsWith("threw");
            string verdict = err > 0 ? "NOBUG" : threw || seated ? "BROKEN" : fixedN > 0 ? "FIXED" : "NOBUG";
            return "boatroutenull force " + arm + ": RouteBoatToLandOnWayToPosition " + sBrnTrig + ", still seated in the destroyed boat " + seated
                + "; since force: would " + would + ", fixed " + fixedN + ", errors " + err + "; verdict: " + verdict;
        }
    }
}
