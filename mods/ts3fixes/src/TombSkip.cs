using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // tombskip (docs/2974, tuning kTombSkip, on): before every route plan EA walks all doors, arches and stairs of the Sim's lot and of the goal's lot and
    // forbids those that touch a fogged room (TombRoomManager.AddForbiddenPortalsToRouteForLot), 22 ms a second at ultra speed
    // [measured: Icopolis]. Only a room in the lot's own table can be fogged, and most tables are empty or visited.
    // Fix: ask the table first. No fogged room for the played household = nothing to forbid, the walk is left out. Fogged rooms = the walk
    // runs once and its list of doors is used again while the same rooms are fogged. Same answer as EA's.
    // Also: every interaction test asks "is it in a fogged room" and "is it in a tomb room" and climbs the object's parents first, 24 ms a
    // second [measured]. The answer of an object that is no Sim is remembered; "fogged" is always asked again, so a room that the
    // household has just found opens at once. All of it is forgotten every 10 seconds (10 Sim minutes at normal
    // speed; at ultra speed those are one second, and all tomb doors of all lots were tested again each second: 10 ms a second [measured]), for another played household and in build/buy.
    // And each Sim that changes its room walks all doors of the lot to open the fogged rooms next door (UnfogAdjacentRooms), 2 ms a second
    // [measured]. It can only open rooms in the lot's own table: an empty table = no walk.
    public static partial class Fixes
    {
        static readonly FieldInfo sTombTable = typeof(TombRoomManager).GetField("mTombRoomInfoTable", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly int kSwTombSkip = SwSlot("tombskip");

        static void ApplyTombSkip()
        {
            if (sTombTable == null || sTombDoor == null || sTombStairs == null) { AppliedLog().Add("tombskip: no room table field"); return; }
            Patch(typeof(TombRoomManager), "AddForbiddenPortalsToRouteForLot", new Type[] { typeof(Route), typeof(Lot), typeof(RoomConnectionObject), typeof(Stairs) },
                typeof(TombSkipHook), "AddHook", "AddOrig");
            Patch(typeof(TombRoomManager), "UnfogAdjacentRooms", new Type[] { typeof(Sim), typeof(short), typeof(Lot) }, typeof(TombUnfogHook), "UnfogHook", "UnfogOrig");
            Type[] ask = new Type[] { typeof(IGameObject), typeof(bool) };
            Patch(typeof(TombRoomManager), "IsObjectInATombOrHiddenRoom", ask, typeof(TombSkipHook), "TombHook", "TombOrig");
            Patch(typeof(TombRoomManager), "IsObjectInAFoggedRoom", ask, typeof(TombSkipHook), "FogHook", "FogOrig");
        }

        // one place per object id; another object in the same place takes it over
        const int kTombSlots = 8192;
        const byte kTombKnown = 1, kTombYes = 2, kTombNoFog = 4;
        static readonly ulong[] sTombId = new ulong[kTombSlots];
        static readonly byte[] sTombAns = new byte[kTombSlots];
        static int sTombAt;
        static bool sTombKnow;
        static Household sTombFor;
        const uint kTombMs = 10000;

        sealed class TombLot
        {
            public TombRoomManager M;
            public Dictionary<short, TombRoomInfo> Rooms;   // EA makes it once per manager and only clears and fills it
            public int Fog;             // the fogged rooms that Doors belongs to; 0 = no list
            public ObjectGuid[] Doors;
        }
        static readonly Dictionary<ulong, TombLot> sTombLots = new Dictionary<ulong, TombLot>();

        // false = nothing may be remembered now
        static bool TombFacts()
        {
            if (sInWork && OnWorker()) return false;
            int now = System.Environment.TickCount;
            if (sTombKnow && unchecked((uint)(now - sTombAt)) < kTombMs && !LotManager.sIsBuildBuyModeOn && (object)Household.ActiveHousehold == (object)sTombFor) return true;
            sTombKnow = false;
            sTombLots.Clear();
            if (LotManager.sIsBuildBuyModeOn || !GameStates.IsLiveState) return false;
            Array.Clear(sTombId, 0, kTombSlots);
            sTombFor = Household.ActiveHousehold; sTombAt = now; sTombKnow = true;
            return true;
        }

        static TombLot TombLotOf(Lot lot)
        {
            TombRoomManager m = lot.TombRoomManager;
            TombLot t;
            if (!sTombLots.TryGetValue(lot.LotId, out t) || (object)t.M != (object)m)
            {
                t = new TombLot();
                t.M = m;
                t.Rooms = sTombTable.GetValue(m) as Dictionary<short, TombRoomInfo>;
                sTombLots[lot.LotId] = t;
            }
            return t;
        }

        // The rooms IsRoomFogged says yes to, as one number; 0 = none. -1 = unknown, let EA's code answer.
        static int FoggedRooms(Dictionary<short, TombRoomInfo> t)
        {
            if (t == null) return -1;
            if (t.Count == 0) return 0;
            Sim a = PlumbBob.SelectedActor;
            if (a == null) return 0;
            List<ulong> members = null;
            int h = 0;
            foreach (KeyValuePair<short, TombRoomInfo> k in t)
            {
                if (k.Value == null) return -1;
                if (k.Value.FogStatus != FogStatus.EnabledAndDrawing || LotManager.RoomIdIsOutside(k.Key)) continue;
                if (members == null && (members = a.SimDescription.HouseholdMembers) == null) return -1;
                if (!k.Value.HasHouseholdBeenToThisRoom(members)) h = h * 31 + k.Key + 7;
            }
            return h == 0 || h == -1 ? h == 0 ? 0 : 1 : h;
        }

        // EA's walk with no exception, kept as a list of ids
        static ObjectGuid[] FoggedDoors(Lot lot)
        {
            List<ObjectGuid> r = new List<ObjectGuid>();
            object[] arg = new object[1];
            foreach (RoomConnectionObject d in lot.GetObjects<RoomConnectionObject>())
            {
                arg[0] = d;
                if ((bool)sTombDoor.Invoke(lot.TombRoomManager, arg)) r.Add(d.ObjectId);
            }
            foreach (Stairs s in lot.GetObjects<Stairs>())
            {
                arg[0] = s;
                if ((bool)sTombStairs.Invoke(lot.TombRoomManager, arg)) r.Add(s.ObjectId);
            }
            return r.ToArray();
        }
        static readonly MethodInfo sTombDoor = typeof(TombRoomManager).GetMethod("DoesObjectConnectAtLeastOneFoggedRoom", BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(RoomConnectionObject) }, null);
        static readonly MethodInfo sTombStairs = typeof(TombRoomManager).GetMethod("DoesObjectConnectAtLeastOneFoggedRoom", BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(Stairs) }, null);

        public class TombUnfogHook
        {
            public void UnfogHook(Sim actor, short roomId, Lot lot)
            {
                if (lot != null && (object)lot.TombRoomManager == (object)this && SwOn(kSwTombSkip) && TombFacts())
                {
                    Dictionary<short, TombRoomInfo> rooms = TombLotOf(lot).Rooms;
                    if (rooms != null && rooms.Count == 0) return;
                }
                UnfogOrig(actor, roomId, lot);
            }
            public void UnfogOrig(Sim actor, short roomId, Lot lot) { } // receives TombRoomManager.UnfogAdjacentRooms's original body
        }

        public static class TombSkipHook
        {
            public static void AddHook(Route r, Lot lot, RoomConnectionObject door, Stairs stairs)
            {
                if (lot != null && lot.TombRoomManager != null && SwOn(kSwTombSkip) && TombFacts())
                {
                    TombLot t = TombLotOf(lot);
                    int fog = FoggedRooms(t.Rooms);
                    if (fog == 0) return;
                    if (fog != -1)
                    {
                        if (t.Fog != fog) { t.Doors = FoggedDoors(lot); t.Fog = fog; }
                        ulong no1 = door != null ? door.ObjectId.Value : 0UL, no2 = stairs != null ? stairs.ObjectId.Value : 0UL;
                        ObjectGuid[] d = t.Doors;
                        for (int i = 0; i < d.Length; i++)
                            if (d[i].Value != no1 && d[i].Value != no2) r.AddObjectToForbiddenPortalList(d[i]);
                        return;
                    }
                }
                AddOrig(r, lot, door, stairs);
            }
            public static bool TombHook(IGameObject o, bool allowHidden)
            {
                if (allowHidden || o == null || o is Sim || !SwOn(kSwTombSkip) || !TombFacts()) return TombOrig(o, allowHidden);
                ulong id = o.ObjectId.Value;
                int i = (int)(id ^ (id >> 13)) & (kTombSlots - 1);
                byte a = sTombId[i] == id ? sTombAns[i] : (byte)0;
                if ((a & kTombKnown) != 0) return (a & kTombYes) != 0;
                bool yes = TombOrig(o, allowHidden);
                sTombAns[i] = (byte)(a | kTombKnown | (yes ? kTombYes : 0)); sTombId[i] = id;
                return yes;
            }
            public static bool TombOrig(IGameObject o, bool allowHidden) { return false; } // receives TombRoomManager.IsObjectInATombOrHiddenRoom's original body
            public static bool FogHook(IGameObject o, bool useCachedValues)
            {
                if (o == null || o is Sim || !SwOn(kSwTombSkip) || !TombFacts()) return FogOrig(o, useCachedValues);
                ulong id = o.ObjectId.Value;
                int i = (int)(id ^ (id >> 13)) & (kTombSlots - 1);
                byte a = sTombId[i] == id ? sTombAns[i] : (byte)0;
                if ((a & kTombNoFog) != 0) return false;
                bool yes = FogOrig(o, useCachedValues);
                sTombAns[i] = (byte)(yes ? a & ~kTombNoFog : a | kTombNoFog); sTombId[i] = id;
                return yes;
            }
            public static bool FogOrig(IGameObject o, bool useCachedValues) { return false; } // receives TombRoomManager.IsObjectInAFoggedRoom's original body
            public static void AddOrig(Route r, Lot lot, RoomConnectionObject door, Stairs stairs) { } // receives TombRoomManager.AddForbiddenPortalsToRouteForLot's original body
        }
    }
}
