using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Agent
{
    // Forced repros for docs/8500 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, the Annex is made for the test. Nothing of the player's household is touched, except by classtoolate_force:
    // its test Sim joins the household until undo {all: true}.
    public static partial class Handlers
    {
        static void RegisterForceTermFixes()
        {
            Dispatcher.Register("gradestuck_force", delegate (Args a) { return FtmRun(a, 0); });
            Dispatcher.Register("techgown_force", delegate (Args a) { return FtmRun(a, 1); });
            Dispatcher.Register("latestgown_force", delegate (Args a) { return FtmRun(a, 2); });
            Dispatcher.Register("gradfinale_force", delegate (Args a) { return FtmRun(a, 3); });
            Dispatcher.Register("gradcleanup_force", delegate (Args a) { return FtmRun(a, 4); });
            Dispatcher.Register("degreeage_force", delegate (Args a) { return FtmRun(a, 5); });
            Dispatcher.Register("examskipped_force", delegate (Args a) { return FtmRun(a, 6); });
            Dispatcher.Register("classtoolate_force", FtmLateRun);
        }

        static readonly string[] kFtmSwitch = { "gradestuck", "techgown", "latestgown", "gradfinale", "gradcleanup", "degreeage", "examskipped" };
        static readonly int[] kFtmWould = { 72000, 72003, 72006, 72009, 72012, 72015, 72018 };
        const BindingFlags kFtmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtmBase;
        static bool sFtmSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FtmPick(params Sim[] not)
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

        // An adult who never studied: the gown tests give and take degrees.
        static Sim FtmNoDegree()
        {
            List<Sim> not = new List<Sim>();
            while (true)
            {
                Sim s = FtmPick(not.ToArray());  // throws when no one is left
                if (s.CareerManager != null && s.CareerManager.DegreeManager != null && s.CareerManager.DegreeManager.Count == 0 && s.CareerManager.OccupationAsAcademicCareer == null) return s;
                not.Add(s);
            }
        }

        // Runs the call with another switch of ts3fixes off, if this build has it.
        static void FtmWithout(string other, FtmVoidFn call)
        {
            Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            if (sw == null || ModOn(other) != true) { call(); return; }
            bool was, had = sw.TryGetValue(other, out was);
            sw[other] = false;
            Util.SwitchesChanged();
            try { call(); }
            finally
            {
                if (had) sw[other] = was; else sw.Remove(other);
                Util.SwitchesChanged();
            }
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FtmObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFtmMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFtmMade = new List<GameObject>();
        delegate void FtmVoidFn();
        static object FtmGet(object o, Type t, string f) { return t.GetField(f, kFtmAll).GetValue(o); }
        static void FtmSet(object o, Type t, string f, object v) { t.GetField(f, kFtmAll).SetValue(o, v); }
        static Delegate FtmFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFtmAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FtmMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFtmAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFtmSims = new Sim[2];
        static Annex sFtmAnnex;
        static SimDescription sFtmKid;
        static ulong sFtmDegree;
        static readonly List<ulong> sFtmAdded = new List<ulong>();
        static bool sFtmBug;
        static string sFtmWhat;

        static MethodInfo FtmFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFtmAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        // An Annex out of the world (any model will do); it is destroyed afterwards.
        static void FtmAnnex()
        {
            sFtmAnnex = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.RabbitHoles.Annex", null) as Annex;
            if (sFtmAnnex == null) throw new McpException("no Annex (University Life missing?)");
            sFtmMade.Add(sFtmAnnex);
            if (sFtmAnnex.RabbitHoleProxy == null) sFtmAnnex.RabbitHoleProxy = sFtmAnnex;
        }

        // What an outfit looks like: its parts with their colours. Its key says nothing, EA's builder makes a new one on every call.
        static string FtmLook(ResourceKey k)
        {
            if (k == ResourceKey.kInvalidResourceKey) return "";
            SimOutfit o = new SimOutfit(k);
            if (!o.IsValid) return "";
            List<string> parts = new List<string>();
            foreach (CASPart p in o.Parts) parts.Add(p.Key + "=" + o.GetPartPreset(p.Key));
            parts.Sort(string.CompareOrdinal);
            return string.Join("|", parts.ToArray());
        }

        // The look of the NPC in the gown of this major, dressed by EA's own code.
        static string FtmGownLook(Sim s, ulong major)
        {
            string[] n = { "Business", "Technology", "ScienceMed", "FineArts", "Comm", "PhysEd" };
            return FtmLook(Sim.CreateAndAddTempOutfit(s, ResourceKey.CreateOutfitKeyFromProductVersion((s.SimDescription.Elder ? "e" : "a") + (s.IsFemale ? "f" : "m") + "BodyEP9Graduation" + n[major - 1], ProductVersion.EP9)));
        }

        // Gives the NPC these finished majors, asks for the gown several times and compares its look with the gown of the wanted major.
        static void FtmGown(ulong[] majors, ulong want)
        {
            Sim s = sFtmSims[0];
            AcademicDegreeManager m = s.CareerManager.DegreeManager;
            if (m.Count > 0) throw new McpException("the NPC has got a degree since the setup");
            string right = FtmGownLook(s, want);
            if (right == "" || right == FtmLook(s.SimDescription.GetOutfit(OutfitCategories.Everyday, 0).Key)) throw new McpException("setup: EA's code does not dress this NPC in the wanted gown");
            if (right != FtmGownLook(s, want)) throw new McpException("setup: the same gown made twice does not compare as equal");
            foreach (ulong i in majors) if (i != want && FtmGownLook(s, i) == right) throw new McpException("setup: the gowns of " + (AcademicDegreeNames)i + " and " + (AcademicDegreeNames)want + " look the same");
            foreach (ulong i in majors)
            {
                AcademicDegree d = m.AddNewDegree((AcademicDegreeNames)i);
                d.EarnedNumberOfCreditsTowardDegree = d.RequiredNumberOfCredit;
                sFtmAdded.Add(i);
            }
            FtmSet(m, typeof(AcademicDegreeManager), "mLastStudiedDegree", (AcademicDegreeNames)want);
            int wrong = 0;
            for (int i = 0; i < 12; i++) if (FtmLook(CollegeGraduation.GetGraduationUniform(s)) != right) wrong++;
            sFtmBug = wrong > 0;
            sFtmWhat = "gown of " + (AcademicDegreeNames)want + " asked for 12 times, wrong " + wrong;
        }

        // The end hour strikes while the exam is in the queue.
        static void FtmExam(AcademicCourse c, InteractionInstance exam, Type def)
        {
            Sim s = sFtmSims[0];
            InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(def, true);
            exam.InteractionObjectPair = new InteractionObjectPair(d, s);
            JobCreationSpec spec = new JobCreationSpec(s.Occupation, JobId.AcademicsGenericRabbitHoleCourse);  // any job of his own names him as the actor
            FtmSet(c, typeof(Job), "Specification", spec);
            // What EA's own order holds: the fix cancels it for an NPC, and the queue and the clean-up ask for these.
            RabbitHole hole = null;
            foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) if (h != null && !h.HasBeenDestroyed && h.RabbitHoleProxy != null) { hole = h; break; }
            if (hole == null) throw new McpException("no rabbit hole in this town");
            exam.InstanceActor = s;
            FtmSet(exam, exam.GetType(), "Actor", s);
            FtmSet(exam, exam.GetType(), "Target", hole);
            FtmSet(exam, typeof(AcademicCourse.AttendUniversityClassInRabbitHole), "mCourse", c);
            InteractionQueue q = s.InteractionQueue;
            List<InteractionInstance> all = (List<InteractionInstance>)FtmGet(q, typeof(InteractionQueue), "mInteractionList");
            string end = "";
            all.Add(exam);
            try { ((FtmVoidFn)FtmFn(typeof(FtmVoidFn), c, typeof(AcademicCourse), "OnJobTimeout"))(); }
            catch (Exception e) { end = ", then " + e.GetType().Name; }  // EA's path for a skipped class needs a student
            finally { all.Remove(exam); }
            sFtmBug = !c.HasTimedOut;
            sFtmWhat = "the end hour finds the Sim at the exam, booked as attended " + c.HasTimedOut + end;
        }

        static object FtmRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtmSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtmUndo(); sFtmSet = true; FtmSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtmSet; FtmUndo(); return r; }
            if (!sFtmSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 72020) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtmBase = (int[])c.Clone(); FtmTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtmBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtmWould[part];
            int would = c[ws] - sFtmBase[ws], fixd = c[ws + 1] - sFtmBase[ws + 1], err = c[ws + 2] - sFtmBase[ws + 2];
            bool bug;
            string detail = FtmRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtmSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtmSwitch[part];
            switch (sw)
            {
                case "gradestuck":
                {
                    sFtmSims[0] = FtmPick();
                    break;
                }
                case "techgown":
                {
                    sFtmSims[0] = FtmNoDegree();
                    break;
                }
                case "latestgown":
                {
                    sFtmSims[0] = FtmNoDegree();
                    break;
                }
                case "gradfinale":
                {
                    FtmAnnex();
                    break;
                }
                case "gradcleanup":
                {
                    FtmAnnex();
                    break;
                }
                case "degreeage":
                {
                    foreach (SimDescription s in Household.EveryHumanSimDescription())
                        if (s != null && !s.YoungAdultOrAbove && s.ToddlerOrAbove && s.Household != null && !s.Household.IsActive && s.CareerManager != null && s.CareerManager.DegreeManager != null && s.CareerManager.DegreeManager.Count == 0) { sFtmKid = s; break; }
                    if (sFtmKid == null) throw new McpException("degreeage_force: no NPC below young adult without a degree");
                    break;
                }
                case "examskipped":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.Occupation != null && s.Household != null && !s.Household.IsActive) { sFtmSims[0] = s; break; }
                    if (sFtmSims[0] == null) throw new McpException("examskipped_force: no NPC with a job");
                    break;
                }
            }
        }

        static void FtmTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtmSwitch[part];
            switch (sw)
            {
                case "gradestuck":
                {
                    AcademicDegreeManager m = sFtmSims[0].CareerManager.DegreeManager;
                    AcademicDegree d = null;
                    for (ulong i = 1; i < 7 && d == null; i++) if (m.GetElement(i) == null) { d = m.AddNewDegree((AcademicDegreeNames)i); sFtmDegree = i; }
                    if (d == null) throw new McpException("gradestuck_force: this Sim has every major");
                    d.EarnedNumberOfCreditsTowardDegree = 0;
                    FtmSet(d, typeof(AcademicDegree), "mSUATBonusCreditsTowardDegree", 2);  // credit from the aptitude test
                    d.CommitCreditsAndGpaEarnedForTerm(0, 0f);   // the first term fails
                    d.CommitCreditsAndGpaEarnedForTerm(12, 95f); // the second is an A
                    AcademicsUtility.AcademicGrade g = d.CurrentGpaAsLetterGrade;
                    d.SetGpa(float.NaN);  // an old save
                    FtmFixes("TrmRepairGrades").Invoke(null, null);
                    AcademicsUtility.AcademicGrade old = d.CurrentGpaAsLetterGrade;
                    sFtmBug = g == AcademicsUtility.AcademicGrade.F || old == AcademicsUtility.AcademicGrade.F;
                    sFtmWhat = "grade after a failed first and an A in the second term " + g + ", stuck grade of an old save " + old;
                    break;
                }
                case "techgown":
                {
                    FtmGown(new ulong[] { 2 }, 2);
                    break;
                }
                case "latestgown":
                {
                    FtmGown(new ulong[] { 1, 3, 4, 5, 6 }, 6);
                    break;
                }
                case "gradfinale":
                {
                    FtmSet(sFtmAnnex, typeof(Annex), "mGraduationCeremonyInProgress", true);
                    ((FtmVoidFn)FtmFn(typeof(FtmVoidFn), sFtmAnnex, typeof(Annex), "FinishGraduationCeremony"))();
                    VisualEffect fx = (VisualEffect)FtmGet(sFtmAnnex, typeof(Annex), "mGraduationCeremonyFireworksFinale");
                    sFtmBug = fx == null || !fx.EffectName.StartsWith("ep9");
                    sFtmWhat = "finale effect asked for: " + (fx == null ? "none" : fx.EffectName);
                    break;
                }
                case "gradcleanup":
                {
                    int had = sFtmAnnex.AmbientSounds.Count;
                    sFtmAnnex.AddAmbientSound("rhole_grad_loop");
                    // gradsoundonce (docs/12287) takes the old sounds off as well
                    FtmWithout("gradsoundonce", (FtmVoidFn)FtmFn(typeof(FtmVoidFn), sFtmAnnex, typeof(Annex), "CleanupAmbientSoundsAndVfx"));
                    int now = sFtmAnnex.AmbientSounds.Count, def = ((string[])FtmGet(null, typeof(Annex), "kDefaultAmbientSounds")).Length;
                    sFtmBug = now != def;
                    sFtmWhat = "sounds of the Annex before the ceremony " + had + ", after it " + now + ", default " + def;
                    break;
                }
                case "degreeage":
                {
                    AcademicDegreeManager m = sFtmKid.CareerManager.DegreeManager;
                    m.SimulateNumberOfTerms(sFtmKid, 12);  // as after a long time away from the university town
                    sFtmBug = m.Count > 0;
                    sFtmWhat = "degrees begun or finished by a " + sFtmKid.Age + " " + m.Count;
                    break;
                }
                case "examskipped":
                {
                    AcademicCourse c = (AcademicCourse)Activator.CreateInstance(typeof(AcademicCourse), true);
                    Type def = typeof(AcademicCourse.TakeTestInRabbitHole).GetNestedType("TakeTestDefinition", kFtmAll);
                    InteractionInstance exam = (InteractionInstance)Activator.CreateInstance(typeof(AcademicCourse.TakeTestInRabbitHole), true);
                    FtmExam(c, exam, def);
                    break;
                }
            }
        }

        static string FtmRead(int part, out bool bug)
        {
            bug = sFtmBug;
            return sFtmWhat;
        }

        static void FtmUndo()
        {
            if (sFtmSims[0] != null && !sFtmSims[0].HasBeenDestroyed)
            {
                AcademicDegreeManager m = sFtmSims[0].CareerManager.DegreeManager;
                if (sFtmDegree != 0) m.RemoveElement(sFtmDegree);
                foreach (ulong i in sFtmAdded) m.RemoveElement(i);
                if (sFtmAdded.Count > 0) FtmSet(m, typeof(AcademicDegreeManager), "mLastStudiedDegree", AcademicDegreeNames.Undefined);
            }
            if (sFtmKid != null) for (ulong i = 1; i < 7; i++) sFtmKid.CareerManager.DegreeManager.RemoveElement(i);
            foreach (GameObject g in sFtmMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFtmMade.Clear(); sFtmAdded.Clear();
            sFtmSims[0] = null; sFtmAnnex = null; sFtmKid = null; sFtmDegree = 0; sFtmWhat = null; sFtmBug = false;
            sFtmSet = false; sFtmBase = null;
        }

        // ---- classtoolate: op setup | trigger | read | undo {all?: true}. A test Sim of our own in the active household, enrolled by EA's code
        // in the home world, walks to the farthest rabbit hole for a class and then for an exam; the end hour strikes while he is on his way.
        // Forced: the place, the hours and the day of the exams (put back after each case). Afterwards the watcher looks for some sim minutes.

        const int kFtmLateWould = 116630;
        const float kFtmLateWay = 60f, kFtmLateLook = 5f;  // sim minutes, our own: longest wait for the start of the way, look after the end hour
        const string kFtmLateFirst = "Student", kFtmLateLast = "Latetest";
        static Sim sFtmLateSim;
        static Vector3 sFtmLateSpot;
        static AcademicCourse sFtmLateCourse;
        static int[] sFtmLateBase;
        static bool sFtmLateRuns, sFtmLateStop;
        static string sFtmLateWhy, sFtmLateWhat;
        static int sFtmLateBad, sFtmLateGood, sFtmLateMissed;

        static SimDescription FtmLateFind()
        {
            Household h = Household.ActiveHousehold;
            if (h != null) foreach (SimDescription d in h.AllSimDescriptions) if (d.FirstName == kFtmLateFirst && d.LastName == kFtmLateLast) return d;
            return null;
        }

        static void FtmLateSetup()
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP9)) throw new McpException("setup: University Life is not installed");
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null || Sim.ActiveActor == null) throw new McpException("setup: no active household with a home");
            SimDescription d = FtmLateFind();
            sFtmLateSim = d != null ? d.CreatedSim : null;
            if (sFtmLateSim == null)
            {
                int humans = 0;
                foreach (SimDescription x in h.AllSimDescriptions) if (x.IsHuman) humans++;
                if (humans > 7) throw new McpException("setup: the household has no room for a test Sim");
                d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                if (d == null) throw new McpException("setup: no test Sim");
                d.FirstName = kFtmLateFirst;
                d.LastName = kFtmLateLast;
                h.Add(d);
                sFtmLateSpot = Sim.ActiveActor.Position;
                sFtmLateSim = d.Instantiate(sFtmLateSpot);
                if (sFtmLateSim == null) throw new McpException("setup: the test Sim got no body");
            }
            FtmLateHome();
            if (sFtmLateSim.OccupationAsAcademicCareer == null) AcademicCareer.EnrollSimInAcademicCareer(sFtmLateSim.SimDescription, AcademicDegreeNames.Business, 1u);
            if (sFtmLateSim.OccupationAsAcademicCareer == null) throw new McpException("setup: the game did not enrol the test Sim");
        }

        // Idle and back at the start.
        static void FtmLateHome()
        {
            Sim s = sFtmLateSim;
            if (s == null || s.HasBeenDestroyed) return;
            s.InteractionQueue.CancelAllInteractions();
            s.SetObjectToReset();
            Vector3 pos = sFtmLateSpot, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd)) throw new McpException("no free spot for the test Sim");
            s.SetPosition(pos);
            s.SetForward(fwd);
        }

        static void FtmLateUndo(bool all)
        {
            if (sFtmLateRuns) { sFtmLateStop = true; throw new McpException("the watcher still runs and has been told to stop: call undo again"); }
            FtmLateHome();
            Sim s = sFtmLateSim;
            if (s != null && !s.HasBeenDestroyed && s.OccupationAsAcademicCareer != null) s.OccupationAsAcademicCareer.LeaveJob(false, Career.LeaveJobReason.kNone);
            sFtmLateBase = null;
            if (!all) return;
            sFtmLateSim = null;
            SimDescription d = FtmLateFind();
            if (d == null) return;
            d.Household.Remove(d);
            d.Dispose();
        }

        static object FtmLateRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FtmLateUndo(a.Bool("all", false)); r["undone"] = true; return r; }
            if (op == "setup")
            {
                if (sFtmLateRuns) throw new McpException("classtoolate_force: a watcher still runs");
                FtmLateSetup();
                r["setup"] = "classtoolate";
                return r;
            }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFtmLateWould + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                if (sFtmLateSim == null || sFtmLateSim.HasBeenDestroyed || sFtmLateRuns) throw new McpException("classtoolate_force: run op setup first");
                sFtmLateBase = (int[])c.Clone();
                sFtmLateWhy = null; sFtmLateWhat = ""; sFtmLateBad = 0; sFtmLateGood = 0; sFtmLateStop = false; sFtmLateRuns = true;
                Simulator.AddObject(new OneShotFunctionTask(FtmLateWatch));
                r["started"] = true;
                return r;
            }
            if (op != "read") throw new McpException("classtoolate_force: op setup|trigger|read|undo");
            if (sFtmLateBase == null) throw new McpException("classtoolate_force: run op trigger before read");
            r["done"] = !sFtmLateRuns;
            string head = "classtoolate force (switch " + (ModOn("classtoolate") == true ? "on" : "off") + "): ";
            if (sFtmLateRuns) { r["line"] = head + "not finished"; return r; }
            if (sFtmLateWhy != null) { r["line"] = head + "not reached: " + sFtmLateWhy + "; so far " + sFtmLateWhat; return r; }
            int would = c[kFtmLateWould] - sFtmLateBase[kFtmLateWould], fixd = c[kFtmLateWould + 1] - sFtmLateBase[kFtmLateWould + 1], err = c[kFtmLateWould + 2] - sFtmLateBase[kFtmLateWould + 2];
            string verdict = err > 0 ? "NOBUG" : would == 2 && fixd == 0 && sFtmLateBad == 2 ? "BROKEN" : fixd == 2 && would == 0 && sFtmLateGood == 2 ? "FIXED" : "NOBUG";
            r["line"] = head + sFtmLateWhat + "would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtmLateWatch()
        {
            try
            {
                FtmLateCase(false);
                FtmLateHome();
                Simulator.Sleep(60u);
                FtmLateCase(true);
            }
            catch (ResetException) { sFtmLateWhy = "the watcher was reset"; throw; }
            catch (Exception e) { sFtmLateWhy = e.Message; }
            finally { sFtmLateRuns = false; }
        }

        // Watcher only: one frame. Throws when undo asked for the end.
        static void FtmLateTick()
        {
            if (sFtmLateStop) throw new McpException("stopped by undo");
            Simulator.Sleep(1u);
        }

        static ListenerAction FtmLateHeard(Event e)
        {
            OccupationJobEvent j = e as OccupationJobEvent;
            if (j != null && j.Job == sFtmLateCourse) sFtmLateMissed++;
            return ListenerAction.Keep;
        }

        static RabbitHole FtmLatePlace()
        {
            RabbitHole best = null;
            float far = 0f;
            foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
            {
                if (h == null || h.HasBeenDestroyed || !h.InWorld || h.RabbitHoleProxy == null || h.RabbitHoleProxy.LotCurrent == null || h.RabbitHoleProxy.LotCurrent.IsWorldLot) continue;
                float m = h.GetDistanceToObject(sFtmLateSim);
                if (m > far) { far = m; best = h; }
            }
            if (best == null) throw new McpException("no rabbit hole in this world");
            return best;
        }

        static void FtmLateCase(bool exam)
        {
            string name = exam ? "exam" : "class";
            Sim s = sFtmLateSim;
            AcademicCareer career = s.OccupationAsAcademicCareer;
            if (career == null) throw new McpException(name + ": the test Sim is not enrolled any more");
            RabbitHole place = FtmLatePlace();
            JobCreationSpec spec = new JobCreationSpec(career, JobId.AcademicsGenericRabbitHoleCourse);
            spec.mRabbitHole = place;
            spec.mLot = place.RabbitHoleProxy.LotCurrent;
            spec.mStartTime = SimClock.CurrentTime();
            spec.mHoursAvailable = 3;
            object dayWas = FtmGet(null, typeof(AcademicCourse), "kTestDay");
            AcademicCourse c = new AcademicCourse(spec);
            EventListener ear = null;
            try
            {
                FtmSet(null, typeof(AcademicCourse), "kTestDay", exam ? SimClock.CurrentDayOfWeek : SimClock.DayBefore(SimClock.CurrentDayOfWeek));
                InteractionDefinition def;
                GameObject target;
                c.GetInteractionDefinitionAndTargetToGoToWork(out def, out target);
                InteractionInstance order = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (order == null || !s.InteractionQueue.Add(order)) throw new McpException(name + ": the queue refused EA's order");
                Vector3 from = s.Position;
                DateAndTime since = SimClock.CurrentTime();
                while (s.InteractionQueue.GetCurrentInteraction() != order || (s.Position - from).Length() < 2f)
                {
                    if (!FtmLateHas(s, order)) throw new McpException(name + ": the order ended before the Sim was on his way");
                    if (SimClock.ElapsedTime(TimeUnit.Minutes, since) > kFtmLateWay) throw new McpException(name + ": the Sim did not set out");
                    FtmLateTick();
                }
                if (s.SimInRabbitHolePosture) throw new McpException(name + ": the Sim was inside already");
                sFtmLateCourse = c;
                sFtmLateMissed = 0;
                ear = EventTracker.AddListener(EventTypeId.kOccupationJobMissed, FtmLateHeard);
                c.ForceEnd();  // EA's own end of a course
                since = SimClock.CurrentTime();
                while (FtmLateHas(s, order) && SimClock.ElapsedTime(TimeUnit.Minutes, since) < kFtmLateLook)
                {
                    if (s.SimInRabbitHolePosture) throw new McpException(name + ": the Sim got there while the watcher looked");
                    FtmLateTick();
                }
                bool goes = FtmLateHas(s, order), attended = c.HasTimedOut;
                if (goes && attended && sFtmLateMissed == 0) sFtmLateBad++;
                else if (!goes && !attended && sFtmLateMissed > 0) sFtmLateGood++;
                sFtmLateWhat += name + " over while the Sim is on the way: still goes there " + goes + ", booked as attended " + attended + ", booked as missed " + sFtmLateMissed + "; ";
            }
            finally
            {
                FtmSet(null, typeof(AcademicCourse), "kTestDay", dayWas);
                sFtmLateCourse = null;
                if (ear != null) EventTracker.RemoveListener(ear);
                if (!s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
                c.Cleanup();
            }
        }

        static bool FtmLateHas(Sim s, InteractionInstance i) { return !s.HasBeenDestroyed && new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }
    }
}
