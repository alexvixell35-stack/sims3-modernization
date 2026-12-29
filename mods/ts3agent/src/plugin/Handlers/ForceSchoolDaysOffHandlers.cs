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

namespace Ts3Agent
{
    // Forced repros for docs/11203 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // An NPC child or teen; the clock goes forward to the hour in question, then EA's own method is called.
    public static partial class Handlers
    {
        static void RegisterForceSchoolDaysOff()
        {
            Dispatcher.Register("snownobus_force", delegate (Args a) { return FsdqRun(a, 0); });
            Dispatcher.Register("clubdayoff_force", delegate (Args a) { return FsdqRun(a, 1); });
            Dispatcher.Register("latejobcurfew_force", delegate (Args a) { return FsdqRun(a, 2); });
        }

        static readonly string[] kFsdqSwitch = { "snownobus", "clubdayoff", "latejobcurfew" };
        static readonly int[] kFsdqWould = { 99050, 99053, 99056 };
        const BindingFlags kFsdqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsdqBase;
        static bool sFsdqSet;
        delegate bool FsdqTestFn();
        static Sim sFsdqSim;
        static School sFsdqSchool;
        static bool sFsdqClub, sFsdqMoved, sFsdqBug;
        static Vector3 sFsdqAt;
        static string sFsdqText;
        static float sFsdqSnowWas;
        static DateAndTime sFsdqSnowAt;

        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsdqPick(params Sim[] not)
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
        static T FsdqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsdqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsdqMade = new List<GameObject>();
        delegate void FsdqVoidFn();
        static object FsdqGet(object o, Type t, string f) { return t.GetField(f, kFsdqAll).GetValue(o); }
        static void FsdqSet(object o, Type t, string f, object v) { t.GetField(f, kFsdqAll).SetValue(o, v); }
        static Delegate FsdqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsdqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsdqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsdqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static void FsdqPupil()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.IsNPC && s.SimDescription.Child && s.School != null && s.LotHome != null && s.LotCurrent == s.LotHome) { sFsdqSim = s; sFsdqSchool = s.School; return; }
            throw new McpException("no NPC child at home with a school in this town");
        }

        // EA's own clock step, up to a week ahead
        static void FsdqClock(int hour, FsdqTestFn day)
        {
            for (int i = 0; i < 24 * 7; i++) { if (SimClock.Hours24 == hour && day()) return; SimClock.AddOneHour(); }
            throw new McpException("no such day this week");
        }

        // Heavy snow on the ground, an hour old, while EA decides
        static void FsdqSnow(bool on)
        {
            object m = typeof(Sims3.Gameplay.Seasons.SeasonsManager).GetField("sInstance", kFsdqAll).GetValue(null);
            if (m == null) throw new McpException("snownobus_force: Seasons is not installed");
            object ground = FsdqGet(m, m.GetType(), "mTerrainCoverManager"), sky = FsdqGet(m, m.GetType(), "mWeatherManager");
            if (on)
            {
                sFsdqSnowWas = (float)FsdqGet(ground, ground.GetType(), "mSnowLevelValue");
                sFsdqSnowAt = (DateAndTime)FsdqGet(sky, sky.GetType(), "mLastHeavySnowTime");
                FsdqSet(ground, ground.GetType(), "mSnowLevelValue", 1000f);
                FsdqSet(sky, sky.GetType(), "mLastHeavySnowTime", SimClock.CurrentTime());
                return;
            }
            FsdqSet(ground, ground.GetType(), "mSnowLevelValue", sFsdqSnowWas);
            FsdqSet(sky, sky.GetType(), "mLastHeavySnowTime", sFsdqSnowAt);
        }

        static object FsdqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsdqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsdqUndo(); sFsdqSet = true; FsdqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsdqSet; FsdqUndo(); return r; }
            if (!sFsdqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 99058) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsdqBase = (int[])c.Clone(); FsdqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsdqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsdqWould[part];
            int would = c[ws] - sFsdqBase[ws], fixd = c[ws + 1] - sFsdqBase[ws + 1], err = c[ws + 2] - sFsdqBase[ws + 2];
            bool bug;
            string detail = FsdqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsdqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsdqSwitch[part];
            switch (sw)
            {
                case "snownobus":
                {
                    FsdqPupil();
                    FsdqClock(7, delegate { return (sFsdqSchool.DaysOfWeekToWork & SimClock.CurrentDayOfWeek) != 0 && !Sims3.Gameplay.Seasons.HolidayManager.Instance.IsThisDayAHoliday(SimClock.CurrentTime()); });
                    DateAndTime lesson = SimClock.CurrentTime();
                    lesson.Ticks += SimClock.ConvertToTicks(2.1f, TimeUnit.Hours);
                    sFsdqSchool = null;  // the first child may have a day off, or a bus: EA's method then does something else
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (sFsdqSchool == null && s != null && !s.HasBeenDestroyed && s.IsHuman && s.IsNPC && s.SimDescription.Child && s.School != null && s.School.PickUpCarpool == null && s.School.IsWorkHour(lesson)) { sFsdqSim = s; sFsdqSchool = s.School; }
                    if (sFsdqSchool == null) throw new McpException("snownobus_force: no child has lessons today and comes without a bus");
                    break;
                }
                case "clubdayoff":
                {
                    FsdqPupil();
                    if (sFsdqSim.LotCurrent != sFsdqSim.LotHome) throw new McpException("clubdayoff_force: the child is not at home");
                    if (sFsdqSchool.AfterschoolActivities == null || sFsdqSchool.AfterschoolActivities.Count == 0) { AfterschoolActivity.AddNewActivity(sFsdqSim, AfterschoolActivityType.Scouts); sFsdqClub = true; }
                    FsdqClock(15, delegate { return AfterschoolActivity.HasAfterschoolActivityOnDays(sFsdqSim, SimClock.CurrentDayOfWeek); });
                    break;
                }
                case "latejobcurfew":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.IsNPC && s.SimDescription.Teen && s.LotHome != null && s.CareerManager != null && s.CareerManager.Occupation == null && s.Parent == null) { sFsdqSim = s; break; }
                    if (sFsdqSim == null) throw new McpException("latejobcurfew_force: no NPC teen without a job in this town");
                    Lot park = null;
                    foreach (Lot l in LotManager.AllLots)
                        if (l != null && !l.IsWorldLot && !l.IsResidentialLot && !l.IsHouseboatLot())
                        {
                            bool family = false;
                            foreach (Sim o in l.GetSims()) if (o.LotHome == sFsdqSim.LotHome) family = true;
                            if (!family) { park = l; break; }
                        }
                    if (park == null) throw new McpException("latejobcurfew_force: no community lot");
                    FsdqClock(1, delegate { return true; });
                    sFsdqSim.SetObjectToReset();  // an action with something at home still counts as supervised
                    sFsdqAt = sFsdqSim.Position; sFsdqMoved = true;
                    Vector3 spot = park.GetRandomPosition(false, true, TerrainType.LotTerrain, 0);
                    if (spot == Vector3.Invalid) throw new McpException("latejobcurfew_force: no free place on " + park.Name + "; run setup again");
                    sFsdqSim.SetPosition(spot);
                    break;
                }
            }
        }

        static void FsdqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsdqSwitch[part];
            switch (sw)
            {
                case "snownobus":
                {
                    FsdqSnow(true);
                    try { ((FsdqVoidFn)FsdqFn(typeof(FsdqVoidFn), sFsdqSchool, typeof(School), "RegularWorkDayTwoHourBeforeStartAlarmHandler"))(); }
                    finally { FsdqSnow(false); }
                    sFsdqText = sFsdqSchool.IsSnowDay ? "" : "NO SNOW DAY, " + SimClock.CurrentTime() + ", snow level " + Sims3.Gameplay.Seasons.SeasonsManager.CurrentSnowLevel;
                    AlarmHandle go = (AlarmHandle)FsdqGet(sFsdqSchool, typeof(Occupation), "mRegularWorkDayGoToWorkHandle");
                    sFsdqBug = go != AlarmHandle.kInvalidHandle;
                    AlarmManager.Global.RemoveAlarm(go);
                    FsdqSet(sFsdqSchool, typeof(Occupation), "mRegularWorkDayGoToWorkHandle", AlarmHandle.kInvalidHandle);
                    break;
                }
                case "clubdayoff":
                {
                    FsdqSet(sFsdqSchool, typeof(Occupation), "mTookDayOff", true);  // as on a day of vacation
                    ((FsdqVoidFn)FsdqFn(typeof(FsdqVoidFn), sFsdqSchool, typeof(School), "RegularWorkDayEndAlarmHandler"))();
                    sFsdqText = sFsdqSchool.GetHoursUntilWorkString();
                    sFsdqBug = sFsdqText == Career.LocalizeCareerString(sFsdqSim.IsFemale, "MissingAfterschoolActivity");
                    break;
                }
                case "latejobcurfew":
                {
                    // The first teen on the first community lot where EA counts nobody as with him: an action of the teen or a relative there can be in the way
                    foreach (Sim t in new List<Sim>(Sims3.Gameplay.Queries.GetObjects<Sim>()))
                    {
                        if (sFsdqSim.LotCurrent != null && !sFsdqSim.LotCurrent.IsWorldLot && !sFsdqSim.IsSupervised()) break;
                        if (t == null || t.HasBeenDestroyed || !t.InWorld || !t.IsHuman || !t.IsNPC || !t.SimDescription.Teen || t.LotHome == null || t.CareerManager == null || t.CareerManager.Occupation != null || t.Parent != null) continue;
                        sFsdqSim.SetPosition(sFsdqAt);
                        sFsdqSim = t; sFsdqAt = t.Position;
                        foreach (Lot l in LotManager.AllLots)
                        {
                            if (l == null || l.IsWorldLot || l.IsResidentialLot || l.IsHouseboatLot()) continue;
                            Vector3 other = l.GetRandomPosition(false, true, TerrainType.LotTerrain, 0);
                            if (other == Vector3.Invalid) continue;
                            t.SetPosition(other);
                            if (t.LotCurrent != null && !t.LotCurrent.IsWorldLot && !t.IsSupervised()) break;
                        }
                    }
                    if (sFsdqSim.LotCurrent == null || sFsdqSim.LotCurrent.IsWorldLot || sFsdqSim.IsSupervised()) throw new McpException("latejobcurfew_force: EA counts the teen as supervised without a job (a friend, a parent or home); run setup again");
                    // a job that ended at 23:00 last night, only for this one question
                    Career job = (Career)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Sims3.Gameplay.Careers.Business));
                    CareerLevel level = (CareerLevel)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(CareerLevel));
                    FsdqSet(level, typeof(CareerLevel), "mIsSupervised", true);
                    FsdqSet(level, typeof(CareerLevel), "mIsSupervisedDowntown", true);
                    foreach (string n in new string[] { "StartTime", "DowntownStartTime" }) FsdqSet(level, typeof(CareerLevel), n, 17f);
                    foreach (string n in new string[] { "DayLength", "DowntownDayLength" }) FsdqSet(level, typeof(CareerLevel), n, 6f);
                    job.OwnerDescription = sFsdqSim.SimDescription;
                    FsdqSet(job, typeof(Career), "mCurLevel", level);
                    FsdqSet(job, typeof(Career), "mHoursToReachWork", new float[] { 0.5f });
                    FieldInfo f = typeof(CareerManager).GetField("mJob", kFsdqAll);
                    f.SetValue(sFsdqSim.CareerManager, job);
                    try { sFsdqBug = sFsdqSim.IsSupervised(); }
                    finally { f.SetValue(sFsdqSim.CareerManager, null); }
                    break;
                }
            }
        }

        static string FsdqRead(int part, out bool bug)
        {
            bug = sFsdqBug;
            if (part == 0) return "a snow day for a child without a bus: the trip to school is planned anyway " + bug + " " + sFsdqText;
            if (part == 1) return "a child with a club after a day off, 15:00: the panel says '" + sFsdqText.Replace("\"", "") + "'";
            return "a teen at a park at 1:00, his job ended at 23:00: free from the curfew " + bug;
        }

        static void FsdqUndo()
        {
            if (sFsdqClub && sFsdqSchool != null) sFsdqSchool.ClearAllAfterschoolActivities();
            if (sFsdqSchool != null) sFsdqSchool.IsSnowDay = false;
            if (sFsdqMoved && sFsdqSim != null && !sFsdqSim.HasBeenDestroyed) sFsdqSim.SetPosition(sFsdqAt);
            sFsdqClub = sFsdqMoved = sFsdqBug = false; sFsdqSim = null; sFsdqSchool = null; sFsdqText = "";
            sFsdqSet = false; sFsdqBase = null;
        }
    }
}
