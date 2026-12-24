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
using Sims3.Gameplay.Seasons;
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
            Dispatcher.Register("schoolmovekeep_force", delegate (Args a) { return FsdwRun(a, 0); });
            Dispatcher.Register("homeworkbed_force", delegate (Args a) { return FsdwRun(a, 1); });
            Dispatcher.Register("homeworkwithcount_force", delegate (Args a) { return FsdwRun(a, 2); });
            Dispatcher.Register("schoolstaylate_force", delegate (Args a) { return FsdwRun(a, 3); });
            Dispatcher.Register("schoolclubdone_force", delegate (Args a) { return FsdwRun(a, 4); });
            Dispatcher.Register("schoolresetday_force", delegate (Args a) { return FsdwRun(a, 5); });
            Dispatcher.Register("detentionhome_force", delegate (Args a) { return FsdwRun(a, 6); });
        }

        static readonly string[] kFsdwSwitch = { "schoolmovekeep", "homeworkbed", "homeworkwithcount", "schoolstaylate", "schoolclubdone", "schoolresetday", "detentionhome" };
        static readonly int[] kFsdwWould = { 84040, 84043, 84046, 84049, 84052, 84055, 84058 };
        const BindingFlags kFsdwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsdwBase;
        static bool sFsdwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsdwPick(params Sim[] not)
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
        static T FsdwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsdwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsdwMade = new List<GameObject>();
        delegate void FsdwVoidFn();
        static object FsdwGet(object o, Type t, string f) { return t.GetField(f, kFsdwAll).GetValue(o); }
        static void FsdwSet(object o, Type t, string f, object v) { t.GetField(f, kFsdwAll).SetValue(o, v); }
        static Delegate FsdwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsdwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsdwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsdwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FsdwLoopFn(StateMachineClient smc, InteractionInstance.LoopData d);
        delegate AfterschoolActivity FsdwClubFn(Sim actor, School school, ISchoolRabbitHole hole, ref bool has);
        static Sim sFsdwPupil;
        static CareerLocation sFsdwLoc;
        static EventListener sFsdwListen;
        static List<AfterschoolActivity> sFsdwClubs;
        static List<AfterschoolActivityType> sFsdwDone;
        static float sFsdwPerf = float.MaxValue;
        static int sFsdwCount;
        static bool sFsdwBug, sFsdwLent;
        static string sFsdwWhat;

        static bool FsdwGood(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && (s.SimDescription.Child || s.SimDescription.Teen) && s.School != null && s.School.CareerLoc != null && s.School.CareerLoc.Owner != null && s.School.CurLevel != null;
        }

        // An NPC pupil who is not in school now.
        static Sim FsdwPupil(bool stop)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (FsdwGood(s) && !s.School.IsAtWork && s.RabbitHoleCurrent == null)
                {
                    if (stop) s.InteractionQueue.CancelAllInteractions();
                    return sFsdwPupil = s;
                }
            throw new McpException("no NPC pupil outside of school (try another hour)");
        }

        static object FsdwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsdwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsdwUndo(); sFsdwSet = true; FsdwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsdwSet; FsdwUndo(); return r; }
            if (!sFsdwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 84060) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsdwBase = (int[])c.Clone(); FsdwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsdwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsdwWould[part];
            int would = c[ws] - sFsdwBase[ws], fixd = c[ws + 1] - sFsdwBase[ws + 1], err = c[ws + 2] - sFsdwBase[ws + 2];
            bool bug;
            string detail = FsdwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsdwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsdwSwitch[part];
            switch (sw)
            {
                case "schoolmovekeep":
                {
                    Sim s = FsdwPupil(false);
                    School c = s.School;
                    sFsdwLoc = c.CareerLoc;
                    sFsdwPerf = c.Performance;
                    FsdwSet(c, typeof(Career), "mPerformance", 77f);
                    break;
                }
                case "homeworkbed":
                {
                    // all in the trigger, in one command
                    break;
                }
                case "homeworkwithcount":
                {
                    Sim s = FsdwPupil(true);
                    s.School.AddHomeworkToStudent(false);
                    s.School.OwnersHomework.PercentComplete = 99.99f;
                    sFsdwCount = 0;
                    sFsdwListen = EventTracker.AddListener(EventTypeId.kDidHomework, delegate (Event e) { if (e.Actor == sFsdwPupil) sFsdwCount++; return ListenerAction.Keep; });
                    break;
                }
                case "schoolstaylate":
                {
                    Sim s = FsdwPupil(true);
                    ISchoolRabbitHole h = s.School.CareerLoc.Owner as ISchoolRabbitHole;
                    if (h == null) throw new McpException("schoolstaylate_force: this school has no clubs (Generations is not installed)");
                    h.HasAfterschoolActivityToday = true;  // left over from a day on which the child of the household did not finish the club
                    break;
                }
                case "schoolclubdone":
                {
                    Sim s = FsdwPupil(true);
                    School c = s.School;
                    sFsdwClubs = c.AfterschoolActivities; sFsdwDone = c.CompletedAfterschoolActivityRecitals;
                    AfterschoolActivityType k = s.SimDescription.Child ? AfterschoolActivityType.Ballet : AfterschoolActivityType.DramaClub;
                    AfterschoolActivity a = new AfterschoolActivity(k);
                    a.DaysForActivity = DaysOfTheWeek.All;
                    c.AfterschoolActivities = new List<AfterschoolActivity>();
                    c.AfterschoolActivities.Add(a);
                    c.CompletedAfterschoolActivityRecitals = new List<AfterschoolActivityType>();
                    c.CompletedAfterschoolActivityRecitals.Add(k);
                    sFsdwLent = true;
                    break;
                }
                case "schoolresetday":
                {
                    Sim s = FsdwPupil(true);
                    if (s.RabbitHoleCurrent != null) throw new McpException("schoolresetday_force: the pupil is in a building");
                    sFsdwPerf = s.School.Performance;
                    FsdwSet(s.School, typeof(Career), "mPerformance", 100f);
                    FsdwSet(s.School, typeof(School), "mConsecutiveDaysWithA", 1);
                    break;
                }
            }
        }

        static void FsdwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsdwSwitch[part];
            switch (sw)
            {
                case "schoolmovekeep":
                {
                    School c = sFsdwPupil.School;
                    sFsdwLoc.Workers.Remove(sFsdwPupil.SimDescription);
                    c.CareerLoc = null;  // the building was deleted
                    CareerManager.FixUpCareersAndCareerLocations();  // the player leaves build mode; a school is there
                    School now = sFsdwPupil.School;
                    if (now == null || now == c) throw new McpException("schoolmovekeep_force: the pupil got no new school");
                    sFsdwBug = now.Performance < 70f;
                    sFsdwWhat = "the grade is gone in the new building " + sFsdwBug;
                    break;
                }
                case "homeworkbed":
                {
                    FsdwBedTime();
                    break;
                }
                case "homeworkwithcount":
                {
                    Type t = typeof(Homework).GetNestedType("DoHomeworkWith", kFsdwAll);
                    InteractionInstance with = FsdwMake(t, sFsdwPupil.School.OwnersHomework, sFsdwPupil);
                    InteractionInstance.LoopData d = new InteractionInstance.LoopData();
                    d.mDeltaTime = 1f;
                    ((FsdwLoopFn)FsdwFn(typeof(FsdwLoopFn), with, t, "LoopDel"))(null, d);  // one step, which finishes it
                    if (!sFsdwPupil.School.OwnersHomework.IsComplete()) throw new McpException("homeworkwithcount_force: the homework is not finished");
                    sFsdwBug = sFsdwCount == 0;
                    sFsdwWhat = "homework done together did not count " + sFsdwBug;
                    break;
                }
                case "schoolstaylate":
                {
                    ISchoolRabbitHole h = (ISchoolRabbitHole)sFsdwPupil.School.CareerLoc.Owner;
                    bool has = false;
                    ((FsdwClubFn)FsdwFn(typeof(FsdwClubFn), FsdwMake(typeof(GoToSchoolInRabbitHole), sFsdwPupil.School.CareerLoc.Owner, sFsdwPupil), typeof(GoToSchoolInRabbitHole), "GetAfterschoolActivity"))(sFsdwPupil, sFsdwPupil.School, h, ref has);
                    sFsdwBug = h.HasAfterschoolActivityToday;
                    h.HasAfterschoolActivityToday = false;
                    sFsdwWhat = "townies would stay for a club nobody attends " + sFsdwBug;
                    break;
                }
                case "schoolclubdone":
                {
                    sFsdwBug = AfterschoolActivity.HasAfterschoolActivityOnDays(sFsdwPupil, SimClock.CurrentDayOfWeek);
                    sFsdwWhat = "a finished club still counts for today " + sFsdwBug;
                    break;
                }
                case "schoolresetday":
                {
                    sFsdwPupil.School.FinishWorking();  // what a reset does while the pupil drives to school
                    int days = sFsdwPupil.School.ConsecutiveDaysWithA;
                    sFsdwBug = days > 1;
                    sFsdwWhat = "the reset counts as a school day " + sFsdwBug;
                    break;
                }
                case "detentionhome":
                {
                    throw new McpException("no forced repro");
                    break;
                }
            }
        }

        // SIMULATED evening: a pupil at home with sleepy energy, the other needs filled, homework not done and a school day tomorrow gets EA's
        // question before a sleep by free will. All in one command, so nobody starts anything in between; then everything is as before.
        static void FsdwBedTime()
        {
            FieldInfo asked = null;  // the fix asks each pupil once an evening; both arms may get the same one
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                if (t != null) asked = t.GetField("sSdyAsked", kFsdwAll);
            }
            if (asked == null) throw new McpException("homeworkbed_force: ts3fixes is not loaded or too old");
            Dictionary<ulong, int> done = (Dictionary<ulong, int>)asked.GetValue(null);
            HolidayManager hm = HolidayManager.Instance;
            object holiday = hm == null ? null : FsdwGet(hm, typeof(HolidayManager), "mCurrentHoliday");
            CommodityKind[] needs = { CommodityKind.Hunger, CommodityKind.Bladder, CommodityKind.Hygiene, CommodityKind.Fun, CommodityKind.Social, CommodityKind.Energy };
            Type queue = typeof(Sims3.Gameplay.ActorSystems.InteractionQueue);
            FieldInfo at = typeof(GameObject).GetField("mLotCurrent", kFsdwAll), asleep = typeof(Sim).GetField("mIsSleeping", kFsdwAll), orders = queue.GetField("mInteractionList", kFsdwAll), busy = queue.GetField("mIsHeadInteractionActive", kFsdwAll);
            int pupils = 0, home = 0, stressed = 0, noBed = 0;
            foreach (Sim s in new List<Sim>(Sims3.Gameplay.Queries.GetObjects<Sim>()))
            {
                if (!FsdwGood(s) || s.SimDescription.CreatedSim != s || s.Motives == null || s.InteractionQueue == null || s.LotHome == null || s.Inventory == null) continue;
                pupils++;
                if (s.HasTrait(TraitNames.CouchPotato) || s.HasTrait(TraitNames.Rebellious) || s.HasTrait(TraitNames.Slob) || Sims3.Gameplay.Situations.Party.GetIsGuestOrHostAtAParty(s) != null) continue;
                home++;
                object lotWas = at.GetValue(s), sleepWas = asleep.GetValue(s), ordersWas = orders.GetValue(s.InteractionQueue), busyWas = busy.GetValue(s.InteractionQueue);
                float[] was = new float[needs.Length];
                CareerLevel level = s.School.CurLevel;
                DaysOfTheWeek days = level.DaysToWork;
                ulong id = s.SimDescription.SimDescriptionId;
                int evening;
                bool had = done.TryGetValue(id, out evening);
                for (int i = 0; i < needs.Length; i++) was[i] = s.Motives.GetValue(needs[i]);
                try
                {
                    // the pupil counts as at home, awake and with nothing to do, wherever he is and whatever he does
                    at.SetValue(s, s.LotHome);
                    asleep.SetValue(s, false);
                    orders.SetValue(s.InteractionQueue, new List<InteractionInstance>());
                    busy.SetValue(s.InteractionQueue, false);
                    if (s.LotCurrent != s.LotHome) throw new McpException("homeworkbed_force: the pupil does not count as at home");
                    for (int i = 0; i < needs.Length; i++) s.Motives.SetValue(needs[i], needs[i] == CommodityKind.Energy ? -70f : 90f);  // -60 to -79 is EA's "Sleepy"; below that the fix leaves a tired pupil alone
                    if (!s.Motives.IsSleepy() || s.Motives.StressInteractionTest() || s.BuffManager.HasElement(BuffNames.Tired) || s.BuffManager.HasElement(BuffNames.Exhausted)) { stressed++; continue; }
                    InteractionInstance bed = null;
                    foreach (Bed b in s.LotHome.GetObjects<Bed>())
                    {
                        if (b.InUse || b.InInventory) continue;
                        InteractionInstance i = BedSleep.Singleton.CreateInstance(b, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                        InteractionInstanceParameters p = i.GetInteractionParameters();
                        GreyedOutTooltipCallback tip = null;
                        if (i.InteractionDefinition.Test(ref p, ref tip) == InteractionTestResult.Pass) { bed = i; break; }  // his own or a free bed, he may enter the room: EA's test without our hook
                    }
                    if (bed == null) { noBed++; continue; }
                    s.School.AddHomeworkToStudent(false);
                    Homework h = s.School.OwnersHomework;
                    if (h == null || !s.Inventory.Contains(h)) throw new McpException("homeworkbed_force: the homework is not in the pocket");
                    h.PercentComplete = 0f;
                    FsdwSet(level, typeof(CareerLevel), "DaysToWork", DaysOfTheWeek.All);
                    if (hm != null) FsdwSet(hm, typeof(HolidayManager), "mCurrentHoliday", null);
                    done.Remove(id);
                    sFsdwPupil = s;
                    bool goes = bed.Test();  // the question EA asks before the sleep goes into the queue
                    sFsdwBug = goes;
                    sFsdwWhat = "goes to bed with the homework undone " + goes;
                    return;
                }
                finally
                {
                    orders.SetValue(s.InteractionQueue, ordersWas);
                    busy.SetValue(s.InteractionQueue, busyWas);
                    asleep.SetValue(s, sleepWas);
                    at.SetValue(s, lotWas);
                    FsdwSet(level, typeof(CareerLevel), "DaysToWork", days);
                    if (hm != null) FsdwSet(hm, typeof(HolidayManager), "mCurrentHoliday", holiday);
                    if (had) done[id] = evening; else done.Remove(id);
                    for (int i = 0; i < needs.Length; i++) s.Motives.SetValue(needs[i], was[i]);
                }
            }
            throw new McpException("homeworkbed_force setup: no pupil fits (" + pupils + " NPC pupils in town, " + home + " without a trait or party that stops the homework, " + stressed + " of them cannot be made sleepy, " + noBed + " without a bed EA lets them use)");
        }

        static string FsdwRead(int part, out bool bug)
        {
            bug = sFsdwBug;
            return sFsdwWhat;
        }

        static void FsdwUndo()
        {
            if (sFsdwListen != null) EventTracker.RemoveListener(sFsdwListen);
            if (sFsdwPupil != null && !sFsdwPupil.HasBeenDestroyed && sFsdwPupil.School != null)
            {
                if (sFsdwPerf != float.MaxValue) FsdwSet(sFsdwPupil.School, typeof(Career), "mPerformance", sFsdwPerf);
                if (sFsdwLent) { sFsdwPupil.School.AfterschoolActivities = sFsdwClubs; sFsdwPupil.School.CompletedAfterschoolActivityRecitals = sFsdwDone; }
                sFsdwPupil.InteractionQueue.CancelAllInteractions();
            }
            sFsdwPupil = null; sFsdwLoc = null; sFsdwListen = null; sFsdwClubs = null; sFsdwDone = null; sFsdwPerf = float.MaxValue; sFsdwCount = 0; sFsdwWhat = null; sFsdwBug = sFsdwLent = false;
            sFsdwSet = false; sFsdwBase = null;
        }
    }
}
