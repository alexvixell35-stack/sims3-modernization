using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // boatdriverhandoff_force (repro boatdriverhandoff-force, docs/2644): when a boat's driver who jumped into the sea leaves the
    // ocean swim posture, EA's SwimmingInPool.OnExitPosture pushes Get Out Into Water on every passenger and parks the boat.
    //   {op: "setup"}   two NPC Sims of one household (known non-active, human, teen or older, same home lot): A gets a speedboat
    //                   owned by that lot on the sea near the active Sim and gets the helm, B a passenger seat (EA's PutInDriver / PutInPassenger
    //                   on a script task). AGENTS.md setup_sims rules, autonomy off.
    //   {op: "state"}   {"seated": true} once A drives and B sits aboard; "done" once the trigger task ended (poll with until).
    //   {op: "trigger"} counters snapshot; EA's Get Out Into Water for A (the driver jumps in), then on a script task, once A swims
    //                   in the ocean with the boat's driver-in-the-water claim, A leaves the swim posture (Posture = Standing runs
    //                   EA's OnExitPosture, the hooked method, as walking ashore does).
    //   {op: "read"}    line "boatdriverhandoff force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = B was sent into the water (EA's Get Out Into Water queued or B no longer aboard) and would up;
    //                   FIXED = B drives the boat and fixed up.
    //   {op: "undo"}    resets A and B and destroys the boat once empty.
    public static partial class Handlers
    {
        static void RegisterForceBoatDriverHandoff() { Dispatcher.Register("boatdriverhandoff_force", ForceBoatDriverHandoff); }

        static Sim sBdfA, sBdfB;
        static BoatOwnable sBdfBoat;
        static int[] sBdfBase;
        static bool sBdfDone, sBdfExited;
        static string sBdfErr;
        const int kBdfFixed = 29150, kBdfNone = 29151, kBdfWould = 29152, kBdfErr = 29153, kBdfFailed = 29154;

        static int[] BdfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kBdfFailed) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool BdfIn(Sim s)
        {
            SittingInBoat sib = s != null ? s.Posture as SittingInBoat : null;
            return sib != null && sBdfBoat != null && sib.Container == sBdfBoat;
        }

        static object ForceBoatDriverHandoff(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                BdfUndo();
                Sim me = Util.ActiveSim();
                Vector3 shore, dir;
                if (!BgsShore(me.Position, out shore, out dir)) throw new McpException("boatdriverhandoff_force: no sea within 400 m of " + me.FullName);
                List<Sim> ok = new List<Sim>();
                foreach (Sim s in new List<Sim>(LotManager.Actors))
                {
                    if (!BgsNpc(s) || s.HasBeenDestroyed || !s.InWorld || s.LotHome == null || s.Posture is SittingInVehicle || s.Posture is SittingInBoat) continue;
                    if (!s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove || s.SimDescription.IsPregnant) continue;
                    ok.Add(s);
                }
                sBdfA = sBdfB = null;
                for (int i = 0; i < ok.Count && sBdfB == null; i++)
                    for (int j = i + 1; j < ok.Count; j++)
                        if (ok[i].LotHome == ok[j].LotHome) { sBdfA = ok[i]; sBdfB = ok[j]; break; }
                if (sBdfB == null) throw new McpException("boatdriverhandoff_force: needs two NPCs of one home lot (known non-active household, human, teen or older)");
                BoatOwnable boat = GlobalFunctions.CreateObjectOutOfWorld("BoatSpeedBoat", ProductVersion.EP10) as BoatOwnable;
                if (boat == null) throw new McpException("boatdriverhandoff_force: could not create a speedboat (Island Paradise missing?)");
                boat.SetOwnerLot(sBdfA.LotHome);
                boat.LotHome = sBdfA.LotHome;
                Vector3 pos = shore + dir * 12f, fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(boat, ref pos, ref fwd)) { boat.Destroy(); throw new McpException("boatdriverhandoff_force: no spot for the boat"); }
                boat.SetPosition(pos); boat.SetForward(fwd); boat.AddToWorld();
                sBdfBoat = boat;
                Vector3 land;
                if (!BgsLandNear(pos, shore, out land)) land = pos + new Vector3(4f, 0f, 0f);
                SetupSimsAt(new List<Sim> { sBdfA, sBdfB }, null, land, true, true, true, false);
                sBdfBase = null; sBdfDone = sBdfExited = false; sBdfErr = null;
                // EA's own seat code, without the walk to the boat (in the first runs the two never got both seats by Board Boat)
                Sim one = sBdfA, two = sBdfB;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try
                    {
                        for (int n = 0; n < 300 && (one.CurrentInteraction != null || two.CurrentInteraction != null || one.Parent != null || two.Parent != null); n++) Simulator.Sleep(10u);
                        one.SetPosition(boat.Position); boat.PutInDriver(one);
                        two.SetPosition(boat.Position); boat.PutInPassenger(two);
                    }
                    catch (Exception e) { sBdfErr = "seats: " + e.GetType().Name + ": " + e.Message; }
                }));
                r["driver"] = sBdfA.FullName; r["passenger"] = sBdfB.FullName; r["boat_m"] = (int)(pos - shore).Length();
                return r;
            }
            if (op == "undo") { r["undone"] = BdfUndo(); return r; }
            if (sBdfA == null || sBdfBoat == null) throw new McpException("boatdriverhandoff_force: run op setup first");
            if (op == "state")
            {
                bool aDrives = BdfIn(sBdfA) && sBdfBoat.Driver == sBdfA;
                r["seated"] = aDrives && BdfIn(sBdfB) && sBdfB.InteractionQueue.Count == 0;
                r["done"] = sBdfDone; r["exited"] = sBdfExited;
                return r;
            }
            if (op == "trigger")
            {
                if (!(BdfIn(sBdfA) && sBdfBoat.Driver == sBdfA && BdfIn(sBdfB))) throw new McpException("boatdriverhandoff_force: driver and passenger are not aboard yet");
                sBdfBase = (int[])BdfCounters().Clone();
                sBdfDone = sBdfExited = false; sBdfErr = null;
                Sim drv = sBdfA; BoatOwnable boat = sBdfBoat;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try
                    {
                        boat.GetOut(drv, false, true);  // the driver jumps in (EA's Get Out Into Water ends in this call)
                        for (int n = 0; n < 600; n++)  // up to ~60 s for the jump
                        {
                            SwimmingInPool sw = drv.Posture as SwimmingInPool;
                            if (sw != null && sw.Container is Ocean && boat.DriverInTheWaterSimId == drv.SimDescription.SimDescriptionId && drv.CurrentInteraction == null) break;
                            Simulator.Sleep(10u);
                        }
                        if (drv.Posture is SwimmingInPool && boat.DriverInTheWaterSimId == drv.SimDescription.SimDescriptionId)
                        {
                            drv.Posture = drv.Standing;  // EA's OnExitPosture runs here, as when the swimmer walks ashore
                            sBdfExited = true;
                        }
                        else sBdfErr = "driver never swam with the boat's claim (posture " + (drv.Posture != null ? drv.Posture.GetType().Name : "null") + ")";
                    }
                    catch (Exception e) { sBdfErr = e.GetType().Name + ": " + e.Message; }
                    sBdfDone = true;
                }));
                r["started"] = true;
                return r;
            }
            if (op != "read") throw new McpException("boatdriverhandoff_force: op setup|state|trigger|read|undo");
            if (sBdfBase == null) throw new McpException("boatdriverhandoff_force: run op trigger before read");
            if (!sBdfDone) throw new McpException("boatdriverhandoff_force: the exit task is still running");
            int[] c = BdfCounters();
            int would = c[kBdfWould] - sBdfBase[kBdfWould], fx = c[kBdfFixed] - sBdfBase[kBdfFixed], none = c[kBdfNone] - sBdfBase[kBdfNone],
                failed = c[kBdfFailed] - sBdfBase[kBdfFailed], err = c[kBdfErr] - sBdfBase[kBdfErr];
            bool bDrives = sBdfBoat.Driver == sBdfB;
            bool sentOut = !BdfIn(sBdfB) || sBdfB.InteractionQueue.HasInteractionOfType(Boat.GetOutOfBoat.GetOutIntoWaterSingleton);
            bool? on = ModOn("boatdriverhandoff");
            string verdict = err > 0 || sBdfErr != null || !sBdfExited ? "NOBUG" : sentOut && !bDrives && would > 0 && fx == 0 ? "BROKEN"
                : bDrives && !sentOut && fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            r["line"] = "boatdriverhandoff force (switch " + (on == true ? "on" : "off") + "): " + sBdfA.FullName + " jumped off and left the ocean, passenger "
                + sBdfB.FullName + ": drives " + bDrives + ", sent into the water " + sentOut + ", boat driver " + (sBdfBoat.HasBeenDestroyed ? "boat gone" : sBdfBoat.Driver != null ? sBdfBoat.Driver.FullName : "none")
                + "; would " + would + ", fixed " + fx + ", none " + none + ", failed " + failed + ", errors " + err + (sBdfErr != null ? ", " + sBdfErr : "") + "; verdict: " + verdict;
            r["would_29152"] = would; r["fixed_29150"] = fx; r["errors_29153"] = err;
            DiagLine((string)r["line"]);
            return r;
        }

        static bool BdfUndo()
        {
            bool any = false;
            foreach (Sim s in new Sim[] { sBdfA, sBdfB })
                if (s != null && !s.HasBeenDestroyed && (s.Posture is SittingInBoat || s.Posture is SwimmingInPool || s.InteractionQueue.Count > 0)) { s.SetObjectToReset(); any = true; }
            if (sBdfBoat != null && !sBdfBoat.HasBeenDestroyed && sBdfBoat.Driver == null && sBdfBoat.Passengers.Length == 0) { sBdfBoat.Destroy(); sBdfBoat = null; any = true; }
            return any;
        }
    }
}
