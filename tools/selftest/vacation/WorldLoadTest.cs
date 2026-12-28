using System;
using System.Collections.Generic;

// The real VacationWorldLoad (cut from EaVacation.cs by run.ts) on small fakes: a save made in the 10 minutes before the
// teen check loses that alarm, so the load sets it again when only `vacteendelete` is on.
class Lot { }
delegate void AlarmTimerCallback();
class Situation
{
    public static List<ParentsLeavingTownSituation> All = new List<ParentsLeavingTownSituation>();
    public static List<ParentsLeavingTownSituation> GetSituations<T>() { return All; }
}
struct AlarmHandle
{
    public static readonly AlarmHandle kInvalidHandle = new AlarmHandle();
    public int Id;
    public static bool operator ==(AlarmHandle a, AlarmHandle b) { return a.Id == b.Id; }
    public static bool operator !=(AlarmHandle a, AlarmHandle b) { return a.Id != b.Id; }
    public override bool Equals(object o) { return o is AlarmHandle && this == (AlarmHandle)o; }
    public override int GetHashCode() { return Id; }
}
class AwayChild { private AlarmHandle mBringParentsBackAlarm; public AwayChild(int id) { mBringParentsBackAlarm.Id = id; } }
class ParentsLeavingTownSituation
{
    public object Child = new AwayChild(0);
    public bool SituationExited, Away = true;
    public Lot Lot = new Lot();
    public List<object> Teens = new List<object>();
    public bool AreParentsOutOfTown() { return Away; }
}

static partial class Fixes
{
    static bool sVacQuitting, sGuard, sTeen;
    static readonly List<ParentsLeavingTownSituation> sRepaired = new List<ParentsLeavingTownSituation>(), sChecked = new List<ParentsLeavingTownSituation>();
    static readonly List<AlarmTimerCallback> sAlarms = new List<AlarmTimerCallback>();
    static readonly List<string> sAlarmAt = new List<string>();

    static bool ShortcutOn(string name)
    {
        if (name == "vacstoreguard") return sGuard;
        if (name == "vacteendelete") return sTeen;
        throw new Exception("unknown switch " + name);
    }
    static int sKept;
    static void VacKeepStored() { sKept++; }
    static void VacRepair(ParentsLeavingTownSituation s, string why) { sRepaired.Add(s); }
    static void VacTeenCheck(ParentsLeavingTownSituation s) { sChecked.Add(s); }
    static void VacLater(Lot owner, float minutes, string name, AlarmTimerCallback f)
    {
        bool known = false;
        foreach (ParentsLeavingTownSituation s in Situation.All) if (s != null && s.Lot == owner) known = true;
        sAlarmAt.Add((known ? "lot " : "no lot ") + minutes);
        sAlarms.Add(f);
    }

    const System.Reflection.BindingFlags kVacAll = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

    static void Load(bool guard, bool teen, params ParentsLeavingTownSituation[] trips)
    {
        sGuard = guard; sTeen = teen; sVacQuitting = true;
        sRepaired.Clear(); sChecked.Clear(); sAlarms.Clear(); sAlarmAt.Clear(); sKept = 0;
        Situation.All = new List<ParentsLeavingTownSituation>(trips);
        VacationWorldLoad();
    }

    public static void Test(Action<bool, string> check)
    {
        ParentsLeavingTownSituation a = new ParentsLeavingTownSituation(), b = new ParentsLeavingTownSituation(), teenLeft = new ParentsLeavingTownSituation(),
            exited = new ParentsLeavingTownSituation(), home = new ParentsLeavingTownSituation(), noList = new ParentsLeavingTownSituation();
        teenLeft.Teens.Add(new object()); exited.SituationExited = true; home.Away = false; noList.Teens = null;

        Load(false, true, a, b);
        check(sAlarms.Count == 2 && sRepaired.Count == 0 && !sVacQuitting, "load, only vacteendelete: the lost teen check is set again");
        check(sAlarmAt.TrueForAll(delegate(string s) { return s == "lot 10"; }), "load: 10 minutes, on the trip's lot");
        check(sChecked.Count == 0, "load: the check itself runs later, not in the load");
        foreach (AlarmTimerCallback f in sAlarms) f();
        check(sChecked.Count == 2 && sChecked[0] == a && sChecked[1] == b, "load: each alarm checks its own trip");

        ParentsLeavingTownSituation eaBack = new ParentsLeavingTownSituation(), noField = new ParentsLeavingTownSituation(), noChild = new ParentsLeavingTownSituation();
        eaBack.Child = new AwayChild(7); noField.Child = new object(); noChild.Child = null;
        Load(false, true, eaBack, noField, noChild);
        check(sAlarms.Count == 0 && sRepaired.Count == 0, "load, only vacteendelete: no check when EA's return is already set, or nobody can tell");

        Load(false, true, null, teenLeft, exited, home, noList);
        check(sAlarms.Count == 0 && sRepaired.Count == 0, "load, only vacteendelete: trip with a teen, over, not away or without a list untouched");
        Load(false, false, a);
        check(sAlarms.Count == 0 && sRepaired.Count == 0 && !sVacQuitting, "load, both switches off: nothing");
        check(sKept == 1, "load: the travel export of the adults is kept with both switches off too");
        for (int i = 0; i < 2; i++)
        {
            Load(true, i == 1, a, teenLeft, exited, home);
            check(sAlarms.Count == 0 && sRepaired.Count == 2 && sRepaired[0] == a && sRepaired[1] == teenLeft, "load, vacstoreguard: the full repair, no second check " + i);
        }
    }
}
