// Fakes and cases for tools/selftest/plantalarms/run.ts. The fakes follow the game's shape (which alarm manager an object uses,
// how an alarm is kept by its handle); they are our own code.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Utilities;
using Ts3Fixes;

namespace Sims3.SimIFace { public class Unused { } }
namespace Sims3.Gameplay
{
    public static class Queries
    {
        public static List<Plant> All = new List<Plant>();
        public static T[] GetObjects<T>() where T : class { return Array.ConvertAll(All.ToArray(), delegate(Plant p) { return (T)(object)p; }); }
    }
}
namespace Sims3.Gameplay.Utilities
{
    public enum AlarmType { AlwaysPersisted, DeleteOnReset, NeverPersisted }
    public enum TimeUnit { Seconds, Minutes, Hours }
    public enum DaysOfTheWeek { All = -1, Sunday = 1 }
    public delegate void AlarmTimerCallback();
    public static class SimClock
    {
        public static float Hours;
        public static float ElapsedTime(TimeUnit u) { return u == TimeUnit.Hours ? Hours : Hours * 60f; }
    }
    public static class RandomUtil
    {
        public static float Max;
        public static float GetFloat(float max) { Max = max; return max / 2f; }
    }
    public struct AlarmHandle
    {
        public static readonly AlarmHandle kInvalidHandle = new AlarmHandle(0);
        readonly int mId;
        public AlarmHandle(int id) { mId = id; }
        public static bool operator ==(AlarmHandle a, AlarmHandle b) { return a.mId == b.mId; }
        public static bool operator !=(AlarmHandle a, AlarmHandle b) { return a.mId != b.mId; }
        public override bool Equals(object o) { return o is AlarmHandle && (AlarmHandle)o == this; }
        public override int GetHashCode() { return mId; }
    }
    public class AlarmManager
    {
        public class Timer { public float Hour, Due; public DaysOfTheWeek Days; public AlarmTimerCallback CallBack; public string Name; public AlarmType Type; }
        static int sNext = 100;
        public static AlarmManager Global = new AlarmManager();
        Dictionary<AlarmHandle, List<Timer>> mTimers = new Dictionary<AlarmHandle, List<Timer>>();
        public AlarmHandle AddAlarmDay(float hour, DaysOfTheWeek days, AlarmTimerCallback cb, string name, AlarmType type)
        {
            float wait = hour - SimClock.Hours % 24f;
            AlarmHandle h = new AlarmHandle(sNext++);
            mTimers[h] = new List<Timer> { new Timer { Hour = hour, Due = SimClock.Hours + (wait < 0f ? wait + 24f : wait), Days = days, CallBack = cb, Name = name, Type = type } };
            return h;
        }
        public List<Timer> Of(Plant p)
        {
            List<Timer> r = new List<Timer>();
            foreach (List<Timer> l in mTimers.Values) foreach (Timer t in l) if (t.CallBack.Target == (object)p) r.Add(t);
            return r;
        }
        // A save and a load; with `drop`, by a game that does not know the callback's class.
        public void Reload(bool drop)
        {
            foreach (AlarmHandle h in new List<AlarmHandle>(mTimers.Keys)) if (drop || mTimers[h][0].Type == AlarmType.NeverPersisted) mTimers.Remove(h);
        }
        public void Run() { foreach (List<Timer> l in mTimers.Values) foreach (Timer t in l) if (t.Due <= SimClock.Hours) { t.Due += 24f; t.CallBack(); } }
        public void Move(Plant p, AlarmManager to)
        {
            foreach (AlarmHandle h in new List<AlarmHandle>(mTimers.Keys)) if (mTimers[h][0].CallBack.Target == (object)p) { to.mTimers[h] = mTimers[h]; mTimers.Remove(h); }
        }
    }
}
namespace Sims3.Gameplay.Core
{
    public class Lot { public AlarmManager AlarmManager = new AlarmManager(); }
    public static class LotManager { public static List<Lot> AllLots = new List<Lot>(); }
}
namespace Sims3.Gameplay.Objects.Gardening
{
    public class Plant
    {
#pragma warning disable 414  // read by reflection
        static float kDailyEvaluatePlantGrowthVarianceInSimMinutes = 120f;
#pragma warning restore 414
        AlarmHandle mDailyEvaluatePlantGrowthAlarm = AlarmHandle.kInvalidHandle;
        float mLastEvaluationTime;
        public string Name, State = "growing";
        public Lot LotCurrent;
        public bool HasBeenDestroyed, Refuse;
        public float Counted;  // hours the last evaluation counted
        public int Evaluations;
        public Plant(string name, Lot lot) { Name = name; LotCurrent = lot; Sims3.Gameplay.Queries.All.Add(this); }
        public void Create()
        {
            mLastEvaluationTime = SimClock.ElapsedTime(TimeUnit.Hours);
            mDailyEvaluatePlantGrowthAlarm = AddAlarmDay(5.5f, DaysOfTheWeek.All, EvaluatePlantGrowth, "PlantGrowth: " + this, AlarmType.AlwaysPersisted);
        }
        public AlarmHandle AddAlarmDay(float hour, DaysOfTheWeek days, AlarmTimerCallback cb, string name, AlarmType type)
        {
            if (Refuse) throw new InvalidOperationException("refused");
            return (LotCurrent == null ? AlarmManager.Global : LotCurrent.AlarmManager).AddAlarmDay(hour, days, cb, name, type);
        }
        public void EvaluatePlantGrowth() { Evaluations++; float now = SimClock.ElapsedTime(TimeUnit.Hours); Counted = now - mLastEvaluationTime; mLastEvaluationTime = now; }
        public float Last { get { return mLastEvaluationTime; } }
        public override string ToString() { return Name; }
    }
}
namespace Ts3Fixes
{
    public static partial class Fixes
    {
        const BindingFlags kInstAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        public static bool On = true;
        public static List<string> Log = new List<string>();
        static bool ShortcutOn(string name) { return On && name == "plantalarmrepair"; }
        static void ShortcutLog(string line) { Log.Add(line); }
    }
}

static class Test
{
    static int sChecks, sFails;
    static void Is(object want, object got, string what)
    {
        sChecks++;
        if (Equals(want, got)) return;
        sFails++;
        Console.WriteLine("FAIL " + what + ": want " + want + ", got " + got);
    }

    static Lot sHome = new Lot(), sPark = new Lot();

    static List<AlarmManager.Timer> Timers(Plant p)
    {
        List<AlarmManager.Timer> r = AlarmManager.Global.Of(p);
        foreach (Lot l in LotManager.AllLots) r.AddRange(l.AlarmManager.Of(p));
        return r;
    }
    static void Each(Action<AlarmManager> a) { a(AlarmManager.Global); foreach (Lot l in LotManager.AllLots) a(l.AlarmManager); }
    static string Load() { Fixes.Log.Clear(); Fixes.PlantAlarmWorldLoad(); return string.Join("|", Fixes.Log.ToArray()); }
    static string Line(int n, int errors) { return "plantalarmrepair: daily growth alarm set again for " + n + " plants, errors=" + errors; }

    static int Main()
    {
        LotManager.AllLots.Add(sHome); LotManager.AllLots.Add(sPark);
        Plant grow = new Plant("grow", sPark), home = new Plant("home", sHome), dead = new Plant("dead", sPark), ripe = new Plant("ripe", sPark), bag = new Plant("bag", null);
        Plant[] all = { grow, home, dead, ripe, bag };
        dead.State = "dead"; ripe.State = "harvest";
        SimClock.Hours = 10f;
        foreach (Plant p in all) p.Create();

        // healthy plants: nothing, also when the alarm is due at this moment or kept by another lot
        SimClock.Hours = 24f + 5.5f;
        Is("", Load(), "healthy plants, alarm due now: no line");
        foreach (Plant p in all) { Is(1, Timers(p).Count, p + ": healthy, one alarm"); Is(10f, p.Last, p + ": healthy, time kept"); }
        Each(delegate(AlarmManager m) { m.Run(); });
        foreach (Plant p in all) { Is(1, p.Evaluations, p + ": due alarm ran once"); Is(19.5f, p.Counted, p + ": due alarm counted its own time"); }
        sPark.AlarmManager.Move(grow, sHome.AlarmManager);
        Is("", Load(), "alarm kept by another lot: no line");
        Is(1, Timers(grow).Count, "alarm kept by another lot: no second one");
        sHome.AlarmManager.Move(grow, sPark.AlarmManager);

        // the loss, then ten days without an alarm
        Each(delegate(AlarmManager m) { m.Reload(true); });
        SimClock.Hours = 240f + 12f;
        foreach (Plant p in all) Is(0, Timers(p).Count, p + ": lost");
        Plant never = new Plant("never", sPark), gone = new Plant("gone", sPark);
        gone.Create(); gone.HasBeenDestroyed = true;
        sPark.AlarmManager.Reload(true);

        Fixes.On = false;
        Is("", Load(), "switch off: no line");
        foreach (Plant p in all) Is(0, Timers(p).Count, p + ": switch off, nothing set");
        Fixes.On = true;

        grow.Refuse = true;   // one plant fails: the others still get theirs, and the next load tries again
        Is(Line(4, 1), Load(), "one plant fails");
        Is(0, Timers(grow).Count, "the failing plant has none");
        Is(29.5f, grow.Last, "the failing plant keeps its time");
        grow.Refuse = false;
        Is(Line(1, 0), Load(), "the next load repairs it");
        Is(2f, RandomUtil.Max, "random part in hours");
        foreach (Plant p in all)
        {
            List<AlarmManager.Timer> t = Timers(p);
            Is(1, t.Count, p + ": one alarm again");
            if (t.Count != 1) continue;
            Is("6 All PlantGrowth: " + p + " AlwaysPersisted", t[0].Hour + " " + t[0].Days + " " + t[0].Name + " " + t[0].Type, p + ": EA's alarm");
            Is(264f + 6f, t[0].Due, p + ": due the next morning");
            Is(252f, p.Last, p + ": evaluation time is now");
        }
        Is("growing growing dead harvest growing", string.Join(" ", Array.ConvertAll(all, delegate(Plant p) { return p.State; })), "no plant's state changed");
        Is(1, AlarmManager.Global.Of(bag).Count, "inventory: the world's alarm manager");

        // a lot without an alarm manager, one whose manager has no table, no lot and no plant: counted, and every other plant is repaired
        Lot bare = new Lot { AlarmManager = null }, empty = new Lot();
        typeof(AlarmManager).GetField("mTimers", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(empty.AlarmManager, null);
        LotManager.AllLots.Insert(0, bare); LotManager.AllLots.Insert(1, empty); LotManager.AllLots.Insert(2, null);
        Sims3.Gameplay.Queries.All.Insert(0, null);
        Is("plantalarmrepair: daily growth alarm set again for 0 plants, errors=0, lots without alarms=3", Load(), "lots without alarms: healthy plants are left alone");
        sHome.AlarmManager.Reload(true);
        Is(Line(1, 0) + ", lots without alarms=3", Load(), "lots without alarms: the lost plant is still repaired");
        LotManager.AllLots.RemoveRange(0, 3); Sims3.Gameplay.Queries.All.RemoveAt(0);
        Is(1, sHome.AlarmManager.Of(home).Count, "household lot: its own alarm manager");
        Is(0, Timers(never).Count, "a plant EA never gave an alarm is left alone");
        Is(0, Timers(gone).Count, "a destroyed plant is left alone");

        // save, load, again: healthy now
        Each(delegate(AlarmManager m) { m.Reload(false); });
        Is("", Load(), "second load: no line");
        Is("", Load(), "third load: no line");
        foreach (Plant p in all) Is(1, Timers(p).Count, p + ": still one alarm");
        SimClock.Hours = 270f;
        Each(delegate(AlarmManager m) { m.Run(); });
        foreach (Plant p in all) { Is(2, p.Evaluations, p + ": one evaluation"); Is(18f, p.Counted, p + ": only the time since the load counts"); }

        Console.WriteLine("plantalarms: " + sChecks + " checks, " + sFails + " failed");
        return sFails == 0 ? 0 : 1;
    }
}
