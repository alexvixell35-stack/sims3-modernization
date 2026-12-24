using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using System.Collections.Generic;
using System.Reflection;
using System;

namespace Ts3Agent
{
    // Forced repros for docs/12368. <switch>_force op run: makes Sims for the test, runs EA's own hiring, picker lines, aptitude score, class bonus or
    // roommate test on them and prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"; op undo removes them. "setup:" errors say
    // nothing about the fix, "control failed" ends the run.
    public static partial class Handlers
    {
        static void RegisterForceDegreeJobs()
        {
            Dispatcher.Register("rehireround_force", DgjfRehireCmd);
            Dispatcher.Register("jobpickerlevel_force", DgjfPickerCmd);
            Dispatcher.Register("suateducation_force", DgjfSuatCmd);
            Dispatcher.Register("whiztech_force", DgjfWhizCmd);
            Dispatcher.Register("roommateparent_force", DgjfRoommateCmd);
        }

        const BindingFlags kDgjfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate int DgjfTest(out string text);  // -1: as EA's bug has it, 1: right, 0: neither
        delegate uint DgjfScoreFn(int degree);
        static readonly List<Household> sDgjfMade = new List<Household>();

        static object DgjfRehireCmd(Args a) { RequireLive(); return DgjfRun(a, "rehireround", 118551, DgjfRehire); }
        static object DgjfPickerCmd(Args a) { RequireLive(); return DgjfRun(a, "jobpickerlevel", 118554, DgjfPicker); }
        static object DgjfSuatCmd(Args a) { RequireLive(); return DgjfRun(a, "suateducation", 118557, DgjfSuat); }
        static object DgjfWhizCmd(Args a) { RequireLive(); return DgjfRun(a, "whiztech", 118560, DgjfWhiz); }
        static object DgjfRoommateCmd(Args a) { RequireLive(); return DgjfRun(a, "roommateparent", 118563, DgjfRoommate); }

        static object DgjfRun(Args a, string sw, int slot, DgjfTest test)
        {
            Dictionary<string, object> r = Util.Obj();
            r["undone"] = DgjfUndo();
            if (a.Str("op", "run") == "undo") return r;
            if (!GameUtils.IsInstalled(ProductVersion.EP9)) throw new McpException("setup: University Life is not installed");
            bool on = ModOn(sw) == true;
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            int w = c[slot], f = c[slot + 1], e = c[slot + 2], v;
            string text;
            DgjfTables();
            try { v = test(out text); } finally { DgjfUndo(); }
            w = c[slot] - w; f = c[slot + 1] - f; e = c[slot + 2] - e;
            // a table that was already right before this arm counts nothing
            bool table = sw == "suateducation" || sw == "whiztech";
            string verdict = v < 0 && w > 0 && f == 0 && e == 0 ? "BROKEN" : v > 0 && (f > 0 || table && on) && w == 0 && e == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + text + "; controls ok; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
            return r;
        }

        static int DgjfUndo()
        {
            int n = sDgjfMade.Count;
            foreach (Household h in sDgjfMade)
                try
                {
                    foreach (SimDescription d in new List<SimDescription>(h.AllSimDescriptions)) if (d.CreatedSim != null) d.CreatedSim.Destroy();
                    h.Destroy();
                }
                catch (Exception e) { sAsyncLog.Add("degreejobs undo: " + e.Message); }
            sDgjfMade.Clear();
            return n;
        }

        // brings the two tables in line with the switches, as the fix does at a world load
        static void DgjfTables()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t == null ? null : t.GetMethod("DgjTables");
                if (m != null) { m.Invoke(null, null); return; }  // ours, never hooked
            }
            throw new McpException("setup: Ts3Fixes has no DgjTables");
        }

        static FieldInfo DgjfField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kDgjfAll);
            if (f == null) throw new McpException("setup: no field " + name);
            return f;
        }

        static void DgjfControl(bool ok, string text) { if (!ok) throw new McpException("control failed: " + text); }

        static List<SimDescription> DgjfFamily(bool live, params CASAgeGenderFlags[] ages)
        {
            Household h = Household.Create(true);
            sDgjfMade.Add(h);
            h.Name = "DegreeJobsTest";
            List<SimDescription> all = new List<SimDescription>();
            foreach (CASAgeGenderFlags age in ages)
            {
                SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                if (d == null) throw new McpException("setup: no Sim was made");
                d.FirstName = "Test" + all.Count; d.LastName = "DegreeJobsTest";
                h.Add(d);
                if (live && (Household.ActiveHouseholdLot == null || d.Instantiate(Household.ActiveHouseholdLot) == null)) throw new McpException("setup: the Sim did not come into the world");
                if (d.CareerManager == null || live && d.CareerManager.DegreeManager == null) throw new McpException("setup: the Sim has no career or degree manager");
                all.Add(d);
            }
            return all;
        }

        // ---- jobs

        static Career DgjfShared(OccupationNames job)
        {
            Career c = CareerManager.GetStaticOccupation(job) as Career;
            if (c == null || c.Locations == null || c.Locations.Count == 0) throw new McpException("setup: the town has no place for " + job);
            return c;
        }

        // EA's own hiring; the level the Sim starts at
        static int DgjfHire(SimDescription d, OccupationNames job)
        {
            AcquireOccupationParameters p = new AcquireOccupationParameters(DgjfShared(job).Locations[0], false, false);
            p.ForceAutomaticChange = true;
            if (!d.CareerManager.AcquireOccupation(p) || d.CareerManager.Occupation == null || d.CareerManager.Occupation.Guid != job) throw new McpException("setup: EA did not hire for " + job);
            return d.CareerManager.Occupation.CareerLevel;
        }

        static void DgjfLevel(SimDescription d, int level)
        {
            Career c = (Career)d.CareerManager.Occupation;
            AcquireOccupationParameters p = new AcquireOccupationParameters(c.Guid, false, false);
            CareerLevel l;
            if (!c.CareerLevels[c.Level1.BranchName].TryGetValue(level, out l)) throw new McpException("setup: no level " + level);
            p.JumpStartJob = true;
            p.JumpStartLevel = l;
            c.JumpStartJob(p);
            if (c.CareerLevel != level) throw new McpException("setup: level is " + c.CareerLevel + ", not " + level);
        }

        static void DgjfQuit(SimDescription d)
        {
            OccupationNames job = d.CareerManager.Occupation.Guid;
            d.CareerManager.Occupation.LeaveJob(false, Career.LeaveJobReason.kQuit);
            if (d.CareerManager.Occupation != null || !d.CareerManager.QuitCareers.ContainsKey(job)) throw new McpException("setup: the Sim did not quit");
        }

        // hired, brought to the level, quit; ready to be hired again
        static void DgjfWas(SimDescription d, int level)
        {
            if (d.CareerManager.Occupation != null) DgjfQuit(d);
            d.CareerManager.QuitCareers.Clear();
            DgjfHire(d, OccupationNames.Business);
            DgjfLevel(d, level);
            DgjfQuit(d);
        }

        static AcademicDegree DgjfDegree(SimDescription d, AcademicDegreeNames name, bool done)
        {
            AcademicDegree g = d.CareerManager.DegreeManager.AddNewDegree(name, done ? AcademicDegreeManager.GetRequiredNumberOfCredits(name) : 0);
            if (g == null) throw new McpException("setup: no degree " + name);
            if (done)
            {
                g.SetGpa(100f);
                if (!g.IsDegreeCompleted || g.CurrentGpaAsLetterGrade != AcademicsUtility.AcademicGrade.A) throw new McpException("setup: the degree is not done with an A");
            }
            return g;
        }

        static int DgjfRehire(out string text)
        {
            List<SimDescription> s = DgjfFamily(true, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Adult);
            int first = DgjfHire(s[0], OccupationNames.Business), right = 0, low = 0;
            string got = "";
            foreach (int level in new int[] { 5, 7, 9, 6 })
            {
                DgjfWas(s[0], level);
                int back = DgjfHire(s[0], OccupationNames.Business);
                if (level == 6) { DgjfControl(back == 3, "quit at 6, back at " + back + " (3)"); continue; }
                got += "quit at " + level + ", back at " + back + "; ";
                if (back == (level + 1) / 2) right++; else if (back == level / 2) low++;
            }
            DgjfControl(first == 1, "a first job starts at " + first + " (1)");
            DgjfDegree(s[1], AcademicDegreeNames.Business, true);
            DgjfWas(s[1], 5);
            int d5 = DgjfHire(s[1], OccupationNames.Business);
            Career c = (Career)s[1].CareerManager.Occupation;
            object tuning = DgjfField(typeof(Career), "kCareerBonusesForDegreeWithGradeOfA").GetValue(null);
            int bonus = (int)DgjfField(tuning.GetType(), "kCareerLevelBonusFromDegree").GetValue(tuning);
            float pay = (float)DgjfField(tuning.GetType(), "kBonusToCareerPay").GetValue(tuning), has = (float)DgjfField(typeof(Career), "mBonusPayFromDegreePerHour").GetValue(c);
            float once = (float)(int)(c.PayPerHourBase * pay);
            DgjfControl(d5 == Math.Max(3, bonus), "degree with an A, quit at 5: back at " + d5 + " (" + Math.Max(3, bonus) + ")");
            DgjfControl(has == once, "pay bonus of the degree " + has + " (" + once + ")");
            DgjfWas(s[1], 9);
            int d9 = DgjfHire(s[1], OccupationNames.Business);
            if (d9 == Math.Max(5, bonus)) right++; else if (d9 == Math.Max(4, bonus)) low++;
            text = got + "with a degree (level " + bonus + ") quit at 5, back at " + d5 + ", quit at 9, back at " + d9 + "; first job " + first + ", quit at 6 back at 3, pay bonus of the degree once";
            return right == 4 ? 1 : low == 4 ? -1 : 0;
        }

        // The lines of CareerSelectionModel.ShowCareerSelection that make one entry of the picker. The window itself is not opened.
        static Career DgjfShow(SimDescription d)
        {
            Career shared = DgjfShared(OccupationNames.Business);
            FieldInfo dialog = DgjfField(typeof(CareerSelectionModel), "mSim");
            if (dialog.GetValue(CareerSelectionModel.Singleton) != null) throw new McpException("setup: the job picker is open");
            Occupation v;
            dialog.SetValue(CareerSelectionModel.Singleton, d.CreatedSim);
            try
            {
                v = d.CareerManager.QuitCareers.TryGetValue(shared.Guid, out v) ? v.CloneCareerAtNewStartingLevel() : shared;
                if (v.OwnerDescription == null || !v.OwnerDescription.IsValidDescription) v.OwnerDescription = d;
                v = ((Career)v).CloneCareerAtNewStartingLevel(v.CalculateBoostedStartingLevel());
                ((Career)v).UpdateCareerBonusesForDegree();
            }
            finally { dialog.SetValue(CareerSelectionModel.Singleton, null); }
            return (Career)v;
        }

        static int DgjfPicker(out string text)
        {
            List<SimDescription> s = DgjfFamily(true, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Adult);
            Career shared = DgjfShared(OccupationNames.Business);
            SimDescription owner = shared.OwnerDescription;
            DgjfDegree(s[0], AcademicDegreeNames.Business, true);
            DgjfWas(s[2], 6);
            int alone; Career[] shown = new Career[3];
            try
            {
                shared.OwnerDescription = null;  // nobody has looked yet
                alone = DgjfShow(s[1]).CareerLevel;
                shared.OwnerDescription = null;
                for (int i = 0; i < 3; i++) shown[i] = DgjfShow(s[i]);
            }
            finally { shared.OwnerDescription = owner; }
            string t = ""; int same = 0;
            string[] who = { "with a degree", "without one, looks second", "quit at 6" };
            for (int i = 0; i < 3; i++)
            {
                int hired = DgjfHire(s[i], OccupationNames.Business);
                Career job = (Career)s[i].CareerManager.Occupation;
                bool pay = shown[i].PayPerHourOrStipend == job.PayPerHourOrStipend;
                t += (i == 0 ? "" : "; ") + who[i] + ": shown level " + shown[i].CareerLevel + ", hired at " + hired + ", pay " + (pay ? "as shown" : "other than shown");
                if (i == 0) DgjfControl(shown[i].CareerLevel == hired && pay, t);
                else if (shown[i].CareerLevel == hired && pay) same++;
            }
            DgjfControl(alone == 1, "a first job, first to look: shown level " + alone + " (1)");
            text = t + "; a first job, first to look, shown level 1";
            return same == 2 ? 1 : same == 0 ? -1 : 0;
        }

        // ---- the aptitude test. The interaction is made without its object: the score reads the Sim only.

        static uint DgjfScore(SimDescription d, AcademicDegreeNames name)
        {
            Type t = typeof(UniversityWelcomeKit).GetNestedType("TakeAptitudeTest", kDgjfAll);
            InteractionInstance i = t == null ? null : Activator.CreateInstance(t, true) as InteractionInstance;
            if (i == null) throw new McpException("setup: no aptitude test");
            i.InstanceActor = d.CreatedSim;
            DgjfField(t, "Actor").SetValue(i, d.CreatedSim);
            t.GetMethod("InitializeTuningArrays", kDgjfAll).Invoke(i, null);  // not hooked
            MethodInfo m = t.GetMethod("GetSUATScore", kDgjfAll);
            return ((DgjfScoreFn)Delegate.CreateDelegate(typeof(DgjfScoreFn), i, m))((int)name);  // bind-ok: private method of a concrete class
        }

        // EA gives a Sim nobody plays the skills of his new career level (Career.GiveCareerLevelSkills; Education 5: Charisma 2, Logic 1),
        // and skills and traits count in the score. Without them only the job is measured, below EA's limit of 400.
        static void DgjfBare(SimDescription d)
        {
            Type test = typeof(UniversityWelcomeKit).GetNestedType("TakeAptitudeTest", kDgjfAll);
            foreach (string row in new string[] { "kBusiness", "kTechnology" })
            {
                foreach (SkillNames x in (SkillNames[])DgjfField(test, row + "Skill").GetValue(null)) if (d.SkillManager.HasElement(x)) d.SkillManager.RemoveElement(x);
                foreach (TraitNames x in (TraitNames[])DgjfField(test, row + "Traits").GetValue(null)) if (d.TraitManager.HasElement(x)) d.TraitManager.RemoveElement(x);
            }
        }

        static int DgjfSuat(out string text)
        {
            SimDescription d = DgjfFamily(true, CASAgeGenderFlags.Adult)[0];
            DgjfBare(d);
            uint none = DgjfScore(d, AcademicDegreeNames.Business), tech = DgjfScore(d, AcademicDegreeNames.Technology);
            DgjfHire(d, OccupationNames.Education);
            DgjfLevel(d, 5);
            uint raw = DgjfScore(d, AcademicDegreeNames.Business);
            DgjfBare(d);
            uint teacher = DgjfScore(d, AcademicDegreeNames.Business), tech2 = DgjfScore(d, AcademicDegreeNames.Technology);
            DgjfQuit(d);
            d.CareerManager.QuitCareers.Clear();
            DgjfHire(d, OccupationNames.Business);
            DgjfLevel(d, 5);
            DgjfBare(d);
            uint business = DgjfScore(d, AcademicDegreeNames.Business);
            DgjfControl(business > none, "a job in Business at level 5: " + business + ", without a job " + none);
            DgjfControl(tech == tech2, "the Technology part changed: " + tech + ", " + tech2);
            text = "Business part without a job " + none + ", at level 5 of Education " + teacher + ", at level 5 of Business " + business + "; Technology part " + tech + " both times (skills and traits taken away; with the skills EA gives an NPC teacher " + raw + ")";
            return teacher == business ? 1 : teacher == none ? -1 : 0;
        }

        // ---- the class and study bonus

        static bool DgjfNear(float a, float b) { return Math.Abs(a - b) < 0.0001f; }

        static int DgjfWhiz(out string text)
        {
            SimDescription d = DgjfFamily(true, CASAgeGenderFlags.Adult)[0];
            AcademicDegree tech = DgjfDegree(d, AcademicDegreeNames.Technology, false), science = DgjfDegree(d, AcademicDegreeNames.Science, false);
            foreach (TraitNames x in new TraitNames[] { TraitNames.ComputerWhiz, TraitNames.Handy }) if (d.TraitManager.HasElement(x)) d.TraitManager.RemoveElement(x);
            float t0 = tech.GetPerformanceMultiplier(d), s0 = science.GetPerformanceMultiplier(d);
            if (!d.TraitManager.AddElement(TraitNames.ComputerWhiz)) throw new McpException("setup: the Sim did not take the trait");
            float t1 = tech.GetPerformanceMultiplier(d), s1 = science.GetPerformanceMultiplier(d);
            if (!d.TraitManager.AddElement(TraitNames.Handy)) throw new McpException("setup: the Sim did not take the second trait");
            float handy = tech.GetPerformanceMultiplier(d) - t1;
            DgjfControl(handy > 0f, "Handy gives " + handy + " in Technology");
            DgjfControl(DgjfNear(s0, s1), "Computer Whiz changed Science by " + (s1 - s0));
            text = "Computer Whiz gives " + (t1 - t0) + " in Technology, Handy " + handy + "; in Science " + (s1 - s0);
            return DgjfNear(t1 - t0, handy) ? 1 : DgjfNear(t1, t0) ? -1 : 0;
        }

        // ---- roommates: EA's test and EA's list of candidates. Nobody moves in.

        static int DgjfRoommate(out string text)
        {
            RoommateManager m = Household.RoommateManager;
            if (m == null) throw new McpException("setup: no roommate manager");
            SimDescription single = DgjfFamily(false, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Child)[0], alone = DgjfFamily(false, CASAgeGenderFlags.Adult)[0];
            List<SimDescription> pair = DgjfFamily(false, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Child);
            Relationship q = Relationship.Get(pair[0], pair[1], true);
            q.LTR.ForceChangeState(Sims3.UI.Controller.LongTermRelationshipTypes.Partner);
            List<SimDescription> list = Household.AllTownieSimDescriptions(delegate(SimDescription d) { return m.CanBeRoommate(d); });
            DgjfControl(list.Contains(alone), "an adult without a family is not taken (roommates of one gender only?)");
            DgjfControl(list.Contains(pair[0]) && list.Contains(pair[1]), "a parent with a partner is not taken");
            bool can = m.CanBeRoommate(single);
            DgjfControl(can == list.Contains(single), "test and list differ");
            text = "a single parent with a child can be a roommate " + can + "; a parent with a partner True, an adult without a family True; candidates " + list.Count;
            return can ? -1 : 1;
        }
    }
}
