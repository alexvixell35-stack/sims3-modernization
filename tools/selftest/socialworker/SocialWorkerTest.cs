using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Ts3Fixes;

namespace Sims3.SimIFace { public enum TimeUnit { Minutes } public enum AlarmType { AlwaysPersisted, DeleteOnReset, NeverPersisted } }
namespace Sims3.Gameplay.Core { public class Lot { } }
namespace Sims3.Gameplay.Actors
{
    public class Sim
    {
        public Lot LotCurrent;
        public int SocialsOff;
        public bool HasBeenDestroyed;
        public void EnableSocialsOnSim() { if (SocialsOff > 0) SocialsOff--; }
    }
}
namespace Sims3.Gameplay.Utilities
{
    public delegate void AlarmTimerCallback();
    public struct AlarmHandle { public int Id; }
    public class AlarmManager
    {
        public class Timer { public int Id; public float Minutes; public AlarmTimerCallback Call; public AlarmType Type; public object Owner; public bool Yields; public float RepeatLength; }
        public static AlarmManager Global = new AlarmManager();
        public static bool Yielding;
        public List<Timer> Timers = new List<Timer>();
        Dictionary<AlarmHandle, List<Timer>> mTimers = new Dictionary<AlarmHandle, List<Timer>>();
        int mNext;
        void Drop(Predicate<Timer> which)
        {
            foreach (Timer t in Timers.FindAll(which)) mTimers.Remove(new AlarmHandle { Id = t.Id });
            Timers.RemoveAll(which);
        }
        public void Clear() { Drop(delegate { return true; }); }
        public void Load() { Drop(delegate(Timer t) { return t.Type == AlarmType.NeverPersisted; }); }
        public void Reset(object o) { Drop(delegate(Timer t) { return t.Type != AlarmType.AlwaysPersisted && t.Owner == o; }); }
        public AlarmHandle AddAlarm(float n, TimeUnit u, AlarmTimerCallback c, string name, AlarmType t, object owner)
        {
            Timers.Add(new Timer { Id = ++mNext, Minutes = n, Call = c, Type = t, Owner = owner });
            AlarmHandle h = new AlarmHandle { Id = mNext };
            mTimers.Add(h, new List<Timer> { Timers[Timers.Count - 1] });
            return h;
        }
        public void AlarmWillYield(AlarmHandle h) { foreach (Timer t in Timers) if (t.Id == h.Id) t.Yields = true; }
        public void RemoveAlarm(AlarmHandle h) { Drop(delegate(Timer t) { return t.Id == h.Id; }); }
        public void Fire()
        {
            Timer t = Timers[0]; // the earliest, the older one of two
            foreach (Timer o in Timers) if (o.Minutes < t.Minutes) t = o;
            Drop(delegate(Timer o) { return o == t; });
            Yielding = t.Yields;
            try { t.Call(); } finally { Yielding = false; }
        }
    }
}
namespace Sims3.Gameplay.Autonomy
{
    public class Situation
    {
        public static List<Situation> sAllSituations = new List<Situation>();
        public Lot Lot;
        public Situation Child, Up;
        public bool SituationExited;
        public virtual void CleanUp() { if (Up != null) Up.Child = null; Up = null; }
        public void SetState(Sims3.Gameplay.Services.State s)
        {
            if (Child != null) Child.CleanUp();
            Child = s; s.Up = this; s.Lot = Lot;
            s.Init((Sims3.Gameplay.Services.Visit)this);
        }
        public void SetState(Situation s) { SetState((Sims3.Gameplay.Services.State)s); }
        public void Exit()
        {
            Situation top = Up ?? this, leaf = top.Child;
            top.SituationExited = true;
            if (leaf != null) { leaf.SituationExited = true; leaf.CleanUp(); }
        }
    }
}
namespace Sims3.Gameplay.Services
{
    public abstract class State : Situation { public Visit Parent; public abstract void Init(Visit p); }
    public abstract class WaitState : State { }
    public abstract class RouteState : State
    {
        protected void Start(Visit p, bool sleeps)
        {
            p.OnServiceStarting();
            p.Started++;
            if (sleeps) p.Worker.EnableSocialsOnSim();
            if (sleeps && !AlarmManager.Yielding && p.Worker.LotCurrent == Lot) p.BadYields++;
        }
    }
    public class Visit : Situation { public Sim Worker; public bool Refuse, NoTeen, Inactive; public int Checked, OffLot, Started, BadYields; public virtual void OnServiceStarting() { } }
    public class ServiceSituation : Visit { protected bool mbServiceStarted; public override void OnServiceStarting() { mbServiceStarted = true; } }
    public class SocialWorkerSituation : ServiceSituation { }

    // What the swapped Init does in the game: the hook's method runs with the game's state as `this`.
    public static class Game
    {
        public static bool Mod;
        public static bool Call(object state, Visit p)
        {
            MethodInfo h;
            if (!Mod || !Fixes.Swaps.TryGetValue(state.GetType(), out h)) return false;
            DynamicMethod d = new DynamicMethod("call", null, new Type[] { typeof(object), typeof(Visit) }, typeof(Game).Module, true);
            ILGenerator il = d.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Call, h); il.Emit(OpCodes.Ret);
            ((Action<object, Visit>)d.CreateDelegate(typeof(Action<object, Visit>)))(state, p);
            return true;
        }
    }
}
namespace Ts3Fixes
{
    public static partial class Fixes
    {
        const BindingFlags kInstAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        public static Dictionary<Type, MethodInfo> Swaps = new Dictionary<Type, MethodInfo>();
        public static bool On;
        static readonly int[] sCounters = new int[400];
        public static int[] PatchCounters() { return sCounters; }
        static bool ShortcutOn(string name) { return On && name == "socialworkeronlot"; }
        static Delegate Bind(Type t, object target, MethodInfo m) { return Delegate.CreateDelegate(t, target, m); }
        static void Patch(Type target, string method, Type hook, string replacement, string stub)
        {
            MethodInfo a = target.GetMethod(method), b = hook.GetMethod(replacement);
            if (b.GetParameters()[0].ParameterType != target.DeclaringType || hook.GetMethod(stub) == null || a == null) throw new Exception("wrong pair " + target);
            Swaps.Add(target, b);
        }
        public static void Apply() { ApplySocialWorkerOnLot(); }
    }
}

static class SocialWorkerTest
{
    static int sFails, sCases;
    static string sType;
    static void Check(bool ok, string what) { sCases++; if (!ok) { sFails++; Console.WriteLine("FAIL " + sType + ": " + what); } }

    static readonly AlarmManager A = AlarmManager.Global;
    static Visit New(Type t, Sim w, Lot lot, bool refuse) { return (Visit)Activator.CreateInstance(t, w, lot, refuse); }
    static bool In(Visit v, string state) { return v.Child != null && v.Child.GetType().Name == state && v.Child.GetType().DeclaringType == v.GetType(); }
    static bool OnlyEa(AlarmManager.Timer t, Visit v) { return t.Call.Target == v.Child && t.Call.Method.Name == "TimeToRoute" && t.Call.Method.DeclaringType == v.Child.GetType(); }

    static int Main()
    {
        Fixes.Apply();
        Check(Fixes.Swaps.Count == 8, "eight states hooked");
        foreach (Type t in new Type[] { typeof(SocialWorkerChildAbuseSituation), typeof(SocialWorkerAdoptionSituation), typeof(SocialWorkerPetAdoptionSituation), typeof(SocialWorkerPetPutUpSituation) })
            foreach (int socials in new int[] { 0, 1 }) One(t, socials);
        Console.WriteLine(sFails == 0 ? "socialworker: " + sCases + " checks ok" : "socialworker: " + sFails + " of " + sCases + " FAILED");
        return sFails == 0 ? 0 : 1;
    }

    // A visit as v0.3.4 saved it: EA's RouteToLot set, Init not run.
    static Visit Lost(Type t, Sim w, Lot home)
    {
        Situation.sAllSituations.Clear();
        A.Clear();
        Visit v = New(t, w, home, false);
        A.Clear();
        State r = (State)Activator.CreateInstance(t.GetNestedType("RouteToLot"), v);
        v.Child = r; r.Up = v; r.Lot = home;
        return v;
    }

    static void One(Type t, int socials)
    {
        sType = t.Name;
        Lot home = new Lot(), away = new Lot();
        bool abuse = t == typeof(SocialWorkerChildAbuseSituation);

        // EA alone, worker on the lot: starts in the constructor, child abuse where it cannot yield
        Game.Mod = false; Fixes.On = false; A.Clear(); Situation.sAllSituations.Clear();
        Sim w = new Sim { LotCurrent = home, SocialsOff = socials };
        Visit v = New(t, w, home, false);
        Check(v.Started == 1 && A.Timers.Count == 0 && In(v, "RouteToLot") && v.BadYields == (abuse ? 1 : 0), "EA alone");
        int eaSocials = w.SocialsOff;

        // switch off: the same
        Game.Mod = true;
        v = New(t, new Sim { LotCurrent = home }, home, false);
        Check(v.Started == 1 && A.Timers.Count == 0 && In(v, "RouteToLot"), "switch off, on the lot");
        v = New(t, new Sim { LotCurrent = away }, home, false);
        Check(A.Timers.Count == 1 && !A.Timers[0].Yields && A.Timers[0].Minutes == 60f, "switch off, elsewhere");
        A.Clear();

        // worker on the lot
        Fixes.On = true;
        int c = Fixes.PatchCounters()[383];
        w = new Sim { LotCurrent = home, SocialsOff = socials };
        v = New(t, w, home, false);
        Check(v.Started == 0 && v.Checked == 1 && In(v, "WaitToRoute"), "waits in EA's wait state, EA's checks made once");
        Check(A.Timers.Count == 2 && A.Timers[1].Minutes == 1f && A.Timers[1].Yields && A.Timers[1].Type == AlarmType.NeverPersisted, "our yielding alarm of a minute, never saved");
        Check(A.Timers.Count == 2 && A.Timers[0].Minutes >= 10f && A.Timers[0].Yields && A.Timers[0].Owner == w && A.Timers[0].Type == AlarmType.AlwaysPersisted && OnlyEa(A.Timers[0], v), "the saved alarm is later and holds only the game's classes");
        Check(Fixes.PatchCounters()[383] == c + 1, "counted");
        A.Fire();
        Check(v.Started == 1 && v.Checked == 1 && v.OffLot == 0 && v.BadYields == 0 && In(v, "RouteToLot") && A.Timers.Count == 0, "starts once, where it can yield, none of EA's checks made again");
        Check(w.SocialsOff == eaSocials, "the worker's socials as without the mod");
        ((State)v.Child).Init(v); // EA's retry after a failed route
        Check(v.Started == 2 && A.Timers.Count == 0, "a retry does not wait again");

        // no teen home, household not active, worker gone from the lot: EA on the lot asks for none of it, nor do we,
        // not after a load in that minute either (with the switch on or off), nor after a reset of the worker
        foreach (int load in new int[] { 0, 1, 2 })
            for (int why = 0; why < 4; why++)
            {
                Sim s = new Sim { LotCurrent = home };
                v = New(t, s, home, false);
                v.NoTeen = why == 0; v.Inactive = why == 1;
                if (why == 2) s.LotCurrent = away;
                if (why == 3) A.Reset(s);
                if (load > 0) { A.Load(); Fixes.On = load == 1; Fixes.SocialWorkerWorldLoad(); Fixes.On = true; }
                A.Fire();
                Check(v.Started == 1 && v.Checked == 1 && v.OffLot == 0 && v.BadYields == 0 && !v.SituationExited && In(v, "RouteToLot") && A.Timers.Count == 0, "EA's on-lot step alone, case " + why + ", load " + load);
            }

        // the worker is deleted in that minute
        w = new Sim { LotCurrent = home };
        v = New(t, w, home, false);
        w.HasBeenDestroyed = true;
        A.Fire();
        Check(v.Started == 0 && In(v, "WaitToRoute"), "no start with a deleted worker");
        A.Clear();

        // world load with a visit in EA's own wait, one under way and one ended: nothing is added
        v = New(t, new Sim { LotCurrent = away }, home, false);
        Visit under = New(t, new Sim { LotCurrent = home }, home, false);
        A.Fire();
        New(t, new Sim { LotCurrent = home }, home, true);
        Situation.sAllSituations.Add(new Situation());
        Fixes.SocialWorkerWorldLoad();
        Check(under.Started == 1 && A.Timers.Count == 1 && A.Timers[0].Minutes == 60f, "EA's own wait is left alone at world load");
        v.NoTeen = true;
        A.Fire();
        Check(v.OffLot == 1 && v.Started == (abuse ? 1 : 0), "EA's off-lot checks stay in EA's own wait");
        A.Clear(); Situation.sAllSituations.Clear();

        // saved in that minute, loaded without the mod, or with the switch off and no world load step
        foreach (bool mod in new bool[] { false, true })
        {
            v = New(t, new Sim { LotCurrent = home }, home, false);
            Game.Mod = mod; Fixes.On = false;
            A.Load();
            A.Fire();
            Check(v.Started == 1 && v.BadYields == 0 && A.Timers.Count == 0 && In(v, "RouteToLot"), "goes on after a load, mod " + mod);
            Game.Mod = true; Fixes.On = true;
        }

        // the visit ends during the wait
        v = New(t, new Sim { LotCurrent = home }, home, false);
        v.Exit();
        Check(A.Timers.Count == 1 && A.Timers[0].Type == AlarmType.NeverPersisted, "EA's alarm goes with the visit");
        A.Fire();
        Check(A.Timers.Count == 0 && v.Started == 0, "our alarm does nothing after the visit ended");
        v = New(t, new Sim { LotCurrent = home }, home, false);
        A.Timers[0].Call(); // EA's alarm first, whatever the reason
        while (A.Timers.Count > 0) A.Fire();
        Check(v.Started == 1, "our alarm does not start a visit that is under way");
        A.Clear();

        // EA's own checks refuse the visit
        c = Fixes.PatchCounters()[383];
        v = New(t, new Sim { LotCurrent = home }, home, true);
        Check(v.SituationExited && v.Child == null && A.Timers.Count == 0 && v.Started == 0 && Fixes.PatchCounters()[383] == c, "a refused visit stays ended");
        A.Clear();

        // worker elsewhere: EA's own wait; he is on the lot when it ends
        w = new Sim { LotCurrent = away };
        v = New(t, w, home, false);
        Check(A.Timers.Count == 1 && A.Timers[0].Minutes == 60f && A.Timers[0].Yields && v.Checked == 1, "EA's own wait, marked as yielding");
        w.LotCurrent = home;
        A.Fire();
        Check(v.Started == 1 && v.BadYields == 0 && A.Timers.Count == 0, "starts once after EA's wait");

        // a visit of ours that waits again later gets EA's own wait
        w = new Sim { LotCurrent = home };
        v = New(t, w, home, false);
        A.Fire();
        w.LotCurrent = away;
        v.SetState((Situation)Activator.CreateInstance(t.GetNestedType("WaitToRoute"), v));
        Check(v.Checked == 2 && A.Timers.Count == 1 && A.Timers[0].Minutes == 60f, "a later wait is EA's own");
        A.Clear();

        // a v0.3.4 save made in that minute: RouteToLot is there, its Init never ran and the alarm on our closure is lost.
        // The worker can have left the lot and have something queued meanwhile: EA's Init drives him back
        foreach (Lot at in new Lot[] { home, away })
            for (int load = 1; load < 3; load++)
            {
                w = new Sim { LotCurrent = home, SocialsOff = socials };
                v = Lost(t, w, home);
                w.LotCurrent = at;
                Fixes.On = load == 1; Fixes.SocialWorkerWorldLoad(); Fixes.On = true;
                Check(v.Started == 0 && A.Timers.Count == 1 && A.Timers[0].Yields && A.Timers[0].Type == AlarmType.NeverPersisted, "a lost start gets our alarm, switch " + load);
                A.Fire();
                Check(v.Started == 1 && v.BadYields == 0 && !v.SituationExited && In(v, "RouteToLot") && A.Timers.Count == 0, "a lost start runs EA's Init once, switch " + load);
                Check(w.SocialsOff == eaSocials, "the worker's socials after a lost start as without the mod");
            }

        // the visit started by itself in our minute (v0.3.4's alarm was not lost after all)
        v = Lost(t, new Sim { LotCurrent = home }, home);
        Fixes.SocialWorkerWorldLoad();
        ((State)v.Child).Init(v);
        A.Fire();
        Check(v.Started == 1, "a start that ran after all is not run again");

        // the worker is deleted in our minute: nothing starts, and nothing is changed on a Sim that is gone
        w = new Sim { LotCurrent = home, SocialsOff = 1 };
        v = Lost(t, w, home);
        Fixes.SocialWorkerWorldLoad();
        w.HasBeenDestroyed = true;
        A.Fire();
        Check(v.Started == 0 && w.SocialsOff == 1, "a lost start with a deleted worker touches nothing");
        A.Clear();
        Situation.sAllSituations.Remove(v);

        // a healthy visit waits in RouteToLot, with any queue: never touched
        v = New(t, new Sim { LotCurrent = home }, home, false);
        A.Fire();
        Situation route = v.Child;
        Fixes.SocialWorkerWorldLoad();
        Check(v.Started == 1 && v.Child == route && A.Timers.Count == 0, "a visit whose Init ran is left alone at load");

        // a later state with a one-minute timer of its own
        v.SetState((Situation)Activator.CreateInstance(t.GetNestedType("Later"), v));
        route = v.Child;
        Fixes.SocialWorkerWorldLoad();
        Check(A.Timers.Count == 1 && v.Child == route, "a later state's minute timer is not ours");
        A.Clear();

        // two visits, the second one made before the first one's alarm
        Visit a = New(t, new Sim { LotCurrent = home }, home, false), b = New(t, new Sim { LotCurrent = home }, home, false);
        Check(A.Timers.Count == 4, "two visits, two alarms each");
        while (A.Timers.Count > 0) A.Fire();
        Check(a.Started == 1 && b.Started == 1, "each visit starts once");
    }
}
