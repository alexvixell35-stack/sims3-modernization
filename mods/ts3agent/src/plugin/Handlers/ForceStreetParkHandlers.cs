using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // streetpark_force (repros streetparkseed-force / streetparkfull-force, docs/2741). Both ops work on a StreetParking
    // object of their own, built by EA's real constructor at a lot's street entrance; the lot's own parking object is
    // never changed by the step itself. Test cars are catalogue cars ("CarUsed1"), destroyed at the end of the call.
    //   {op: "seed"}  a test car is put on the road at the lot's first street spot, EA's constructor runs (it seeds every
    //                 spot within 8 m with that car, no listener), the car is taken out of the world (it "drove away"),
    //                 then a second test car asks EA's GetParkingSpotForCar once. Read: spots still held by the first car.
    //                 BROKEN = some still held and would (29911) is up; FIXED = none held and fixed (29910) is up.
    //   {op: "full"}  one test car is granted all ten spots by EA's own method (ten asks), then a second car asks.
    //                 BROKEN = EA answers true with spot 0 and the car holds no spot anywhere, would (29914) up;
    //                 FIXED = the car holds a spot on a lot's real parking (EA's nearest lot), fixed (29913) up, and that spot is free
    //                 again after FreeParkingSpotForCar on the full parking (29917 up).
    //   Line "streetparkseed force ..." / "streetparkfull force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        const int kPskCleared = 29910, kPskSeedWould = 29911, kPskErr = 29912, kPskLent = 29913, kPskFullWould = 29914, kPskLentFreed = 29917;
        const BindingFlags kPskAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void RegisterForceStreetPark() { Dispatcher.Register("streetpark_force", ForceStreetPark); }

        static Array PskSpots(StreetParking p)
        {
            FieldInfo f = typeof(StreetParking).GetField("mParkingSpots", kPskAny);
            return p == null || f == null ? null : f.GetValue(p) as Array;
        }

        static int PskHeldBy(Array spots, ObjectGuid id)
        {
            if (spots == null) return 0;
            int n = 0;
            foreach (object s in spots) if ((ObjectGuid)s.GetType().GetField("ParkedCarId", kPskAny).GetValue(s) == id) n++;
            return n;
        }

        static Vector3 PskPos(Array spots, int i)
        {
            object s = spots.GetValue(i);
            return (Vector3)s.GetType().GetField("Position", kPskAny).GetValue(s);
        }

        // Spots the car holds on the street parking of any lot (the lending lot is whichever EA's GetNearestLot names).
        static int PskHeldAnywhere(ObjectGuid id)
        {
            int n = 0;
            List<StreetParking> seen = new List<StreetParking>();
            foreach (Lot l in LotManager.AllLots)
            {
                StreetParking p = l == null || l.IsWorldLot ? null : l.StreetParking;
                if (p == null || seen.Contains(p)) continue;
                seen.Add(p);
                n += PskHeldBy(PskSpots(p), id);
            }
            return n;
        }

        static Car PskCar()
        {
            Car c = GlobalFunctions.CreateObjectOutOfWorld("CarUsed1", ProductVersion.BaseGame) as Car;
            if (c == null) throw new McpException("streetpark_force: no CarUsed1 in the catalogue");
            if (c.NumParkingSpotsOccupied != 1) { c.Destroy(); throw new McpException("streetpark_force: CarUsed1 is not a one-spot car"); }
            return c;
        }

        // The game's object query, with the test car as the only car near a point (op seed, for the length of one constructor call).
        class PskOneCar : IQueries
        {
            readonly IQueries mReal;
            readonly Car mCar;
            internal PskOneCar(IQueries real, Car car) { mReal = real; mCar = car; }
            public uint CountObjects(Type type) { return mReal.CountObjects(type); }
            public uint CountObjects(Type type, ulong lotId, int roomId) { return mReal.CountObjects(type, lotId, roomId); }
            public uint CountObjects(Type type, Vector3 center, float radius) { return mReal.CountObjects(type, center, radius); }
            public uint CountGlobalObjects(Type type) { return mReal.CountGlobalObjects(type); }
            public Array GetObjects(Type type) { return mReal.GetObjects(type); }
            public Array GetObjects(Type type, ulong lotId, int roomId) { return mReal.GetObjects(type, lotId, roomId); }
            public Array GetObjects(Type type, Vector3 center, float radius)
            {
                if (type != typeof(Car)) return mReal.GetObjects(type, center, radius);
                return (mCar.Position - center).LengthSqr() <= radius * radius ? new Car[] { mCar } : new Car[0];
            }
            public Array GetGlobalObjects(Type type) { return mReal.GetGlobalObjects(type); }
            public Array GetSimsIntersectingFootprint(Type type, ObjectGuid objId, uint footprintNameHash, float simRadius) { return mReal.GetSimsIntersectingFootprint(type, objId, footprintNameHash, simRadius); }
            public Array GetObjectsIntersectingObject(Type type, ObjectGuid objId) { return mReal.GetObjectsIntersectingObject(type, objId); }
        }

        static object ForceStreetPark(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            if (op != "seed" && op != "full") throw new McpException("streetpark_force: op seed|full");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPskLentFreed) throw new McpException("streetpark_force: ts3fixes counters too short (this ts3fixes build has no streetparkseed)");
            Lot home = Sims3.Gameplay.CAS.Household.ActiveHousehold == null ? null : Sims3.Gameplay.CAS.Household.ActiveHousehold.LotHome, lot = null;
            Array own = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || l == home || l == LotManager.ActiveLot || l.IsHouseboatLot() || !l.HasValidStreetParking()) continue;
                Array s = PskSpots(l.StreetParking);
                if (s == null || s.Length != 10) continue;
                int free = 0;
                foreach (object o in s) if ((ObjectGuid)o.GetType().GetField("ParkedCarId", kPskAny).GetValue(o) == ObjectGuid.InvalidObjectGuid) free++;
                if (free < 4) continue;  // the full op lends from this lot's own parking: it needs room
                lot = l; own = s;
                break;
            }
            if (lot == null) throw new McpException("streetpark_force: no lot with ten street spots (4 free) besides the active and home lots");
            Vector3 origin;
            if (!World.GetLotMainEntranceLocation(lot.LotId, out origin)) { Vector3[] e = lot.LotEntryPnts; origin = e.Length == 0 ? lot.Position : e[0]; }  // as Lot.UpdateStreetParking
            int cleared0 = c[kPskCleared], seedWould0 = c[kPskSeedWould], err0 = c[kPskErr], lent0 = c[kPskLent], fullWould0 = c[kPskFullWould], freed0 = c[kPskLentFreed];
            Car first = null, second = null;
            StreetParking sp = null;
            Dictionary<string, object> res = Util.Obj();
            try
            {
                first = PskCar(); second = PskCar();
                Matrix44 mat = default(Matrix44);
                if (op == "seed")
                {
                    Vector3 at = PskPos(own, 0);
                    first.SetPosition(at);
                    first.AddToWorld();
                    // EA's constructor seeds every spot within 8 m of a Car. SIMULATED: the game's query does not list a car placed in this same
                    // command (r43-ip22 and two runs before: 0 spots seeded), so for this one call it answers for cars with the test car.
                    FieldInfo qf = typeof(Sims3.SimIFace.Queries).GetField("Instance", kPskAny);
                    IQueries real = qf == null ? null : qf.GetValue(null) as IQueries;
                    if (real == null) throw new McpException("streetpark_force: Queries.Instance not found");
                    qf.SetValue(null, new PskOneCar(real, first));
                    try { sp = new StreetParking(origin); }
                    finally { qf.SetValue(null, real); }
                    Array spots = PskSpots(sp);
                    int seeded = PskHeldBy(spots, first.ObjectId);
                    if (spots == null || seeded == 0) throw new McpException("streetpark_force: EA's constructor seeded no spot with the test car (spots " + (spots == null ? "none" : spots.Length.ToString()) + "): the case cannot be shown at " + lot.Name);
                    first.RemoveFromWorld();  // the seeded car is gone from the street
                    bool granted = sp.GetParkingSpotForCar(second, ref mat);
                    int still = PskHeldBy(spots, first.ObjectId);
                    int fixd = c[kPskCleared] - cleared0, would = c[kPskSeedWould] - seedWould0, err = c[kPskErr] - err0;
                    bool? on = ModOn("streetparkseed");
                    string verdict = err > 0 ? "NOBUG" : on == true ? (still == 0 && fixd > 0 ? "FIXED" : "NOBUG") : (still > 0 && would > 0 && fixd == 0 ? "BROKEN" : "NOBUG");
                    res["line"] = "streetparkseed force (switch " + (on == true ? "on" : "off") + "): lot " + lot.Name + ", spots seeded by the test car " + seeded + ", car taken out of the world, next ask granted " + granted
                        + ", spots still held by it " + still + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
                    res["would_" + kPskSeedWould] = would; res["fixed_" + kPskCleared] = fixd; res["errors_" + kPskErr] = err;
                }
                else
                {
                    sp = new StreetParking(origin);
                    Array spots = PskSpots(sp);
                    if (spots == null || spots.Length != 10) throw new McpException("streetpark_force: EA's constructor found no road spots at " + lot.Name);
                    foreach (object s in spots) s.GetType().GetField("ParkedCarId", kPskAny).SetValue(s, ObjectGuid.InvalidObjectGuid);  // seeds of real cars nearby are not this test
                    for (int i = 0; i < 10; i++) sp.GetParkingSpotForCar(first, ref mat);  // EA grants the next free spot at every ask
                    int filled = PskHeldBy(spots, first.ObjectId);
                    if (filled != 10) throw new McpException("streetpark_force: ten asks filled " + filled + " of 10 spots");
                    lent0 = c[kPskLent]; fullWould0 = c[kPskFullWould]; freed0 = c[kPskLentFreed];
                    Matrix44 m2 = default(Matrix44);
                    bool answer = sp.GetParkingSpotForCar(second, ref m2);
                    Vector3 spot0 = PskPos(spots, 0);
                    bool atSpot0 = (m2.pos.V3 - spot0).LengthSqr() < 0.01f;
                    int onFull = PskHeldBy(spots, second.ObjectId), onLot = PskHeldAnywhere(second.ObjectId);
                    sp.FreeParkingSpotForCar(second);  // what every EA caller does on the lot it asked
                    int onLotAfter = PskHeldAnywhere(second.ObjectId);
                    int fixd = c[kPskLent] - lent0, would = c[kPskFullWould] - fullWould0, err = c[kPskErr] - err0, freed = c[kPskLentFreed] - freed0;
                    bool? on = ModOn("streetparkfull");
                    string verdict = err > 0 || !answer || onLotAfter > 0 ? "NOBUG"
                        : on == true ? (onLot > 0 && fixd > 0 && freed > 0 ? "FIXED" : "NOBUG")
                        : (atSpot0 && onFull == 0 && onLot == 0 && would > 0 && fixd == 0 ? "BROKEN" : "NOBUG");
                    res["line"] = "streetparkfull force (switch " + (on == true ? "on" : "off") + "): lot " + lot.Name + ", all 10 spots granted to one test car, next ask answered " + answer + (atSpot0 ? " at spot 0's place" : " at another place")
                        + ", spots it holds on the full parking " + onFull + ", on another lot's parking " + onLot + ", after the free " + onLotAfter + "; would " + would + ", fixed " + fixd + ", lent freed " + freed + ", errors " + err + "; verdict: " + verdict;
                    res["would_" + kPskFullWould] = would; res["fixed_" + kPskLent] = fixd; res["errors_" + kPskErr] = err;
                }
            }
            finally
            {
                if (sp != null) { try { sp.FreeParkingSpotForCar(first); sp.FreeParkingSpotForCar(second); } catch (Exception) { } }
                if (second != null && PskHeldAnywhere(second.ObjectId) > 0)
                    foreach (Lot l in LotManager.AllLots) { try { if (l != null && !l.IsWorldLot && l.StreetParking != null) l.StreetParking.FreeParkingSpotForCar(second); } catch (Exception) { } }
                if (first != null && !first.HasBeenDestroyed) first.Destroy();
                if (second != null && !second.HasBeenDestroyed) second.Destroy();
            }
            return res;
        }
    }
}
