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
    // TEST-ONLY setup of the forced repro boatgetout-force-{off,on} (docs/2007 §3, ts3fixes boatroutenull GetOutIntoWater):
    // EA's own water taxi (Vehicle.CreateTaxiBoat, "BoatTaxiBoat") on the sea by the shore nearest the active Sim, two NPCs of
    // one household board it with EA's Board Boat (the first is the driver, the second a passenger: BoatTaxi seats passengers
    // in Slot.None), then the passenger gets EA's Get Out Into Water (GetOutOfBoat.GetOutIntoWaterSingleton): GetOut ->
    // GetOutIntoWater with no specific position -> GetRoutingSlotForSeatSlot(Slot.None) -> a random pick of the boat's
    // routing slots, which throws "The list is empty" on a model with none (switch off) or is answered false (switch on).
    //   boat_taxi_getout {setup: true} | {poll: true} (advances: driver boards, passenger boards, get out pushed, done) | {end: true}
    // The answer's "line" reads the game state and ts3fixes' counters 9662-9664; script errors are counted through NRaas
    // ErrorTrap's ScriptCore.ExceptionTrap.OnScriptError when it is installed ("n/a" otherwise).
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
        static bool sBtgPushed;
        static FieldInfo sBtgTrapField;
        static Delegate sBtgTrapHook;
        static string sBtgTrap = "n/a";

        static object BoatTaxiGetOut(Args a)
        {
            RequireLive();
            if (a.Bool("setup", false)) return BtgSetup();
            if (a.Bool("end", false)) return BtgEnd();
            return BtgPoll();
        }

        static int BtgCounter(int slot) { int[] c = BgsCounters(); return c != null && c.Length > slot ? c[slot] : -1; }

        static object BtgSetup()
        {
            BtgEnd();
            sBtgStage = "none"; sBtgFirstError = null; sBtgErrors = 0; sBtgPushed = false; sBtgPolls = 0;
            // two NPCs of one non-active household with a home lot, teen or older, humans, nothing in hand (Board Boat's owner test:
            // the boat's owner lot is their home)
            Dictionary<Household, List<Sim>> by = new Dictionary<Household, List<Sim>>();
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (!BgsNpc(s) || s.HasBeenDestroyed || !s.InWorld || s.LotHome == null || s.Posture is SittingInVehicle || s.Posture is SittingInBoat) continue;
                SimDescription d = s.SimDescription;
                if (!d.IsHuman || !d.TeenOrAbove || d.IsPregnant || s.GetObjectInRightHand() != null) continue;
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
            Boat boat = Vehicle.CreateTaxiBoat();
            if (boat == null) throw new McpException("boat_taxi_getout: Vehicle.CreateTaxiBoat made nothing (Island Paradise not installed?)");
            typeof(GameObject).GetField("mOwnerLot", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(boat, sBtgDriver.LotHome);
            Vector3 pos = shore + dir * 12f, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(boat, ref pos, ref fwd)) { boat.Destroy(); throw new McpException("boat_taxi_getout: no water spot for the taxi"); }
            boat.SetPosition(pos); boat.SetForward(fwd); boat.AddToWorld();
            sBtgBoat = boat;
            Vector3 land;
            if (!BgsLandNear(pos, shore, out land)) land = shore;
            SetupSimsAt(new List<Sim> { sBtgDriver, sBtgPassenger }, null, land, true, true, true, false);
            sBtgBase0 = BtgCounter(9662); sBtgBase1 = BtgCounter(9663); sBtgBase2 = BtgCounter(9664);
            BtgTrapOn();
            sBtgStage = "placed";
            Slot[] slots = boat.GetRoutingSlots();
            Dictionary<string, object> r = Util.Obj();
            r["boat"] = boat.GetType().Name;
            r["routing_slots"] = slots != null ? slots.Length : -1;
            r["driver"] = sBtgDriver.FullName;
            r["passenger"] = sBtgPassenger.FullName;
            r["boat_at"] = Pos(pos);
            r["land_m"] = Math.Round((land - pos).Length(), 1);
            r["trap"] = sBtgTrap;
            return r;
        }

        static bool BtgAboard(Sim s, out Slot seat)
        {
            SittingInBoat sib = s != null ? s.Posture as SittingInBoat : null;
            seat = sib != null ? sib.SeatSlot : Slot.None;
            return sib != null && sib.Container == sBtgBoat;
        }

        // one step per poll: driver boards, passenger boards, Get Out Into Water pushed, done (the passenger left the interaction)
        static object BtgPoll()
        {
            Dictionary<string, object> r = Util.Obj();
            if (sBtgBoat == null) throw new McpException("boat_taxi_getout: setup first");
            sBtgPolls++;
            InteractionPriority prio = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            Slot ds, ps;
            bool dIn = BtgAboard(sBtgDriver, out ds), pIn = BtgAboard(sBtgPassenger, out ps);
            if (sBtgStage == "placed" || sBtgStage == "driver boarding")
            {
                if (dIn) sBtgStage = "driver aboard";
                else if (sBtgDriver.InteractionQueue.Count == 0 && !sBtgBoat.HasBeenDestroyed)
                {
                    r["queued"] = sBtgDriver.InteractionQueue.Add(Boat.BoardBoat.Singleton.CreateInstance(sBtgBoat, sBtgDriver, prio, false, true));
                    sBtgStage = "driver boarding";
                }
            }
            if (sBtgStage == "driver aboard" || sBtgStage == "passenger boarding")
            {
                if (pIn) sBtgStage = "passenger aboard";
                else if (sBtgPassenger.InteractionQueue.Count == 0 && !sBtgBoat.HasBeenDestroyed)
                {
                    r["queued"] = sBtgPassenger.InteractionQueue.Add(Boat.BoardBoat.Singleton.CreateInstance(sBtgBoat, sBtgPassenger, prio, false, true));
                    sBtgStage = "passenger boarding";
                }
            }
            if (sBtgStage == "passenger aboard" && !sBtgPushed)
            {
                sBtgPushed = true;
                r["queued"] = sBtgPassenger.InteractionQueue.Add(Boat.GetOutOfBoat.GetOutIntoWaterSingleton.CreateInstance(sBtgBoat, sBtgPassenger, prio, false, true));
                sBtgStage = "get out pushed";
            }
            else if (sBtgStage == "get out pushed" && !(sBtgPassenger.CurrentInteraction is Boat.GetOutOfBoat) && sBtgPassenger.InteractionQueue.Count == 0)
                sBtgStage = "done";
            pIn = BtgAboard(sBtgPassenger, out ps);
            r["stage"] = sBtgStage;
            r["polls"] = sBtgPolls;
            r["driver_aboard"] = dIn;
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
            Slot[] slots = sBtgBoat != null && !sBtgBoat.HasBeenDestroyed ? sBtgBoat.GetRoutingSlots() : null;
            float sea = World.GetSeaLevel();
            bool land = p != null && !aboard && World.GetTerrainHeight(p.Position.x, p.Position.z) > sea;
            bool? on = ModOn("boatroutenull");
            int f = BtgCounter(9662), e = BtgCounter(9663), w = BtgCounter(9664);
            return "boat_taxi_getout: " + (p != null ? p.FullName : "none") + " (npc) " + sBtgStage + ", " + (sBtgBoat != null ? sBtgBoat.GetType().Name : "no boat")
                + ", routing slots " + (slots != null ? slots.Length.ToString() : "n/a") + ": posture " + (p != null && p.Posture != null ? p.Posture.GetType().Name : "none")
                + (aboard ? ", aboard seat " + seat : "") + ", on land " + (land ? "yes" : "no") + ", script errors " + (sBtgTrapHook != null ? sBtgErrors.ToString() : "n/a")
                + (sBtgFirstError != null ? " (" + sBtgFirstError + ")" : "") + "; boatroutenull " + (on == true ? "on" : on == false ? "off" : "unknown")
                + ": answered false " + (f - sBtgBase0) + ", would " + (w - sBtgBase2) + ", errors " + (e - sBtgBase1);
        }

        static object BtgEnd()
        {
            Dictionary<string, object> r = Util.Obj();
            if (sBtgBoat != null) r["line"] = BtgLine();
            BtgTrapOff();
            foreach (Sim s in new Sim[] { sBtgPassenger, sBtgDriver })
            {
                Slot seat;
                try { if (s != null && !s.HasBeenDestroyed && s.Posture is SittingInBoat && !BtgAboard(s, out seat)) s.SetObjectToReset(); }  // EA's thrown GetOut left the boat posture
                catch (Exception) { }
                try
                {
                    if (s != null && BtgAboard(s, out seat))
                        s.InteractionQueue.Add(Boat.GetOutOfBoat.Singleton.CreateInstance(sBtgBoat, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                }
                catch (Exception) { }
            }
            try { if (sBtgBoat != null && !sBtgBoat.HasBeenDestroyed && sBtgBoat.Occupants.Length == 0) sBtgBoat.Destroy(); } catch (Exception) { }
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
                string st = e.StackTrace ?? "";
                int at = st.IndexOf("GetRoutingSlotForSeatSlot", StringComparison.Ordinal);
                sBtgFirstError = e.GetType().Name + ": " + e.Message + (at >= 0 ? " in GetRoutingSlotForSeatSlot" : "");
            }
            catch (Exception) { }
        }
    }
}
