using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/4601: tomb and hidden-room fog, the household list it reads and the per-plan door scan. Five switches, all ON:
    // one bug (tombfogactor) and four speedups. Lots with a TombRoomManager: World Adventures tomb lots, Bridgeport
    // apartment buildings (HiddenRoomMarker units), any lot with a placed tomb marker. Elsewhere none of these hooks has
    // work to do (docs/3201 tombfogskip answers the static fog questions at once in worlds with no such lot).
    //
    // [verified, decompiled TombRoomManager / Autonomy / SimDescription]
    // tombfogactor (A2, bug). IsRoomFogged(room, useCachedValues: true), which every interaction test asks through
    //   CommonTests (InteractionDefinitionUtilities), reads PlumbBob.SelectedActor.Autonomy.CachedSimHouseholdMembers: the
    //   selected Sim's own autonomy cache, filled only when the selected Sim last ran its own autonomy. Every other Sim's
    //   autonomy pass fills its own cache (Autonomy.CacheValuesToOptimizeTestFunctions) and never reads it. After a
    //   household switch the selected Sim's cache still holds the old household's ids until it runs autonomy again, so
    //   pie menus and every Sim's autonomy judge "is this room explored" with the old household's visits (objects in
    //   explored rooms greyed "in fogged room", or objects in unexplored rooms usable). Fix: the test reads the cache of the
    //   Sim whose autonomy pass is running (the Sim of the current task, Autonomy.IsCacheActive); outside a pass (pie
    //   menu, any other caller) it reads the selected Sim's current household list, as EA's uncached path does.
    // tombfogalloc (C2). The uncached path builds a new List<ulong> of the household's ids per call (SimDescription.
    //   HouseholdMembers); door scans call it twice per door per route plan. With the switch on, that call inside
    //   IsRoomFogged gets a kept list of the selected Sim's household ids, rebuilt when the ids differ (checked against
    //   Household.AllSimDescriptions on each use, so it is never stale). Same answer, no allocation.
    // autcachehh (C4). Every autonomy pass of every Sim, in every world, allocates the same list for its
    //   CachedSimHouseholdMembers. With the switch on it gets the kept list. The field keeps its type and its null meaning
    //   (null = no selected Sim); AutShadowLocal compares it by reference, and the reference now changes only when the ids do.
    // tombportalcache (C1). AboutToPlanRouteCallback calls AddForbiddenPortalsToRouteForLot for the Sim's lot and the goal
    //   lot on every route plan: GetObjects<RoomConnectionObject>, GetObjects<Stairs>, room connections per door and
    //   IsRoomFogged per room (docs/74: 0.95% of managed time). With the switch on, the ids of the doors and stairs that
    //   connect a fogged room are kept per lot and added in EA's order, minus EA's two exceptions. Rebuilt when anything
    //   that feeds the answer changes: a visit is recorded (TombRoomInfo.SetWhetherOrNotHouseholdHasBeenToThisRoom), the
    //   tomb table is re-read (RetrieveTombRoomInfoFromTombRoomMarkers), the selected household's ids change, the lot's
    //   manager changes, a build/buy/Edit Town sub-state ends (the only place doors, stairs and rooms change), world load.
    //   Not seen: the debug-only ToggleFog interaction in live mode (picked up at the next of those). Same portals.
    // tombadjskip (C3). OnSimsRoomChanged and NotifyDoorChanged run UnfogAdjacentRooms for every Sim on the lot: a scan of
    //   every CommonDoor with ConnectsToRoom. When no room of the lot is fogged for the active household (the common case
    //   after a tomb or building was explored) the scan cannot unfog anything; with the switch on it returns at once.
    //   Difference from EA: rooms seen through an open arch are then not recorded as visited for the walker's household
    //   when that household is not the active one, or when the room's fog is turned off (no effect on the active
    //   household's fog; the awe reaction chance on a first visit is the only reader).
    // Household Sims: no teleport, no fake, no save change; every hook gives EA's answer or the same answer faster.
    // Counters 41220-41249: 41220 tombfogactor fixed (the right list replaced a different one) / 41221 would / 41222 errors;
    // 41223 tombfogalloc kept list served / 41224 would (EA allocated) / 41225 errors; 41226 autcachehh served / 41227 would /
    // 41228 errors; 41229 kept-list rebuilds; 41230 tombportalcache answered from the cache / 41231 would / 41232 rebuilds /
    // 41233 portals added / 41234 errors; 41235 tombadjskip scans skipped / 41236 would / 41237 errors; 41238 stamp bumps.
    // Check: TombFogCacheChecks.cs.
    public static partial class Fixes
    {
        const int kTfcActFixed = 41220, kTfcActWould = 41221, kTfcActErr = 41222, kTfcAllocServed = 41223, kTfcAllocWould = 41224,
            kTfcAllocErr = 41225, kTfcAutServed = 41226, kTfcAutWould = 41227, kTfcAutErr = 41228, kTfcRebuilds = 41229,
            kTfcPortHit = 41230, kTfcPortWould = 41231, kTfcPortBuild = 41232, kTfcPortAdded = 41233, kTfcPortErr = 41234,
            kTfcAdjSkip = 41235, kTfcAdjWould = 41236, kTfcAdjErr = 41237, kTfcBumps = 41238;

        static int sTfcScope;                 // 1 inside IsRoomFogged's uncached path, 2 inside CacheValuesToOptimizeTestFunctions
        static List<ulong> sTfcKept;          // the selected Sim's household ids (EA's HouseholdMembers content)
        static SimDescription sTfcKeptFor;
        static int sTfcStamp;                 // bumped by every change that can move the fog answer of any lot
        static readonly Dictionary<ulong, TfcLot> sTfcLots = new Dictionary<ulong, TfcLot>();
        static MethodInfo sTfcRcoFog, sTfcStairsFog, sTfcRoomFog;
        static FieldInfo sTfcTable;
        static bool sTfcHooked;
        static EventListener sTfcExit;

        internal sealed class TfcLot
        {
            public int Stamp = -1;
            public TombRoomManager Mgr;
            public List<ulong> Members;
            public ObjectGuid[] Portals;
            public bool AnyFogged;
        }

        static void ApplyTombFogCache()
        {
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
            bool act = ShortcutOn("tombfogactor"), alloc = ShortcutOn("tombfogalloc"), aut = ShortcutOn("autcachehh");
            bool port = ShortcutOn("tombportalcache"), adj = ShortcutOn("tombadjskip");
            if (act || alloc)
                Patch(typeof(TombRoomManager), "IsRoomFogged", new Type[] { typeof(short), typeof(bool) }, typeof(TfcFogHook), "FogHook", "FogOrig");
            if (alloc || aut)
                Patch(typeof(SimDescription), "get_HouseholdMembers", Type.EmptyTypes, typeof(TfcMembersHook), "MembersHook", "MembersOrig");
            if (aut)
                Patch(typeof(Autonomy), "CacheValuesToOptimizeTestFunctions", new Type[] { typeof(IGameObject) }, typeof(TfcAutHook), "CacheHook", "CacheOrig");
            if (!port && !adj) return;
            sTfcRcoFog = typeof(TombRoomManager).GetMethod("DoesObjectConnectAtLeastOneFoggedRoom", inst, null, new Type[] { typeof(RoomConnectionObject) }, null);
            sTfcStairsFog = typeof(TombRoomManager).GetMethod("DoesObjectConnectAtLeastOneFoggedRoom", inst, null, new Type[] { typeof(Stairs) }, null);
            sTfcRoomFog = typeof(TombRoomManager).GetMethod("IsRoomFogged", inst, null, new Type[] { typeof(short) }, null);   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)   // swapinvoke-ok: the hooked one is the overload with (short, bool)
            sTfcTable = typeof(TombRoomManager).GetField("mTombRoomInfoTable", inst);
            if (sTfcRcoFog == null || sTfcStairsFog == null || sTfcRoomFog == null || sTfcTable == null)
            {
                AppliedLog().Add("tombportalcache/tombadjskip: TombRoomManager private members not found, not patched");
                return;
            }
            // the stamp: visits, tomb table re-reads, sub-state exits, world load
            Patch(typeof(TombRoomInfo), "SetWhetherOrNotHouseholdHasBeenToThisRoom", new Type[] { typeof(List<ulong>), typeof(bool) }, typeof(TfcStampHook), "VisitHook", "VisitOrig");
            Patch(typeof(TombRoomManager), "RetrieveTombRoomInfoFromTombRoomMarkers", Type.EmptyTypes, typeof(TfcTableHook), "TableHook", "TableOrig");
            if (!sTfcHooked)
            {
                sTfcHooked = true;
                World.OnWorldLoadFinishedEventHandler += TfcWorldLoaded;
                World.OnWorldQuitEventHandler += TfcWorldQuit;
            }
            if (port)
                Patch(typeof(TombRoomManager), "AddForbiddenPortalsToRouteForLot", new Type[] { typeof(Route), typeof(Lot), typeof(RoomConnectionObject), typeof(Stairs) },
                    typeof(TfcPortalHook), "PortalHook", "PortalOrig");
            if (adj)
                Patch(typeof(TombRoomManager), "UnfogAdjacentRooms", new Type[] { typeof(Sim), typeof(short), typeof(Lot) }, typeof(TfcAdjHook), "AdjHook", "AdjOrig");
        }

        static void TfcBump() { sTfcStamp++; PatchCounters()[kTfcBumps]++; }

        static void TfcWorldLoaded(object sender, EventArgs e)
        {
            sTfcLots.Clear(); sTfcKept = null; sTfcKeptFor = null; TfcBump();
            try { sTfcExit = EventTracker.AddListener(EventTypeId.kExitInWorldSubState, TfcOnExit); }
            catch (Exception) { sTfcExit = null; PatchCounters()[kTfcPortErr]++; }
        }

        static void TfcWorldQuit(object sender, EventArgs e) { sTfcLots.Clear(); sTfcKept = null; sTfcKeptFor = null; sTfcExit = null; TfcBump(); }

        static ListenerAction TfcOnExit(Event e) { TfcBump(); return ListenerAction.Keep; }

        // Pure (also used by the check): do two id lists hold the same ids in the same order? Two nulls are the same.
        internal static bool TfcSameIds(List<ulong> a, List<ulong> b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // The kept list for d, the content EA's HouseholdMembers returns in the home world; null when EA's other branch
        // applies (away from the home world: MiniSimDescription's own stored list) or d has no household.
        static List<ulong> TfcKept(SimDescription d)
        {
            if (d == null || d.HomeWorld != GameUtils.GetCurrentWorld()) return null;
            Household h = d.Household;
            if (h == null) return null;
            List<SimDescription> all = h.AllSimDescriptions;
            if (all == null) return null;
            List<ulong> k = sTfcKept;
            bool same = k != null && ReferenceEquals(sTfcKeptFor, d) && k.Count == all.Count;
            for (int i = 0; same && i < all.Count; i++) same = all[i] != null && all[i].SimDescriptionId == k[i];
            if (same) return k;
            List<ulong> fresh = new List<ulong>(all.Count);
            foreach (SimDescription s in all) if (s != null) fresh.Add(s.SimDescriptionId);
            sTfcKept = fresh; sTfcKeptFor = d;
            PatchCounters()[kTfcRebuilds]++;
            return fresh;
        }

        // The household ids that decide fog right now (EA: the selected Sim's), as a kept list; null when there is none.
        static List<ulong> TfcActiveIds()
        {
            Sim sel = PlumbBob.SelectedActor;
            return sel != null ? TfcKept(sel.SimDescription) : null;
        }

        // The kept answer for one lot, rebuilt when the stamp, the selected household's ids or the lot's manager moved.
        static TfcLot TfcFor(Lot lot)
        {
            TombRoomManager mgr = lot.TombRoomManager;
            if (mgr == null) return null;
            List<ulong> ids = TfcActiveIds();
            TfcLot e;
            if (!sTfcLots.TryGetValue(lot.LotId, out e)) sTfcLots[lot.LotId] = e = new TfcLot();
            if (e.Stamp == sTfcStamp && ReferenceEquals(e.Mgr, mgr) && ReferenceEquals(e.Members, ids)) return e;
            List<ObjectGuid> p = new List<ObjectGuid>();
            object[] arg = new object[1];
            foreach (RoomConnectionObject o in lot.GetObjects<RoomConnectionObject>())
            {
                arg[0] = o;
                if ((bool)sTfcRcoFog.Invoke(mgr, arg)) p.Add(o.ObjectId);
            }
            foreach (Stairs s in lot.GetObjects<Stairs>())
            {
                arg[0] = s;
                if ((bool)sTfcStairsFog.Invoke(mgr, arg)) p.Add(s.ObjectId);
            }
            bool any = false;
            System.Collections.IDictionary table = sTfcTable.GetValue(mgr) as System.Collections.IDictionary;
            if (table != null)
                foreach (object key in table.Keys)
                {
                    arg[0] = key;
                    if ((bool)sTfcRoomFog.Invoke(mgr, arg)) { any = true; break; }
                }
            e.Portals = p.ToArray(); e.AnyFogged = any; e.Stamp = sTfcStamp; e.Mgr = mgr; e.Members = ids;
            PatchCounters()[kTfcPortBuild]++;
            return e;
        }

        // Pure (also used by the check): is this portal one EA adds? EA skips the Sim's own door or stairs only.
        internal static bool TfcPortalAdds(ulong id, ulong doorException, ulong stairsException)
        {
            return id != 0 && id != doorException && id != stairsException;
        }

        public class TfcFogHook
        {
            public bool FogHook(short roomId, bool useCachedValues)
            {
                if (OnWorker()) return FogOrig(roomId, useCachedValues);
                int[] c = PatchCounters();
                if (useCachedValues)
                {
                    Sim sel = PlumbBob.SelectedActor;
                    if (sel == null || sel.Autonomy == null) return FogOrig(roomId, true);
                    try
                    {
                        List<ulong> ea = sel.Autonomy.CachedSimHouseholdMembers;
                        if (ea == null) return FogHook(roomId, false); // EA's uncached path (with tombfogalloc)
                        Sim t = GameObject.GetObject<Sim>(Simulator.CurrentTask);
                        List<ulong> own = t != null && t.Autonomy != null && t.Autonomy.IsCacheActive() ? t.Autonomy.CachedSimHouseholdMembers : null;
                        List<ulong> want = own ?? TfcKept(sel.SimDescription) ?? sel.SimDescription.HouseholdMembers;
                        if (TfcSameIds(want, ea)) return FogOrig(roomId, true);
                        if (!ShortcutOn("tombfogactor")) { c[kTfcActWould]++; return FogOrig(roomId, true); }
                        c[kTfcActFixed]++;
                        sel.Autonomy.CachedSimHouseholdMembers = want;
                        try { return FogOrig(roomId, true); }
                        finally { sel.Autonomy.CachedSimHouseholdMembers = ea; }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kTfcActErr]++; }
                    return FogOrig(roomId, true);
                }
                if (!ShortcutOn("tombfogalloc"))
                {
                    if (PlumbBob.SelectedActor != null) c[kTfcAllocWould]++;
                    return FogOrig(roomId, false);
                }
                int prev = sTfcScope;
                sTfcScope = 1;
                try { return FogOrig(roomId, false); }
                finally { sTfcScope = prev; }
            }
            public bool FogOrig(short roomId, bool useCachedValues) { return false; } // receives TombRoomManager.IsRoomFogged(short, bool)'s original body
        }

        public class TfcMembersHook
        {
            public List<ulong> MembersHook()
            {
                int scope = sTfcScope;
                if (scope == 0 || OnWorker()) return MembersOrig();
                try
                {
                    SimDescription d = (SimDescription)(object)this;
                    Sim sel = PlumbBob.SelectedActor;
                    if (sel != null && ReferenceEquals(sel.SimDescription, d))
                    {
                        List<ulong> k = TfcKept(d);
                        if (k != null) { PatchCounters()[scope == 1 ? kTfcAllocServed : kTfcAutServed]++; return k; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[scope == 1 ? kTfcAllocErr : kTfcAutErr]++; }
                return MembersOrig();
            }
            public List<ulong> MembersOrig() { return null; } // receives SimDescription.get_HouseholdMembers's original body
        }

        public class TfcAutHook
        {
            public void CacheHook(IGameObject obj)
            {
                if (OnWorker()) { CacheOrig(obj); return; }
                if (!ShortcutOn("autcachehh"))
                {
                    if (PlumbBob.SelectedActor != null) PatchCounters()[kTfcAutWould]++;
                    CacheOrig(obj);
                    return;
                }
                int prev = sTfcScope;
                sTfcScope = 2;
                try { CacheOrig(obj); }
                finally { sTfcScope = prev; }
            }
            public void CacheOrig(IGameObject obj) { } // receives Autonomy.CacheValuesToOptimizeTestFunctions's original body
        }

        public class TfcStampHook
        {
            public void VisitHook(List<ulong> householdMembers, bool hasBeenToRoom)
            {
                VisitOrig(householdMembers, hasBeenToRoom);
                if (householdMembers != null && householdMembers.Count > 0) TfcBump();
            }
            public void VisitOrig(List<ulong> householdMembers, bool hasBeenToRoom) { } // receives TombRoomInfo.SetWhetherOrNotHouseholdHasBeenToThisRoom's original body
        }

        public class TfcTableHook
        {
            public void TableHook()
            {
                try { TableOrig(); }
                finally { TfcBump(); }
            }
            public void TableOrig() { } // receives TombRoomManager.RetrieveTombRoomInfoFromTombRoomMarkers's original body
        }

        public class TfcPortalHook
        {
            public static void PortalHook(Route r, Lot lot, RoomConnectionObject doorException, Stairs stairsException)
            {
                if (r == null || lot == null || lot.TombRoomManager == null || OnWorker()) { PortalOrig(r, lot, doorException, stairsException); return; }
                int[] c = PatchCounters();
                if (!ShortcutOn("tombportalcache")) { c[kTfcPortWould]++; PortalOrig(r, lot, doorException, stairsException); return; }
                TfcLot e;
                try { e = TfcFor(lot); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTfcPortErr]++; e = null; }
                if (e == null) { PortalOrig(r, lot, doorException, stairsException); return; }
                ulong door = doorException != null ? doorException.ObjectId.Value : 0, stairs = stairsException != null ? stairsException.ObjectId.Value : 0;
                foreach (ObjectGuid id in e.Portals)
                    if (TfcPortalAdds(id.Value, door, stairs)) { r.AddObjectToForbiddenPortalList(id); c[kTfcPortAdded]++; }
                c[kTfcPortHit]++;
            }
            public static void PortalOrig(Route r, Lot lot, RoomConnectionObject doorException, Stairs stairsException) { } // receives TombRoomManager.AddForbiddenPortalsToRouteForLot's original body
        }

        public class TfcAdjHook
        {
            public void AdjHook(Sim actor, short roomId, Lot lot)
            {
                if (lot == null || OnWorker()) { AdjOrig(actor, roomId, lot); return; }
                int[] c = PatchCounters();
                try
                {
                    TfcLot e = TfcFor(lot);
                    if (e != null && !e.AnyFogged)
                    {
                        if (!ShortcutOn("tombadjskip")) c[kTfcAdjWould]++;
                        else { c[kTfcAdjSkip]++; return; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTfcAdjErr]++; }
                AdjOrig(actor, roomId, lot);
            }
            public void AdjOrig(Sim actor, short roomId, Lot lot) { } // receives TombRoomManager.UnfogAdjacentRooms's original body
        }
    }
}
