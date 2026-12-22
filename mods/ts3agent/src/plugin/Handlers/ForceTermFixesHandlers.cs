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
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Agent
{
    // Forced repros for docs/8500 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, the Annex is made for the test. Nothing of the player's household is touched.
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

        // Gives the NPC these finished majors, asks for the gown several times and compares it with the gown of the wanted major.
        static void FtmGown(ulong[] majors, ulong want)
        {
            Sim s = sFtmSims[0];
            AcademicDegreeManager m = s.CareerManager.DegreeManager;
            if (m.Count > 0) throw new McpException("the NPC has degrees already, run setup again");
            foreach (ulong i in majors)
            {
                AcademicDegree d = m.AddNewDegree((AcademicDegreeNames)i);
                d.EarnedNumberOfCreditsTowardDegree = d.RequiredNumberOfCredit;
                sFtmAdded.Add(i);
            }
            FtmSet(m, typeof(AcademicDegreeManager), "mLastStudiedDegree", (AcademicDegreeNames)want);
            string[] n = { "Business", "Technology", "ScienceMed", "FineArts", "Comm", "PhysEd" };
            ResourceKey right = Sim.CreateAndAddTempOutfit(s, ResourceKey.CreateOutfitKeyFromProductVersion((s.SimDescription.Elder ? "e" : "a") + (s.IsFemale ? "f" : "m") + "BodyEP9Graduation" + n[want - 1], ProductVersion.EP9));
            int wrong = 0;
            for (int i = 0; i < 12; i++) if (CollegeGraduation.GetGraduationUniform(s) != right) wrong++;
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
                    sFtmSims[0] = FtmPick();
                    break;
                }
                case "latestgown":
                {
                    sFtmSims[0] = FtmPick();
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
                    ((FtmVoidFn)FtmFn(typeof(FtmVoidFn), sFtmAnnex, typeof(Annex), "CleanupAmbientSoundsAndVfx"))();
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
    }
}
