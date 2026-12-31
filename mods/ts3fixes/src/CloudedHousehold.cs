using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/376 §11.8 (Rodney 2026-12-05), kCloudedHouseholdPlan (default off; needs cloudedborn). Live side of
    // CloudedHouseholdCore, called from the born live scan (CbScan, once a second):
    //   route-through: a household-scope Sim (IsPlayerSim: household, selected, selectable, unknown) that is routing pages in every
    //   clouded lot its current route's segments cross (Route.GetNumSegments / GetSegmentStart/EndPoint [V, decompiled
    //   Sims3.SimIFace.Route]); NPCs keep route-around (CloudedHouseholdCore.RouteAroundApplies). A route that cannot be read = the
    //   Sim's whole straight line to every lot within kCldFarM is not known: the lot is held (page-in), never skipped.
    //   camera fly-over: the camera eye (CameraController.GetPosition) near a clouded lot pages it in, as the target already does.
    //   GC-12: an NPC description's preferred car does not pin its lot (CldVehPicksFill); EA's GetVehicleForSim then picks another
    //   car or none [V, decompiled Sim.cs], and a reserved car still pins.
    // Log lines only (no counters): "clouded-household: pagein lot=0x.. why=..", "npccar ..", "memory gate ..".
    public static partial class Fixes
    {
        static bool HpOn() { return Instantiator.kCloudedHouseholdPlan && ShortcutOn("cloudedborn"); }

        struct HpSeg { public float Ax, Az, Bx, Bz; public string Who; }
        static readonly List<HpSeg> sHpSegs = new List<HpSeg>();
        static readonly List<Vector3> sHpBlind = new List<Vector3>();   // household Sims routing whose route could not be read
        static readonly Dictionary<ulong, bool> sHpLogged = new Dictionary<ulong, bool>();   // bounded by the world's lots
        static Vector3 sHpEye;
        static int sHpScanNo;
        static readonly Dictionary<ulong, int> sHpQuiet = new Dictionary<ulong, int>();   // lot -> last scan that found it cloudable before HpMust; bounded by the world's lots

        // once per scan: the household routes and the camera eye
        static void HpScanBegin(Sim[] sims)
        {
            sHpSegs.Clear(); sHpBlind.Clear(); sHpScanNo++;
            if (!HpOn()) return;
            HpNpcCars(sims);
            try { sHpEye = CameraController.GetPosition(); } catch (Exception) { sHpEye = CameraController.GetTarget(); }
            foreach (Sim s in sims)
            {
                if (s == null || !IsPlayerSim(s)) continue;
                Vector3 at = new Vector3(); bool haveAt = false;
                try
                {
                    if (s.HasBeenDestroyed) continue;
                    at = s.Position; haveAt = true;
                    Route sr = null, vr = null;
                    bool simRouting = s.SimRoutingComponent != null && s.SimRoutingComponent.IsRouting;
                    if (simRouting) sr = s.SimRoutingComponent.GetCurrentRoute();
                    // hhplan-1209: a Sim seated in a car, taxi, carpool or boat is carried by the vehicle's route, not its own
                    Vehicle v = s.Parent as Vehicle;
                    bool vehRouting = false;
                    if (v != null) { at = v.Position; vehRouting = v.RoutingComponent != null && v.RoutingComponent.IsRouting; if (vehRouting) vr = v.RoutingComponent.GetCurrentRoute(); }
                    int plan = CloudedHouseholdCore.RoutePlan(simRouting, HpSegCount(sr), v != null, vehRouting, HpSegCount(vr));
                    bool blind = (plan & CloudedHouseholdCore.kBlind) != 0;
                    if ((plan & CloudedHouseholdCore.kReadSim) != 0 && !HpAddRoute(sr, s.FullName)) blind = true;
                    if ((plan & CloudedHouseholdCore.kReadVehicle) != 0 && !HpAddRoute(vr, s.FullName + " in vehicle")) blind = true;
                    if (blind) sHpBlind.Add(at);
                }
                catch (Exception) { try { sHpBlind.Add(haveAt ? at : s.Position); } catch (Exception) { } }
            }
        }

        static int HpSegCount(Route r) { try { return r == null ? 0 : (int)r.GetNumSegments(); } catch (Exception) { return 0; } }

        // every segment of the route into sHpSegs; false = a segment could not be read (the caller holds the lots near the Sim)
        static bool HpAddRoute(Route r, string who)
        {
            uint n = r.GetNumSegments();
            for (uint i = 0; i < n; i++)
            {
                Vector3 a, b;
                if (!r.GetSegmentStartPoint(i, out a) || !r.GetSegmentEndPoint(i, out b)) return false;
                HpSeg g = new HpSeg(); g.Ax = a.x; g.Az = a.z; g.Bx = b.x; g.Bz = b.z; g.Who = who; sHpSegs.Add(g);
            }
            return true;
        }

        // a clouded lot the scan found cloudable: kSimRefers when a household route crosses it, kCameraNear when the eye is near
        static int HpMust(Lot lot, ulong id)
        {
            sHpQuiet[id] = sHpScanNo;   // harness pick (hhplan-1209): no other rule holds this lot at this scan
            if (!HpOn()) return CloudedCore.kCloudable;
            float x0, z0, x1, z1;
            string why = null;
            if (!HpBox(lot, out x0, out z0, out x1, out z1)) why = "lot box unreadable";
            else
            {
                foreach (HpSeg g in sHpSegs)
                    if (CloudedHouseholdCore.SegHitsBox(g.Ax, g.Az, g.Bx, g.Bz, x0, z0, x1, z1, 1f)) { why = "route " + g.Who; break; }
                if (why == null) foreach (Vector3 p in sHpBlind) if (CldNear(p, lot)) { why = "route unreadable"; break; }
            }
            int r = CloudedCore.kCloudable;
            if (why != null) r = CloudedCore.kSimRefers;
            else if (CloudedHouseholdCore.CameraNear(CldDist(sHpEye, lot), float.MaxValue, kCldFarM)) { r = CloudedCore.kCameraNear; why = "camera eye"; }
            if (why != null && !sHpLogged.ContainsKey(id))
            {
                sHpLogged[id] = true;
                DiagLine("clouded-household: pagein lot=0x" + id.ToString("X16") + " why=" + why);
            }
            if (why == null) sHpLogged.Remove(id);
            return r;
        }

        static bool HpBox(Lot lot, out float x0, out float z0, out float x1, out float z1)
        {
            x0 = z0 = float.MaxValue; x1 = z1 = float.MinValue;
            try
            {
                Corners k = lot.Corners;
                if (k == null) return false;
                for (int i = 0; i < 4; i++) { Vector3 q = k[i]; x0 = Math.Min(x0, q.x); z0 = Math.Min(z0, q.z); x1 = Math.Max(x1, q.x); z1 = Math.Max(z1, q.z); }
                return true;
            }
            catch (Exception) { return false; }
        }

        // ---- memory gate (docs/376 §11.8, Rodney 12-05): largest free address-space block < [Compaction] ThresholdMB (320) ----
        // ts3native op 7 lo 0x20000 (compaction.cpp CpTightOp) answers with Compaction off; asked at most every 10 s. No answer
        // (no ts3native, [UserDiag] off) = not tight: household lots then stay as vanilla holds them.
        static int sHpForce = -1;        // harness: -1 ask native, 0 loose, 1 tight
        static int sHpTightAt = int.MinValue;
        static bool sHpTight;
        static bool HpTight()
        {
            if (sHpForce >= 0) return sHpForce == 1;
            int now = System.Environment.TickCount;
            if (now - sHpTightAt >= 10000 || sHpTightAt == int.MinValue)
            {
                sHpTightAt = now;
                bool t; try { t = DiagSend(7, 0x20000u); } catch (Exception) { t = false; }
                if (t != sHpTight) DiagLine("clouded-household: memory gate " + (t ? "tight" : "loose"));
                sHpTight = t;
            }
            return sHpTight;
        }
        // GC-10 wish forget removed 12-10 (docs/376 §11.8): it cancelled household Sims' wishes under memory pressure, which the
        // household rule forbids. Wish-reached lots stay held at any memory level; relief comes from non-household lots.

        // ---- GC-12 cleanup: EA's generated NPC car (Sim.GetVehicleForSim: CarOwnable.GeneratedOwnableForNpc, LotHome = the NPC's
        // home) for an NPC whose home (and own car) is clouded. Once the NPC is off screen and out of the car, the car is destroyed
        // and the NPC goes through the de-sim stub's EA fade (UdFade). Non-household only (UdPlayer refuses every household,
        // selected or unknown-scope Sim). A generated car left with no live driver whose home is clouded goes when the camera is far.
        static int sHpCarsGone, sHpNpcsGone;
        static void HpNpcCars(Sim[] sims)
        {
            Dictionary<Sim, bool> carriers = new Dictionary<Sim, bool>();
            foreach (Sim s in sims) { try { Sim p = s == null ? null : s.Parent as Sim; if (p != null) carriers[p] = true; } catch (Exception) { } }
            Dictionary<Lot, bool> drivers = new Dictionary<Lot, bool>();
            Sim sel = Sim.ActiveActor;
            foreach (Sim s in sims)
            {
                try
                {
                    if (s == null || s.HasBeenDestroyed || s.LotHome == null) continue;
                    drivers[s.LotHome] = true;
                    bool player = UdPlayer(s);   // a visitor near the household stays
                    if (!CloudedHouseholdCore.NpcCarDrop(player, !player && HpClouded(s.LotHome.LotId), !player && UdOdd(s, carriers), !player && TownieUnseen(s, null),
                        s.LotCurrent == LotManager.ActiveLot, sel != null && CldNear(sel.Position, s.LotCurrent ?? s.LotHome))) continue;
                    List<CarOwnable> cars = s.Inventory == null ? null : s.Inventory.FindAll<CarOwnable>(false);
                    if (cars == null) continue;
                    cars.RemoveAll(c => c == null || !c.GeneratedOwnableForNpc);
                    if (cars.Count == 0) continue;   // only NPCs EA gave a spawned car
                    foreach (CarOwnable c in cars) { s.Inventory.TryToRemove(c); c.Destroy(); sHpCarsGone++; }
                    sHpNpcsGone++;
                    DiagLine("clouded-household: npccar sim=" + s.FullName + " cars=" + cars.Count + " home=0x" + s.LotHome.LotId.ToString("X16"));
                    UdFade(s);
                }
                catch (Exception) { }
            }
            foreach (CarOwnable c in Sims3.Gameplay.Queries.GetObjects<CarOwnable>())
            {
                try
                {
                    if (c == null || c.HasBeenDestroyed || !c.GeneratedOwnableForNpc || c.InInventory || c.InUse || c.Driver != null) continue;
                    if (c.LotHome == null || drivers.ContainsKey(c.LotHome) || !HpClouded(c.LotHome.LotId)) continue;
                    if ((CameraController.GetPosition() - c.Position).Length() < kCldFarM) continue;
                    c.Destroy(); sHpCarsGone++;
                    DiagLine("clouded-household: npccar orphan home=0x" + c.LotHome.LotId.ToString("X16"));
                }
                catch (Exception) { }
            }
        }

        static bool HpClouded(ulong id) { return CbIndex(id) >= 0 || RcIsOut(id) || RcSlicing(id) || SpiLoading(id); }   // docs/384 §2.1: a Loading lot too   // §114: a lot mid-drop is clouding

        // harness (hhplan-1209): the last live scan found this clouded lot cloudable before HpMust, and it is fully out
        static bool HpQuietNow(ulong id) { int n; return sHpQuiet.TryGetValue(id, out n) && n == sHpScanNo && !RcSlicing(id) && !SpiLoading(id); }

        // harness re-cloud pick "recloud-kind:far" (hhplan-1209): no household, no rabbit hole, every household-scope Sim and the
        // camera target farther than kCldFarM + 60 m, so the hhroute / hhcam steps find a lot no must-load holds
        static bool HpFarLot(Lot lot)
        {
            if (lot.Household != null || lot.GetObjects<RabbitHole>().Length > 0) return false;
            if (CldDist(CameraController.GetTarget(), lot) < kCldFarM + 60f) return false;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && IsPlayerSim(s) && CldDist(s.Position, lot) < kCldFarM + 60f) return false;
            return true;
        }

        // ---- harness (queue clouded-hhplan-1205): reflect_call Ts3Fixes.Fixes.HouseholdPlanCheck(op) ----
        static ulong sHpRouteLot, sHpCamLot;
        public static string HouseholdPlanCheck(string op)
        {
            try
            {
                string[] a = (op ?? "").Split(' ');
                Sim sel = Sim.ActiveActor;
                Household hh = Household.ActiveHousehold;
                switch (a[0])
                {
                    case "gate":
                        sHpForce = a.Length < 2 || a[1] == "auto" ? -1 : a[1] == "tight" ? 1 : 0;
                        sHpTightAt = int.MinValue;
                        return "clouded-household: gate force=" + sHpForce + " tight=" + (HpTight() ? 1 : 0) + " on=" + (HpOn() ? 1 : 0);
                    case "hhroute":
                    case "hhcam":
                    {
                        if (sel == null) return "clouded-household: " + a[0] + " no selected Sim";
                        // hhplan-1209: only a lot the last live scan found cloudable with no other rule holding it (sHpQuiet) and
                        // fully out (not slicing, not loading). 1208 sv-clouded-hhplan: the route lot was mid page-in (a festival
                        // pin after the re-cloud flush) and the camera lot an NPC home an NPC was heading to, so neither page-in was ours
                        Lot pick = null; float best = float.MaxValue; int far = 0;
                        foreach (Lot l in LotManager.AllLots)
                        {
                            if (l == null || l.IsWorldLot || !HpClouded(l.LotId) || l.LotId == sHpRouteLot || l.LotId == sHpCamLot) continue;
                            float d = CldDist(sel.Position, l);
                            if (d <= kCldFarM + 20f) continue;
                            far++;
                            if (!HpQuietNow(l.LotId)) continue;
                            if (d < best) { best = d; pick = l; }
                        }
                        if (pick == null) return "clouded-household: " + a[0] + " no quiet far clouded lot (far " + far + ")";
                        float x0, z0, x1, z1;
                        if (!HpBox(pick, out x0, out z0, out x1, out z1)) return "clouded-household: " + a[0] + " lot box unreadable";
                        Vector3 sp = sel.Position;
                        if (a[0] == "hhcam")
                        {
                            float ex, ez, tx, tz;   // eye 200 m from the lot (< kCldFarM), target 60 m further (> kCldFarM): only the eye rule pages it
                            if (!CloudedHouseholdCore.CamPlace(sp.x, sp.z, x0, z0, x1, z1, kCldFarM - 50f, 60f, out ex, out ez, out tx, out tz)) return "clouded-household: hhcam no camera place";
                            sHpCamLot = pick.LotId;
                            float ty = World.GetTerrainHeight(tx, tz);
                            CameraController.SetPositionAndTarget(new Vector3(ex, Math.Max(World.GetTerrainHeight(ex, ez), ty) + 30f, ez), new Vector3(tx, ty, tz));
                            return "clouded-household: hhcam lot=0x" + pick.LotId.ToString("X16") + " dist=" + (int)best;
                        }
                        // a straight walk through the lot to land past its far side: on the world lot, not the sea, terrain height
                        // (1208 and every earlier hhplan run: the mirrored goal kept a mirrored height, so EA's plan failed with
                        // FailedBecauseNoPathToDestination and the Sim never routed)
                        Vector3 p = new Vector3(); bool found = false; int tried = 0;
                        for (int k = 0; k < CloudedHouseholdCore.kRouteGoals && !found; k++)
                        {
                            float gx, gz;
                            if (!CloudedHouseholdCore.RouteGoal(k, sp.x, sp.z, x0, z0, x1, z1, out gx, out gz)) continue;
                            tried++;
                            if (!CloudedHouseholdCore.SegHitsBox(sp.x, sp.z, gx, gz, x0, z0, x1, z1, 0f)) continue;
                            if ((TerrainType)World.GetTerrainType(gx, gz, 0) == TerrainType.WorldSea) continue;
                            Lot at = LotManager.GetLotAtPoint(new Vector3(gx, 0f, gz));
                            if (at != null && !at.IsWorldLot) continue;
                            p = new Vector3(gx, World.GetTerrainHeight(gx, gz), gz); found = true;
                        }
                        if (!found) return "clouded-household: hhroute lot=0x" + pick.LotId.ToString("X16") + " no land goal past the lot (tried " + tried + ")";
                        sHpRouteLot = pick.LotId;
                        Terrain.GoHere go = Terrain.GoHere.GetSingleton(sel, p).CreateInstance(Terrain.Singleton, sel, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Terrain.GoHere;
                        if (go == null) return "clouded-household: hhroute no go-here";
                        go.SetDestination(p, Terrain.GoHere.DestinationType.OnTerrain);
                        return "clouded-household: hhroute lot=0x" + pick.LotId.ToString("X16") + " dist=" + (int)best + " queued=" + (sel.InteractionQueue.Add(go) ? 1 : 0)
                            + " goal=" + (int)p.x + "," + (int)p.y + "," + (int)p.z;
                    }
                    case "expect":   // expect route|cam: the picked lot is in (paged in) now; the rest says why not (triage)
                    {
                        bool cam = a.Length > 1 && a[1] == "cam";
                        ulong id = cam ? sHpCamLot : sHpRouteLot;
                        string s0 = "clouded-household: expect " + (a.Length > 1 ? a[1] : "route") + " lot=0x" + id.ToString("X16") + " in=" + (id != 0 && !HpClouded(id) ? 1 : 0);
                        Lot el = id == 0 ? null : LotManager.GetLot(id);
                        if (el == null) return s0;
                        if (cam) return s0 + " eye=" + (int)CldDist(CameraController.GetPosition(), el) + " target=" + (int)CldDist(CameraController.GetTarget(), el);
                        float bx0, bz0, bx1, bz1; int hits = 0;
                        if (HpBox(el, out bx0, out bz0, out bx1, out bz1)) foreach (HpSeg g in sHpSegs) if (CloudedHouseholdCore.SegHitsBox(g.Ax, g.Az, g.Bx, g.Bz, bx0, bz0, bx1, bz1, 1f)) hits++;
                        return s0 + " routing=" + (sel != null && sel.IsRouting ? 1 : 0) + " segs=" + sHpSegs.Count + " crossing=" + hits;
                    }
                    case "hhhome":   // the active home never clouds: a direct re-cloud attempt must refuse
                    {
                        if (hh == null || hh.LotHome == null) return "clouded-household: hhhome no home";
                        List<ulong> v = new List<ulong>();
                        RcCensus(hh.LotHome.LotId, v);
                        int d = CloudedCore.RecloudDecide(RcFacts(hh.LotHome, v));   // the decision only: nothing is paged
                        return "clouded-household: hhhome refused=" + (d != CloudedCore.kCloudable ? 1 : 0) + " out=" + (HpClouded(hh.LotHome.LotId) ? 1 : 0) + " (" + CloudedCore.Name(d) + ")";
                    }
                    case "wish":   // household wishes never cancelled (12-10): read only. wish-reached lots all held, none cloud-able, node count stable across calls
                    {
                        if (hh == null) return "clouded-household: wish no household";
                        List<object> wr = new List<object>();
                        foreach (Sim ws in hh.AllActors) if (ws != null && ws.DreamsAndPromisesManager != null) wr.Add(ws.DreamsAndPromisesManager);
                        Dictionary<object, bool> wl = new Dictionary<object, bool>(new RcByRef());
                        bool wc = RcReach(wr, 6, kRcHouseCap, false, wl);
                        int wn = sRcReachNodes;
                        Dictionary<object, bool> held = RcHouseLots(hh, out wc);
                        int n = 0, inHeld = 0, clouded = 0, refused = 0;
                        foreach (object o in wl.Keys)
                        {
                            Lot l = o as Lot; if (l == null) continue;
                            n++;
                            if (held.ContainsKey(l)) inHeld++;
                            if (HpClouded(l.LotId)) clouded++;
                            List<ulong> v = new List<ulong>(); RcCensus(l.LotId, v);
                            if (CloudedCore.RecloudDecide(RcFacts(l, v)) != CloudedCore.kCloudable) refused++;
                        }
                        return "clouded-household: wish nodes " + wn + " lots " + n + " held " + inHeld + " refused " + refused + " clouded " + clouded + " complete " + (wc ? 1 : 0);
                    }
                    case "status":
                    {
                        int gen = 0;
                        foreach (CarOwnable c in Sims3.Gameplay.Queries.GetObjects<CarOwnable>()) if (c != null && c.GeneratedOwnableForNpc) gen++;
                        return "clouded-household: status forgot 0 npccars " + sHpCarsGone + " npcs " + sHpNpcsGone + " generated-live " + gen + " tight " + (HpTight() ? 1 : 0);
                    }
                }
                return "clouded-household: unknown op " + op;
            }
            catch (Exception x) { return "clouded-household: " + op + " threw " + x.GetType().Name + ": " + x.Message; }
        }

        // GC-12: does this description's preferred car pin its lot?
        static bool HpCarPins(SimDescription d) { return CloudedHouseholdCore.CarPins(HpOn(), d == null || IsPlayerDesc(d), false); }
    }
}
