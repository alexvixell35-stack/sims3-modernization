using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12368. University: taking a job back, the job picker, two gaps in EA's tables, and a parent as roommate. Switches are read per call; the two
    // tables are brought in line with their switch after every world load. [verified, decompiled + IL + shipped tuning]
    // Counters are would (switch off, the case came up) / fixed (switch on, put right) / errors.
    //
    //   rehireround    [118551-118553] ON: half the old level is rounded up with University installed too
    //   jobpickerlevel [118554-118556] ON: the job picker shows the level the Sim will be hired at
    //   suateducation  [118557-118559] ON: Education counts in the Business part of the aptitude test
    //   whiztech       [118560-118562] ON: Computer Whiz helps in Technology
    //   roommateparent [118563-118565] ON: no roommate whose children would be left without an adult
    public static partial class Fixes
    {
        const int kDgjRound = 118551, kDgjPicker = 118554, kDgjSuat = 118557, kDgjWhiz = 118560, kDgjParent = 118563;
        const BindingFlags kDgjAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sDgjDialogSim = typeof(CareerSelectionModel).GetField("mSim", kDgjAll);
        static readonly FieldInfo sDgjTraits = typeof(AcademicDegreeStaticData).GetField("mBeneficialTraits", kDgjAll);
        static FieldInfo sDgjBusiness;

        // EA's shipped rows. A row that reads differently is somebody's tuning and is left alone.
        static readonly OccupationNames[] sDgjEaBusiness = { OccupationNames.Business, OccupationNames.Criminal };
        static readonly TraitNames[] sDgjEaTechnology = { TraitNames.Ambitious, TraitNames.Genius, TraitNames.Workaholic, TraitNames.Brave, TraitNames.Daredevil, TraitNames.Handy };

        // The lists we put in and the ones they replaced: static tables of the program, nothing from a save.
        static OccupationNames[] sDgjOurBusiness, sDgjWasBusiness;
        static List<TraitNames> sDgjOurTraits, sDgjWasTraits;

        static void ApplyDegreeJobs()
        {
            Type test = typeof(UniversityWelcomeKit).GetNestedType("TakeAptitudeTest", kDgjAll);
            sDgjBusiness = test == null ? null : test.GetField("kBusinessCareer", kDgjAll);
            if (sDgjBusiness == null || sDgjBusiness.FieldType != typeof(OccupationNames[])) { sDgjBusiness = null; AppliedLog().Add("suateducation: kBusinessCareer not found, does nothing"); }
            if (sDgjTraits == null) AppliedLog().Add("whiztech: mBeneficialTraits not found, does nothing");
            if (sDgjDialogSim == null) AppliedLog().Add("jobpickerlevel: mSim not found, does nothing");
            Patch(typeof(CareerManager), "AdjustParameters", new Type[] { typeof(Sim), typeof(Occupation), typeof(AcquireOccupationParameters).MakeByRefType() }, typeof(DgjAdjustHook), "AdjustHook", "AdjustOrig");
            Patch(typeof(Career), "CloneCareerAtNewStartingLevel", new Type[] { typeof(int) }, typeof(DgjPickerHook), "PickerHook", "PickerOrig");
            Patch(typeof(RoommateManager), "CanBeRoommate", new Type[] { typeof(SimDescription) }, typeof(DgjRoommateHook), "RoommateHook", "RoommateOrig");
            World.OnWorldLoadFinishedEventHandler -= DgjWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += DgjWorldLoaded;
        }

        static void DgjError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- pure rules (also used by the check)

        // EA's own rule for a job that is taken back (Career.SetStartingLevelGeneric; the tuning comment says "rounded up in code").
        internal static int DgjRehired(float percent, int level) { return (int)Math.Ceiling(percent * (float)level); }

        // Is a level EA is about to set lower than the one the Sim gets back? have <= 0: none is set, then EA's own rounding stands.
        internal static bool DgjTooLow(int have, int back) { return have > 0 && have < back; }

        // The same entries as EA ships, in any order.
        internal static bool DgjShipped<T>(ICollection<T> row, ICollection<T> ea)
        {
            if (row == null || row.Count != ea.Count) return false;
            foreach (T x in ea) if (!row.Contains(x)) return false;
            return true;
        }

        // Would the Sim's children stay behind without an adult? others: age is young adult or above, one entry per other human of the household.
        internal static bool DgjLeavesMinors(List<bool> others) { return others.Count > 0 && !others.Contains(true); }

        // ---- rehireround

        // EA looks the level up in the branch the Sim worked in, then in the base branch.
        static CareerLevel DgjLevel(Career job, string branch, int level)
        {
            Dictionary<int, CareerLevel> d; CareerLevel l;
            if (branch != null && job.CareerLevels.TryGetValue(branch, out d) && d.TryGetValue(level, out l)) return l;
            return job.CareerLevels.TryGetValue(job.Level1.BranchName, out d) && d.TryGetValue(level, out l) ? l : null;
        }

        // The level the Sim gets back if the one in p is lower, else null. A higher one (a degree, followers, a boarding school, savedsimkeep) stays.
        static CareerLevel DgjRaise(Sim sim, Career job, CareerLevel have)
        {
            Occupation o;
            if (sim == null || job == null || have == null || !GameUtils.IsInstalled(ProductVersion.EP9) || !sim.CareerManager.QuitCareers.TryGetValue(job.Guid, out o)) return null;
            Career quit = o as Career;
            if (quit == null || quit.CurLevel == null) return null;
            int back = DgjRehired(Career.PercentLevelRehired, quit.Level);
            return DgjTooLow(have.Level, back) ? DgjLevel(job, quit.CurLevel.BranchName, back) : null;
        }

        public class DgjAdjustHook
        {
            public void AdjustHook(Sim sim, Occupation occupation, ref AcquireOccupationParameters occupationParameters)
            {
                AdjustOrig(sim, occupation, ref occupationParameters);
                try
                {
                    // JumpStartJob without a level, or no JumpStartJob: SetStartingLevel has the last word, and it rounds up
                    CareerLevel l = occupationParameters.JumpStartJob ? DgjRaise(sim, occupation as Career, occupationParameters.JumpStartLevel) : null;
                    if (l == null) return;
                    if (!ShortcutOn("rehireround")) { PatchCounters()[kDgjRound]++; return; }
                    occupationParameters.JumpStartLevel = l;
                    PatchCounters()[kDgjRound + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { DgjError("rehireround", kDgjRound, e); }
            }
            public void AdjustOrig(Sim sim, Occupation occupation, ref AcquireOccupationParameters occupationParameters) { }  // CareerManager.AdjustParameters
        }

        // ---- jobpickerlevel. CareerSelectionModel.ShowCareerSelection is the only caller of CloneCareerAtNewStartingLevel(int). `this` is the job that was quit,
        // already at its new level, or the town's shared career, with the first Sim who ever looked as its owner.

        // The level AcquireOccupation will give: the boarding school's, EA's AdjustParameters, then its first level.
        static CareerLevel DgjHired(Sim sim, Career shown, Career job)
        {
            CareerLevel have = null;
            // ShowCareerSelection asks the boarding school before it hires
            if (BoardingSchool.DidSimGraduate(sim.SimDescription, BoardingSchool.BoardingSchoolTypes.None, false))
            {
                AcquireOccupationParameters p = new AcquireOccupationParameters(job.Guid, false, false);
                BoardingSchool.UpdateAcquireOccupationParameters(sim.SimDescription.BoardingSchool, job.CareerGuid, ref p);
                if (p.JumpStartJob) have = p.JumpStartLevel;
            }
            Occupation quit;
            int val = job.CalculateBoostedStartingLevel();
            bool back = sim.CareerManager.QuitCareers.TryGetValue(job.Guid, out quit);
            if (back) val = Math.Max(val, (int)(Career.PercentLevelRehired * (float)quit.Level));
            if (val > 1 && (have == null || have.Level < val)) have = DgjLevel(job, null, val) ?? have;
            if (ShortcutOn("rehireround")) have = DgjRaise(sim, job, have) ?? have;
            return have ?? (back ? shown.CurLevel : null) ?? job.Level1;
        }

        static bool DgjSame(CareerLevel a, CareerLevel b) { return a == b || a != null && b != null && a.Level == b.Level && a.BranchName == b.BranchName; }

        public class DgjPickerHook
        {
            public Occupation PickerHook(int careerLevel)
            {
                Occupation r = PickerOrig(careerLevel);
                try
                {
                    Career me = (object)this as Career, job = r as Career;
                    Sim sim = sDgjDialogSim == null ? null : sDgjDialogSim.GetValue(CareerSelectionModel.Singleton) as Sim;
                    if (me == null || job == null || sim == null || sim.SimDescription == null || sim.CareerManager == null) return r;
                    SimDescription ea = job.OwnerDescription;
                    job.OwnerDescription = sim.SimDescription;  // the copy only
                    CareerLevel l = DgjHired(sim, me, job);
                    if (!ShortcutOn("jobpickerlevel"))
                    {
                        job.OwnerDescription = ea;
                        if (!DgjSame(job.CurLevel, l) || ea != sim.SimDescription) PatchCounters()[kDgjPicker]++;
                        return r;
                    }
                    if (DgjSame(job.CurLevel, l) && ea == sim.SimDescription) return r;
                    AcquireOccupationParameters p = new AcquireOccupationParameters(job.Guid, false, false);
                    p.JumpStartJob = true;
                    p.JumpStartLevel = l;
                    PatchCounters()[kDgjPicker + 1]++;
                    return job.CloneCareerAtNewStartingLevel(ref p);  // EA works out the pay bonus on what we return
                }
                catch (ResetException) { throw; }
                catch (Exception e) { DgjError("jobpickerlevel", kDgjPicker, e); return r; }
            }
            public Occupation PickerOrig(int careerLevel) { return null; }  // Career.CloneCareerAtNewStartingLevel(int)
        }

        // ---- suateducation, whiztech: one entry more in EA's tables, in memory

        static void DgjWorldLoaded(object sender, EventArgs e) { DgjTables(); }

        // Brings both tables in line with their switches; doing it twice changes nothing. Public: the repro calls it after it turned a switch.
        public static void DgjTables()
        {
            try { DgjBusinessTable(ShortcutOn("suateducation")); }
            catch (Exception e) { DgjError("suateducation", kDgjSuat, e); }
            try { DgjTechnologyTable(ShortcutOn("whiztech")); }
            catch (Exception e) { DgjError("whiztech", kDgjWhiz, e); }
        }

        static void DgjBusinessTable(bool on)
        {
            if (sDgjBusiness == null) return;
            OccupationNames[] now = sDgjBusiness.GetValue(null) as OccupationNames[];
            if (now != null && now == sDgjOurBusiness)
            {
                if (on) return;
                sDgjBusiness.SetValue(null, now = sDgjWasBusiness);
            }
            if (!DgjShipped<OccupationNames>(now, sDgjEaBusiness)) return;
            if (!on) { PatchCounters()[kDgjSuat]++; return; }
            sDgjWasBusiness = now;
            sDgjOurBusiness = new OccupationNames[] { now[0], now[1], OccupationNames.Education };
            sDgjBusiness.SetValue(null, sDgjOurBusiness);  // each test copies the reference when it is made
            PatchCounters()[kDgjSuat + 1]++;
        }

        static void DgjTechnologyTable(bool on)
        {
            AcademicDegreeStaticData d = sDgjTraits == null ? null : AcademicDegreeManager.GetStaticElement(AcademicDegreeNames.Technology);
            if (d == null) return;  // no University
            List<TraitNames> now = d.BeneficialTraits;
            if (now != null && now == sDgjOurTraits)
            {
                if (on) return;
                sDgjTraits.SetValue(d, now = sDgjWasTraits);
            }
            if (!DgjShipped<TraitNames>(now, sDgjEaTechnology) || d.DetrimentalTraits != null && d.DetrimentalTraits.Contains(TraitNames.ComputerWhiz)) return;
            if (!on) { PatchCounters()[kDgjWhiz]++; return; }
            sDgjWasTraits = now;
            List<TraitNames> ours = new List<TraitNames>(now);
            ours.Add(TraitNames.ComputerWhiz);
            sDgjOurTraits = ours;
            sDgjTraits.SetValue(d, ours);  // a new list: nobody who walks the old one is disturbed
            PatchCounters()[kDgjWhiz + 1]++;
        }

        // ---- roommateparent

        static bool DgjParentAlone(SimDescription d)
        {
            Household h = d == null ? null : d.Household;
            if (h == null || h.IsSpecialHousehold) return false;
            List<bool> others = new List<bool>();
            foreach (SimDescription m in h.AllSimDescriptions) if (m != null && m != d && m.IsHuman) others.Add(m.YoungAdultOrAbove);
            return DgjLeavesMinors(others);
        }

        public class DgjRoommateHook
        {
            public bool RoommateHook(SimDescription simDesc)
            {
                bool r = RoommateOrig(simDesc);
                if (!r) return r;
                try
                {
                    if (!DgjParentAlone(simDesc)) return r;
                    if (!ShortcutOn("roommateparent")) { PatchCounters()[kDgjParent]++; return r; }
                    PatchCounters()[kDgjParent + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { DgjError("roommateparent", kDgjParent, e); return r; }
            }
            public bool RoommateOrig(SimDescription simDesc) { return false; }  // RoommateManager.CanBeRoommate(SimDescription)
        }

        // ---- Ts3Fixes.Fixes.DegreeJobsCheck run: the hooks are in, the members were found, the rules answer right. result: one counter line per switch (also to ts3native.log).
        public static object DegreeJobsCheck(string what)
        {
            if (what == "result")
                return DgjLine("rehireround", kDgjRound) + "\n" + DgjLine("jobpickerlevel", kDgjPicker) + "\n" + DgjLine("suateducation", kDgjSuat) + "\n" + DgjLine("whiztech", kDgjWhiz) + "\n" + DgjLine("roommateparent", kDgjParent);
            if (what != "run") return "degreejobs <run|result>";
            int hooks = EpSwapCount(typeof(DgjAdjustHook)) + EpSwapCount(typeof(DgjPickerHook)) + EpSwapCount(typeof(DgjRoommateHook));
            bool members = sDgjBusiness != null && sDgjTraits != null && sDgjDialogSim != null;
            bool rules = DgjRehired(0.5f, 5) == 3 && DgjRehired(0.5f, 7) == 4 && DgjRehired(0.5f, 9) == 5 && DgjRehired(0.5f, 6) == 3 && DgjRehired(0.5f, 10) == 5
                && DgjTooLow(2, 3) && !DgjTooLow(4, 3) && !DgjTooLow(0, 2)
                && DgjShipped<OccupationNames>(new OccupationNames[] { OccupationNames.Criminal, OccupationNames.Business }, sDgjEaBusiness)
                && !DgjShipped<OccupationNames>(new OccupationNames[] { OccupationNames.Business, OccupationNames.Education }, sDgjEaBusiness)
                && DgjLeavesMinors(new List<bool>(new bool[] { false })) && !DgjLeavesMinors(new List<bool>(new bool[] { false, true })) && !DgjLeavesMinors(new List<bool>());
            return "degreejobs check: hooks " + hooks + " of 3; members " + members + "; rules " + rules + "; verdict: " + (hooks == 3 && members && rules ? "OK" : "UNEXPECTED");
        }

        static string DgjLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
