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
            if (op == "do" && part == 0) return FwtSave(a.Str("what", ""), r);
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

        // ---- worktonekeep-save: "pick" before the save; "check" (switch on) and "checkoff" (switch off) once it is loaded.
        // Only ids and names are kept here: a load makes every object new. 0 the worker, 1 the pupil, 2 a worker without a choice.
        static readonly ulong[] sFwtIds = new ulong[3];
        static readonly string[] sFwtPicks = new string[2], sFwtNames = new string[2];
        const string kFwtMark = "Ts3Tone:";  // WorkTone.cs, kWtkMark

        static Career FwtJob(Sim s, int who) { return who == 1 ? s.School : s.OccupationAsCareer; }

        // The next work or school day of this Sim, made but never run.
        static InteractionInstance FwtDay(Sim s, int who)
        {
            InteractionDefinition d = who == 1 ? GoToSchoolInRabbitHole.Singleton : WorkInRabbitHole.Singleton;
            return d.CreateInstance(FwtJob(s, who).CareerLoc.Owner, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static CareerTone FwtTone(Sim s, int who, InteractionInstance day)
        {
            Career c = FwtJob(s, who);
            foreach (CareerTone t in c.Tones)
            {
                StringDelegate why;
                if ((who == 1 ? t is TakeItEasyTone : t is WorkHardTone) && t.ShouldAddTone(c) && t.Test(day, out why)) return t;
            }
            return null;
        }

        // Every kept choice in town, and any that got into a career's own list of tones.
        static void FwtMarks(out int kept, out int stray)
        {
            kept = 0; stray = 0;
            foreach (SimDescription d in Household.EverySimDescription())
            {
                if (d == null || d.CareerManager == null) continue;
                foreach (Career c in new Career[] { d.CareerManager.OccupationAsCareer, d.CareerManager.School })
                {
                    if (c == null) continue;
                    if (c.LastTone != null && c.LastTone.mName != null && c.LastTone.mName.StartsWith(kFwtMark)) kept++;
                    if (c.Tones == null) continue;
                    foreach (CareerTone t in c.Tones) if (t != null && (t == c.LastTone || t.mName != null && t.mName.StartsWith(kFwtMark))) stray++;
                }
            }
        }

        static object FwtSave(string what, Dictionary<string, object> r)
        {
            int[] n = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (n == null || n.Length <= 84002) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            int would = n[84000], fixd = n[84001], errors = n[84002], kept, stray;
            if (what == "pick")
            {
                Array.Clear(sFwtIds, 0, 3);
                Sim[] who = new Sim[3];
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.Service != null || s.SimDescription.AssignedRole != null || s.LotHome == null
                        || s.TraitManager.HasElement(TraitNames.Workaholic) || s.TraitManager.HasElement(TraitNames.Schmoozer)) continue;
                    int k = s.SimDescription.YoungAdultOrAbove ? 0 : 1;
                    Career c = FwtJob(s, k);
                    if (c == null || k == 0 && c is School || c.CareerLoc == null || c.CareerLoc.Owner == null || c.CurLevel == null || c.IsAtWork) continue;
                    if (k == 0 && who[2] == null) { who[2] = s; continue; }
                    s.Motives.SetMax(CommodityKind.Fun);
                    // the best mood: Work Hard is not allowed in a bad one
                    if (FwtTone(s, k, FwtDay(s, k)) != null && (who[k] == null || s.MoodManager.MoodValue > who[k].MoodManager.MoodValue)) who[k] = s;
                }
                if (who[0] == null || who[1] == null || who[2] == null) throw new McpException("worktonekeep_force: set-up: worker who can work hard " + (who[0] != null) + ", pupil " + (who[1] != null) + ", second worker " + (who[2] != null));
                for (int k = 0; k < 3; k++)
                {
                    FwtJob(who[k], k).LastTone = null;
                    sFwtIds[k] = who[k].SimDescription.SimDescriptionId;
                    if (k == 2) break;
                    InteractionInstance day = FwtDay(who[k], k);
                    CareerTone t = FwtTone(who[k], k, day);
                    day.CurrentITone = t;  // the click of the player
                    CareerTone last = FwtJob(who[k], k).LastTone;
                    sFwtPicks[k] = t.mName;
                    sFwtNames[k] = last == null ? null : last.mName;
                }
                FwtMarks(out kept, out stray);
                r["ok"] = sFwtNames[0] != null && sFwtNames[1] != null && kept == 2 && stray == 0 && n[84002] == errors;
                r["work"] = sFwtPicks[0]; r["school"] = sFwtPicks[1]; r["kept"] = kept; r["stray"] = stray; r["errors"] = n[84002] - errors;
                return r;
            }
            if (what != "check" && what != "checkoff" || sFwtIds[0] == 0) throw new McpException("do pick, save and load, do check or checkoff");
            bool off = what == "checkoff", ok = ModOn("worktonekeep") == !off;
            string[] label = { "work", "school", "nochoice" };
            for (int k = 0; k < 3; k++)
            {
                SimDescription d = SimDescription.Find(sFwtIds[k]);
                if (d == null || d.CreatedSim == null || FwtJob(d.CreatedSim, k) == null) throw new McpException("worktonekeep_force: after the load: no Sim or no job (" + label[k] + ")");
                Career c = FwtJob(d.CreatedSim, k);
                d.CreatedSim.Motives.SetMax(CommodityKind.Fun);
                string name = c.LastTone == null ? null : c.LastTone.mName;
                CareerTone now = FwtDay(d.CreatedSim, k).CurrentTone as CareerTone;
                bool same = name == (k == 2 ? null : sFwtNames[k]);  // the kept choice came through the save
                ok = ok && same && (now == null ? null : now.mName) == (off || k == 2 ? null : sFwtPicks[k]);
                r[label[k]] = (now == null ? "business as usual" : now.mName) + (same ? "" : ", kept choice changed");
            }
            FwtMarks(out kept, out stray);
            int f = n[84001] - fixd, e = n[84002] - errors;
            r["ok"] = ok && kept == 2 && stray == 0 && e == 0 && f == (off ? 0 : 2);
            r["kept"] = kept; r["stray"] = stray; r["would"] = n[84000] - would; r["fixed"] = f; r["errors"] = e;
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
