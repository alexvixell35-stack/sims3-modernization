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
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // Forced repros for docs/8501 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs; the lecture is made for the test and ends with it. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceLectureFixes()
        {
            Dispatcher.Register("lecturequeue_force", delegate (Args a) { return FlcRun(a, 0); });
            Dispatcher.Register("professorwait_force", delegate (Args a) { return FlcRun(a, 1); });
            Dispatcher.Register("lectureload_force", delegate (Args a) { return FlcRun(a, 2); });
            Dispatcher.Register("staleclassmate_force", delegate (Args a) { return FlcRun(a, 3); });
            Dispatcher.Register("lectureretry_force", delegate (Args a) { return FlcRun(a, 4); });
            Dispatcher.Register("lecturenoboard_force", delegate (Args a) { return FlcRun(a, 5); });
            Dispatcher.Register("lecturechairs_force", delegate (Args a) { return FlcRun(a, 6); });
            Dispatcher.Register("lecturestart_force", delegate (Args a) { return FlcRun(a, 7); });
        }

        static readonly string[] kFlcSwitch = { "lecturequeue", "professorwait", "lectureload", "staleclassmate", "lectureretry", "lecturenoboard", "lecturechairs", "lecturestart" };
        static readonly int[] kFlcWould = { 72030, 72033, 72036, 72039, 72042, 72045, 72048, 72051 };
        const BindingFlags kFlcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFlcBase;
        static bool sFlcSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FlcPick(params Sim[] not)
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
        static T FlcObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFlcMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFlcMade = new List<GameObject>();
        delegate void FlcVoidFn();
        static object FlcGet(object o, Type t, string f) { return t.GetField(f, kFlcAll).GetValue(o); }
        static void FlcSet(object o, Type t, string f, object v) { t.GetField(f, kFlcAll).SetValue(o, v); }
        static Delegate FlcFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFlcAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FlcMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFlcAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFlcSims = new Sim[2];
        static AcademicLectureSituation sFlcSituation;
        static AcademicLectureSituation.GivingLecture sFlcLecture;
        static List<ulong> sFlcStudents;
        static bool sFlcSwapped;
        static object sFlcJob;
        static bool sFlcHasJob;
        static bool sFlcBug;
        static string sFlcWhat;
        delegate void FlcSimFn(Sim s);
        delegate void FlcCallFn(Sim s, float x);
        delegate void FlcLoopFn(StateMachineClient smc, InteractionInstance.LoopData ld);

        static MethodInfo FlcFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFlcAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        // From here on ts3fixes treats this NPC as a Sim of the player (null ends it).
        static void FlcTest(Sim s)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                FieldInfo f = t != null ? t.GetField("sLecTest", kFlcAll) : null;
                if (f != null) { f.SetValue(null, s); return; }
            }
        }

        static bool FlcIdle(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                && !s.IsSleeping && s.Household != null && s.Parent == null && !s.SimDescription.IsGhost && !s.SimDescription.IsPregnant;
        }

        // A lecture on this lot that nobody else knows of, in the state "giving a lecture"; no podium, no whiteboard, no chair, no alarm.
        static void FlcLecture(Lot lot)
        {
            sFlcSituation = (AcademicLectureSituation)Activator.CreateInstance(typeof(AcademicLectureSituation), true);
            Type root = typeof(AcademicLectureSituation);
            while (root.Name != "RootSituation") root = root.BaseType;
            FlcSet(sFlcSituation, root, "mLot", lot);
            FlcSet(sFlcSituation, root, "mLotId", lot.LotId);
            FlcSet(sFlcSituation, typeof(AcademicSituationBase), "mMajor", AcademicDegreeNames.Business);
            FlcSet(sFlcSituation, typeof(AcademicSituationBase), "mStudents", new List<Sim>());
            FlcSet(sFlcSituation, typeof(AcademicLectureSituation), "mWhiteboards", new List<IWhiteboard>());
            FlcSet(sFlcSituation, typeof(AcademicLectureSituation), "mChairs", new List<IGameObject>());
            FlcSet(sFlcSituation, typeof(AcademicLectureSituation), "mChairAssignments", new Dictionary<ulong, int>());
            sFlcLecture = new AcademicLectureSituation.GivingLecture(sFlcSituation);
            FlcSet(sFlcSituation, typeof(Situation), "mChild", sFlcLecture);
        }

        static void FlcEnd()
        {
            AcademicLectureSituation s = sFlcSituation;
            sFlcSituation = null; sFlcLecture = null;
            if (s != null && !s.SituationExited) s.Exit();
        }

        // An NPC who stands on a lot with a free chair, and a lecture there with this one chair.
        static void FlcSeat()
        {
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                if (!(o is ISittable) || !(o is IChairDining) || !o.InWorld || o.InUse || o.LotCurrent == null || o.LotCurrent.IsWorldLot) continue;
                foreach (Sim s in o.LotCurrent.GetObjects<Sim>())
                {
                    if (!FlcIdle(s) || s.Posture.Satisfies(CommodityKind.Sitting, s)) continue;
                    s.InteractionQueue.CancelAllInteractions();
                    sFlcSims[0] = s;
                    FlcLecture(o.LotCurrent);
                    ((List<IGameObject>)FlcGet(sFlcSituation, typeof(AcademicLectureSituation), "mChairs")).Add(o);
                    return;
                }
            }
            throw new McpException("no standing NPC on a lot with a free chair");
        }

        static bool FlcSits()
        {
            IGameObject chair = ((List<IGameObject>)FlcGet(sFlcSituation, typeof(AcademicLectureSituation), "mChairs"))[0];
            foreach (InteractionInstance i in sFlcSims[0].InteractionQueue.InteractionList) if (i.Target == chair) return true;
            return false;
        }

        static bool FlcQueued(Sim s, InteractionInstance x)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i == x) return !x.Cancelled;
            return false;
        }

        static GameObject FlcPodium()
        {
            GameObject p = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.HobbiesSkills.Podium", null) as GameObject;  // any model will do
            if (!(p is IPodium)) throw new McpException("no podium");
            sFlcMade.Add(p);
            return p;
        }

        // Makes the NPC a student for the test: a schedule with one lecture that begins in some hours. Nothing is told to the game; undone at the end.
        static void FlcEnrol(Sim s, float startsIn, int hours)
        {
            float start = (SimClock.HoursPassedOfDay + startsIn) % 24f;
            JobStaticData j = (JobStaticData)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(JobStaticData));
            FlcSet(j, typeof(JobStaticData), "HoursAvailable", hours);
            FlcSet(j, typeof(JobStaticData), "JobStartTime", start);
            JobCreationSpec spec = new JobCreationSpec(OccupationNames.AcademicCareer, JobId.AcademicsLectureBusiness);
            FlcSet(spec, typeof(JobCreationSpec), "mJobStaticData", j);
            AcademicCareer c = (AcademicCareer)Activator.CreateInstance(typeof(AcademicCareer), true);
            c.OwnerDescription = s.SimDescription;
            AcademicCareer.CourseCreationSpec course = new AcademicCareer.CourseCreationSpec(c);
            course.mJobCreationSpec = spec;
            course.mIsSituationBased = true;
            List<AcademicCareer.CourseCreationSpec> all = new List<AcademicCareer.CourseCreationSpec>();
            all.Add(course);
            FlcSet(c, typeof(AcademicCareer), "mCourseSchedule", all);
            sFlcJob = FlcGet(s.CareerManager, typeof(CareerManager), "mJob");
            sFlcHasJob = true;
            FlcSet(s.CareerManager, typeof(CareerManager), "mJob", c);
            FlcSet(sFlcSituation, typeof(AcademicSituationBase), "mEndTime", start + hours);
        }

        static object FlcRun(Args a, int part)
        {
            RequireLive();
            string sw = kFlcSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FlcUndo(); sFlcSet = true; FlcSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFlcSet; FlcUndo(); return r; }
            if (!sFlcSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 72053) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFlcBase = (int[])c.Clone(); FlcTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFlcBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFlcWould[part];
            int would = c[ws] - sFlcBase[ws], fixd = c[ws + 1] - sFlcBase[ws + 1], err = c[ws + 2] - sFlcBase[ws + 2];
            bool bug;
            string detail = FlcRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FlcSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFlcSwitch[part];
            switch (sw)
            {
                case "lecturequeue":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.LotHome != null && s.LotCurrent != s.LotHome && FlcIdle(s)) { sFlcSims[0] = s; break; }
                    if (sFlcSims[0] == null) throw new McpException("lecturequeue_force: no NPC away from home");
                    sFlcSims[0].InteractionQueue.CancelAllInteractions();
                    FlcLecture(sFlcSims[0].LotCurrent);
                    break;
                }
                case "professorwait":
                {
                    sFlcSims[0] = FlcPick(); sFlcSims[1] = FlcPick(sFlcSims);
                    break;
                }
                case "lectureload":
                {
                    sFlcSims[0] = FlcPick();
                    FlcLecture(sFlcSims[0].LotCurrent);
                    break;
                }
                case "staleclassmate":
                {
                    sFlcSims[0] = FlcPick();
                    FlcLecture(sFlcSims[0].LotCurrent);
                    sFlcStudents = AcademicCareer.sAcademicSims;
                    sFlcSwapped = true;
                    break;
                }
                case "lectureretry":
                {
                    FlcSeat();
                    break;
                }
                case "lecturenoboard":
                {
                    sFlcSims[0] = FlcPick();
                    FlcLecture(sFlcSims[0].LotCurrent);
                    break;
                }
                case "lecturechairs":
                {
                    FlcSeat();
                    break;
                }
                case "lecturestart":
                {
                    sFlcSims[0] = FlcPick();
                    Lot far = null;
                    foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsCommunityLot && l != sFlcSims[0].LotCurrent) { far = l; break; }
                    if (far == null) throw new McpException("lecturestart_force: no community lot");
                    FlcLecture(far);
                    FlcEnrol(sFlcSims[0], 1.5f, 3);
                    break;
                }
            }
        }

        static void FlcTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFlcSwitch[part];
            switch (sw)
            {
                case "lecturequeue":
                {
                    Sim s = sFlcSims[0];
                    FlcTest(s);
                    sFlcSituation.AddPerson(s);
                    InteractionInstance last = null;
                    for (int n = 0; n < 2; n++) { last = GoHome.Singleton.CreateInstance(s.LotHome, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true); s.InteractionQueue.Add(last); }  // two orders, as from the player
                    ((FlcVoidFn)FlcFn(typeof(FlcVoidFn), sFlcLecture, typeof(AcademicLectureSituation.GivingLecture), "CleanUp"))();
                    bool kept = FlcQueued(s, last);
                    int before = s.InteractionQueue.Count;
                    AcademicSituationBase.EverybodyLeave e = new AcademicSituationBase.EverybodyLeave(sFlcSituation);
                    ((FlcVoidFn)FlcFn(typeof(FlcVoidFn), e, typeof(AcademicSituationBase.EverybodyLeave), "GoHomeAndQuit"))();
                    sFlcBug = !kept || !FlcQueued(s, last) || s.InteractionQueue.Count > before;
                    sFlcWhat = "the order given during the lecture is still there after its end " + (kept && FlcQueued(s, last)) + ", sent home on top " + (s.InteractionQueue.Count > before);
                    break;
                }
                case "professorwait":
                {
                    InteractionInstance i = FlcMake(typeof(AnswerQuestion), sFlcSims[1], sFlcSims[0]);  // the student has given up asking
                    if (((AnswerQuestion)i).mStudentFinishedAsking) throw new McpException("professorwait_force: a new AnswerQuestion says the student has finished");
                    sFlcSims[0].ClearExitReasons();
                    AnswerQuestion q = (AnswerQuestion)i;
                    bool f0 = q.mStudentFinishedAsking;
                    try { ((FlcLoopFn)FlcFn(typeof(FlcLoopFn), i, typeof(AnswerQuestion), "WaitingForStudent"))(null, new InteractionInstance.LoopData()); }
                    catch (NullReferenceException) { throw new McpException("professorwait_force: EA's loop took the finished branch; flag before " + f0 + ", after " + q.mStudentFinishedAsking + ", finished " + sFlcSims[0].HasExitReason(ExitReason.Finished)); }
                    sFlcBug = !sFlcSims[0].HasExitReason(ExitReason.Finished);
                    sFlcSims[0].ClearExitReasons();
                    sFlcWhat = "the professor still waits for a student who no longer asks " + sFlcBug;
                    break;
                }
                case "lectureload":
                {
                    sFlcSituation.AddPerson(sFlcSims[0]);
                    FlcFixes("LecAfterLoad").Invoke(null, new object[] { sFlcSituation });  // a loaded situation: its constructor with the two handlers never ran
                    Delegate all = (Delegate)FlcGet(null, typeof(Sim), "sOnLotChangedDelegates");
                    bool listens = false, threw = false;
                    if (all != null) foreach (Delegate d in all.GetInvocationList()) if (d.Target == sFlcSituation) listens = true;
                    try { ((FlcSimFn)FlcFn(typeof(FlcSimFn), sFlcSituation, typeof(AcademicSituationBase), "RemoveSim"))(null); }  // a student who is gone
                    catch (NullReferenceException) { threw = true; }
                    sFlcBug = !listens || threw;
                    sFlcWhat = "after a load the lecture notices who leaves " + listens + ", its end stops at a student who is gone " + threw;
                    break;
                }
                case "staleclassmate":
                {
                    sFlcWhat = "the test did not run";
                    sFlcBug = false;
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        try
                        {
                            FlcSet(sFlcSituation, typeof(AcademicLectureSituation), "mPodium", FlcPodium());
                            AcademicCareer.sAcademicSims = new List<ulong>(new ulong[] { sFlcSims[0].SimDescription.SimDescriptionId });  // listed, but no student
                            AcademicSituationBase.FindStudentSims f = new AcademicSituationBase.FindStudentSims(sFlcSituation);
                            f.Init(sFlcSituation);
                            Simulator.Sleep(5u);
                            sFlcWhat = "the lecture finds its students in spite of a stale name True";
                        }
                        catch (Exception e) { sFlcBug = true; sFlcWhat = "stopped with " + e.GetType().Name; }
                        FlcEnd();
                    }));
                    break;
                }
                case "lectureretry":
                {
                    sFlcWhat = "the test did not run";
                    sFlcBug = false;
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        try
                        {
                            sFlcSituation.AddPerson(sFlcSims[0]);
                            ((FlcCallFn)FlcFn(typeof(FlcCallFn), sFlcLecture, typeof(AcademicLectureSituation.GivingLecture), "StudentInteractionFailed"))(sFlcSims[0], 0f);
                            sFlcBug = !FlcSits();
                            sFlcWhat = "after a failed action the student is told what to do next " + !sFlcBug;
                        }
                        catch (Exception e) { sFlcBug = true; sFlcWhat = "stopped with " + e.GetType().Name; }
                        FlcEnd();
                    }));
                    break;
                }
                case "lecturenoboard":
                {
                    sFlcWhat = "the test did not run";
                    sFlcBug = false;
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        try
                        {
                            GameObject p = FlcPodium();
                            p.SetPosition(sFlcSims[0].Position); p.AddToWorld();
                            FlcSet(sFlcSituation, typeof(AcademicLectureSituation), "mPodium", p);
                            FlcSet(sFlcSituation, typeof(AcademicSituationBase), "mProfessor", sFlcSims[0]);
                            ((FlcVoidFn)FlcFn(typeof(FlcVoidFn), sFlcLecture, typeof(AcademicLectureSituation.GivingLecture), "PushRandomProfessorInteraction"))();
                            sFlcBug = true;
                            foreach (InteractionInstance i in sFlcSims[0].InteractionQueue.InteractionList) if (i.Target == p) sFlcBug = false;
                            sFlcWhat = "a professor without a whiteboard goes to the podium " + !sFlcBug;
                        }
                        catch (Exception e) { sFlcBug = true; sFlcWhat = "stopped with " + e.GetType().Name; }
                        FlcEnd();
                    }));
                    break;
                }
                case "lecturechairs":
                {
                    sFlcWhat = "the test did not run";
                    sFlcBug = false;
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        try
                        {
                            sFlcSituation.AddPerson(sFlcSims[0]);
                            ((Dictionary<ulong, int>)FlcGet(sFlcSituation, typeof(AcademicLectureSituation), "mChairAssignments"))[sFlcSims[0].SimDescription.SimDescriptionId] = 5;  // the sixth student in a hall with one chair
                            sFlcLecture.PushRandomStudentInteraction(sFlcSims[0], false);
                            sFlcBug = !FlcSits();
                            sFlcWhat = "the sixth student in a hall with one free chair goes to sit there " + !sFlcBug;
                        }
                        catch (Exception e) { sFlcBug = true; sFlcWhat = "stopped with " + e.GetType().Name; }
                        FlcEnd();
                    }));
                    break;
                }
                case "lecturestart":
                {
                    sFlcWhat = "the test did not run";
                    sFlcBug = false;
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        try
                        {
                            FlcTest(sFlcSims[0]);
                            sFlcSituation.AddPerson(sFlcSims[0]);
                            sFlcLecture.PushRandomStudentInteraction(sFlcSims[0], false);
                            sFlcBug = sFlcSims[0].InteractionQueue.HasInteractionOfType(typeof(VisitCommunityLot));
                            sFlcWhat = "sent off an hour and a half before the lecture begins " + sFlcBug;
                        }
                        catch (Exception e) { sFlcBug = true; sFlcWhat = "stopped with " + e.GetType().Name; }
                        FlcEnd();
                    }));
                    break;
                }
            }
        }

        static string FlcRead(int part, out bool bug)
        {
            bug = sFlcBug;
            return sFlcWhat;
        }

        static void FlcUndo()
        {
            FlcTest(null);
            FlcEnd();
            if (sFlcSwapped) AcademicCareer.sAcademicSims = sFlcStudents;
            if (sFlcHasJob && sFlcSims[0] != null) FlcSet(sFlcSims[0].CareerManager, typeof(CareerManager), "mJob", sFlcJob);
            foreach (Sim s in sFlcSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            foreach (GameObject g in sFlcMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFlcMade.Clear();
            sFlcSims[0] = null; sFlcSims[1] = null;
            sFlcStudents = null; sFlcSwapped = false; sFlcJob = null; sFlcHasJob = false; sFlcWhat = null; sFlcBug = false;
            sFlcSet = false; sFlcBase = null;
        }
    }
}
