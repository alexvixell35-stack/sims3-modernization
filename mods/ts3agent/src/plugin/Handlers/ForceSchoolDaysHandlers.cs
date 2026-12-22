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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Miscellaneous;

namespace Ts3Agent
{
    // Forced repros for docs/9702 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sims are NPC pupils; undo gives everything back.
    public static partial class Handlers
    {
        static void RegisterForceSchoolDays()
        {
            Dispatcher.Register("schoolmovekeep_force", delegate (Args a) { return FsdRun(a, 0); });
            Dispatcher.Register("homeworkbed_force", delegate (Args a) { return FsdRun(a, 1); });
            Dispatcher.Register("homeworkwithcount_force", delegate (Args a) { return FsdRun(a, 2); });
            Dispatcher.Register("schoolstaylate_force", delegate (Args a) { return FsdRun(a, 3); });
            Dispatcher.Register("schoolclubdone_force", delegate (Args a) { return FsdRun(a, 4); });
            Dispatcher.Register("schoolresetday_force", delegate (Args a) { return FsdRun(a, 5); });
            Dispatcher.Register("detentionhome_force", delegate (Args a) { return FsdRun(a, 6); });
        }

        static readonly string[] kFsdSwitch = { "schoolmovekeep", "homeworkbed", "homeworkwithcount", "schoolstaylate", "schoolclubdone", "schoolresetday", "detentionhome" };
        static readonly int[] kFsdWould = { 84040, 84043, 84046, 84049, 84052, 84055, 84058 };
        const BindingFlags kFsdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsdBase;
        static bool sFsdSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsdPick(params Sim[] not)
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
        static T FsdObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsdMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsdMade = new List<GameObject>();
        delegate void FsdVoidFn();
        static object FsdGet(object o, Type t, string f) { return t.GetField(f, kFsdAll).GetValue(o); }
        static void FsdSet(object o, Type t, string f, object v) { t.GetField(f, kFsdAll).SetValue(o, v); }
        static Delegate FsdFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsdAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsdMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsdAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FsdLoopFn(StateMachineClient smc, InteractionInstance.LoopData d);
        delegate AfterschoolActivity FsdClubFn(Sim actor, School school, ISchoolRabbitHole hole, ref bool has);
        static Sim sFsdPupil;
        static CareerLocation sFsdLoc;
        static Bed sFsdBed;
        static EventListener sFsdListen;
        static List<AfterschoolActivity> sFsdClubs;
        static List<AfterschoolActivityType> sFsdDone;
        static float sFsdPerf = float.MaxValue;
        static int sFsdCount;
        static bool sFsdBug, sFsdLent;
        static string sFsdWhat;

        static bool FsdGood(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && (s.SimDescription.Child || s.SimDescription.Teen) && s.School != null && s.School.CareerLoc != null && s.School.CareerLoc.Owner != null && s.School.CurLevel != null;
        }

        // An NPC pupil who is not in school now.
        static Sim FsdPupil(bool stop)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (FsdGood(s) && !s.School.IsAtWork && s.RabbitHoleCurrent == null)
                {
                    if (stop) s.InteractionQueue.CancelAllInteractions();
                    return sFsdPupil = s;
                }
            throw new McpException("no NPC pupil outside of school (try another hour)");
        }

        static object FsdRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsdSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsdUndo(); sFsdSet = true; FsdSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsdSet; FsdUndo(); return r; }
            if (!sFsdSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 84060) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsdBase = (int[])c.Clone(); FsdTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsdBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsdWould[part];
            int would = c[ws] - sFsdBase[ws], fixd = c[ws + 1] - sFsdBase[ws + 1], err = c[ws + 2] - sFsdBase[ws + 2];
            bool bug;
            string detail = FsdRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsdSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsdSwitch[part];
            switch (sw)
            {
                case "schoolmovekeep":
                {
                    Sim s = FsdPupil(false);
                    School c = s.School;
                    sFsdLoc = c.CareerLoc;
                    sFsdPerf = c.Performance;
                    FsdSet(c, typeof(Career), "mPerformance", 77f);
                    break;
                }
                case "homeworkbed":
                {
                    Sim s = null;
                    foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (!FsdGood(o) || o.LotHome == null || o.LotCurrent != o.LotHome || o.School.IsAtWork || o.IsSleeping || o.HasTrait(TraitNames.CouchPotato) || o.HasTrait(TraitNames.Rebellious) || o.HasTrait(TraitNames.Slob)) continue;
                        foreach (Bed b in o.LotHome.GetObjects<Bed>()) if (b.CanBeUsedAsBed && !b.InUse && !b.InInventory) { sFsdBed = b; break; }
                        if (sFsdBed != null) { s = o; break; }
                    }
                    if (s == null) throw new McpException("homeworkbed_force: no NPC pupil at home next to a free bed");
                    sFsdPupil = s;
                    s.InteractionQueue.CancelAllInteractions();
                    s.Motives.MaxEverything();
                    s.Motives.SetValue(CommodityKind.Energy, -20f);
                    s.School.AddHomeworkToStudent(false);
                    if (!s.Inventory.Contains(s.School.OwnersHomework)) throw new McpException("homeworkbed_force: the homework is not in the pocket");
                    s.School.OwnersHomework.PercentComplete = 0f;
                    break;
                }
                case "homeworkwithcount":
                {
                    Sim s = FsdPupil(true);
                    s.School.AddHomeworkToStudent(false);
                    s.School.OwnersHomework.PercentComplete = 99.99f;
                    sFsdCount = 0;
                    sFsdListen = EventTracker.AddListener(EventTypeId.kDidHomework, delegate (Event e) { if (e.Actor == sFsdPupil) sFsdCount++; return ListenerAction.Keep; });
                    break;
                }
                case "schoolstaylate":
                {
                    Sim s = FsdPupil(true);
                    ISchoolRabbitHole h = s.School.CareerLoc.Owner as ISchoolRabbitHole;
                    if (h == null) throw new McpException("schoolstaylate_force: this school has no clubs (Generations is not installed)");
                    h.HasAfterschoolActivityToday = true;  // left over from a day on which the child of the household did not finish the club
                    break;
                }
                case "schoolclubdone":
                {
                    Sim s = FsdPupil(true);
                    School c = s.School;
                    sFsdClubs = c.AfterschoolActivities; sFsdDone = c.CompletedAfterschoolActivityRecitals;
                    AfterschoolActivityType k = s.SimDescription.Child ? AfterschoolActivityType.Ballet : AfterschoolActivityType.DramaClub;
                    AfterschoolActivity a = new AfterschoolActivity(k);
                    a.DaysForActivity = DaysOfTheWeek.All;
                    c.AfterschoolActivities = new List<AfterschoolActivity>();
                    c.AfterschoolActivities.Add(a);
                    c.CompletedAfterschoolActivityRecitals = new List<AfterschoolActivityType>();
                    c.CompletedAfterschoolActivityRecitals.Add(k);
                    sFsdLent = true;
                    break;
                }
                case "schoolresetday":
                {
                    Sim s = FsdPupil(true);
                    if (s.RabbitHoleCurrent != null) throw new McpException("schoolresetday_force: the pupil is in a building");
                    sFsdPerf = s.School.Performance;
                    FsdSet(s.School, typeof(Career), "mPerformance", 100f);
                    FsdSet(s.School, typeof(School), "mConsecutiveDaysWithA", 1);
                    break;
                }
            }
        }

        static void FsdTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsdSwitch[part];
            switch (sw)
            {
                case "schoolmovekeep":
                {
                    School c = sFsdPupil.School;
                    sFsdLoc.Workers.Remove(sFsdPupil.SimDescription);
                    c.CareerLoc = null;  // the building was deleted
                    CareerManager.FixUpCareersAndCareerLocations();  // the player leaves build mode; a school is there
                    School now = sFsdPupil.School;
                    if (now == null || now == c) throw new McpException("schoolmovekeep_force: the pupil got no new school");
                    sFsdBug = now.Performance < 70f;
                    sFsdWhat = "the grade is gone in the new building " + sFsdBug;
                    break;
                }
                case "homeworkbed":
                {
                    InteractionInstance bed = BedSleep.Singleton.CreateInstance(sFsdBed, sFsdPupil, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    bool goes = bed.Test();  // the question EA asks before the sleep goes into the queue
                    sFsdBug = goes;
                    sFsdWhat = "goes to bed with the homework undone " + goes;
                    break;
                }
                case "homeworkwithcount":
                {
                    Type t = typeof(Homework).GetNestedType("DoHomeworkWith", kFsdAll);
                    InteractionInstance with = FsdMake(t, sFsdPupil.School.OwnersHomework, sFsdPupil);
                    InteractionInstance.LoopData d = new InteractionInstance.LoopData();
                    d.mDeltaTime = 1f;
                    ((FsdLoopFn)FsdFn(typeof(FsdLoopFn), with, t, "LoopDel"))(null, d);  // one step, which finishes it
                    if (!sFsdPupil.School.OwnersHomework.IsComplete()) throw new McpException("homeworkwithcount_force: the homework is not finished");
                    sFsdBug = sFsdCount == 0;
                    sFsdWhat = "homework done together did not count " + sFsdBug;
                    break;
                }
                case "schoolstaylate":
                {
                    ISchoolRabbitHole h = (ISchoolRabbitHole)sFsdPupil.School.CareerLoc.Owner;
                    bool has = false;
                    ((FsdClubFn)FsdFn(typeof(FsdClubFn), FsdMake(typeof(GoToSchoolInRabbitHole), sFsdPupil.School.CareerLoc.Owner, sFsdPupil), typeof(GoToSchoolInRabbitHole), "GetAfterschoolActivity"))(sFsdPupil, sFsdPupil.School, h, ref has);
                    sFsdBug = h.HasAfterschoolActivityToday;
                    h.HasAfterschoolActivityToday = false;
                    sFsdWhat = "townies would stay for a club nobody attends " + sFsdBug;
                    break;
                }
                case "schoolclubdone":
                {
                    sFsdBug = AfterschoolActivity.HasAfterschoolActivityOnDays(sFsdPupil, SimClock.CurrentDayOfWeek);
                    sFsdWhat = "a finished club still counts for today " + sFsdBug;
                    break;
                }
                case "schoolresetday":
                {
                    sFsdPupil.School.FinishWorking();  // what a reset does while the pupil drives to school
                    int days = sFsdPupil.School.ConsecutiveDaysWithA;
                    sFsdBug = days > 1;
                    sFsdWhat = "the reset counts as a school day " + sFsdBug;
                    break;
                }
                case "detentionhome":
                {
                    throw new McpException("no forced repro");
                    break;
                }
            }
        }

        static string FsdRead(int part, out bool bug)
        {
            bug = sFsdBug;
            return sFsdWhat;
        }

        static void FsdUndo()
        {
            if (sFsdListen != null) EventTracker.RemoveListener(sFsdListen);
            if (sFsdPupil != null && !sFsdPupil.HasBeenDestroyed && sFsdPupil.School != null)
            {
                if (sFsdPerf != float.MaxValue) FsdSet(sFsdPupil.School, typeof(Career), "mPerformance", sFsdPerf);
                if (sFsdLent) { sFsdPupil.School.AfterschoolActivities = sFsdClubs; sFsdPupil.School.CompletedAfterschoolActivityRecitals = sFsdDone; }
                sFsdPupil.InteractionQueue.CancelAllInteractions();
            }
            sFsdPupil = null; sFsdLoc = null; sFsdBed = null; sFsdListen = null; sFsdClubs = null; sFsdDone = null; sFsdPerf = float.MaxValue; sFsdCount = 0; sFsdWhat = null; sFsdBug = sFsdLent = false;
            sFsdSet = false; sFsdBase = null;
        }
    }
}
