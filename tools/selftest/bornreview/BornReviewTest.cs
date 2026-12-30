// Model world for the functions run.ts cuts out of the mod sources.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.SimIFace;

namespace Sims3.SimIFace
{
    public class ResetException : Exception { }
    public struct ObjectGuid { public ulong Value; public ObjectGuid(ulong v) { Value = v; } }
    public struct AlarmHandle
    {
        public int V; public static readonly AlarmHandle kInvalidHandle = new AlarmHandle();
        public static bool operator ==(AlarmHandle a, AlarmHandle b) { return a.V == b.V; }
        public static bool operator !=(AlarmHandle a, AlarmHandle b) { return a.V != b.V; }
        public override bool Equals(object o) { return false; } public override int GetHashCode() { return V; }
    }
}

namespace Sims3.Gameplay { static class Queries { public static T[] GetObjects<T>() { return new T[0]; } } }

namespace Ts3Fixes
{
    class Inventory { public bool IsEmpty = true; }
    class GameObject
    {
        public static Dictionary<ulong, GameObject> All = new Dictionary<ulong, GameObject>();
        public static T GetObject<T>(ObjectGuid g) where T : class { GameObject o; All.TryGetValue(g.Value, out o); return o as T; }
        public ObjectGuid ObjectId; public bool HasBeenDestroyed, InInventory; public Lot LotCurrent; public List<object> ActorsUsingMe; public Inventory Inventory;
        public void Destroy() { HasBeenDestroyed = true; }
    }
    class Lot { public object Household; public List<GameObject> Objects = new List<GameObject>(); public List<T> GetObjects<T>() { return (List<T>)(object)Objects; } }
    static class LotManager { public delegate bool LotPredicate(Lot l); public static Lot GetLot(ulong id) { return null; } }
    static class LoadSaveManager { public static ulong Game; public static ulong GetCurrentGameGuid() { return Game; } }
    static class SimClock { public static long CurrentTicks; }
    static class GameStates { public static bool IsNewGame, IsTravelling; }
    static class World { public static string Name = "A.world"; public static string GetWorldFileName() { return Name; } }
    static class CloudedIc
    {
        public static void Clock(uint a, uint b, uint c, uint d) { }
        public static bool IsKept(ulong id, ulong o) { return false; }   // nothing kept here: rhcloud covers the keep set
        public static List<ulong> Lots = new List<ulong>(); public static List<ulong[]> Pairs = new List<ulong[]>();
        public static int Count() { return Lots.Count; } public static ulong Id(int i) { return Lots[i]; }
        public static uint Expect(uint lo, uint hi, int op) { return 0; }
        public static int ScriptPairs() { return Pairs.Count; } public static uint ScriptPair(int i, int c) { return (uint)Pairs[i][c]; }
    }
    static class CloudedHouseboatsCore { public static int UnitOf(uint v) { return 0; } }
    static class CloudedIdentityCore
    {
        public static string BornHold(bool held, bool live) { return null; }
        public static bool ScriptBind(bool held, bool refill, bool paged) { return held; }
    }
    static class Simulator
    {
        public static Exception DestroyThrows, AddThrows; public static ulong AddReturns;
        public static void DestroyObject(ObjectGuid g) { if (DestroyThrows != null) throw DestroyThrows; }
        public static ObjectGuid AddObjectPostLoad(GameObject logic, ObjectGuid id) { if (AddThrows != null) throw AddThrows; return AddReturns != 0 ? new ObjectGuid(AddReturns) : id; }
    }
    class AlarmManager { public static AlarmManager Global = new AlarmManager(); public static int Removed; public void RemoveAlarm(AlarmHandle a) { Removed++; } }
    class SimDescription { public ulong SimDescriptionId; }
    class Urnstone : GameObject { public SimDescription DeadSimsDescription; public AlarmHandle mGhostAlarm; }
    class Group { public bool Throws; public void DetachObject(object o) { if (Throws) throw new InvalidOperationException(); } }
    class BuPark { public ulong Guid; public Urnstone Logic; public Group Group; public SimDescription Desc; public bool Served, HadAlarm; }
    class WorldBuilderDeathComponent { public ObjectGuid ClaimedGrave; }
    class Sim { public WorldBuilderDeathComponent WorldBuilderDeath; }

    public static partial class Fixes
    {
        // twins
        static readonly Dictionary<ulong, Dictionary<ulong, bool>> sCbKeepLive = new Dictionary<ulong, Dictionary<ulong, bool>>();
        static readonly Dictionary<ulong, bool> sCiTwinDropped = new Dictionary<ulong, bool>();
        static int sCbKeepTwinDrops, sGated;
        static int CbSpotPair(List<GameObject> w, List<ulong> lotIds, ulong[] pair) { pair[0] = 2; return 1; }
        static void CbDestroyGated(GameObject g) { sGated++; g.HasBeenDestroyed = true; }
        static string CbKeyOf(ulong o) { return ""; }
        static void CbDiag(string s) { } static void DiagLine(string s) { } static void ShortcutLog(string s) { }
        // save snapshot
        static readonly List<int> sCbSaveLedger = new List<int>(), sCbSaveSnap = new List<int>(), sCbLoadSnap = new List<int>(), sCbSaveBorn = new List<int>(), sCbReloadIn = new List<int>();
        // re-cloud census
        static ulong sRcSavedGuid;
        // mark lists
        static readonly List<int> sCbMarkClasses = new List<int>(), sCbMarkIds = new List<int>(), sCbMarkLv = new List<int>(), sCbMarkOut = new List<int>(), sCbMarkNoScript = new List<int>(), sCbMarkGate = new List<int>();
        static void CiMarkClear() { } static void FpClear() { }
        // page all
        static int sCbEpoch; static List<ulong> sPaged = new List<ulong>(); static Exception sPageThrows; static readonly int[] sCounters = new int[6008];
        static int CbCount() { return CloudedIc.Lots.Count; }
        static uint Lo(ulong v) { return (uint)v; } static uint Hi(ulong v) { return (uint)(v >> 32); }
        static bool CbBackedOff(ulong id) { return false; } static int CbIndex(ulong id) { return 0; }
        static bool CbPageIn(ulong id, string why) { if (id == 1 && sPageThrows != null) throw sPageThrows; sPaged.Add(id); return true; }
        static int[] PatchCounters() { return sCounters; }
        // urns
        static readonly Dictionary<ulong, SimDescription> sCiHeld = new Dictionary<ulong, SimDescription>();
        static readonly Dictionary<ulong, BuPark> sBuParked = new Dictionary<ulong, BuPark>();
        static int sBuDup, sBuFail, sBuPark;
        static readonly FieldInfo sCiGhostAlarm = typeof(Urnstone).GetField("mGhostAlarm");
        // script binds
        static readonly Dictionary<int, GameObject> sBsHeld = new Dictionary<int, GameObject>();
        static readonly Dictionary<object, List<object>> sBsAlarms = new Dictionary<object, List<object>>();
        static readonly Dictionary<object, ulong> sBsServed = new Dictionary<object, ulong>();
        static readonly List<ulong> sBsBound = new List<ulong>();
        static readonly MethodInfo sBsAddM = null;
        static int sBsFail, sBsAlarmBack;
        static bool BsOn() { return true; }

        static int sBad;
        static void Check(bool ok, string what) { if (!ok) { Console.WriteLine("FAIL " + what); sBad++; } }
        static bool Resets(Action a) { try { a(); } catch (ResetException) { return true; } return false; }

        static GameObject Twin(out Lot lot)
        {
            lot = new Lot(); sCiTwinDropped.Clear(); sGated = 0; GameObject.All.Clear();
            GameObject kept = new GameObject(), tw = new GameObject(); kept.ObjectId = new ObjectGuid(1); tw.ObjectId = new ObjectGuid(2);
            kept.LotCurrent = tw.LotCurrent = lot; GameObject.All[1] = kept; GameObject.All[2] = tw;
            sCbKeepLive[7] = new Dictionary<ulong, bool>(); sCbKeepLive[7][1] = true;
            return tw;
        }

        public static int Main()
        {
            Lot lot; GameObject tw = Twin(out lot); CbDropKeepTwins(lot, 7, new List<ObjectGuid>());
            Check(tw.HasBeenDestroyed && sCiTwinDropped.ContainsKey(2) && sGated == 1, "a twin is dropped through the gate and recorded");
            tw = Twin(out lot); tw.InInventory = true; CbDropKeepTwins(lot, 7, new List<ObjectGuid>());
            Check(!tw.HasBeenDestroyed, "a held twin stays");
            tw = Twin(out lot); tw.Inventory = new Inventory(); tw.Inventory.IsEmpty = false; CbDropKeepTwins(lot, 7, new List<ObjectGuid>());
            Check(!tw.HasBeenDestroyed, "a twin that holds things stays");

            sCbMarkGuid = 5; sCbMarkIds.Add(1); CbMarkDataFor(5); CbMarkDataFor(0);
            Check(sCbMarkIds.Count == 1, "the same or an unknown game keeps the lists");
            sCbMarkClasses.Add(1); sCbMarkWorld = "A.world";
            GameStates.IsNewGame = true; CbMarkDataFor(6);
            Check(sCbMarkIds.Count == 1 && sCbMarkGuid == 6, "a new game on the same world keeps the lists and takes them over");
            CbMarkDataFor(0); Check(sCbMarkIds.Count == 1 && sCbMarkGuid == 0, "a second never saved new game keeps them");
            World.Name = "B.world"; CbMarkDataFor(0); Check(sCbMarkIds.Count == 0, "a new game on another world drops them");
            World.Name = "A.world"; sCbMarkIds.Add(1); sCbMarkClasses.Clear(); sCbMarkClasses.Add(1); sCbMarkGuid = 5;
            GameStates.IsTravelling = true; CbMarkDataFor(6); Check(sCbMarkIds.Count == 0, "a first arrival on a trip is judged by the guid, as before");
            GameStates.IsNewGame = GameStates.IsTravelling = false; sCbMarkIds.Add(1); sCbMarkGuid = 5;
            CbMarkDataFor(6); Check(sCbMarkIds.Count == 0, "another game drops the lists");

            sCbMarkGuid = 0; sCbMarkClasses.Add(1); CbMarkDataFor(6);
            Check(sCbMarkClasses.Count == 0, "a load drops the lists of a never saved game");
            sCbMarkClasses.Add(1); LoadSaveManager.Game = 7; CbClock(); CbMarkDataFor(7);
            Check(sCbMarkClasses.Count == 1, "lists survive a reload after the first save");

            sCbSaveGuid = 5; sCbSaveTicks = 100; sCbSaveBorn.Add(1); CbSnapFor(5, 100);
            Check(sCbSaveBorn.Count == 1, "the snapshot's own save keeps it");
            CbSnapFor(5, 90); Check(sCbSaveBorn.Count == 0, "an older save of the same game drops the snapshot");

            sRcSavedGuid = 5; sRcSavedTicks = 100;
            Check(RcSavedFor(5, 100, false) && RcSavedFor(5, 130, true) && !RcSavedFor(6, 100, true), "re-cloud census: its own save and a trip keep it");
            Check(!RcSavedFor(5, 90, false), "re-cloud census: an older save of the same game drops it");

            CloudedIc.Lots.Add(1); CloudedIc.Lots.Add(2); sPageThrows = new InvalidOperationException();
            try { CbPageAll("t", false, null); } catch (InvalidOperationException) { }
            Check(sPaged.Contains(2), "the other lots are still paged in");
            sPageThrows = new ResetException(); Check(Resets(delegate { CbPageAll("t", false, null); }), "a reset goes through the page-all");

            CloudedIc.Pairs.Add(new ulong[] { 9, 0, 0 }); GameObject.All.Clear(); sBsHeld[0] = new GameObject();
            Simulator.AddThrows = new InvalidOperationException(); BsBind(7);
            Check(sBsHeld.ContainsKey(0), "a failed bind stays held");
            Simulator.AddThrows = new ResetException(); Check(Resets(delegate { BsBind(7); }) && sBsHeld.ContainsKey(0), "a reset goes through the bind");
            Simulator.AddThrows = null; BsBind(7);
            Check(!sBsHeld.ContainsKey(0) && sBsBound.Count == 1, "the next page-in binds it");

            sBsHeld[0] = new GameObject(); Simulator.AddReturns = 11; BsBind(7); Simulator.AddReturns = 0;
            Check(!sBsHeld.ContainsKey(0) && sBsBound.Contains(11), "a logic bound under another id is no longer held");

            BuPark p = new BuPark(); p.Guid = 3; p.Logic = new Urnstone(); p.Group = new Group(); p.Desc = new SimDescription(); p.Desc.SimDescriptionId = 4;
            p.Logic.DeadSimsDescription = p.Desc; Simulator.DestroyThrows = new InvalidOperationException();
            BuParkOne(p, new Dictionary<ulong, bool>(), new Dictionary<ulong, bool>());
            Check(sBuParked.ContainsKey(3) && sCiHeld.ContainsKey(4), "a detached urn is not lost when parking throws");
            p.Guid = 8; p.Desc.SimDescriptionId = 9; p.Logic.mGhostAlarm.V = 1; p.Logic.DeadSimsDescription = p.Desc; p.Group.Throws = true;
            BuParkOne(p, new Dictionary<ulong, bool>(), new Dictionary<ulong, bool>());
            Check(!sBuParked.ContainsKey(8) && p.Logic.DeadSimsDescription == p.Desc && AlarmManager.Removed == 0, "a failed detach leaves the urn and its alarm");
            return sBad == 0 ? 0 : 1;
        }
    }
}
