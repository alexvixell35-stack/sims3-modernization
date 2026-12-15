// Model of the game types CloudedAlarmCarry.cs and ChildPlaceholderAlarm.cs touch, written from the member names our source asks
// for (no EA code). Shared by tools/selftest/alarmcarryshell and tools/selftest/childplaceholder; the Fixes stubs both need are at the end.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Sims3.SimIFace
{
    public enum TimeUnit { Minutes, Hours, Days }
    public struct DateAndTime { public long Ticks; public DateAndTime(long t) { Ticks = t; } }
    public struct ObjectGuid { public ulong Value; public ObjectGuid(ulong v) { Value = v; } }
}

namespace Sims3.Gameplay
{
    public delegate void Function();
    public class OneShotFunction { protected Function mFunction; public OneShotFunction(Function f) { mFunction = f; } }
    public static class Queries { public static T[] GetObjects<T>() where T : class { return Ts3Fixes.Fixes.Objects<T>(null); } }
}

namespace Sims3.Gameplay.Abstracts
{
    public class GameObject
    {
        protected List<ObjectComponent> mObjComponents = new List<ObjectComponent>();
        public ObjectGuid ObjectId; public bool HasBeenDestroyed; public Lot LotCurrent;
    }
    public class ObjectComponent { public GameObject Owner; }
}

namespace Sims3.Gameplay.Actors { public class Sim : GameObject { public int Waved; public void Wave() { Waved++; } } }
namespace Sims3.Gameplay.Interactions { public class InteractionInstance { } }

namespace Sims3.Gameplay.CAS
{
    public class Household { public static Household ActiveHousehold; }
    public class SimDescription
    {
        public string FullName; public ulong SimDescriptionId; public Sim CreatedSim; public bool IsValidDescription = true, IsDead, ToddlerOrBelow = true;
        public Lot LotHome, VirtualLotHome;
    }
}

namespace Sims3.Gameplay.Core
{
    public class Lot : GameObject
    {
        public ulong LotId; public Household Household; public AlarmManager AlarmManager = new AlarmManager();
        public T[] GetObjects<T>() where T : class { return Ts3Fixes.Fixes.Objects<T>(this); }
    }
}

namespace Sims3.Gameplay.Utilities
{
    public delegate void AlarmTimerCallback();

    public struct AlarmHandle
    {
        public static readonly AlarmHandle kInvalidHandle = new AlarmHandle(0);
        public uint Id; public AlarmHandle(uint id) { Id = id; }
    }

    public static class SimClock
    {
        public const long kMinute = 1000, kDay = 1440 * kMinute;
        public static long CurrentTicks;
        public static long ConvertToTicks(float n, TimeUnit u) { return (long)(n * (u == TimeUnit.Minutes ? kMinute : u == TimeUnit.Hours ? 60 * kMinute : kDay)); }
    }

    public class AlarmManager
    {
        // mData: 0x80 repeating, 0x40 yielding, 0x20 cleared, 0x18 type, low bits the unit
        internal sealed class Timer
        {
            public DateAndTime AlarmDateAndTime; public AlarmTimerCallback CallBack; public float RepeatLength; public object ObjectRef; public AlarmHandle Handle;
            internal byte mData;
            public bool Repeating { get { return (mData & 0x80) != 0; } }
            public TimeUnit UnitOfTime { get { return (TimeUnit)(mData & 7); } }
            public bool Cleared { get { return (mData & 0x20) != 0; } }
        }
        internal sealed class AlarmOneShot : OneShotFunction
        {
            Timer mTimer;
            public AlarmOneShot(Timer t, Function f) : base(f) { mTimer = t; }
        }

        public static AlarmManager Global;
        internal static Func<Timer, bool> Refuse;   // a test makes the add throw for a timer
        static uint sNext;
        internal Dictionary<AlarmHandle, List<Timer>> mTimers = new Dictionary<AlarmHandle, List<Timer>>();
        internal Dictionary<GameObject, List<AlarmHandle>> mGameObjectIndex = new Dictionary<GameObject, List<AlarmHandle>>();
        internal List<AlarmOneShot> mAlarmOneShotList = new List<AlarmOneShot>();

        // one handle can hold several timers (one per weekday); the index names a handle once
        void InternalAddAlarm(Timer t)
        {
            if (Refuse != null && Refuse(t)) throw new InvalidOperationException();
            List<Timer> l;
            if (!mTimers.TryGetValue(t.Handle, out l)) mTimers[t.Handle] = l = new List<Timer>();
            l.Add(t);
            GameObject g = t.ObjectRef as GameObject;
            if (g == null) return;
            List<AlarmHandle> hs;
            if (!mGameObjectIndex.TryGetValue(g, out hs)) mGameObjectIndex[g] = hs = new List<AlarmHandle>();
            if (!hs.Contains(t.Handle)) hs.Add(t.Handle);
        }
        internal Timer Add(object owner, AlarmTimerCallback cb, long due, int data, float repeat, AlarmHandle h)
        {
            Timer t = new Timer { AlarmDateAndTime = new DateAndTime(due), CallBack = cb, RepeatLength = repeat, ObjectRef = owner, Handle = h, mData = (byte)data };
            InternalAddAlarm(t);
            return t;
        }
        internal static AlarmHandle NewHandle() { return new AlarmHandle(++sNext); }

        public void RemoveAlarm(AlarmHandle h)
        {
            List<Timer> l;
            if (!mTimers.TryGetValue(h, out l)) return;
            mTimers.Remove(h);
            foreach (Timer t in l) { t.mData |= 0x20; GameObject g = t.ObjectRef as GameObject; if (g != null && mGameObjectIndex.ContainsKey(g)) mGameObjectIndex[g].Remove(h); }
        }
        // the drop: an object takes its timers off its own lot's manager only
        public void OnDispose(GameObject g)
        {
            List<AlarmHandle> hs;
            if (!mGameObjectIndex.TryGetValue(g, out hs)) return;
            foreach (AlarmHandle h in hs.ToArray()) RemoveAlarm(h);
            mGameObjectIndex.Remove(g);
        }
    }
}

namespace Ts3Fixes
{
    static class Instantiator { public static bool kCloudedAlarmCarry, kCloudedAlarmCarryAll; }

    public static partial class Fixes
    {
        const BindingFlags kInstAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Dictionary<ulong, GameObject> W = new Dictionary<ulong, GameObject>();   // the world by object id
        static readonly List<string> Log = new List<string>();
        static readonly int[] sCounters = new int[8000];
        static readonly List<ulong> sFpoKilled = new List<ulong>();
        static readonly List<string> Allowed = new List<string>(), Once = new List<string>();   // callback names the catch-up takes
        static bool Born, CatchUp; static long Us;
        static Lot L; static Household Player, Npc;

        static bool DiagLine(string s) { Log.Add(s); return true; }
        static int[] PatchCounters() { return sCounters; }
        static bool ShortcutOn(string name) { return name == "cloudedborn" && Born; }
        static GameObject RcObj(ulong id) { GameObject g; return W.TryGetValue(id, out g) && !g.HasBeenDestroyed ? g : null; }
        static long CbNowUs() { return Us; }
        static bool CxOn() { return CatchUp; }
        static string CxAllowed(Delegate cb) { return Allowed.Contains(cb.Method.Name) ? cb.Method.Name : null; }
        static bool ApOnce(Delegate cb, GameObject owner, Lot lot) { return Once.Contains(cb.Method.Name); }
        public static T[] Objects<T>(Lot lot) where T : class
        {
            List<T> l = new List<T>();
            foreach (GameObject g in W.Values) if (g is T && (lot == null || g.LotCurrent == lot)) l.Add(g as T);
            return l.ToArray();
        }

        static int sN, sBad, sCases;
        static void Ok(bool ok, string what) { sN++; if (!ok) { sBad++; Console.WriteLine("FAIL " + what); } }

        const long kOut = 10000000, kIn = 10500000, kShift = kIn - kOut;   // the clock at the page-out and at the page-in
        static void ModelReset()
        {
            sCases++;
            W.Clear(); Log.Clear(); Array.Clear(sCounters, 0, sCounters.Length); sFpoKilled.Clear(); Allowed.Clear(); Once.Clear();
            Born = true; CatchUp = false; Us = 0; AlarmManager.Refuse = null;
            Instantiator.kCloudedAlarmCarry = true; Instantiator.kCloudedAlarmCarryAll = false;
            Player = new Household(); Npc = new Household(); Household.ActiveHousehold = Player;
            L = new Lot { LotId = 0x10, Household = Npc }; AlarmManager.Global = new AlarmManager();
            SimClock.CurrentTicks = kOut;
            AcWorldReset();
        }

        static T Put<T>(ulong id) where T : GameObject, new() { T g = new T { ObjectId = new ObjectGuid(id), LotCurrent = L }; W[id] = g; return g; }
        static List<AlarmManager.Timer> Live(AlarmManager m)
        {
            List<AlarmManager.Timer> l = new List<AlarmManager.Timer>();
            foreach (List<AlarmManager.Timer> ts in m.mTimers.Values) if (ts != null) foreach (AlarmManager.Timer t in ts) if (!t.Cleared) l.Add(t);
            return l;
        }
        static AlarmManager.Timer Add(AlarmManager m, object owner, AlarmTimerCallback cb, long due, int data, float repeat) { return m.Add(owner, cb, due, data, repeat, AlarmManager.NewHandle()); }
        static AlarmManager.Timer Add(AlarmManager m, object owner, AlarmTimerCallback cb, long due) { return Add(m, owner, cb, due, 0, 0f); }
        static bool Logged(string part) { return Log.Exists(x => x.Contains(part)); }

        static int Finish(string name)
        {
            Console.WriteLine(name + ": " + sCases + " cases, " + (sN - sBad) + " of " + sN + " asserts ok");
            return sBad == 0 ? 0 : 1;
        }
    }
}
