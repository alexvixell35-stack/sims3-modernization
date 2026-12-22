using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // streetparkseed and streetparkfull (tuning kStreetParkSeed / kStreetParkFull, both ON by default: the user's 12-22
    // decision for car / taxi fixes and logic improvements; docs/2741). EA bugs and one logic improvement, street parking.
    //
    // [verified, decompiled StreetParking]
    // (1) Seed: the constructor builds ten spots and gives each one, as holder, the first Car found within 8 m. No
    //     disposed listener is added for that car and FreeParkingSpotForCar only runs for cars that asked for a spot, so
    //     the holder is never cleared: not when the car drives away, not when it is destroyed. Any Car counts (a household
    //     car in a driveway near the road, a parked NPC car, a taxi passing by) and Lot builds the object again at every
    //     load. The lot loses those spots for the session.
    // (2) Pair: for a car that fills two spots (limo, school bus, fire engine) the search only tests the FIRST spot of a
    //     pair and then writes the car into both: the second spot's holder is overwritten and two cars stand in each other.
    // (3) Full: with no spot free the method answers spot 0 with NO reservation and returns true. Every carpool, school
    //     bus, service car and truck sent to a full lot is told to stand on spot 0.
    //
    // streetparkseed (fix for 1), before EA's search: a spot is cleared when its holder object no longer exists, or when
    // the holder was seeded (no entry in mObjectIdToEventListenerDictionary: it never asked) and is destroyed, out of the
    // world, farther than EA's own 8 m seed radius from the spot, or is the very car that is asking now. A car that was
    // GRANTED a spot is never touched: it may still be driving there. No spot is taken from a car that is really there.
    // streetparkfull (2 and 3): pair starts whose second spot is held are hidden from EA's search for the one call, so
    // EA picks a pair that is really free. When this parking has no free run at all, the nearest other lot with valid
    // street parking is asked (LotManager.GetNearestLot(pos, ignore, requireStreetParking: true), the fallback EA itself
    // uses in CarNpcManager.InitCarForLotRoute) and EA's own grant runs there, within kSksLendRange. The lent spot is
    // freed when the caller frees on its own lot (FreeParkingSpotForCar hook), when the car asks again anywhere, and by
    // EA's disposed listener on the lending lot. Only when no lot nearby has room, EA's spot 0 stays.
    // The spot pick itself is EA's in every case; no tuning value is read or changed; no Sim is moved.
    // Rides ParkingSpotHook (UnseenThrottle.cs), outside streetparkinglisten's listener handling.
    //
    // Counters: [29910] stale holders cleared; [29911] stale holders seen, streetparkseed off (would; a spot counts again
    // at every ask); [29912] errors; [29913] full asks granted on the nearest other lot; [29914] full asks with
    // streetparkfull off (would: EA's unreserved spot 0, or a pair over a held spot); [29915] full asks left to EA's spot 0
    // (no other lot in range has room); [29916] pair starts hidden (second spot held); [29917] lent spots freed.
    // Check: StreetParkSeedChecks.cs.
    public static partial class Fixes
    {
        const int kSksCleared = 29910, kSksSeedWould = 29911, kSksErrors = 29912, kSksLent = 29913, kSksFullWould = 29914, kSksSpot0 = 29915, kSksPairs = 29916, kSksLentFreed = 29917;
        internal const float kSksSeedRadius2 = 64f;   // EA's seed query radius (8 m), squared
        internal const float kSksLendRange2 = 6400f;  // ours, not EA tuning: a lending lot's first spot at most 80 m away
        static readonly FieldInfo sSksSpots = typeof(StreetParking).GetField("mParkingSpots", kInstAll);
        static readonly FieldInfo sSksDict = typeof(StreetParking).GetField("mObjectIdToEventListenerDictionary", kInstAll);
        static readonly Type sSksSpotType = typeof(StreetParking).GetNestedType("ParkingSpot", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sSksSpotPos = sSksSpotType == null ? null : sSksSpotType.GetField("Position", kInstAll);
        static readonly FieldInfo sSksSpotCar = sSksSpotType == null ? null : sSksSpotType.GetField("ParkedCarId", kInstAll);
        static readonly ObjectGuid sSksMask = new ObjectGuid(0xFFFFFFFFFFFFFFF1UL);  // stands in a hidden pair start for one call
        static readonly Dictionary<ulong, StreetParking> sSksLentTo = new Dictionary<ulong, StreetParking>();  // car -> the other lot's parking that holds its spot
        static bool sSksLending, sSksReady;

        static void ApplyStreetParkSeed()
        {
            if (sSksSpots == null || sSksDict == null || sSksSpotPos == null || sSksSpotCar == null) { AppliedLog().Add("streetparkseed: StreetParking spot fields not found"); return; }
            sSksReady = true;
            Patch(typeof(StreetParking), "FreeParkingSpotForCar", new Type[] { typeof(Car) }, typeof(SksFreeHook), "FreeHook", "FreeOrig");
            World.OnWorldLoadFinishedEventHandler += delegate { sSksLentTo.Clear(); };
        }

        // ---- pure rules (also used by the check) ----

        // A holder is stale when its object is gone, or when it never asked (seeded) and is not standing on the spot.
        internal static bool SksStale(bool exists, bool granted, bool isAsker, bool inWorld, float dist2)
        {
            if (!exists) return true;
            if (granted) return false;
            return isAsker || !inWorld || dist2 > kSksSeedRadius2;
        }

        // First start of a run of n free spots as EA aligns them (i % n == 0), -1 when there is none.
        internal static int SksFreeRun(bool[] held, int n)
        {
            if (held == null || n < 1) return -1;
            for (int i = 0; i + n <= held.Length; i += n)
            {
                bool free = true;
                for (int k = 0; k < n && free; k++) if (held[i + k]) free = false;
                if (free) return i;
            }
            return -1;
        }

        // A pair start EA's search would take although a later spot of the run is held (EA tests the first spot only).
        internal static bool SksBadStart(bool[] held, int n, int i)
        {
            if (held == null || n < 2 || i % n != 0 || i + n > held.Length || held[i]) return false;
            for (int k = 1; k < n; k++) if (held[i + k]) return true;
            return false;
        }

        // ---- spot access ----

        static Array SksSpotArray(object parking) { return parking == null ? null : sSksSpots.GetValue(parking) as Array; }
        static ObjectGuid SksHolder(object spot) { return (ObjectGuid)sSksSpotCar.GetValue(spot); }
        static Vector3 SksPos(object spot) { return (Vector3)sSksSpotPos.GetValue(spot); }

        static bool[] SksHeld(Array spots)
        {
            bool[] held = new bool[spots.Length];
            for (int i = 0; i < held.Length; i++) held[i] = SksHolder(spots.GetValue(i)) != ObjectGuid.InvalidObjectGuid;
            return held;
        }

        // streetparkseed: stale holders of this parking cleared (switch on) or counted (off). Returns how many were stale.
        static int SksSweep(object parking, Array spots, Car asker, int[] c)
        {
            Dictionary<ObjectGuid, EventListener> d = sSksDict.GetValue(parking) as Dictionary<ObjectGuid, EventListener>;
            bool on = ShortcutOn("streetparkseed");
            int stale = 0;
            for (int i = 0; i < spots.Length; i++)
            {
                object spot = spots.GetValue(i);
                ObjectGuid id = SksHolder(spot);
                if (id == ObjectGuid.InvalidObjectGuid || id == sSksMask) continue;
                GameObject o = GameObject.GetObject(id);
                bool exists = o != null, granted = d != null && d.ContainsKey(id);
                bool live = exists && !o.HasBeenDestroyed && o.InWorld;
                float dist2 = live ? (o.Position - SksPos(spot)).LengthSqr() : float.MaxValue;
                if (!SksStale(exists, granted, asker != null && id == asker.ObjectId, live, dist2)) continue;
                stale++;
                if (!on) { c[kSksSeedWould]++; continue; }
                sSksSpotCar.SetValue(spot, ObjectGuid.InvalidObjectGuid);
                c[kSksCleared]++;
                EventListener l;
                if (!exists && d != null && d.TryGetValue(id, out l))
                {
                    bool more = false;  // the listener goes with the car's last spot here
                    for (int k = 0; k < spots.Length && !more; k++) if (SksHolder(spots.GetValue(k)) == id) more = true;
                    if (!more) { EventTracker.RemoveListener(l); d.Remove(id); }
                }
            }
            return stale;
        }

        // ParkingSpotHook, before everything else. 0 = go on with EA's search; 1 = as 0, pair starts are hidden: call
        // SksAfter when the search is over; 2 = granted on another lot, mat is set: answer true.
        internal static int SksBefore(object parking, Car car, ref Matrix44 mat)
        {
            if (!sSksReady || car == null) return 0;
            int[] c = PatchCounters();
            try
            {
                Array spots = SksSpotArray(parking);
                if (spots == null || spots.Length == 0) return 0;
                ulong carId = car.ObjectId.Value;
                StreetParking lentAt;
                if (!sSksLending && sSksLentTo.Count > 0 && sSksLentTo.TryGetValue(carId, out lentAt))
                {
                    sSksLentTo.Remove(carId);  // the car asks again: its spot on the lending lot goes back first
                    if ((object)lentAt != parking) { lentAt.FreeParkingSpotForCar(car); c[kSksLentFreed]++; }
                }
                SksSweep(parking, spots, car, c);
                int n = (int)car.NumParkingSpotsOccupied;
                bool[] held = SksHeld(spots);
                bool full = SksFreeRun(held, n) < 0, anyBad = false;
                for (int i = 0; i < held.Length && !anyBad; i += Math.Max(1, n)) anyBad = SksBadStart(held, n, i);
                if (!full && !anyBad) return 0;
                if (!ShortcutOn("streetparkfull")) { c[kSksFullWould]++; return 0; }
                if (full)
                {
                    if (!sSksLending && SksLend(parking, spots, car, n, ref mat, c)) return 2;
                    if (!sSksLending) c[kSksSpot0]++;
                    return 0;
                }
                for (int i = 0; i < held.Length; i += n)
                    if (SksBadStart(held, n, i)) { sSksSpotCar.SetValue(spots.GetValue(i), sSksMask); c[kSksPairs]++; }
                return 1;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSksErrors]++; return 0; }
        }

        // After EA's search of a call SksBefore answered 1 for: the hidden pair starts are free again.
        internal static void SksAfter(object parking)
        {
            try
            {
                Array spots = SksSpotArray(parking);
                if (spots == null) return;
                for (int i = 0; i < spots.Length; i++)
                {
                    object spot = spots.GetValue(i);
                    if (SksHolder(spot) == sSksMask) sSksSpotCar.SetValue(spot, ObjectGuid.InvalidObjectGuid);
                }
            }
            catch (Exception) { PatchCounters()[kSksErrors]++; }
        }

        // streetparkfull: this parking has no free run for the car. EA's own grant on the nearest other lot that has one.
        static bool SksLend(object parking, Array spots, Car car, int n, ref Matrix44 mat, int[] c)
        {
            Vector3 at = SksPos(spots.GetValue(0));
            List<Lot> ignore = new List<Lot>();
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && (object)l.StreetParking == parking) ignore.Add(l);
            for (int tries = 0; tries < 3; tries++)
            {
                Lot near = LotManager.GetNearestLot(at, ignore, true);
                if (near == null) return false;
                ignore.Add(near);
                StreetParking np = near.StreetParking;
                Array ns = SksSpotArray(np);
                if (ns == null || ns.Length == 0 || (object)np == parking) continue;
                if ((SksPos(ns.GetValue(0)) - at).LengthSqr() > kSksLendRange2) return false;  // lots come nearest first
                SksSweep(np, ns, car, c);
                if (SksFreeRun(SksHeld(ns), n) < 0) continue;
                bool ok;
                Matrix44 m = mat;
                sSksLending = true;
                try { ok = np.GetParkingSpotForCar(car, ref m); }  // EA's grant, through the same hook (pair starts hidden there too)
                finally { sSksLending = false; }
                if (!ok) continue;
                bool holds = false;
                for (int i = 0; i < ns.Length && !holds; i++) if (SksHolder(ns.GetValue(i)) == car.ObjectId) holds = true;
                if (!holds) continue;  // EA's unreserved answer after all: not a grant
                mat = m;
                sSksLentTo[car.ObjectId.Value] = np;
                c[kSksLent]++;
                return true;
            }
            return false;
        }

        public class SksFreeHook
        {
            public void FreeHook(Car car)
            {
                FreeOrig(car);
                if (sSksLentTo.Count == 0 || car == null || sSksLending) return;
                try
                {
                    StreetParking lentAt;
                    ulong id = car.ObjectId.Value;
                    if (!sSksLentTo.TryGetValue(id, out lentAt)) return;
                    sSksLentTo.Remove(id);
                    if ((object)lentAt != (object)this) lentAt.FreeParkingSpotForCar(car);
                    PatchCounters()[kSksLentFreed]++;
                }
                catch (Exception) { PatchCounters()[kSksErrors]++; }
            }
            public void FreeOrig(Car car) { } // receives StreetParking.FreeParkingSpotForCar's original header
        }
    }
}
