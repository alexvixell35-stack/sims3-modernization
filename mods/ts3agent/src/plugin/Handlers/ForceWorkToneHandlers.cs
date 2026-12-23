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
using Sims3.Gameplay.Academics;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/9700 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sim is an NPC with a job; undo gives everything back.
    public static partial class Handlers
    {
        static void RegisterForceWorkTone()
        {
            Dispatcher.Register("worktonekeep_force", delegate (Args a) { return FwtRun(a, 0); });
            Dispatcher.Register("classtonekeep_force", delegate (Args a) { return FwtRun(a, 1); });
            Dispatcher.Register("cheatnextclass_force", delegate (Args a) { return FwtRun(a, 2); });
        }

        static readonly string[] kFwtSwitch = { "worktonekeep", "classtonekeep", "cheatnextclass" };
        static readonly int[] kFwtWould = { 84000, 84003, 84006 };
        const BindingFlags kFwtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFwtBase;
        static bool sFwtSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FwtPick(params Sim[] not)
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
        static T FwtObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFwtMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFwtMade = new List<GameObject>();
        delegate void FwtVoidFn();
        static object FwtGet(object o, Type t, string f) { return t.GetField(f, kFwtAll).GetValue(o); }
        static void FwtSet(object o, Type t, string f, object v) { t.GetField(f, kFwtAll).SetValue(o, v); }
        static Delegate FwtFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFwtAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FwtMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFwtAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle adult NPC with an ordinary career and a workplace, off duty; no trait that picks a tone. His actions are cancelled.
        static Sim FwtWorker(bool atHome)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.Service != null || s.SimDescription.AssignedRole != null || s.IsSleeping || s.LotHome == null
                    || s.TraitManager.HasElement(Sims3.Gameplay.ActorSystems.TraitNames.Workaholic) || s.TraitManager.HasElement(Sims3.Gameplay.ActorSystems.TraitNames.Schmoozer)) continue;
                Sims3.Gameplay.Careers.Career c = s.OccupationAsCareer;
                if (c == null || c is Sims3.Gameplay.Careers.School || c.CareerLoc == null || c.CareerLoc.Owner == null || c.CurLevel == null || c.IsAtWork || atHome && s.LotCurrent != s.LotHome) continue;
                s.InteractionQueue.CancelAllInteractions();
                return s;
            }
            throw new McpException("no idle NPC with an ordinary job");
        }
        static Sim sFwtSim;
        static Career sFwtCareer;
        static CareerTone sFwtWas;
        static Occupation sFwtJob;
        static RabbitHole sFwtHole;
        static bool sFwtBug;
        static string sFwtWhat;

        static object FwtRun(Args a, int part)
        {
            RequireLive();
            string sw = kFwtSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FwtUndo(); sFwtSet = true; FwtSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFwtSet; FwtUndo(); return r; }
            if (!sFwtSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 84008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFwtBase = (int[])c.Clone(); FwtTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFwtBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFwtWould[part];
            int would = c[ws] - sFwtBase[ws], fixd = c[ws + 1] - sFwtBase[ws + 1], err = c[ws + 2] - sFwtBase[ws + 2];
            bool bug;
            string detail = FwtRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 || detail.Contains("control failed") || detail.Contains("HALF") ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FwtSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFwtSwitch[part];
            switch (sw)
            {
                case "worktonekeep":
                {
                    Sim s = FwtWorker(false);
                    sFwtSim = s; sFwtCareer = s.OccupationAsCareer; sFwtWas = sFwtCareer.LastTone;
                    sFwtCareer.LastTone = null;
                    break;
                }
                case "classtonekeep":
                case "cheatnextclass":
                {
                    Sim s = FwtWorker(false);
                    sFwtSim = s; sFwtJob = s.Occupation;
                    Occupation o = CareerManager.GetStaticOccupation(OccupationNames.AcademicCareer);
                    if (o == null) throw new McpException(sw + "_force: University Life is not installed");
                    sFwtHole = s.OccupationAsCareer.CareerLoc.Owner;
                    AcademicCareer a = (AcademicCareer)o.Clone();
                    a.OwnerDescription = s.SimDescription;
                    if (sw == "classtonekeep") a.LastAcademicTone = new AcademicCourse.FunAcademicTone("TakeItEasyName", "TakeItEasyDescription", 1f, 1f, false);  // what a load makes of the kept tone
                    FwtSet(s.CareerManager, typeof(CareerManager), "mJob", a);
                    break;
                }
            }
        }

        static void FwtTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFwtSwitch[part];
            switch (sw)
            {
                case "worktonekeep":
                {
                    WorkInRabbitHole day = (WorkInRabbitHole)WorkInRabbitHole.Singleton.CreateInstance(sFwtCareer.CareerLoc.Owner, sFwtSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    CareerTone pick = null;
                    foreach (CareerTone t in sFwtCareer.Tones) { StringDelegate why; if (t is TakeItEasyTone && t.ShouldAddTone(sFwtCareer) && t.Test(day, out why)) pick = t; }
                    if (pick == null) throw new McpException("worktonekeep_force: this job has no Take It Easy tone");
                    day.CurrentITone = pick;  // the click of the player
                    if (sFwtCareer.LastTone == null) sFwtCareer.LastTone = pick;  // EA does this when the shift starts
                    sFwtCareer.OnLoadFixup(false);  // the step of a load
                    WorkInRabbitHole next = (WorkInRabbitHole)WorkInRabbitHole.Singleton.CreateInstance(sFwtCareer.CareerLoc.Owner, sFwtSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    CareerTone now = next.CurrentTone as CareerTone;
                    sFwtBug = now == null || now.mName != pick.mName;
                    sFwtWhat = "the chosen tone is gone after a load " + sFwtBug;
                    break;
                }
                case "classtonekeep":
                {
                    AcademicCourse.AttendUniversityClassInRabbitHole c = new AcademicCourse.AttendUniversityClassInRabbitHole();
                    InteractionInstanceParameters q = new InteractionInstanceParameters(new InteractionObjectPair(WorkInRabbitHole.Singleton, sFwtHole), sFwtSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    c.Init(ref q);
                    FwtSet(c, typeof(AcademicCourse.AttendUniversityClassInRabbitHole), "mCourse", new AcademicCourse());
                    c.ConfigureInteraction();
                    sFwtBug = c.CurrentTone == null;
                    sFwtWhat = "the chosen tone is gone after a load " + sFwtBug;
                    break;
                }
                case "cheatnextclass":
                {
                    AcademicCareer a = sFwtSim.Occupation as AcademicCareer;
                    AcademicCourse.AcademicCourseTone cheat = null, easy = null;
                    foreach (Tone t in (List<Tone>)typeof(AcademicCourse).GetField("sClassToneList", kFwtAll).GetValue(null))
                    {
                        AcademicCourse.AcademicCourseTone k = t as AcademicCourse.AcademicCourseTone;
                        if (k != null && k.GetToneKeyName() == "CheatName") cheat = k;
                        if (k != null && k.GetToneKeyName() == "TakeItEasyName") easy = k;
                    }
                    if (a == null || cheat == null || easy == null) throw new McpException("cheatnextclass_force: setup: no student or no such tones");
                    sFwtDay = typeof(AcademicCourse).GetField("kTestDay", kFwtAll);
                    if (sFwtDayWas == null) sFwtDayWas = sFwtDay.GetValue(null);
                    DaysOfTheWeek today = SimClock.CurrentDayOfWeek, other = today == DaysOfTheWeek.Sunday ? DaysOfTheWeek.Monday : DaysOfTheWeek.Sunday;
                    // Controls: an exam that still runs keeps the cheat, also when its order ends early and is given again; an
                    // ordinary tone stays over the end of an exam and into an ordinary class.
                    sFwtDay.SetValue(null, today);
                    a.LastAcademicTone = cheat;
                    AcademicCourse.AttendUniversityClassInRabbitHole o = FwtClass(1f);
                    bool keeps = o.CurrentTone == cheat;
                    o.Cleanup();
                    keeps = keeps && a.LastAcademicTone == cheat && FwtClass(1f).CurrentTone == cheat;
                    a.LastAcademicTone = easy;
                    FwtClass(-2f).Cleanup();
                    keeps = keeps && a.LastAcademicTone == easy;
                    sFwtDay.SetValue(null, other);
                    keeps = keeps && FwtClass(1f).CurrentTone == easy;
                    // Monday: an ordinary class after the exam.
                    a.LastAcademicTone = cheat;
                    bool monday = FwtClass(1f).CurrentTone == cheat;
                    // The exam is over (its two hours began three hours ago), then the next exam.
                    sFwtDay.SetValue(null, today);
                    a.LastAcademicTone = cheat;
                    FwtClass(-3f).Cleanup();
                    bool next = FwtClass(1f).CurrentTone == cheat;
                    sFwtDay.SetValue(null, sFwtDayWas);
                    sFwtBug = monday && next || !keeps;
                    sFwtWhat = "an ordinary class starts cheating " + monday + ", the next exam starts cheating " + next + "; control " + (keeps ? "ok" : "failed");
                    if (monday != next) sFwtWhat += "; HALF";
                    break;
                }
            }
        }

        // A class or exam order of the test student that never runs; its two hours start in `start` hours.
        static AcademicCourse.AttendUniversityClassInRabbitHole FwtClass(float start)
        {
            AcademicCourse.AttendUniversityClassInRabbitHole c = new AcademicCourse.AttendUniversityClassInRabbitHole();
            InteractionInstanceParameters q = new InteractionInstanceParameters(new InteractionObjectPair(WorkInRabbitHole.Singleton, sFwtHole), sFwtSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            c.Init(ref q);
            JobCreationSpec j = new JobCreationSpec(OccupationNames.AcademicCareer, JobId.Invalid);
            j.mStartTime = SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, start);
            j.mHoursAvailable = 2;
            AcademicCourse k = new AcademicCourse();
            FwtSet(k, typeof(Job), "Specification", j);
            FwtSet(c, typeof(AcademicCourse.AttendUniversityClassInRabbitHole), "mCourse", k);
            c.ConfigureInteraction();
            return c;
        }
        static FieldInfo sFwtDay;
        static object sFwtDayWas;

        static string FwtRead(int part, out bool bug)
        {
            bug = sFwtBug;
            return sFwtWhat;
        }

        static void FwtUndo()
        {
            if (sFwtDay != null && sFwtDayWas != null) sFwtDay.SetValue(null, sFwtDayWas);
            sFwtDayWas = null;
            if (sFwtCareer != null) sFwtCareer.LastTone = sFwtWas;
            if (sFwtSim != null && sFwtJob != null) FwtSet(sFwtSim.CareerManager, typeof(CareerManager), "mJob", sFwtJob);
            sFwtSim = null; sFwtCareer = null; sFwtWas = null; sFwtJob = null; sFwtHole = null; sFwtWhat = null; sFwtBug = false;
            sFwtSet = false; sFwtBase = null;
        }
    }
}
