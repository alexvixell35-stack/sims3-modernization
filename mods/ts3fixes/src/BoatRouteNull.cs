using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Interactions;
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
                    if (!BoatRouteNullCore.Swallow(true, true, BrnBoatGone(a))) throw;
                    PatchCounters()[3982]++;
                    VlLog("boatroutenull", "boatroutenull: " + (a != null ? a.FullName : "?") + " lost the boat's RoutingComponent during the plan: returned false");
                    return false;
                }
            }

            // RouteHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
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

        // 'result': one line "boatroutenull result (switch on|off): would 3983=<n>, fixed 3982=<n>, errors 3984=<n>, water would 9664=<n>, water fixed 9662=<n>, water errors 9663=<n>", also to ts3native.log
        // (repro boatroutenull-force: [3983] seen with the switch off, [3982] returned false, [3984] errors).
        public static string BoatRouteNullCheck(string op)
        {
            if (op != "result") return "boatroutenull <result>";
            int[] c = PatchCounters();
            string line = "boatroutenull result (switch " + (ShortcutOn("boatroutenull") ? "on" : "off") + "): would 3983=" + c[3983] + ", fixed 3982=" + c[3982] + ", errors 3984=" + c[3984] + ", water would 9664=" + c[9664] + ", water fixed 9662=" + c[9662] + ", water errors 9663=" + c[9663];
            DiagLine(line);
            return line;
        }

        // 2026-12-11 (leads, docs/2007 §1): the same null route in two interaction bodies. [verified, decompiled Boat.cs]
        // BoatAround.Run plans a roam (CreateRoamingBoatPath -> CreateSubPath: a null route is used at once in
        // CreateRoamingPathInternal) and, after the roam's DoRoute (yields), plans back with Target.CreateRoute().SetOption2.
        // WaterskiDrive.Run (pushed onto the driver by WaterskiHere / Waterski.Run, so it runs after the driver's current
        // interaction ends, Test always true) starts with Target.CreateRoute() or the same roam. A boat disposed before or
        // during either body throws there. With boatroutenull on: a boat with no RoutingComponent at entry gets EA's
        // failed-plan answer (BoatAround: false, its plan-failed result; WaterskiDrive: its own failed-plan tail, which
        // finishes the linked skier interaction), and a NullReferenceException out of the body while the boat is gone
        // returns false the same way. BoatAround rides boatroamcap's BrcRunHook (BoatRoamCap.cs, always installed);
        // WaterskiDrive's hook goes in only with kBoatRouteNull on at load (ApplyBoatRouteNull2).
        // Counters [9460] BoatAround answered false, [9461] WaterskiDrive answered false, [9462] seen with the switch off.
        const int kBrnAround = 9460, kBrnSki = 9461, kBrnWould = 9462;

        static bool BrnGone(Boat b) { return b != null && b.RoutingComponent == null; }

        // BoatAround (from BrcRunHook, before EA's body): true = answer false now (switch on, the boat is gone).
        internal static bool BrnAroundEntry(Boat b, Sim driver)
        {
            bool on = ShortcutOn("boatroutenull");
            int at = BoatRouteNullCore.Entry(on, BrnGone(b));
            if (at == BoatRouteNullCore.kEa) return false;
            PatchCounters()[at == BoatRouteNullCore.kFail ? kBrnAround : kBrnWould]++;
            BrnLine(driver, b, "BoatAround", "at entry", on);
            return at == BoatRouteNullCore.kFail;
        }

        // BoatAround, a NullReferenceException out of EA's body: true = answer false (switch on, the boat is gone now), else rethrow.
        internal static bool BrnAroundThrew(Boat b, Sim driver)
        {
            if (!BoatRouteNullCore.Swallow(ShortcutOn("boatroutenull"), true, BrnGone(b))) return false;
            PatchCounters()[kBrnAround]++;
            BrnLine(driver, b, "BoatAround", "during the run", true);
            return true;
        }

        static void BrnLine(Sim a, GameObject b, string where, string when, bool on)
        {
            try
            {
                VlLog("boatroutenull", "boatroutenull: " + (a != null ? a.FullName + " (" + (IsPlayerSim(a) ? "household" : "npc") + ")" : "?") + " " + where + " " + when
                    + ": " + (b != null ? b.GetType().Name + " " + b.ObjectId.Value.ToString("X16") + " destroyed " + b.HasBeenDestroyed + ", inWorld " + b.InWorld : "no boat")
                    + " has no RoutingComponent, switch " + (on ? "on: returned false" : "off: EA throws"));
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[3984]++; }
        }

        static void ApplyBoatRouteNull2()
        {
            if (!ShortcutOn("boatroutenull")) return;
            TunedLog("kBoatRouteNull", Patch(typeof(Boat.WaterskiDrive), "Run", Type.EmptyTypes, typeof(BrnSkiHook), "RunHook", "RunOrig"), "boatroutenull Boat.WaterskiDrive.Run");
            TunedLog("kBoatRouteNull", Patch(typeof(Helm).GetNestedType("GoCruising", System.Reflection.BindingFlags.NonPublic), "Run", Type.EmptyTypes, typeof(BrnCruiseHook), "RunHook", "RunOrig"), "boatroutenull Helm.GoCruising.Run");  // private nested class; a null type fails inside Patch's try
            TunedLog("kBoatRouteNull", Patch(typeof(PositionBoatForAttack), "Run", Type.EmptyTypes, typeof(BrnKrakenHook), "RunHook", "RunOrig"), "boatroutenull PositionBoatForAttack.Run");
            TunedLog("kBoatRouteNull", Patch(typeof(Boat), "GetOutIntoWater", new Type[] { typeof(Sim), typeof(Vector3), typeof(bool) }, typeof(BrnWaterHook), "WaterHook", "WaterOrig"), "boatroutenull Boat.GetOutIntoWater");
        }

        // 2026-12-12 (docs/2007 §2): the other boat CreateRoute() callers that use the route at once. [verified, decompiled]
        // Helm.GoCruising.Run (the helm's map-view "cruise here" for a houseboat): houseboat.CreateRoute().IsPointRoutable(..),
        // then Houseboat.RouteToRadialRange, which plans with CreateRoute() again after LeavePort and WaitForSafeToRoute (both
        // yield). EA's own answer for "no houseboat" there is false. PositionBoatForAttack.Run (the kraken pushes it on a
        // boat's driver): Target.CreateRoute().SetOption2(..), then PlanToSlot; EA's failed-plan answer is false (the
        // interaction's failure callback, KrakenHelper.AttackFailed, ends the attack). A boat that has lost its
        // RoutingComponent (disposed) at entry gets that answer; a NullReferenceException out of the body while it is gone
        // returns false the same way. Terrain.ModifyRouteForSpecies's boat.CreateRoute() branch is dead code (the method
        // returns early whenever the Sim sits in a boat), so it needs no site. Both hooks go in only with kBoatRouteNull on
        // at load. Counters [9652] GoCruising answered false, [9653] PositionBoatForAttack answered false.
        const int kBrnCruise = 9652, kBrnKraken = 9653;

        // EA's body with the boatroutenull answer: false when the boat is gone at entry or throws a null reference while gone
        delegate bool BrnBody();
        static bool BrnRun(GameObject boat, Sim driver, string where, int slot, BrnBody orig)
        {
            bool gone = boat != null && boat.RoutingComponent == null;
            if (BoatRouteNullCore.Entry(true, gone) == BoatRouteNullCore.kFail)
            {
                PatchCounters()[slot]++;
                BrnLine(driver, boat, where, "at entry", true);
                return false;
            }
            try { return orig(); }
            catch (NullReferenceException)
            {
                if (!BoatRouteNullCore.Swallow(ShortcutOn("boatroutenull"), true, boat != null && boat.RoutingComponent == null)) throw;
                PatchCounters()[slot]++;
                BrnLine(driver, boat, where, "during the run", true);
                return false;
            }
        }

        public class BrnCruiseHook
        {
            public bool RunHook()
            {
                InteractionInstance g = (object)this as InteractionInstance;  // Helm+GoCruising (private): Target is the Helm
                if (g == null || !ShortcutOn("boatroutenull")) return RunOrig();
                Helm helm = g.Target as Helm;
                Lot lot = helm != null ? helm.LotCurrent : null;  // EA reads the helm's houseboat; the helm stands on its lot
                return BrnRun(lot != null ? lot.GetHouseboat() : null, g.InstanceActor as Sim, "Helm.GoCruising", kBrnCruise, RunOrig);
            }
            public bool RunOrig() { return false; } // receives Helm+GoCruising.Run's original body
        }

        public class BrnKrakenHook
        {
            public bool RunHook()
            {
                PositionBoatForAttack p = (object)this as PositionBoatForAttack;
                if (p == null || !ShortcutOn("boatroutenull")) return RunOrig();
                return BrnRun(p.Target, p.Actor, "PositionBoatForAttack", kBrnKraken, RunOrig);
            }
            public bool RunOrig() { return false; } // receives PositionBoatForAttack.Run's original body
        }


        // 2026-12-12 (docs/2007 §3; hbnodest1212-ip, NPC Go Home from a water taxi, switch off: ArgumentException "The list
        // is empty" in RandomUtil.GetRandomObjectFromList < Boat.GetRoutingSlotForSeatSlot < GetOutIntoWater < GetOut <
        // GetOutOfBoat.Run). [verified, decompiled Boat.cs, BoatTaxi.cs] GetOutOfBoat.Run sends a passenger who can swim
        // (ShouldGetOutIntoWater: Driver != Actor) to GetOut(tryWaterFirst: true). GetOutIntoWater with no specific position
        // maps the seat to a routing slot: ContainmentSlot_1..6 by a fixed switch, any other seat to a random entry of the
        // boat's GetRoutingSlots(). BoatTaxi seats its passengers in Slot.None (AddToVehiclePassenger), and a boat model with
        // no routing slots makes that pick throw, after GetOut has faded the Sim out and unparented its routing. With
        // boatroutenull on (hook installed only then) that case answers false before EA's body, GetOutIntoWater's own result
        // when no water spot is found: GetOut then takes its land branch (GetOutOntoLand at the shoreline spot
        // GetOutOfBoat.Run passed in) as for any failed water exit. Every Sim: an exception becomes EA's failed answer.
        // Counters [9662] answered false, [9663] errors (EA's body runs), [9664] compare mode: the case met with the switch set
        // off after an armed load (EA's body runs and throws).
        const int kBrnWater = 9662, kBrnWaterErr = 9663, kBrnWaterWould = 9664;

        public class BrnWaterHook
        {
            public bool WaterHook(Sim a, Vector3 specificPosition, bool ifItMakesSenseSwitchToMermaidTail)
            {
                if (BrnWaterEmpty((Boat)(object)this, a, specificPosition)) return false;
                return WaterOrig(a, specificPosition, ifItMakesSenseSwitchToMermaidTail);
            }
            public bool WaterOrig(Sim a, Vector3 specificPosition, bool ifItMakesSenseSwitchToMermaidTail) { return false; } // receives Boat.GetOutIntoWater's original body
        }

        // true = the seat's routing-slot pick would throw on an empty list (switch on): answer false. Never throws.
        static bool BrnWaterEmpty(Boat b, Sim a, Vector3 specificPosition)
        {
            try
            {
                SittingInBoat sib = a != null ? a.Posture as SittingInBoat : null;
                if (b == null || sib == null) return false;  // EA's body meets the same state (boatgetoutguard's case)
                Slot seat = sib.SeatSlot;
                Slot[] slots = b.GetRoutingSlots();
                bool on = ShortcutOn("boatroutenull");
                int at = BoatRouteNullCore.WaterEntry(on, specificPosition != Vector3.Invalid, BrnSeatMapped(b, seat), slots != null ? slots.Length : 0);
                if (at == BoatRouteNullCore.kWould)
                {
                    PatchCounters()[kBrnWaterWould]++;
                    VlLog("boatroutenull", "boatroutenull: off: would return false: " + a.FullName + " (" + (IsPlayerSim(a) ? "household" : "npc") + ") GetOutIntoWater from "
                        + b.GetType().Name + " " + b.ObjectId.Value.ToString("X16") + " seat " + seat + ", the boat has no routing slots (EA's pick runs)");
                }
                if (at != BoatRouteNullCore.kFail) return false;
                PatchCounters()[kBrnWater]++;
                VlLog("boatroutenull", "boatroutenull: " + a.FullName + " (" + (IsPlayerSim(a) ? "household" : "npc") + ") GetOutIntoWater from " + b.GetType().Name
                    + " " + b.ObjectId.Value.ToString("X16") + " seat " + seat + ": the boat has no routing slots, returned false (GetOut goes on to land)");
                return true;
            }
            catch (Exception) { PatchCounters()[kBrnWaterErr]++; return false; }
        }

        // EA's Boat.GetRoutingSlotForSeatSlot maps ContainmentSlot_1..6 itself; a boat type that overrides it is left to its override
        static bool BrnSeatMapped(Boat b, Slot seat)
        {
            if (b.GetType().GetMethod("GetRoutingSlotForSeatSlot", new Type[] { typeof(Slot) }).DeclaringType != typeof(Boat)) return true;
            return seat == Slot.ContainmentSlot_1 || seat == Slot.ContainmentSlot_2 || seat == Slot.ContainmentSlot_3
                || seat == Slot.ContainmentSlot_4 || seat == Slot.ContainmentSlot_5 || seat == Slot.ContainmentSlot_6;
        }

        public class BrnSkiHook
        {
            public bool RunHook()
            {
                Boat.WaterskiDrive wd = (object)this as Boat.WaterskiDrive;
                Boat b = wd != null ? wd.Target : null;
                bool on = ShortcutOn("boatroutenull");
                int at = BoatRouteNullCore.Entry(on, BrnGone(b));
                if (at == BoatRouteNullCore.kEa)
                {
                    if (!on) return RunOrig();
                    try { return RunOrig(); }
                    catch (NullReferenceException)
                    {
                        if (!BoatRouteNullCore.Swallow(true, true, BrnGone(b))) throw;
                        PatchCounters()[kBrnSki]++;
                        BrnLine(wd.Actor, b, "WaterskiDrive", "during the run", true);
                        wd.FinishLinkedInteraction(false);  // the skier waits on this link (StartSync); EA's failed-plan tail ends it
                        return false;
                    }
                }
                PatchCounters()[at == BoatRouteNullCore.kFail ? kBrnSki : kBrnWould]++;
                BrnLine(wd.Actor, b, "WaterskiDrive", "at entry", on);
                if (at != BoatRouteNullCore.kFail) return RunOrig();
                // EA's own tail after a failed plan (WaterskiDrive.Run with route.PlanResult failed): finish the linked
                // interaction (the skier's WaterskiHere / Waterski), wait for the sync to complete, answer false
                wd.Actor.AddExitReason(ExitReason.Finished);
                wd.FinishLinkedInteraction(false);
                wd.WaitForSyncComplete();
                return false;
            }
            public bool RunOrig() { return false; } // receives Boat+WaterskiDrive.Run's original body
        }
    }
}
