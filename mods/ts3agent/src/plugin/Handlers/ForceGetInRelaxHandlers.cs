using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Agent
{
    // getinrelax_force (repro getinrelax-force, docs/2743): Vehicle.PrePutIn gives a Sim one route to a 2 m .. 3.5 m ring
    // around the car and fails for good when that ring has no free point.
    //   {op: "setup"}   a spot is searched around the active Sim where the world itself blocks the ring: the car centre
    //                   and 24 points on the 2.0 / 2.75 / 3.5 m rings are not Sim-routable (water, cliff, world edge),
    //                   an outdoor routable point exists 6 .. 9 m out, and another 14 .. 20 m out for the Sim. A driverless
    //                   NPC taxi is placed there and the Sim set down at the far point. The spot is taken only when EA's
    //                   own car.CreateGetInRoute(sim) does NOT plan and the same route with EA's kPrePutInDistance as
    //                   outer radius DOES plan to an outdoor point. Throws when no such spot exists (the case cannot be
    //                   shown in this save); nothing is left behind then.
    //                   The search runs as its own script task (RunAsync) and setup answers at once: Route.Plan waits for
    //                   the route worker and yields, and on the agent's mailbox task that wait never ended (first run
    //                   2026-12-22: no answer in two loads, every later step "previous request still pending").
    //   {op: "status"}  {state: "running"|"ready"} and the facts; throws with the search's reason when it failed.
    //   {op: "trigger"} the Sim's queue cleared, the counters taken, EA's GetInCarPassenger pushed as a player order.
    //   {op: "read"}    line "getinrelax force (getinrelaxhh off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the deltas
    //                   since trigger. BROKEN = the Sim is not in the car and would (29933) is up; FIXED = the Sim sits
    //                   in the car and fixed (29931) is up.
    //   {op: "undo"}    a seated Sim is reset first (EA's reset takes it out; call undo again afterwards); then the
    //                   taxi is destroyed and the Sim put back where it stood.
    public static partial class Handlers
    {
        const int kGifFixedHh = 29931, kGifWouldHh = 29933, kGifErr = 29934, kGifSeen = 29935, kGifShort = 29938;
        static Sim sGifSim;
        static Car sGifCar;
        static Vector3 sGifHome;
        static bool sGifMoved;
        static string sGifFacts;
        static string sGifState = "idle", sGifError;  // the setup search task: idle | running | ready | failed
        static Dictionary<string, object> sGifSetup;
        static int[] sGifBase;

        static void RegisterForceGetInRelax() { Dispatcher.Register("getinrelax_force", ForceGetInRelax); }

        static Vector3 GifAt(Vector3 c, float radius, int i, int n)
        {
            double ang = 2.0 * Math.PI * i / n;
            float x = c.x + radius * (float)Math.Cos(ang), z = c.z + radius * (float)Math.Sin(ang);
            return new Vector3(x, World.GetTerrainHeight(x, z), z);
        }

        static bool GifRingBlocked(Vector3 c)
        {
            if (World.IsSimRoutable(c.x, c.z)) return false;
            float[] radii = { 2f, 2.75f, 3.5f };
            foreach (float r in radii)
                for (int i = 0; i < 8; i++) { Vector3 p = GifAt(c, r, i, 8); if (World.IsSimRoutable(p.x, p.z)) return false; }
            return true;
        }

        static bool GifOpenPoint(Vector3 c, float rMin, float rMax, out Vector3 found)
        {
            for (float r = rMin; r <= rMax; r += 1.5f)
                for (int i = 0; i < 16; i++)
                {
                    Vector3 p = GifAt(c, r, i, 16);
                    if (World.IsSimRoutable(p.x, p.z) && !GlobalFunctions.IsInside(p.x, p.y, p.z, 0f)) { found = p; return true; }
                }
            found = c;
            return false;
        }

        static bool GifWidePlans(Sim sim, Car car)
        {
            Route r = sim.CreateRoute();
            r.SetOption(Route.RouteOption.EnablePlanningAsCar, false);
            RadialRangeDestination d = new RadialRangeDestination();
            d.mCenterPoint = car.Position; d.mfMinRadius = 2f; d.mfMaxRadius = Vehicle.kPrePutInDistance; d.mfPreferredSpacing = 0.15f;
            d.ScoreFunctionWeights[0] = 1f;
            r.AddDestination(d);
            r.Plan();
            Vector3 dest;
            return r.PlanResult.Succeeded() && r.GetDestPoint(out dest) && !GlobalFunctions.IsInside(dest.x, dest.y, dest.z, 0f);
        }

        static bool GifSeated()
        {
            SittingInVehicle p = sGifSim.Posture as SittingInVehicle;
            return p != null && p.Container == sGifCar;
        }

        static void GifDrop()
        {
            if (sGifCar != null && !sGifCar.HasBeenDestroyed) sGifCar.Destroy();
            sGifCar = null;
            if (sGifSim != null && !sGifSim.HasBeenDestroyed && sGifMoved) sGifSim.SetPosition(sGifHome);
            sGifMoved = false; sGifBase = null;
        }

        // The setup search (see the header), on its own task: Route.Plan may yield.
        static Dictionary<string, object> GifSearch(Sim sim, int maxPlans, float maxR)
        {
            int filtered = 0, planned = 0;
            Vector3 o = sim.Position;
            Car car = null;
            bool found = false;
            Vector3 centre = o, start = o, near;
            for (float R = 16f; R <= maxR && !found && planned < maxPlans; R += 4f)
            {
                Simulator.Sleep(0);  // one ring of candidates per frame: the filter makes ~70 native queries per point
                int n = Math.Max(8, (int)(2.0 * Math.PI * R / 4.0));
                for (int i = 0; i < n && !found && planned < maxPlans; i++)
                {
                    Vector3 c = GifAt(o, R, i, n);
                    if (!GifRingBlocked(c) || !GifOpenPoint(c, 6f, 9f, out near) || !GifOpenPoint(c, 14f, 20f, out start)) continue;
                    filtered++; planned++;
                    if (car == null) car = CarNpcManager.Singleton.CreateNpcCar(CarNpcManager.NpcCars.Taxi);
                    if (car == null) throw new McpException("getinrelax_force: no NPC taxi could be created");
                    car.PlaceAt(c, (near - c).Normalize(), null);
                    sim.SetPosition(start); sGifMoved = true;
                    Route ring = car.CreateGetInRoute(sim);
                    if (ring.PlanResult.Succeeded() || !GifWidePlans(sim, car)) continue;
                    centre = c; found = true;
                }
            }
            sGifCar = car;
            if (!found)
            {
                GifDrop();
                throw new McpException("getinrelax_force: no spot within " + maxR + " m where the 2-3.5 m ring is blocked by the world and the " + Vehicle.kPrePutInDistance + " m ring is open (" + filtered + " candidates, " + planned + " planned): the case cannot be shown in this save");
            }
            float dist = (centre - start).Length();
            sGifFacts = "taxi at " + centre.x.ToString("F1") + "," + centre.z.ToString("F1") + " (ring not routable), Sim set down " + dist.ToString("F1") + " m away, EA ring route does not plan, " + Vehicle.kPrePutInDistance + " m ring plans";
            Dictionary<string, object> r0 = Util.Obj();
            r0["sim"] = sim.FullName; r0["facts"] = sGifFacts; r0["candidates"] = filtered; r0["planned"] = planned; r0["household"] = !sim.IsNPC;
            return r0;
        }

        static object ForceGetInRelax(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                if (sGifSim != null && !sGifSim.HasBeenDestroyed && sGifCar != null && !sGifCar.HasBeenDestroyed && GifSeated())
                {
                    if (sGifSim.InteractionQueue != null) sGifSim.InteractionQueue.CancelAllInteractions();
                    sGifSim.SetObjectToReset();
                    u["reset_queued"] = true; u["done"] = false;
                    return u;
                }
                if (sGifSim != null && !sGifSim.HasBeenDestroyed && sGifSim.InteractionQueue != null) sGifSim.InteractionQueue.CancelAllInteractions();
                u["car_destroyed"] = sGifCar != null && !sGifCar.HasBeenDestroyed; u["moved_back"] = sGifMoved; u["done"] = true;
                GifDrop();
                if (sGifState != "running") { sGifState = "idle"; sGifSetup = null; }
                return u;
            }
            if (op == "status")
            {
                if (sGifState == "failed") throw new McpException(sGifError ?? "getinrelax_force: the setup search failed");
                Dictionary<string, object> st = sGifState == "ready" && sGifSetup != null ? new Dictionary<string, object>(sGifSetup) : Util.Obj();
                st["state"] = sGifState;
                return st;
            }
            if (op == "setup")
            {
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.HasBeenDestroyed || !sim.InWorld) throw new McpException("getinrelax_force: no active Sim in the world");
                if (sGifState == "running") throw new McpException("getinrelax_force: a setup search is already running");
                if (sGifCar != null) GifDrop();
                if (CarNpcManager.Singleton == null) throw new McpException("getinrelax_force: no CarNpcManager");
                if (sim.InteractionQueue != null) sim.InteractionQueue.CancelAllInteractions();
                sGifSim = sim; sGifHome = sim.Position; sGifMoved = false; sGifBase = null;
                int maxPlans = (int)a.Long("max_plans", 10);
                float maxR = (float)a.Double("max_radius", 240.0);
                sGifState = "running"; sGifError = null; sGifSetup = null;
                RunAsync("getinrelax_force setup", delegate
                {
                    try { sGifSetup = GifSearch(sim, maxPlans, maxR); sGifState = "ready"; }
                    catch (Exception e) { sGifError = e.Message; sGifState = "failed"; try { GifDrop(); } catch (Exception) { } }
                });
                Dictionary<string, object> s0 = Util.Obj();
                s0["state"] = sGifState; s0["sim"] = sim.FullName; s0["poll"] = "op status until state ready";
                return s0;
            }
            if (op == "trigger" && sGifState != "ready") throw new McpException("getinrelax_force: setup not ready (" + sGifState + (sGifError != null ? ": " + sGifError : "") + ")");
            if (sGifSim == null || sGifSim.HasBeenDestroyed || sGifCar == null || sGifCar.HasBeenDestroyed) throw new McpException("getinrelax_force: run op setup first");
            int[] c2 = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c2 == null || c2.Length <= kGifShort) throw new McpException("getinrelax_force: ts3fixes counters too short (this ts3fixes build has no getinrelax)");
            if (op == "trigger")
            {
                if (GifSeated()) throw new McpException("getinrelax_force: the Sim already sits in the taxi");
                if (sGifSim.InteractionQueue != null) sGifSim.InteractionQueue.CancelAllInteractions();
                sGifBase = (int[])c2.Clone();
                InteractionInstance inst = GetInCarPassenger.Singleton.CreateInstance(sGifCar, sGifSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (!sGifSim.InteractionQueue.Add(inst)) throw new McpException("getinrelax_force: the Sim's queue refused GetInCarPassenger");
                Dictionary<string, object> tr = Util.Obj();
                tr["pushed"] = "GetInCarPassenger"; tr["facts"] = sGifFacts;
                return tr;
            }
            if (op != "read") throw new McpException("getinrelax_force: op setup|status|trigger|read|undo");
            if (sGifBase == null) throw new McpException("getinrelax_force: run op trigger before read");
            int would = c2[kGifWouldHh] - sGifBase[kGifWouldHh], fixd = c2[kGifFixedHh] - sGifBase[kGifFixedHh], err = c2[kGifErr] - sGifBase[kGifErr], seen = c2[kGifSeen] - sGifBase[kGifSeen], shortN = c2[kGifShort] - sGifBase[kGifShort];
            bool seated = GifSeated();
            bool? on = ModOn("getinrelaxhh");
            string verdict = err > 0 ? "NOBUG" : on == true ? (seated && fixd > 0 ? "FIXED" : "NOBUG") : (!seated && would > 0 && fixd == 0 ? "BROKEN" : "NOBUG");
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "getinrelax force (getinrelaxhh " + (on == true ? "on" : "off") + "): " + sGifSim.FullName + ", " + sGifFacts + ", Sim in the taxi " + seated + ", now " + (sGifCar.Position - sGifSim.Position).Length().ToString("F1")
                + " m from it; ring failures seen " + seen + ", would " + would + ", fixed " + fixd + ", walk short " + shortN + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kGifWouldHh] = would; res["fixed_" + kGifFixedHh] = fixd; res["errors_" + kGifErr] = err;
            return res;
        }
    }
}
