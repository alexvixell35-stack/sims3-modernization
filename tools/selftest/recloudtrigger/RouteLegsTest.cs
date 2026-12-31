// Runs the route readers cut out by route-legs.ts. EA facts modelled (docs/51): the segment calls see the first leg only; GetDestPoint
// walks to the last leg with nodes and is false without a leg or when the first has no nodes; GetPathEndPoint answers (0,0,0) on failure.
using System;
using System.Collections.Generic;
using Sims3.SimIFace;

namespace Sims3.SimIFace
{
    public struct Vector3
    {
        public float x, y, z;
        public static readonly Vector3 Invalid = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        public Vector3(float a, float b, float c) { x = a; y = b; z = c; }
        public static bool operator ==(Vector3 a, Vector3 b) { return a.x == b.x && a.y == b.y && a.z == b.z; }
        public static bool operator !=(Vector3 a, Vector3 b) { return !(a == b); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public float Length() { return (float)Math.Sqrt(x * x + y * y + z * z); }
    }
    public class PathData { public int PathType; }
    public class Route
    {
        public readonly List<Vector3[]> Legs = new List<Vector3[]>();   // a leg = its points; none = a path without nodes
        public float Len;
        Vector3[] First { get { return Legs.Count == 0 ? new Vector3[0] : Legs[0]; } }
        public uint GetNumSegments() { return (uint)Math.Max(0, First.Length - 1); }
        public bool GetSegmentStartPoint(uint i, out Vector3 p) { p = new Vector3(); if (i >= GetNumSegments()) return false; p = First[i]; return true; }
        public bool GetSegmentEndPoint(uint i, out Vector3 p) { p = new Vector3(); if (i >= GetNumSegments()) return false; p = First[i + 1]; return true; }
        public uint GetNumPaths() { return (uint)Legs.Count; }
        public void GetPathEndPoint(uint i, ref Vector3 p) { p = i < Legs.Count && Legs[(int)i].Length > 0 ? Legs[(int)i][Legs[(int)i].Length - 1] : new Vector3(); }
        public bool GetDestPoint(out Vector3 p)
        {
            p = Vector3.Invalid;
            if (First.Length == 0) return false;
            foreach (Vector3[] l in Legs) if (l.Length > 0) p = l[l.Length - 1];
            return true;
        }
        public PathData GetPathData(uint i) { return new PathData(); }
        public float GetRouteLength() { return Len; }
        public float GetDistanceRemaining() { return Len; }
    }
}

namespace Sims3.Gameplay
{
    public static class Queries { public static List<Ts3Fixes.Fixes.Sim> All = new List<Ts3Fixes.Fixes.Sim>(); public static Ts3Fixes.Fixes.Sim[] GetObjects<T>() { return All.ToArray(); } }
}

namespace Ts3Fixes
{
    static class Instantiator { public static bool kCloudedRecloudRouteLog; }
    static class CloudedLimits { public const int kCtrRtDist = 0; }
    public static partial class Fixes
    {
        public class SimRoutingComponent { public Route R; public bool IsRouting = true; public Route GetCurrentRoute() { return R; } public List<object> Actions = new List<object>(); }
        static System.Collections.IList RtActions(SimRoutingComponent rc) { return rc.Actions; }
        public class FollowRouteAction { public Vehicle RoutingObject; public Route RouteToBeFollowed; }
        public class VehicleFollowSubPathRouteAction : FollowRouteAction { }
        public class SubclassedDrive : VehicleFollowSubPathRouteAction { }
        public class CarUFO : CarOwnable { }
        public class CarpoolWithDriver : Vehicle { }
        public class CarMovingVan : CarOwnable { }
        public class Vehicle { public SimRoutingComponent RoutingComponent; public Vector3 Position; }
        public struct ObjId { public ulong Value; }
        public class CarOwnable : Vehicle { }
        public class CarSedan : CarOwnable { }
        public class Taxi : Vehicle { }
        public class HoverTaxi : Vehicle { }
        public class FoodTruck : Vehicle { }
        public class Boat : Vehicle { }
        public class Bicycle : Vehicle { }
        public class SimDesc { public ulong SimDescriptionId; }
        public class Sim { public static Sim ActiveActor; public SimDesc SimDescription; public ObjId ObjectId; public SimRoutingComponent SimRoutingComponent = new SimRoutingComponent(); public Vector3 Position; public bool HasBeenDestroyed; }
        public class Lot { public float X, Z; public float[] Box { get { return new float[] { X - 20, Z - 20, X + 20, Z + 20 }; } } }
        static class LotManager { public static Lot GetLotAtPoint(Vector3 p) { foreach (Lot l in sLots) if (CldDist(p, l) == 0) return l; return null; } }
        class PlAnchor { public Vector3 P; public double ExtraS; public bool Dest; }
        class RtMover
        {
            public Sim S; public Vehicle V; public Vector3 At, End; public bool Read, Routing = true, Hh, Anywhere, HasEnd; public string Blind;
            public RtMover Driver; public int Drivers;
            public List<Vector3> Dests = new List<Vector3>(); public List<RecloudTriggerCore.RoutePath> Paths = new List<RecloudTriggerCore.RoutePath>();
        }
        struct HpSeg { public float Ax, Az, Bx, Bz; public string Who; }
        static readonly List<HpSeg> sHpSegs = new List<HpSeg>();
        static readonly List<Lot> sImp = new List<Lot>();
        static readonly int[] sCounters = new int[8];
        static string sHeld;
        static int[] PatchCounters() { return sCounters; }
        static readonly List<string> sLog = new List<string>();
        static void DiagLine(string s) { sLog.Add(s); }
        static bool MgLogOn() { return Instantiator.kCloudedRecloudRouteLog; }
        static bool ShortcutOn(string name) { return true; }
        static bool sRvQuiet; static int sWsRawEnd, sPfFar;
        static string sRtHeld; static bool RtHeld(string why) { sHeld = sRtHeld = why; return true; }
        static bool sSampleOn = true; static bool RtSampleOn() { return sSampleOn; }
        static string RtSampled(RtMover x, RecloudTriggerCore.RoutePath r, float[] box) { return "longer-than-segments"; }
        static bool RtCrossOn() { return true; }
        static float RtOutM() { return 370f; }
        static bool IsPlayerSim(Sim s) { return true; }
        static void CbImpLot(Lot l) { if (l != null) sImp.Add(l); }
        static float CldDist(Vector3 p, Lot l) { float[] b = l.Box; return CloudedHouseholdCore.BoxDist(p.x, p.z, b[0], b[1], b[2], b[3]); }

        // the first leg ends on A, a middle leg on M, the last on B; Off is on no leg, but nearer than the route is long
        static readonly Lot A = new Lot { X = 100 }, M = new Lot { X = 2000, Z = 500 }, B = new Lot { X = 3000 }, Off = new Lot { X = 1000, Z = -1500 }, Far = new Lot { X = 9000 };
        static readonly Lot[] sLots = { A, M, B, Off, Far };
        static Vector3 P(Lot l) { return new Vector3(l.X, 10, l.Z); }
        static Route Of(float len, params Vector3[][] legs) { Route r = new Route(); r.Len = len; r.Legs.AddRange(legs); return r; }
        static readonly Vector3 kStart = new Vector3(1, 10, 1);
        static Route One() { return Of(100, new Vector3[] { kStart, P(A) }); }
        static Route Two(float len) { return Of(len, new Vector3[] { kStart, P(A) }, new Vector3[] { P(A), P(B) }); }
        static Route Three(float len) { return Of(len, new Vector3[] { kStart, P(A) }, new Vector3[] { P(A), P(M) }, new Vector3[] { P(M), P(B) }); }
        static Route LastEmpty() { return Of(3000, new Vector3[] { kStart, P(A) }, new Vector3[0]); }
        static Route NoLegs() { return Of(0); }
        static Sim On(Route r) { Sim s = new Sim(); s.Position = kStart; s.SimRoutingComponent.R = r; return s; }
        static RtMover Mover(Route r, bool hh) { RtMover x = new RtMover(); x.S = On(r); x.At = kStart; x.Hh = hh; return x; }

        static int sBad, sN;
        static void Is(bool ok, string what) { sN++; if (!ok) { sBad++; Console.WriteLine("FAIL route legs: " + what); } }
        static bool Seg(Lot l) { float[] b = l.Box; foreach (HpSeg g in sHpSegs) if (CloudedHouseholdCore.SegHitsBox(g.Ax, g.Az, g.Bx, g.Bz, b[0], b[1], b[2], b[3], 1f)) return true; return false; }
        static List<Vector3> Anchors(Route r) { Sims3.Gameplay.Queries.All.Clear(); Sims3.Gameplay.Queries.All.Add(On(r)); return RtAnchors(); }
        static List<PlAnchor> Pre(Route r) { Sim s = On(r); List<PlAnchor> l = new List<PlAnchor>(); Preload(s, s.SimRoutingComponent, l); return l; }

        static void Trigger()
        {
            Is(RtRouteTo(Mover(Two(3000), false), B, 0), "RtRouteTo: two legs go to the last leg's lot");
            Is(!RtRouteTo(Mover(Two(3000), false), A, 0), "RtRouteTo: two legs do not end on the first leg's lot");
            Is(RtRouteTo(Mover(One(), false), A, 0), "RtRouteTo: one leg as before");
            List<Vector3> l = Anchors(Two(3000));
            Is(l != null && l.Count == 2 && l[1] == P(B), "RtAnchors: the anchor is the last leg's end");
            Is(Anchors(LastEmpty()) == null, "RtAnchors: a last leg without nodes is unknown");
            Is(Anchors(NoLegs()) == null, "RtAnchors: no leg is unknown");
            // a portal's jump is not in the length: only the leg ends can hold the far lots
            Is(RtCrosses(Mover(Two(110), false), B.Box), "RtCrosses: an NPC's last leg end holds its lot");
            Is(RtCrosses(Mover(Three(110), true), M.Box) && sHeld == "dest-lot", "RtCrosses: a household route's middle leg end holds its lot");
            Is(RtCrosses(Mover(Three(110), true), B.Box), "RtCrosses: a household route's last leg end holds its lot");
            Is(!RtCrosses(Mover(Three(4000), true), Far.Box) && !RtCrosses(Mover(Three(110), true), Off.Box), "RtCrosses: a long household route does not hold every lot");
            Is(RtCrosses(Mover(Three(4000), false), Off.Box), "RtCrosses: the length rule still holds");
            Is(RtCrosses(Mover(LastEmpty(), true), Off.Box), "RtCrosses: a leg that cannot be read holds");
            Is(!RtCrosses(Mover(One(), true), B.Box) && RtCrosses(Mover(One(), true), A.Box), "RtCrosses: one leg as before");
            Is(sLog.Count == 0, "rt-dest: no line with the log off");
            Instantiator.kCloudedRecloudRouteLog = true;
            Instantiator.kCloudedRecloudRouteLog = false;
        }
        // a Sim seated in a vehicle that is not routing, its own route readable: only own car and taxi may drop the hold
        static string Seated(Vehicle v) { RtMover x = Mover(One(), true); v.RoutingComponent = null; x.V = v; RtRead(x); return x.Blind; }
        static void VehicleRows()
        {
            Is(Seated(new CarSedan()) == null && Seated(new Taxi()) == null && Seated(new HoverTaxi()) == null, "vehicle: own car and taxi read the Sim's route");
            Is(Seated(new FoodTruck()) == "blind-vehicle", "vehicle: a food truck keeps the hold");
            Is(Seated(new Boat()) == "blind-vehicle", "vehicle: a boat keeps the hold");
            Is(Seated(new Bicycle()) == "blind-vehicle", "vehicle: a bike keeps the hold");
            Is(Seated(new CarUFO()) == "blind-vehicle", "vehicle: a UFO keeps the hold");
            Is(Seated(new CarMovingVan()) == "blind-vehicle", "vehicle: a moving van keeps the hold");
            // 900 m of route, 100 m of it in the segments, the lot 3000 m off
            Lot away = new Lot { X = 3000, Z = 3000 };
            RtMover h = Mover(Of(900, new Vector3[] { kStart, P(A) }), true);
            sHeld = null; Is(!RtCrosses(h, away.Box), "sampling on: a household Sim's long route counts only near");
            sSampleOn = false; sHeld = null; Is(RtCrosses(h, away.Box), "sampling off: a household Sim's doubt holds every lot"); sSampleOn = true;
        }
        static void DriveOwnRows()
        {
            RtMover x = Mover(One(), false); x.V = new CarpoolWithDriver(); x.V.RoutingComponent = new SimRoutingComponent();
            Is(RtDriveOwn(x, x.V.RoutingComponent, x.V.RoutingComponent.Actions, One()) == null, "drive: a car that routes itself is not checked");
            Is(RtDriveOwn(x, x.S.SimRoutingComponent, x.S.SimRoutingComponent.Actions, One()) != null, "drive: the Sim's own route in a car is checked");
        }
        // docs/416 sec. 9a: a driver on its one drive action and a passenger in the same car
        static RtMover Drives(Vehicle car, Route r, bool hh, FollowRouteAction a)
        {
            car.RoutingComponent = null; RtMover d = Mover(r, hh); d.V = car;
            a.RoutingObject = car; a.RouteToBeFollowed = r; d.S.SimRoutingComponent.Actions.Add(a); return d;
        }
        static RtMover Rides(Vehicle car, bool hh)
        {
            RtMover x = Mover(null, hh); x.V = car; x.Routing = false; x.S.SimRoutingComponent.IsRouting = false; return x;
        }
        // the answer the rider gets after a scan of these movers, "free" when its lot is released
        static string Ride(RtMover rider, Lot lot, params RtMover[] others)
        {
            List<RtMover> l = new List<RtMover>(others); l.Add(rider);
            string first = RideIn(l, rider, lot);
            l.Reverse();
            string second = RideIn(l, rider, lot);
            return first == second ? first : "order: " + first + " / " + second;
        }
        static string RideIn(List<RtMover> l, RtMover rider, Lot lot)
        {
            foreach (RtMover x in l) { x.Read = false; x.Blind = null; x.Driver = null; x.Drivers = 0; x.Dests.Clear(); x.Paths.Clear(); }
            RtPair(l); sHeld = null;
            return RtCrosses(rider, lot.Box) ? sHeld : "free";
        }
        static string DriverAs(Action<RtMover> change, Vehicle car)
        {
            RtMover d = Drives(car, One(), false, new VehicleFollowSubPathRouteAction()); change(d);
            return Ride(Rides(car, false), Far, d);
        }
        static void RiderRows()
        {
            foreach (bool hh in new[] { false, true })
            {
                Vehicle c = new CarSedan(); RtMover d = Drives(c, One(), hh, new VehicleFollowSubPathRouteAction());
                Is(Ride(Rides(c, hh), Far, d) == "free", "rider: released where the driver's route does not go");
                string at = Ride(Rides(c, hh), A, d);
                Is(at.StartsWith("rider ") && at.Length > 6, "rider: held where the driver's route goes");
            }
            Is(DriverAs(d => { }, new Taxi()) == "free" && DriverAs(d => { }, new HoverTaxi()) == "free", "rider: taxis too");
            Vehicle uc = new CarSedan(); RtMover ud = Drives(uc, One(), false, new VehicleFollowSubPathRouteAction()), ur = Rides(uc, false); ur.Anywhere = true;
            Is(Ride(ur, Far, ud) == "blind-vehicle", "rider: unknown scope keeps the hold");
            int counted = 0; foreach (int n in sCounters) counted += n;
            Ride(Rides(uc, false), Far, ud); foreach (int n in sCounters) counted -= n;
            Is(counted == 0, "rider: the driver is not counted again");
            RtMover lr = Rides(uc, false); lr.S.SimDescription = new SimDesc { SimDescriptionId = 7 }; ud.S.SimDescription = new SimDesc { SimDescriptionId = 8 };
            Instantiator.kCloudedRecloudRouteLog = true; sRtLot = 0xAB; sLog.Clear();
            Ride(lr, Far, ud); string free = sLog.Count == 0 ? "" : sLog[sLog.Count - 1]; string held = Ride(lr, A, ud);
            Instantiator.kCloudedRecloudRouteLog = false;
            Is(free == "recloud-auto: rt-rider released sim=" + lr.S.ObjectId.Value + " driver=" + ud.S.ObjectId.Value + " lot=0x00000000000000AB desc=7 driver-desc=8", "rider log: released line");
            Is(held.StartsWith("rider ") && held.EndsWith(" driver=" + ud.S.ObjectId.Value + " driver-desc=8"), "rider log: held names the driver");
            Vehicle car = new CarSedan();
            Is(Ride(Rides(car, false), Far) == "blind-vehicle rider-no-driver", "rider: no driver holds");
            Is(Ride(Rides(car, false), Far, Drives(new CarSedan(), One(), false, new VehicleFollowSubPathRouteAction())) == "blind-vehicle rider-no-driver", "rider: a driver of another car does not count");
            Is(Ride(Rides(car, false), Far, Drives(car, One(), false, new VehicleFollowSubPathRouteAction()), Drives(car, One(), false, new VehicleFollowSubPathRouteAction())) == "blind-vehicle rider-several-drivers", "rider: two drivers hold");
            Is(DriverAs(d => d.S.SimRoutingComponent.Actions.Add(new object()), new CarSedan()) == "blind-vehicle rider-drive-actions", "rider: a second action holds");
            Is(DriverAs(d => d.S.SimRoutingComponent.Actions.Clear(), new CarSedan()) == "blind-vehicle rider-drive-actions", "rider: no action holds");
            Is(DriverAs(d => d.S.SimRoutingComponent.Actions[0] = new object(), new CarSedan()) == "blind-vehicle rider-drive-type", "rider: get-in phase holds");
            Is(DriverAs(d => d.S.SimRoutingComponent.Actions[0] = new SubclassedDrive { RoutingObject = d.V, RouteToBeFollowed = d.S.SimRoutingComponent.R }, new CarSedan()) == "blind-vehicle rider-drive-type", "rider: the exact action type only");
            Is(DriverAs(d => ((FollowRouteAction)d.S.SimRoutingComponent.Actions[0]).RoutingObject = new CarSedan(), new CarSedan()) == "blind-vehicle rider-drive-vehicle", "rider: the action drives another object");
            Is(DriverAs(d => ((FollowRouteAction)d.S.SimRoutingComponent.Actions[0]).RouteToBeFollowed = One(), new CarSedan()) == "blind-vehicle rider-drive-route", "rider: the action follows another route");
            Is(DriverAs(d => d.S.SimRoutingComponent = null, new CarSedan()) == "blind-vehicle rider-no-routing-component", "rider: an unreadable driver holds");
            Is(DriverAs(d => d.S.SimRoutingComponent.R = LastEmpty(), new CarSedan()) != "free", "rider: a driver's unreadable route holds");
            foreach (Vehicle v in new Vehicle[] { new CarUFO(), new CarMovingVan(), new FoodTruck(), new Boat(), new Bicycle() })
                Is(DriverAs(d => { }, v) == "blind-vehicle", "rider: old hold in a " + v.GetType().Name);
            Vehicle routed = new CarSedan(); RtMover drv = Drives(routed, One(), false, new VehicleFollowSubPathRouteAction());
            routed.RoutingComponent = new SimRoutingComponent();
            Is(Ride(Rides(routed, false), Far, drv) == "blind-vehicle", "rider: a car that routes itself keeps its own reading");
        }
        static void BornSite()
        {
            Is(Born(On(Two(3000))) && sImp.Count == 1 && sImp[0] == B, "imposter gate: the last leg's lot is sent");
            sImp.Clear();
            Is(!Born(On(LastEmpty())) && !Born(On(NoLegs())) && !Born(On(null)) && sImp.Count == 0, "imposter gate: unknown end = unknown scope");
            sImp.Clear();
            Is(Born(On(One())) && sImp.Count == 1 && sImp[0] == A, "imposter gate: one leg as before");
        }
        static void PreloadSite()
        {
            List<PlAnchor> l = Pre(Two(3000));
            Is(l.Count == 1 && l[0].Dest && l[0].P == P(B), "preload: the ring is at the last leg's end");
            Is(l.Count == 1 && l[0].ExtraS == (P(B) - kStart).Length() / PreloadCore.kWalkMps, "preload: the extra time is to the last leg's end");
            Is(Pre(LastEmpty()).Count == 0 && Pre(NoLegs()).Count == 0 && Pre(null).Count == 0, "preload: unknown end = no second anchor");
            Is(Pre(One()).Count == 1 && Pre(One())[0].P == P(A), "preload: one leg as before");
        }
        static void Stamp()
        {
            Is(RcGenSim(On(Two(3000)), B, null) == RecloudTriggerCore.kEndNear, "stamp: near the last leg's end");
            Is(RcGenSim(On(Two(3000)), A, null) == RecloudTriggerCore.kEndFar, "stamp: the first leg's end is not the route's");
            Is(RcGenSim(On(LastEmpty()), A, null) == RecloudTriggerCore.kEndUnknown && RcGenSim(On(NoLegs()), A, null) == RecloudTriggerCore.kEndUnknown && RcGenSim(On(null), A, null) == RecloudTriggerCore.kEndUnknown, "stamp: unknown end");
            Is(RcGenSim(On(One()), A, null) == RecloudTriggerCore.kEndNear, "stamp: one leg as before");
        }
        static void Household()
        {
            Is(HpAddRoute(Three(4000), "x") && Seg(A) && Seg(M) && Seg(B), "household route: the lot of every leg end");
            Is(!Seg(Off), "household route: a lot on no leg is not loaded");
            sHpSegs.Clear();
            Is(!HpAddRoute(LastEmpty(), "x"), "household route: a leg that cannot be read = blind");
            sHpSegs.Clear();
            Is(HpAddRoute(One(), "x") && sHpSegs.Count == 1, "household route: one leg as before");
        }
        static int Main(string[] a)
        {
            switch (a[0]) { case "trigger": Trigger(); VehicleRows(); RiderRows(); DriveOwnRows(); break; case "born": BornSite(); break; case "preload": PreloadSite(); break; case "stamp": Stamp(); break; case "household": Household(); break; default: sBad++; break; }
            Console.WriteLine("route legs " + a[0] + ": " + (sN - sBad) + "/" + sN + " passed");
            return sBad == 0 ? 0 : 1;
        }
    }
}
