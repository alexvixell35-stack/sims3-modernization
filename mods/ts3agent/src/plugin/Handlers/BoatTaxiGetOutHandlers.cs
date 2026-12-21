using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // TEST-ONLY setup of the forced repro boatgetout-force-{off,on} (docs/2007 §3, ts3fixes boatroutenull GetOutIntoWater).
    // The soak hit (hbnodest1212-ip: "boatlandstuck: pass threw ArgumentException: The list is empty") was a GetOut that
    // reached GetOutIntoWater with a seat EA does not map and an empty GetRoutingSlots(). Only BoatTaxi seats in Slot.None
    // (AddToVehiclePassenger), and a live taxi has 4 routing slots (forced run 1217: routing_slots 4), so the list is empty
    // because GetRoutingSlots() reads Slots.GetRoutingSlotNames(ObjectId) of a destroyed boat: the natural boatroutenull
    // state (docs/51 I-636-3: a Sim seated in a disposed boat, "destroyed True"). Staging:
    //   EA's water taxi (Vehicle.CreateTaxiBoat) by the shore nearest the active Sim, owned by the home lot of two NPCs of one
    //   household; both board with EA's Board Boat (the first drives, ContainmentSlot_1; the second sits in Slot.None); the
    //   driver gets out with EA's Get Out Of Boat (the taxi stays: a passenger is left, BoatTaxi.ShouldRelease); the taxi is
    //   destroyed under the passenger (GameObject.Destroy destroys only objects in containment slots: none is left); then,
    //   in a one-shot task, EA's Boat.GetOut(passenger, land spot, bOnReset false, tryWaterFirst true, no houseboat, no water
    //   spot), the call GetOutOfBoat.Run makes for a passenger who swims: GetOutIntoWater(a, Vector3.Invalid) ->
    //   GetRoutingSlotForSeatSlot(Slot.None) -> RandomUtil.GetRandomObjectFromList(empty) throws (switch off) or answers
    //   false and GetOut goes on to land (switch on).
    //   boat_taxi_getout {setup: true} | {poll: true} (one stage per poll) | {end: true}
    // boatroutenull_force (ForceBoatRouteNullHandlers.cs) uses the same staging and stops at "taxi destroyed" (sBtgRouteMode).
    // The answer's "line" reads the game state, the exception the GetOut call threw (caught here) and ts3fixes' counters
    // 9662-9664 as deltas from setup; script errors through NRaas ErrorTrap's OnScriptError when installed ("n/a" otherwise).
    public static partial class Handlers
    {
        static void RegisterBoatTaxiGetOut()
        {
            Dispatcher.Register("boat_taxi_getout", BoatTaxiGetOut);
        }

        static Boat sBtgBoat;
        static Sim sBtgDriver, sBtgPassenger;
        static string sBtgStage = "none", sBtgFirstError;
        static int sBtgErrors, sBtgBase0, sBtgBase1, sBtgBase2, sBtgPolls;
        static FieldInfo sBtgTrapField;
        static Delegate sBtgTrapHook;
        static string sBtgTrap = "n/a";

        static object BoatTaxiGetOut(Args a)
        {
            RequireLive();
            if (a.Bool("setup", false)) { sBtgRouteMode = false; return BtgSetup(); }
            if (a.Bool("end", false)) return BtgEnd();
            return BtgPoll();
        }

        static int BtgCounter(int slot) { int[] c = BgsCounters(); return c != null && c.Length > slot ? c[slot] : -1; }

        static object BtgSetup()
        {
            BtgEnd();
            sBtgStage = "none"; sBtgFirstError = null; sBtgErrors = 0; sBtgPolls = 0; sBtgThrew = null; sBtgSlotsAfter = -1; sBtgCalled = sBtgReturned = sBtgDestroyed = false;
            // two NPCs of one non-active household with a home lot, teen or older, humans, nothing in hand (Board Boat's owner test:
            // the boat's owner lot is their home)
            Dictionary<Household, List<Sim>> by = new Dictionary<Household, List<Sim>>();
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (!BgsNpc(s) || s.HasBeenDestroyed || !s.InWorld || s.LotHome == null || s.Posture is SittingInVehicle || s.Posture is SittingInBoat) continue;
                SimDescription d = s.SimDescription;
                if (!d.IsHuman || !d.TeenOrAbove || d.IsPregnant || !BtgHandsFree(s)) continue;  // run 2 on arm: a carried object made EA's boarding throw "exit carry with no carry state machine"
                List<Sim> l;
                if (!by.TryGetValue(s.Household, out l)) by[s.Household] = l = new List<Sim>();
                l.Add(s);
            }
            List<Sim> pair = null;
            foreach (List<Sim> l in by.Values) if (l.Count >= 2) { pair = l; break; }
            if (pair == null) throw new McpException("boat_taxi_getout: no NPC household with two Sims that fit (teen or older, home lot, in the world)");
            sBtgDriver = pair[0]; sBtgPassenger = pair[1];
            Vector3 shore, dir;
            if (!BgsShore(Util.ActiveSim().Position, out shore, out dir)) throw new McpException("boat_taxi_getout: no sea within 400 m of the active Sim");
            Vector3 pos = shore + dir * 12f, fwd = Vector3.UnitZ;
            Boat boat = BtgMakeBoat(ref pos, ref fwd);
            sBtgBoat = boat; sBtgBoatPos = pos; sBtgBoatFwd = fwd; sBtgRemade = 0;
            Vector3 land;
            if (!BgsLandNear(pos, shore, out land)) land = shore;
            SetupSimsAt(new List<Sim> { sBtgDriver, sBtgPassenger }, null, land, true, true, true, false);
            sBtgBase0 = BtgCounter(9662); sBtgBase1 = BtgCounter(9663); sBtgBase2 = BtgCounter(9664);
            BtgTrapOn();
            sBtgStage = "placed";
            Slot[] slots = boat.GetRoutingSlots();
            Dictionary<string, object> r = Util.Obj();
            // the driver's boarding queued here, not a poll later (run 3's on arm: the taxi read 0 routing slots 2 s after setup and
            // every BoardBoat was refused; the poll also remakes a taxi lost before anyone boards, twice at most)
            r["queued"] = sBtgDriver.InteractionQueue.Add(Boat.BoardBoat.Singleton.CreateInstance(boat, sBtgDriver, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
            sBtgStage = "driver boarding";
            r["boat"] = boat.GetType().Name;
            r["routing_slots"] = slots != null ? slots.Length : -1;
            r["driver"] = sBtgDriver.FullName;
            r["passenger"] = sBtgPassenger.FullName;
            r["boat_at"] = Pos(pos);
            r["land_m"] = Math.Round((land - pos).Length(), 1);
            r["trap"] = sBtgTrap;
            r["hands_free"] = BtgHandsFree(sBtgDriver) && BtgHandsFree(sBtgPassenger);  // after the teleport (a cancelled carry can leave an object in hand)
            return r;
        }

        // nothing in either hand and no carry state machine (EA's vehicle entry puts a carried object away through CarrySystem)
        static bool BtgHandsFree(Sim s)
        {
            return s.GetObjectInRightHand() == null && s.GetObjectInLeftHand() == null && s.CarryStateMachine == null;
        }

        static Boat BtgMakeBoat(ref Vector3 pos, ref Vector3 fwd)
        {
            Boat boat = Vehicle.CreateTaxiBoat();
            if (boat == null) throw new McpException("boat_taxi_getout: Vehicle.CreateTaxiBoat made nothing (Island Paradise not installed?)");
            typeof(GameObject).GetField("mOwnerLot", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(boat, sBtgDriver.LotHome);
            if (!GlobalFunctions.FindGoodLocationNearby(boat, ref pos, ref fwd)) { boat.Destroy(); throw new McpException("boat_taxi_getout: no water spot for the taxi"); }
            boat.SetPosition(pos); boat.SetForward(fwd); boat.AddToWorld();
            return boat;
        }

        // the taxi is gone without our destroy (read only)
        static bool BtgLost()
        {
            if (sBtgBoat == null || sBtgDestroyed) return false;
            if (sBtgBoat.HasBeenDestroyed || !sBtgBoat.InWorld) return true;
            try { Slot[] s = sBtgBoat.GetRoutingSlots(); return s == null || s.Length == 0; } catch (Exception) { return true; }
        }

        static bool BtgAboard(Sim s, out Slot seat)
        {
            SittingInBoat sib = s != null ? s.Posture as SittingInBoat : null;
            seat = sib != null ? sib.SeatSlot : Slot.None;
            return sib != null && sib.Container == sBtgBoat;
        }

        static string sBtgThrew;
        static int sBtgSlotsAfter = -1;
        static bool sBtgCalled, sBtgReturned, sBtgDestroyed, sBtgRouteMode;
        static Vector3 sBtgBoatPos, sBtgBoatFwd;
        static int sBtgRemade;
        static Vector3 sBtgLand;

        static object BtgPoll()
        {
            Dictionary<string, object> r = Util.Obj();
            if (sBtgBoat == null) throw new McpException("boat_taxi_getout: setup first");
            sBtgPolls++;
            InteractionPriority prio = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            Slot ds, ps;
            bool dIn = BtgAboard(sBtgDriver, out ds), pIn = BtgAboard(sBtgPassenger, out ps);
            switch (sBtgStage)
            {
                case "placed":
                case "driver boarding":
                    if (!dIn && !pIn && BtgLost() && sBtgRemade < 2)
                    {
                        r["lost"] = "destroyed " + sBtgBoat.HasBeenDestroyed + ", in world " + sBtgBoat.InWorld;
                        try { if (!sBtgBoat.HasBeenDestroyed) sBtgBoat.Destroy(); } catch (Exception) { }
                        sBtgDriver.InteractionQueue.CancelAllInteractions();
                        Vector3 bp = sBtgBoatPos, bf = sBtgBoatFwd;
                        sBtgBoat = BtgMakeBoat(ref bp, ref bf);
                        sBtgRemade++;
                        r["remade"] = sBtgRemade;
                        break;
                    }
                    if (dIn) sBtgStage = "driver aboard";
                    else if (sBtgDriver.InteractionQueue.Count == 0)
                    {
                        r["queued"] = sBtgDriver.InteractionQueue.Add(Boat.BoardBoat.Singleton.CreateInstance(sBtgBoat, sBtgDriver, prio, false, true));
                        sBtgStage = "driver boarding";
                    }
                    break;
                case "driver aboard":
                case "passenger boarding":
                    if (pIn) sBtgStage = "passenger aboard";
                    else if (sBtgPassenger.InteractionQueue.Count == 0)
                    {
                        r["queued"] = sBtgPassenger.InteractionQueue.Add(Boat.BoardBoat.Singleton.CreateInstance(sBtgBoat, sBtgPassenger, prio, false, true));
                        sBtgStage = "passenger boarding";
                    }
                    break;
                case "passenger aboard":
                    if (!pIn) { sBtgStage = "passenger left before the stage"; break; }
                    if (ps != Slot.None) { sBtgStage = "passenger seat " + ps + ", not Slot.None"; break; }
                    if (!dIn) { sBtgStage = "driver out"; break; }
                    if (sBtgDriver.InteractionQueue.Count == 0)
                        r["queued"] = sBtgDriver.InteractionQueue.Add(Boat.GetOutOfBoat.Singleton.CreateInstance(sBtgBoat, sBtgDriver, prio, false, true));
                    break;
                case "driver out":
                    if (!pIn) { sBtgStage = "passenger left before the stage"; break; }
                    sBtgPassenger.InteractionQueue.CancelAllInteractions();
                    if (!BgsLandNear(sBtgBoat.Position, sBtgDriver.Position, out sBtgLand)) sBtgLand = sBtgDriver.Position;
                    sBtgDestroyed = true;
                    sBtgBoat.Destroy();  // TEST-ONLY: the natural state, a Sim seated in a destroyed boat
                    Slot[] after = null;
                    try { after = sBtgBoat.GetRoutingSlots(); } catch (Exception) { }
                    sBtgSlotsAfter = after != null ? after.Length : -1;
                    sBtgStage = "taxi destroyed";
                    break;
                case "taxi destroyed":
                    if (!(sBtgPassenger.Posture is SittingInBoat)) { sBtgStage = "passenger left the boat posture before the call"; break; }
                    if (sBtgRouteMode) break;  // boatroutenull_force: its own trigger makes EA's call (ForceBoatRouteNullHandlers.cs)
                    sBtgCalled = true;
                    Boat b = sBtgBoat;
                    Sim p = sBtgPassenger;
                    Vector3 land = sBtgLand;
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        try { b.GetOut(p, land, false, true, null, Vector3.Invalid); }
                        catch (ResetException) { throw; }
                        catch (Exception e)
                        {
                            string st = e.StackTrace ?? "";
                            sBtgThrew = e.GetType().Name + ": " + e.Message + (st.IndexOf("GetRoutingSlotForSeatSlot", StringComparison.Ordinal) >= 0 ? " in GetRoutingSlotForSeatSlot" : "");
                        }
                        finally { sBtgReturned = true; }
                    }));
                    sBtgStage = "get out called";
                    break;
                case "get out called":
                    if (sBtgReturned) sBtgStage = "done";
                    break;
            }
            pIn = BtgAboard(sBtgPassenger, out ps);
            r["stage"] = sBtgStage;
            r["polls"] = sBtgPolls;
            r["driver_aboard"] = BtgAboard(sBtgDriver, out ds);
            r["passenger_aboard"] = pIn;
            r["passenger_seat"] = pIn ? ps.ToString() : null;
            r["line"] = BtgLine();
            return r;
        }

        static string BtgLine()
        {
            Sim p = sBtgPassenger;
            Slot seat;
            bool aboard = BtgAboard(p, out seat);
            bool gone = sBtgDestroyed;  // our Destroy call (run 2: HasBeenDestroyed still read false at the next poll, the routing slots already 0)
            Slot[] slots = null;
            if (sBtgBoat != null && !gone) try { slots = sBtgBoat.GetRoutingSlots(); } catch (Exception) { }
            if (gone && sBtgBoat != null && !sBtgBoat.HasBeenDestroyed) try { slots = sBtgBoat.GetRoutingSlots(); } catch (Exception) { }
            int nSlots = slots != null ? slots.Length : gone ? sBtgSlotsAfter : -1;
            bool land = p != null && !(p.Posture is SittingInBoat) && World.GetTerrainHeight(p.Position.x, p.Position.z) > World.GetSeaLevel();
            bool? on = ModOn("boatroutenull");
            int f = BtgCounter(9662), e = BtgCounter(9663), w = BtgCounter(9664);
            return "boat_taxi_getout: " + (p != null ? p.FullName : "none") + " (npc) " + sBtgStage + ", " + (sBtgBoat != null ? sBtgBoat.GetType().Name : "no boat")
                + (gone ? " destroyed" : BtgLost() ? " lost (destroyed " + sBtgBoat.HasBeenDestroyed + ", in world " + sBtgBoat.InWorld + ")" : "") + (sBtgRemade > 0 ? " (remade " + sBtgRemade + ")" : "") + ", routing slots " + (nSlots >= 0 ? nSlots.ToString() : "n/a") + ": posture " + (p != null && p.Posture != null ? p.Posture.GetType().Name : "none")
                + (aboard ? ", seat " + seat : "") + ", on land " + (land ? "yes" : "no") + ", EA's GetOut " + (!sBtgCalled ? "not called" : !sBtgReturned ? "running" : sBtgThrew != null ? "threw " + sBtgThrew : "returned")
                + ", script errors " + (sBtgTrapHook != null ? sBtgErrors.ToString() : "n/a") + (sBtgFirstError != null ? " (" + sBtgFirstError + ")" : "")
                + "; boatroutenull " + (on == true ? "on" : on == false ? "off" : "unknown") + ": answered false " + (f - sBtgBase0) + ", would " + (w - sBtgBase2) + ", errors " + (e - sBtgBase1);
        }

        static object BtgEnd()
        {
            Dictionary<string, object> r = Util.Obj();
            if (sBtgBoat != null) r["line"] = BtgLine();
            BtgTrapOff();
            foreach (Sim s in new Sim[] { sBtgPassenger, sBtgDriver })
            {
                try
                {
                    if (s == null || s.HasBeenDestroyed || !(s.Posture is SittingInBoat)) continue;
                    Slot seat;
                    if (sBtgBoat != null && !sBtgDestroyed && !sBtgBoat.HasBeenDestroyed && BtgAboard(s, out seat))
                        s.InteractionQueue.Add(Boat.GetOutOfBoat.Singleton.CreateInstance(sBtgBoat, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                    else s.SetObjectToReset();  // left in the boat posture of a destroyed taxi (EA's thrown GetOut): EA's reset
                }
                catch (Exception) { }
            }
            try { if (sBtgBoat != null && !sBtgDestroyed && !sBtgBoat.HasBeenDestroyed && sBtgBoat.Occupants.Length == 0) sBtgBoat.Destroy(); } catch (Exception) { }
            sBtgBoat = null;
            r["ended"] = true;
            return r;
        }

        static void BtgTrapOn()
        {
            try
            {
                Type t = Type.GetType("ScriptCore.ExceptionTrap, ScriptCore");
                sBtgTrapField = t != null ? t.GetField("OnScriptError", BindingFlags.Public | BindingFlags.Static) : null;
                if (sBtgTrapField == null) { sBtgTrap = "n/a: ErrorTrap not installed"; return; }
                if (sBtgTrapHook != null) return;
                sBtgTrapHook = Delegate.CreateDelegate(sBtgTrapField.FieldType, typeof(Handlers).GetMethod("OnBtgScriptError", BindingFlags.Public | BindingFlags.Static));
                sBtgTrapField.SetValue(null, Delegate.Combine((Delegate)sBtgTrapField.GetValue(null), sBtgTrapHook));
                sBtgTrap = "hooked";
            }
            catch (Exception x) { sBtgTrapHook = null; sBtgTrap = "hook failed: " + x.GetType().Name; }
        }

        static void BtgTrapOff()
        {
            if (sBtgTrapHook == null) return;
            try { sBtgTrapField.SetValue(null, Delegate.Remove((Delegate)sBtgTrapField.GetValue(null), sBtgTrapHook)); } catch (Exception) { }
            sBtgTrapHook = null;
        }

        // never throws (game error path): every script error while the stage is up counts; the first one is named
        public static void OnBtgScriptError(ScriptCore.ScriptProxy proxy, Exception e)
        {
            try
            {
                sBtgErrors++;
                if (sBtgFirstError != null || e == null) return;
                string st = (e.StackTrace ?? "").Replace("\r", "");
                string[] fr = st.Split('\n');
                string top = "";
                for (int i = 0, n = 0; i < fr.Length && n < 4; i++) { string f = fr[i].Trim(); if (f.Length == 0) continue; top += (n > 0 ? " < " : "") + f.Replace("at ", ""); n++; }
                sBtgFirstError = e.GetType().Name + ": " + e.Message + (st.IndexOf("GetRoutingSlotForSeatSlot", StringComparison.Ordinal) >= 0 ? " in GetRoutingSlotForSeatSlot" : "") + " @ " + top + " (stage " + sBtgStage + ")";
            }
            catch (Exception) { }
        }
    }
}
