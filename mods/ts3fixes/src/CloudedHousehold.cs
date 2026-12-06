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
    // Log lines only (no counters): "clouded-household: pagein lot=0x.. why=..", "forget lot=..", "npccar ..", "memory gate ..".
    public static partial class Fixes
    {
        static bool HpOn() { return Instantiator.kCloudedHouseholdPlan && ShortcutOn("cloudedborn"); }

        struct HpSeg { public float Ax, Az, Bx, Bz; public string Who; }
        static readonly List<HpSeg> sHpSegs = new List<HpSeg>();
        static readonly List<Vector3> sHpBlind = new List<Vector3>();   // household Sims routing whose route could not be read
        static readonly Dictionary<ulong, bool> sHpLogged = new Dictionary<ulong, bool>();   // bounded by the world's lots
        static Vector3 sHpEye;

        // once per scan: the household routes and the camera eye
        static void HpScanBegin(Sim[] sims)
        {
            sHpSegs.Clear(); sHpBlind.Clear();
            if (!HpOn()) return;
            HpNpcCars(sims);
            try { sHpEye = CameraController.GetPosition(); } catch (Exception) { sHpEye = CameraController.GetTarget(); }
            foreach (Sim s in sims)
            {
                if (s == null || !IsPlayerSim(s)) continue;
                try
                {
                    if (s.HasBeenDestroyed || s.SimRoutingComponent == null || !s.SimRoutingComponent.IsRouting) continue;
                    Route r = s.SimRoutingComponent.GetCurrentRoute();
                    uint n = r == null ? 0 : r.GetNumSegments();
                    if (n == 0) { sHpBlind.Add(s.Position); continue; }
                    for (uint i = 0; i < n; i++)
                    {
                        Vector3 a, b;
                        if (!r.GetSegmentStartPoint(i, out a) || !r.GetSegmentEndPoint(i, out b)) { sHpBlind.Add(s.Position); break; }
                        HpSeg g = new HpSeg(); g.Ax = a.x; g.Az = a.z; g.Bx = b.x; g.Bz = b.z; g.Who = s.FullName; sHpSegs.Add(g);
                    }
                }
                catch (Exception) { try { sHpBlind.Add(s.Position); } catch (Exception) { } }
            }
        }

        // a clouded lot the scan found cloudable: kSimRefers when a household route crosses it, kCameraNear when the eye is near
        static int HpMust(Lot lot, ulong id)
        {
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
        static bool HpForgetGate() { return HpOn() && HpTight(); }

        // ---- GC-10 forget: wishes ----
        // RcHouseLots walks the household without its DreamsAndPromisesManager subtrees when the gate is tight; this walks them
        // apart and keeps (adds to lots) every wish-reached lot CloudedHouseholdCore.Verdict holds: a household Sim near it or the
        // active home. Far wish-only lots are left out: they may cloud, and their wishes drop at page-out (HpCancelWishes).
        static bool HpWishLots(Household hh, Dictionary<object, bool> lots)
        {
            List<object> roots = new List<object>();
            foreach (Sim s in hh.AllActors) if (s != null && s.DreamsAndPromisesManager != null) roots.Add(s.DreamsAndPromisesManager);
            Dictionary<object, bool> wish = new Dictionary<object, bool>(new RcByRef());
            if (!RcReach(roots, 6, 60000, false, wish)) return false;
            foreach (object o in wish.Keys)
            {
                Lot l = o as Lot;
                if (l == null || lots.ContainsKey(l)) continue;
                if (HpVerdict(hh, l, false) != CloudedHouseholdCore.kForget) lots[l] = true;
            }
            return true;
        }

        static int HpVerdict(Household hh, Lot l, bool clouded)
        {
            bool near = false, known = hh != null;
            try { if (known) foreach (Sim s in hh.AllActors) if (s == null || CldNear(s.Position, l)) { near = true; break; } }
            catch (Exception) { known = false; }
            return CloudedHouseholdCore.Verdict(known, near, false, known && hh.LotHome == l, HpForgetGate(), clouded);
        }

        sealed class HpWish { public DreamsAndPromisesManager M; public ActiveDreamNode N; public string Who; }
        static FieldInfo sHpDreams, sHpShown;
        static int sHpForgot;

        // before the page-out: unpromised wishes of household Sims whose subject object is on the lot (gate tight, verdict forget)
        static List<HpWish> HpWishesOn(Lot lot)
        {
            List<HpWish> r = new List<HpWish>();
            Household hh = Household.ActiveHousehold;
            if (!HpForgetGate() || hh == null || HpVerdict(hh, lot, false) != CloudedHouseholdCore.kForget) return r;
            if (sHpDreams == null)
            {
                sHpDreams = typeof(DreamsAndPromisesManager).GetField("mDreamNodes", BindingFlags.Instance | BindingFlags.NonPublic);
                sHpShown = typeof(DreamsAndPromisesManager).GetField("mDisplayedDreamNodes", BindingFlags.Instance | BindingFlags.NonPublic);
            }
            foreach (Sim s in hh.AllActors)
            {
                DreamsAndPromisesManager m = s == null ? null : s.DreamsAndPromisesManager;
                if (m == null) continue;
                foreach (FieldInfo f in new FieldInfo[] { sHpDreams, sHpShown })
                {
                    IList list = f == null ? null : f.GetValue(m) as IList;
                    if (list == null) continue;
                    foreach (object o in list)
                    {
                        ActiveDreamNode n = o as ActiveDreamNode;
                        try
                        {
                            if (n == null || n.IsPromised || n.Subject == null || n.Subject.mType != DreamNodePrimitive.InputSubjectType.Object) continue;
                            GameObject g = n.Subject.mObject;
                            if (g == null || g.HasBeenDestroyed || g.LotCurrent != lot) continue;
                            bool dup = false; foreach (HpWish w in r) if (w.N == n) dup = true;
                            if (!dup) { HpWish w = new HpWish(); w.M = m; w.N = n; w.Who = s.FullName; r.Add(w); }
                        }
                        catch (Exception) { }
                    }
                }
            }
            return r;
        }

        // the lot's row is written: EA's own CancelDream (removes it from the dream lists, tells the wish panel); promised = a plan, never here
        static void HpCancelWishes(List<HpWish> wishes, ulong id)
        {
            if (wishes == null || wishes.Count == 0) return;
            int n = 0;
            foreach (HpWish w in wishes) { try { if (!w.N.IsPromised) { w.M.CancelDream(w.N); n++; } } catch (Exception) { } }
            sHpForgot += n;
            DiagLine("clouded-household: forget lot=0x" + id.ToString("X16") + " wishes=" + n + " total=" + sHpForgot);
        }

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
                    if (UdPlayer(s) || !HpClouded(s.LotHome.LotId) || UdOdd(s, carriers) || !TownieUnseen(s, null)) continue;
                    if (s.LotCurrent == LotManager.ActiveLot || (sel != null && CldNear(sel.Position, s.LotCurrent ?? s.LotHome))) continue;   // a visitor near the household stays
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

        static bool HpClouded(ulong id) { return CbIndex(id) >= 0 || RcIsOut(id); }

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
                        Lot pick = null; float best = float.MaxValue;
                        foreach (Lot l in LotManager.AllLots)
                        {
                            if (l == null || l.IsWorldLot || !HpClouded(l.LotId) || l.LotId == sHpRouteLot || l.LotId == sHpCamLot) continue;
                            float d = CldDist(sel.Position, l);
                            if (d > kCldFarM + 20f && d < best) { best = d; pick = l; }
                        }
                        if (pick == null) return "clouded-household: " + a[0] + " no far clouded lot";
                        Vector3 c = pick.GetCenterPosition();
                        if (a[0] == "hhcam")
                        {
                            sHpCamLot = pick.LotId;
                            CameraController.SetPositionAndTarget(c + new Vector3(0f, 40f, 0f), c + new Vector3(400f, 0f, 0f));
                            return "clouded-household: hhcam lot=0x" + pick.LotId.ToString("X16") + " dist=" + (int)best;
                        }
                        sHpRouteLot = pick.LotId;
                        Vector3 p = c + (c - sel.Position);   // mirrored past the lot centre: the straight route crosses the lot
                        Terrain.GoHere go = Terrain.GoHere.GetSingleton(sel, p).CreateInstance(Terrain.Singleton, sel, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Terrain.GoHere;
                        if (go == null) return "clouded-household: hhroute no go-here";
                        go.SetDestination(p, Terrain.GoHere.DestinationType.OnTerrain);
                        return "clouded-household: hhroute lot=0x" + pick.LotId.ToString("X16") + " dist=" + (int)best + " queued=" + (sel.InteractionQueue.Add(go) ? 1 : 0);
                    }
                    case "expect":   // expect route|cam: the picked lot is in (paged in) now
                    {
                        ulong id = a.Length > 1 && a[1] == "cam" ? sHpCamLot : sHpRouteLot;
                        return "clouded-household: expect " + (a.Length > 1 ? a[1] : "route") + " lot=0x" + id.ToString("X16") + " in=" + (id != 0 && !HpClouded(id) ? 1 : 0);
                    }
                    case "hhhome":   // the active home never clouds: a direct re-cloud attempt must refuse
                    {
                        if (hh == null || hh.LotHome == null) return "clouded-household: hhhome no home";
                        List<ulong> v = new List<ulong>();
                        RcCensus(hh.LotHome.LotId, v);
                        int d = CloudedCore.RecloudDecide(RcFacts(hh.LotHome, v));   // the decision only: nothing is paged
                        return "clouded-household: hhhome refused=" + (d != CloudedCore.kCloudable ? 1 : 0) + " out=" + (HpClouded(hh.LotHome.LotId) ? 1 : 0) + " (" + CloudedCore.Name(d) + ")";
                    }
                    case "status":
                    {
                        int gen = 0;
                        foreach (CarOwnable c in Sims3.Gameplay.Queries.GetObjects<CarOwnable>()) if (c != null && c.GeneratedOwnableForNpc) gen++;
                        return "clouded-household: status forgot " + sHpForgot + " npccars " + sHpCarsGone + " npcs " + sHpNpcsGone + " generated-live " + gen + " tight " + (HpTight() ? 1 : 0);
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
