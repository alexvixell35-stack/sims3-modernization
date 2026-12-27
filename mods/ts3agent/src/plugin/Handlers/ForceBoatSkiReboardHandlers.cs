using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // boatskireboard_force (repro boatskireboard-force, docs/2643): EA's Boat.BoardBoat.Run calls Boat.BecomeDriver(Actor) after
    // a failed re-board (the end of waterskiing); BecomeDriver strips the current driver before it checks that the new one sits
    // in the boat. This step builds that exact state and makes that exact call.
    //   {op: "setup"}   two NPC Sims (known non-active household, human, teen or older, home lot): A gets a speedboat owned by
    //                   its home lot on the sea near the active Sim and boards it as driver (EA's Board Boat, player-directed);
    //                   B (the skier who could not get back aboard) stands on the shore next to it. AGENTS.md setup_sims rules.
    //   {op: "state"}   {"seated": true} once A sits in the boat as its driver; "done" once the trigger call returned (poll with until).
    //   {op: "trigger"} counters snapshot, then EA's Boat.BecomeDriver(B) on a script task (it yields), B not in the boat.
    //   {op: "read"}    line "boatskireboard force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = A no longer the driver while still in a SittingInBoat posture (stripped) and would up;
    //                   FIXED = A still the driver and fixed up.
    //   {op: "undo"}    resets A and B (EA's reset gets a stripped A out of the posture) and destroys the boat once empty.
    public static partial class Handlers
    {
        static void RegisterForceBoatSkiReboard() { Dispatcher.Register("boatskireboard_force", ForceBoatSkiReboard); }

        static Sim sBsfA, sBsfB;
        static BoatOwnable sBsfBoat;
        static int[] sBsfBase;
        static bool sBsfDone;
        static string sBsfErr;
        const int kBsfFixed = 29140, kBsfFixedSelf = 29141, kBsfWould = 29142, kBsfErr = 29143;

        static int[] BsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kBsfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool BsfSeatedDriver()
        {
            if (sBsfA == null || sBsfBoat == null || sBsfBoat.HasBeenDestroyed) return false;
            SittingInBoat sib = sBsfA.Posture as SittingInBoat;
            return sib != null && sib.Container == sBsfBoat && sBsfBoat.Driver == sBsfA;
        }

        static object ForceBoatSkiReboard(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                BsfUndo();
                Sim me = Util.ActiveSim();
                Vector3 shore, dir;
                if (!BgsShore(me.Position, out shore, out dir)) throw new McpException("boatskireboard_force: no sea within 400 m of " + me.FullName);
                List<Sim> picks = new List<Sim>();
                foreach (Sim s in new List<Sim>(LotManager.Actors))
                {
                    if (picks.Count >= 2) break;
                    if (!BgsNpc(s) || s.HasBeenDestroyed || !s.InWorld || s.LotHome == null || s.Posture is SittingInVehicle || s.Posture is SittingInBoat) continue;
                    if (!s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove || s.SimDescription.IsPregnant) continue;
                    picks.Add(s);
                }
                if (picks.Count < 2) throw new McpException("boatskireboard_force: needs two NPCs (known non-active household, human, teen or older, home lot)");
                sBsfA = picks[0]; sBsfB = picks[1];
                BoatOwnable boat = GlobalFunctions.CreateObjectOutOfWorld("BoatSpeedBoat", ProductVersion.EP10) as BoatOwnable;
                if (boat == null) throw new McpException("boatskireboard_force: could not create a speedboat (Island Paradise missing?)");
                boat.SetOwnerLot(sBsfA.LotHome);
                boat.LotHome = sBsfA.LotHome;
                Vector3 pos = shore + dir * 12f, fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(boat, ref pos, ref fwd)) { boat.Destroy(); throw new McpException("boatskireboard_force: no spot for the boat"); }
                boat.SetPosition(pos); boat.SetForward(fwd); boat.AddToWorld();
                sBsfBoat = boat;
                Vector3 land;
                if (!BgsLandNear(pos, shore, out land)) land = pos + new Vector3(4f, 0f, 0f);
                SetupSimsAt(new List<Sim> { sBsfA, sBsfB }, null, land, true, true, true, false);
                sBsfA.InteractionQueue.Add(Boat.BoardBoat.Singleton.CreateInstance(boat, sBsfA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                sBsfBase = null; sBsfDone = false; sBsfErr = null;
                r["driver"] = sBsfA.FullName; r["skier"] = sBsfB.FullName; r["boat_m"] = (int)(pos - shore).Length();
                return r;
            }
            if (op == "undo") { r["undone"] = BsfUndo(); return r; }
            if (sBsfA == null || sBsfBoat == null) throw new McpException("boatskireboard_force: run op setup first");
            if (op == "state") { r["seated"] = BsfSeatedDriver(); r["done"] = sBsfDone; r["posture"] = sBsfA.Posture != null ? sBsfA.Posture.GetType().Name : null; return r; }
            if (op == "trigger")
            {
                if (!BsfSeatedDriver()) throw new McpException("boatskireboard_force: " + sBsfA.FullName + " is not seated as the driver yet");
                if (sBsfB.Posture is SittingInBoat) throw new McpException("boatskireboard_force: the skier sits in a boat");
                sBsfBase = (int[])BsfCounters().Clone();
                sBsfDone = false; sBsfErr = null;
                Boat boat = sBsfBoat; Sim b = sBsfB;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try { boat.BecomeDriver(b); }  // the call BoardBoat.Run makes after a failed RouteToAndGetIn
                    catch (Exception e) { sBsfErr = e.GetType().Name + ": " + e.Message; }
                    sBsfDone = true;
                }));
                r["started"] = true;
                return r;
            }
            if (op != "read") throw new McpException("boatskireboard_force: op setup|state|trigger|read|undo");
            if (sBsfBase == null) throw new McpException("boatskireboard_force: run op trigger before read");
            if (!sBsfDone) throw new McpException("boatskireboard_force: BecomeDriver still running");
            int[] c = BsfCounters();
            int would = c[kBsfWould] - sBsfBase[kBsfWould], fx = c[kBsfFixed] - sBsfBase[kBsfFixed] + c[kBsfFixedSelf] - sBsfBase[kBsfFixedSelf], err = c[kBsfErr] - sBsfBase[kBsfErr];
            bool stillDriver = sBsfBoat.Driver == sBsfA, stripped = !stillDriver && sBsfA.Posture is SittingInBoat;
            bool? on = ModOn("boatskireboard");
            string verdict = err > 0 || sBsfErr != null ? "NOBUG" : stripped && would > 0 && fx == 0 ? "BROKEN" : stillDriver && fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            r["line"] = "boatskireboard force (switch " + (on == true ? "on" : "off") + "): " + sBsfA.FullName + " driving, BecomeDriver(" + sBsfB.FullName
                + ") with the skier on the shore; driver after: " + (sBsfBoat.Driver != null ? sBsfBoat.Driver.FullName : "none") + ", " + sBsfA.FullName
                + " posture " + (sBsfA.Posture != null ? sBsfA.Posture.GetType().Name : "null") + ", stripped " + stripped + "; would " + would + ", fixed " + fx
                + ", errors " + err + (sBsfErr != null ? ", threw " + sBsfErr : "") + "; verdict: " + verdict;
            r["would_29142"] = would; r["fixed_29140_29141"] = fx; r["errors_29143"] = err;
            DiagLine((string)r["line"]);
            return r;
        }

        static bool BsfUndo()
        {
            bool any = false;
            foreach (Sim s in new Sim[] { sBsfA, sBsfB })
                if (s != null && !s.HasBeenDestroyed && (s.Posture is SittingInBoat || s.Posture is Sims3.Gameplay.Pools.SwimmingInPool)) { s.SetObjectToReset(); any = true; }
            if (sBsfBoat != null && !sBsfBoat.HasBeenDestroyed && sBsfBoat.Driver == null && sBsfBoat.Passengers.Length == 0) { sBsfBoat.Destroy(); sBsfBoat = null; any = true; }
            return any;
        }
    }
}
