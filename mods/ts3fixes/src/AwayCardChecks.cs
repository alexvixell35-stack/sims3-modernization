using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness check of AwayCard.cs (docs/12612). Real: EA's refresh of the travel record (what it does for every Sim at a trip) and EA's rows
    // for the tooltip. SIMULATED: the degree is given and noted twice more (what earlier trips leave without simler90's core), the job is taken out and the teenager is made older only while the check runs.
    // Nothing is saved.
    public static partial class Fixes
    {
        public static object AwayCardCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("awaycard");
            string line = "awaycard " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                if (what == "result") line += "would " + kAwWould + "=" + (c[kAwWould] > 0 ? 1 : 0) + ", done " + (kAwWould + 1) + "=" + (c[kAwWould + 1] > 0 ? 1 : 0) + ", errors " + (kAwWould + 2) + "=" + c[kAwWould + 2];
                else line += AwForce();
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static MiniSimDescription AwRefresh(SimDescription d)
        {
            MiniSimDescription.AddMiniSim(d);
            return MiniSimDescription.Find(d.SimDescriptionId);
        }

        static int AwIcons(MiniSimDescription m)
        {
            int n = 0;
            foreach (KnownInfo k in m.GetKnownInfoOfSelf()) if (k.mDegreeIcons != null) n += k.mDegreeIcons.Count;
            return n;
        }

        static string AwForce()
        {
            FieldInfo jobField = typeof(CareerManager).GetField("mJob", BindingFlags.Instance | BindingFlags.NonPublic);
            SimDescription worker = null, teen = null;
            foreach (Sim s in LotManager.Actors)
            {
                SimDescription d = s == null || s.HasBeenDestroyed ? null : s.SimDescription;
                if (d == null || !d.IsHuman || s.IsSelectable || d.CareerManager == null || d.Partner != null || d.HomeWorld != GameUtils.GetCurrentWorld()) continue;
                if (worker == null && d.YoungAdultOrAbove && d.CareerManager.Occupation != null && d.CareerManager.DegreeManager != null && d.CareerManager.DegreeManager.GetCompletedDegreeEntries().Count == 0) worker = d;
                if (teen == null && d.Teen && d.CareerManager.School != null) teen = d;
            }
            if (worker == null || teen == null || jobField == null) return "worker " + (worker != null) + ", teenager " + (teen != null) + "; verdict: SETUP";

            MiniDegree degree = new MiniDegree();
            degree.AcademicDegreeName = AcademicDegreeNames.Business;
            degree.EarnedNumberOfCreditsTowardDegree = 120;
            List<MiniDegree> one = new List<MiniDegree>();
            one.Add(degree);
            worker.CareerManager.DegreeManager.AddMiniDegrees(one);
            MiniSimDescription m = AwRefresh(worker);
            List<MiniDegree> noted = (List<MiniDegree>)sAwDegrees.GetValue(m);
            noted.Add(degree);
            noted.Add(degree);
            m = AwRefresh(worker);
            int icons = AwIcons(m);
            bool jobNoted = !string.IsNullOrEmpty(m.JobOrServiceName);
            object job = jobField.GetValue(worker.CareerManager);
            bool jobStays;
            try
            {
                jobField.SetValue(worker.CareerManager, null);
                jobStays = !string.IsNullOrEmpty(AwRefresh(worker).JobOrServiceName);
            }
            finally { jobField.SetValue(worker.CareerManager, job); }
            bool jobBack = !string.IsNullOrEmpty(AwRefresh(worker).JobOrServiceName);

            AwRefresh(teen);
            bool schoolNoted = !string.IsNullOrEmpty(AwRefresh(teen).SchoolName);
            float years = teen.AgingYearsSinceLastAgeTransition;
            bool schoolStays;
            try
            {
                teen.Age = CASAgeGenderFlags.YoungAdult;
                schoolStays = !string.IsNullOrEmpty(AwRefresh(teen).SchoolName);
            }
            finally { teen.Age = CASAgeGenderFlags.Teen; teen.AgingYearsSinceLastAgeTransition = years; }

            string v = !jobNoted || !jobBack || !schoolNoted ? "WRONG" : icons >= 3 && jobStays && schoolStays ? "BROKEN" : icons == 1 && !jobStays && !schoolStays ? "FIXED" : "WRONG";
            return "a degree the record holds three times is shown after the next trip " + icons + " times; the old job " + (jobStays ? "stays" : "goes") + ", the old school " + (schoolStays ? "stays" : "goes") + "; a job and a school that are current are " + (jobNoted && jobBack && schoolNoted ? "noted" : "missing") + "; verdict: " + v;
        }
    }
}
