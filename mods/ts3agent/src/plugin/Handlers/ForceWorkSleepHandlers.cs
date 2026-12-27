using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Electronics;

namespace Ts3Agent
{
    // Forced repros for docs/9701 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sims are NPCs with a job; undo gives everything back.
    public static partial class Handlers
    {
        static void RegisterForceWorkSleep()
        {
            Dispatcher.Register("workwake_force", delegate (Args a) { return FwsRun(a, 0); });
            Dispatcher.Register("alarmclockjob_force", delegate (Args a) { return FwsRun(a, 1); });
            Dispatcher.Register("alarmclockdayoff_force", delegate (Args a) { return FwsRun(a, 2); });
        }

        static readonly string[] kFwsSwitch = { "workwake", "alarmclockjob", "alarmclockdayoff" };
        static readonly int[] kFwsWould = { 84020, 84023, 84026 };
        const BindingFlags kFwsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFwsBase;
        static bool sFwsSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FwsPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FwsObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFwsMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFwsMade = new List<GameObject>();
        delegate void FwsVoidFn();
        static object FwsGet(object o, Type t, string f) { return t.GetField(f, kFwsAll).GetValue(o); }
        static void FwsSet(object o, Type t, string f, object v) { t.GetField(f, kFwsAll).SetValue(o, v); }
        static Delegate FwsFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFwsAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FwsMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFwsAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FwsBoolFn(bool x);
        static Sim sFwsSim;
        static Career sFwsCareer;
        static Bed sFwsBed;
        static AlarmClock sFwsClock;
        static Vector3 sFwsClockWas;
        static bool sFwsBug, sFwsLent;
        static string sFwsWhat;

        static object FwsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFwsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FwsUndo(); sFwsSet = true; FwsSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFwsSet; FwsUndo(); return r; }
            if (!sFwsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 84028) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFwsBase = (int[])c.Clone(); FwsTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFwsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFwsWould[part];
            int would = c[ws] - sFwsBase[ws], fixd = c[ws + 1] - sFwsBase[ws + 1], err = c[ws + 2] - sFwsBase[ws + 2];
            bool bug;
            string detail = FwsRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FwsSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFwsSwitch[part];
            switch (sw)
            {
                case "workwake":
                {
                    Sim s = null; Bed bed = null;
                    int jobs = 0, off = 0;
                    foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (o == null || o.HasBeenDestroyed || !o.InWorld || !o.IsHuman || o.IsSelectable || !o.SimDescription.YoungAdultOrAbove || o.SimDescription.IsGhost || o.SimDescription.IsRobot || o.SimDescription.IsVampire || o.LotHome == null || o.Parent != null || o.Service != null) continue;
                        Career c = o.OccupationAsCareer;
                        if (c == null || c.CareerLoc == null || c.CareerLoc.Owner == null) continue;
                        jobs++;
                        if (c.IsAtWork || c.HasCarpool && SimClock.HoursUntil(c.CurLevel.StartTime) < 3f) continue;  // the carpool would come meanwhile
                        off++;
                        foreach (Bed b in o.LotHome.GetObjects<Bed>()) if (b.CanBeUsedAsBed && !b.InUse && !b.InInventory) { bed = b; break; }
                        if (bed != null) { s = o; break; }
                    }
                    if (s == null) throw new McpException("workwake_force: no NPC with a job, off work, who has a free bed at home (with a job " + jobs + ", off work " + off + ")");
                    sFwsSim = s; sFwsCareer = s.OccupationAsCareer;
                    s.InteractionQueue.CancelAllInteractions();
                    s.Motives.SetValue(CommodityKind.Energy, -60f);
                    sFwsBed = bed;
                    Vector3 at = bed.PositionOnFloor, to = Vector3.UnitZ;
                    if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("workwake_force: no room next to the bed");
                    s.SetPosition(at); s.SetForward(to);  // home; to bed in the trigger, once he is there
                    break;
                }
                case "alarmclockjob":
                {
                    School school = null;
                    foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (o != null && !o.HasBeenDestroyed && !o.IsSelectable && o.School != null && o.School.CurLevel != null) { school = o.School; break; }
                    if (school == null) throw new McpException("alarmclockjob_force: no pupil in town");
                    foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        Career c = o == null || o.HasBeenDestroyed || o.IsSelectable || o.School != null || o.WakeupAlarm != AlarmHandle.kInvalidHandle ? null : o.OccupationAsCareer;
                        if (c == null || c.CurLevel == null || c.CareerLoc == null || SimClock.HoursUntil(c.WakeupTime) < SimClock.HoursUntil(school.WakeupTime) + 1f) continue;
                        sFwsSim = o; sFwsCareer = c;
                        break;
                    }
                    if (sFwsSim == null) throw new McpException("alarmclockjob_force: no NPC whose job wakes later than school");
                    FwsSet(sFwsSim.CareerManager, typeof(CareerManager), "mSchool", school);  // job and school, as a teen with a part-time job
                    sFwsLent = true;
                    sFwsSim.WakeupAlarm = sFwsSim.AddAlarm(1f, TimeUnit.Days, delegate { }, "Ts3Agent.alarmclockjob", AlarmType.DeleteOnReset);
                    break;
                }
                case "alarmclockdayoff":
                {
                    Sim s = null;
                    foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        Career c = o == null || o.HasBeenDestroyed || o.IsSelectable || o.School != null || o.LotHome == null || o.WakeupAlarm != AlarmHandle.kInvalidHandle ? null : o.OccupationAsCareer;
                        if (c == null || c is ProSports || c.CurLevel == null || c.CareerLoc == null || c.IsAtWork || c.ShouldBeAtWork() || c.HasVacationOrLeave || c.WakeupTime < 9f || c.WakeupTime > 13f) continue;
                        s = o; sFwsCareer = c;
                        break;
                    }
                    if (s == null) throw new McpException("alarmclockdayoff_force: no NPC with a job that begins late in the morning");
                    sFwsSim = s;
                    AlarmClock k = FwsObj<AlarmClock>("AlarmClockCheap", "AlarmClockModern");
                    sFwsClock = k; sFwsClockWas = k.Position;
                    k.SetPosition(s.LotHome.GetCenterPosition());
                    if (k.LotCurrent != s.LotHome) throw new McpException("alarmclockdayoff_force: the clock did not go to the home lot");
                    ((List<Sim>)FwsGet(k, typeof(AlarmClock), "SimsWithAlarms")).Add(s);
                    s.WakeupAlarmClocks.Add(k);
                    FwsSet(sFwsCareer, typeof(Occupation), "mUnpaidDaysOff", 1);  // a day off
                    break;
                }
            }
        }

        static void FwsTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFwsSwitch[part];
            switch (sw)
            {
                case "workwake":
                {
                    if (!sFwsSim.IsSleeping)
                    {
                        if (!sFwsSim.InteractionQueue.HasInteractionOfType(BedSleep.Singleton))
                        {
                            sFwsSim.InteractionQueue.CancelAllInteractions();
                            sFwsSim.Motives.SetValue(CommodityKind.Energy, -60f);
                            sFwsSim.InteractionQueue.Add(BedSleep.Singleton.CreateInstance(sFwsBed, sFwsSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true));
                        }
                        InteractionInstance now = sFwsSim.InteractionQueue.GetHeadInteraction();
                        throw new McpException("workwake_force: the NPC is not asleep yet (at home " + (sFwsSim.LotCurrent == sFwsSim.LotHome) + ", now " + (now == null ? "nothing" : now.GetType().Name) + ")");
                    }
                    FwsSet(sFwsCareer, typeof(Occupation), "mIsSpecialWorkTime", true);  // work is open for this NPC at any hour
                    ((FwsVoidFn)FwsFn(typeof(FwsVoidFn), sFwsCareer, typeof(Career), "RegularWorkDayGoToWorkHandle"))();
                    if (!sFwsSim.InteractionQueue.HasInteractionOfType(WorkInRabbitHole.Singleton)) throw new McpException("workwake_force: the way to work was not queued ");
                    sFwsBug = !sFwsSim.HasExitReason(ExitReason.Canceled);
                    sFwsWhat = "sleeps on while work waits " + sFwsBug;
                    break;
                }
                case "alarmclockjob":
                {
                    ((FwsBoolFn)FwsFn(typeof(FwsBoolFn), sFwsCareer, typeof(Career), "OnSetupWorkDayAlarms"))(false);  // the last step of a promotion
                    float left = sFwsSim.GetTimeLeft(sFwsSim.WakeupAlarm, TimeUnit.Hours), school = SimClock.HoursUntil(sFwsSim.School.WakeupTime);
                    sFwsBug = left > school + 0.2f;
                    sFwsWhat = "the clock misses the next school morning " + sFwsBug;
                    break;
                }
                case "alarmclockdayoff":
                {
                    Type t = typeof(AlarmClock).GetNestedType("SetAlarmClock", kFwsAll).GetNestedType("AlarmWakeUp", kFwsAll);
                    object ring = t.GetConstructor(kFwsAll, null, new Type[] { typeof(Sim) }, null).Invoke(new object[] { sFwsSim });
                    int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                    int rings = c[84026];
                    ((FwsVoidFn)FwsFn(typeof(FwsVoidFn), ring, t, "AlarmWakeUpCallback"))();
                    sFwsBug = c[84026] > rings;  // EA's ring ran; a sound cannot be read back
                    if (sFwsSim.WakeupAlarm == AlarmHandle.kInvalidHandle) throw new McpException("alarmclockdayoff_force: no next ring was set");
                    sFwsWhat = "the clock rings on a day off " + sFwsBug;
                    break;
                }
            }
        }

        static string FwsRead(int part, out bool bug)
        {
            bug = sFwsBug;
            return sFwsWhat;
        }

        static void FwsUndo()
        {
            if (sFwsSim != null && sFwsLent) FwsSet(sFwsSim.CareerManager, typeof(CareerManager), "mSchool", null);
            if (sFwsClock != null && !sFwsClock.HasBeenDestroyed)
            {
                if (sFwsSim != null) sFwsClock.RemoveSim(sFwsSim);
                sFwsClock.SetPosition(sFwsClockWas);
                if (sFwsCareer != null) FwsSet(sFwsCareer, typeof(Occupation), "mUnpaidDaysOff", 0);
            }
            else if (sFwsSim != null && sFwsLent) { sFwsSim.RemoveAlarm(sFwsSim.WakeupAlarm); sFwsSim.WakeupAlarm = AlarmHandle.kInvalidHandle; }
            else if (sFwsSim != null) sFwsSim.InteractionQueue.CancelAllInteractions();
            if (sFwsCareer != null) FwsSet(sFwsCareer, typeof(Occupation), "mIsSpecialWorkTime", false);
            foreach (GameObject o in sFwsMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFwsMade.Clear();
            sFwsSim = null; sFwsCareer = null; sFwsClock = null; sFwsWhat = null; sFwsBug = sFwsLent = false;
            sFwsSet = false; sFwsBase = null;
        }
    }
}
