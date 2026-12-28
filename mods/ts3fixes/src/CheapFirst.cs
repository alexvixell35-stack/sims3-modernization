using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Door;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12581, all on. Three places that do heavy work before (or instead of) a cheap question [verified, decompiled]:
    //   doorpublicfirst  SimDescription.Instantiate(Lot, ResourceKey) places a resident at its own apartment door. For each side of the door the selected Sim
    //                    plans a full route (IsPointInLotSafelyRoutable), and only then EA asks if that side is public; the inner side never is. The public
    //                    question comes first, and a door spot that was reachable is remembered for 6 Sim hours.
    //                    A resident without a door of its own (99 of 101 in Bridgeport) gets a spot at an elevator: one plan for every elevator of the
    //                    building, for every resident again. A reachable one is remembered for 6 Sim hours, one that was not for 1.
    //   traitpairkeep    TraitManager.DoTraitsConflict makes two new Trait objects for every pair it compares; one copy per trait is kept instead.
    //   islandonce       UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker counts objects on every lot of the town; a town without any marker (counted
    //                    once per Sim hour) answers no at once.
    // Counters: doorpublicfirst [120681] would (off) / [120682] inner sides skipped / [120683] errors / [120684] spots remembered / [120685] plans run;
    // traitpairkeep [120686] would / [120687] fixed / [120688] errors / [120689] copies kept; islandonce [120690] would / [120691] fixed / [120692] errors /
    // [120693] town counts; [120694] elevator spots remembered as reachable / [120695] as not / [120696] elevator plans run; 120697-120700 spare.
    public static partial class Fixes
    {
        const int kCfSlot = 120681;
        const long kCfKeepHours = 6, kCfTicksPerHour = 2250; // SimClock.kSimulatorTicksPerSimHour (private)

        sealed class CfPlace { public SimDescription Who; public Lot Test; public List<Vector3> Door, Lift; }
        sealed class CfSpot { public Vector3 Pos; public long Until; public bool Yes, Lift; }
        static readonly Dictionary<ulong, CfPlace> sCfPlace = new Dictionary<ulong, CfPlace>();       // by task: Instantiate yields
        static readonly Dictionary<ulong, List<CfSpot>> sCfSpots = new Dictionary<ulong, List<CfSpot>>(); // by lot
        static readonly Dictionary<ulong, Trait> sCfTraits = new Dictionary<ulong, Trait>();
        static readonly int kSwCfPair = SwSlot("traitpairkeep"), kSwCfIsle = SwSlot("islandonce");
        static long sCfMarkerHour = long.MinValue;
        static int sCfMarkers;
        static bool sCfAsEa; // the check asks without the shortcut

        static void ApplyCheapFirst()
        {
            Patch(typeof(TraitManager), "DoTraitsConflict", new Type[] { typeof(TraitNames), typeof(TraitNames) }, typeof(CfTraitHook), "PairHook", "PairOrig");
            Patch(typeof(UnchartedIslandMarker), "DoesLotHaveUnchartedIslandMarker", new Type[] { typeof(Lot) }, typeof(CfIslandHook), "MarkerHook", "MarkerOrig");
            World.OnWorldLoadStartedEventHandler += CfForget;
            World.OnWorldQuitEventHandler += CfForget;
        }
        static void CfForget(object sender, EventArgs e) { sCfPlace.Clear(); sCfSpots.Clear(); sCfTraits.Clear(); sCfMarkerHour = long.MinValue; }

        // ---- doorpublicfirst: called from ResidentSpawnSlot.cs (RsTestLot, RsLeave) and FewerPlans.cs (RoutableHook)
        static Lot CfPlaceStart(SimDescription d, Lot test)
        {
            try
            {
                if (d != null && d.VirtualLotHome != null) { CfPlace p = new CfPlace(); p.Who = d; p.Test = test; sCfPlace[Simulator.CurrentTask.Value] = p; }
            }
            catch (Exception) { PatchCounters()[kCfSlot + 2]++; }
            return test;
        }
        static void CfPlaceEnd(ulong task) { if (sCfPlace.Count > 0) sCfPlace.Remove(task); }

        // 0 = ask EA, 1 = not public: no, 2 = reachable not long ago: yes, 3 = a door's public side: ask EA and remember a yes
        static int CfDoor(Sim sim, Lot lot, Vector3 pos)
        {
            CfPlace p;
            if (sCfAsEa || sCfPlace.Count == 0 || lot == null || !sCfPlace.TryGetValue(Simulator.CurrentTask.Value, out p)) return 0;
            try
            {
                if (p.Test == null || sim != PlumbBob.SelectedActor || lot != p.Who.VirtualLotHome) return 0;
                if (p.Door == null) p.Door = CfDoorSpots(lot, p.Who);
                bool door = false;
                foreach (Vector3 v in p.Door) if (CfSame(v, pos)) { door = true; break; }
                if (!door) return CfLift(p, lot, pos);
                bool on = ShortcutOn("doorpublicfirst");
                LotLocation at = LotLocation.Invalid;
                World.GetLotLocation(pos, ref at);
                if (!p.Test.LotLocationIsPublicResidential(at)) { PatchCounters()[kCfSlot + (on ? 1 : 0)]++; return on ? 1 : 0; }
                if (!on) return 0;
                if (!GameStates.IsLiveState) { sCfSpots.Clear(); return 0; }
                List<CfSpot> l;
                if (sCfSpots.TryGetValue(lot.LotId, out l))
                    for (int i = l.Count - 1; i >= 0; i--)
                    {
                        if (l[i].Lift || !CfSame(l[i].Pos, pos)) continue;
                        long left = l[i].Until - SimClock.CurrentTicks;
                        if (left > 0 && left <= kCfKeepHours * kCfTicksPerHour) { PatchCounters()[kCfSlot + 3]++; return 2; }
                        l.RemoveAt(i);
                    }
                PatchCounters()[kCfSlot + 4]++;
                return 3;
            }
            catch (Exception) { PatchCounters()[kCfSlot + 2]++; return 0; }
        }
        // an elevator spot: EA's FindGoodLocation picks the free tile nearest to the elevator, so the same elevator may give a neighbour tile next time
        static int CfLift(CfPlace p, Lot lot, Vector3 pos)
        {
            if (p.Lift == null)
            {
                p.Lift = new List<Vector3>();
                foreach (ElevatorDoors e in lot.GetObjects<ElevatorDoors>()) p.Lift.Add(e.GetPositionOfSlot(Slot.RoutingSlot_0));
            }
            bool lift = false;
            foreach (Vector3 v in p.Lift) if (CfNear(v, pos, 6f)) { lift = true; break; }
            if (!lift) return 0;
            int[] c = PatchCounters();
            if (!ShortcutOn("doorpublicfirst")) { c[kCfSlot]++; return 0; }
            if (!GameStates.IsLiveState) { sCfSpots.Clear(); return 0; }
            List<CfSpot> l;
            if (sCfSpots.TryGetValue(lot.LotId, out l))
                for (int i = l.Count - 1; i >= 0; i--)
                {
                    if (!l[i].Lift || !CfNear(l[i].Pos, pos, 1f)) continue;
                    long left = l[i].Until - SimClock.CurrentTicks;
                    if (left > 0 && left <= kCfKeepHours * kCfTicksPerHour) { c[kCfSlot + (l[i].Yes ? 13 : 14)]++; return l[i].Yes ? 2 : 1; }
                    l.RemoveAt(i);
                }
            c[kCfSlot + 15]++;
            return 4;
        }
        static bool CfNear(Vector3 a, Vector3 b, float m)
        {
            float x = a.x - b.x, y = a.y - b.y, z = a.z - b.z;
            return y < 1f && y > -1f && x * x + z * z <= m * m;
        }
        static void CfDoorKeep(Lot lot, Vector3 pos, bool yes, bool lift)
        {
            List<CfSpot> l;
            if (!sCfSpots.TryGetValue(lot.LotId, out l)) sCfSpots[lot.LotId] = l = new List<CfSpot>();
            CfSpot s = new CfSpot();
            s.Pos = pos;
            s.Yes = yes;
            s.Lift = lift;
            s.Until = SimClock.CurrentTicks + (yes ? kCfKeepHours : 1) * kCfTicksPerHour;
            l.Add(s);
        }
        static bool CfSame(Vector3 a, Vector3 b) { return a.x == b.x && a.y == b.y && a.z == b.z; }

        static List<Vector3> CfDoorSpots(Lot home, SimDescription d)
        {
            List<Vector3> r = new List<Vector3>();
            Door door = home.GetAssociatedNPCDoor(d);
            if (door == null) return r;
            uint lanes = door.PortalComponent.GetNumLanes();
            for (uint n = 0u; n < lanes; n++)
                foreach (Slot s in door.PortalComponent.GetSlotsForLaneIndex(n))
                    if (!home.IsRoomHidden(door.GetRoomIdOfSlot(s))) r.Add(door.GetPositionOfSlot(s));
            return r;
        }

        // ---- traitpairkeep
        static Trait CfTrait(TraitNames t)
        {
            Trait r;
            if (sCfTraits.TryGetValue((ulong)t, out r)) return r;
            r = TraitManager.GetTraitFromDictionary(t); // a copy shares its data with the game's own one, so later changes are seen
            if (r != null) { sCfTraits[(ulong)t] = r; PatchCounters()[kCfSlot + 8]++; }
            return r;
        }
        static bool CfConflict(TraitNames t1, TraitNames t2)
        {
            Trait a = CfTrait(t1), b = CfTrait(t2);
            int[] x = a == null || b == null ? null : a.AdditionalSetNumbers, y = x == null ? null : b.AdditionalSetNumbers;
            if (y == null) return false;
            foreach (int i in x) foreach (int j in y) if (i == j) return true;
            return false;
        }
        public static class CfTraitHook
        {
            public static bool PairHook(TraitNames t1, TraitNames t2)
            {
                if (!OnSimThread()) return PairOrig(t1, t2);
                if (!SwOn(kSwCfPair)) { PatchCounters()[kCfSlot + 5]++; return PairOrig(t1, t2); }
                try { bool r = CfConflict(t1, t2); PatchCounters()[kCfSlot + 6]++; return r; }
                catch (Exception) { PatchCounters()[kCfSlot + 7]++; return PairOrig(t1, t2); }
            }
            public static bool PairOrig(TraitNames t1, TraitNames t2) { return false; } // receives TraitManager.DoTraitsConflict
        }

        // ---- islandonce
        static bool CfNoMarkers()
        {
            if (!GameStates.IsLiveState) { sCfMarkerHour = long.MinValue; return false; }
            long hour = SimClock.CurrentTicks / kCfTicksPerHour;
            if (hour != sCfMarkerHour)
            {
                sCfMarkers = (int)Sims3.Gameplay.Queries.CountObjects<UnchartedIslandMarker>();
                sCfMarkerHour = hour;
                PatchCounters()[kCfSlot + 12]++;
            }
            return sCfMarkers == 0;
        }
        public static class CfIslandHook
        {
            public static bool MarkerHook(Lot lot)
            {
                if (!OnSimThread()) return MarkerOrig(lot);
                if (!SwOn(kSwCfIsle)) { PatchCounters()[kCfSlot + 9]++; return MarkerOrig(lot); }
                try { if (CfNoMarkers()) { PatchCounters()[kCfSlot + 10]++; return false; } }
                catch (Exception) { PatchCounters()[kCfSlot + 11]++; }
                return MarkerOrig(lot);
            }
            public static bool MarkerOrig(Lot lot) { return false; } // receives UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker
        }
    }
}
