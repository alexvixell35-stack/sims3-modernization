using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Firefighter emergencies on the lot, and the stars after a job (docs/9101). Five switches, all ON by default. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   windowtask        [78030-78032] the job panel lists the burning windows of a large fire
    //   firereach         [78033-78035] fires start only where the firefighter can get to
    //   fireuniform       [78036-78038] a firefighter hired at an even level gets the turnout gear
    //   gnomeplace        [78039-78041] an angry gnome that finds no place does not stop the whole job from starting
    //   jobstars          [78042-78044] the stars after a job show how good the experience was, not always five
    public static partial class Fixes
    {
        const int kFreTask = 78030, kFreReach = 78033, kFreGear = 78036, kFreGnome = 78039, kFreStars = 78042;
        const BindingFlags kFreAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FreDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FreTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FreDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FreHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sFreLabels = typeof(OccupationStaticData).GetField("TrackedAsStaticDataMap", kFreAll), sFreTasks = typeof(OccupationStaticData).GetField("TaskStaticDataMap", kFreAll),
            sFreLevels = typeof(ActiveFireFighter).GetField("sLevelData", kFreAll);

        static void ApplyFireRescue()
        {
            if (ShortcutOn("windowtask") && FreHave("windowtask", sFreLabels, "OccupationStaticData.TrackedAsStaticDataMap") && FreHave("windowtask", sFreTasks, "OccupationStaticData.TaskStaticDataMap"))
                Patch(typeof(Occupation), "ConvertTasksToTaskInfo", new Type[] { typeof(bool) }, typeof(FreTaskHook), "ListHook", "ListOrig");
            if (ShortcutOn("firereach"))
                Patch(typeof(FireFightingJob), "FindIsolatedFirePosition", Type.EmptyTypes, typeof(FreReachHook), "FindHook", "FindOrig");
            if (ShortcutOn("fireuniform") && FreHave("fireuniform", sFreLevels, "ActiveFireFighter.sLevelData"))
                Patch(typeof(ActiveFireFighter), "GetOutfitForCurrentLevel", new Type[] { typeof(CASAgeGenderFlags), typeof(bool) }, typeof(FreGearHook), "GearHook", "GearOrig");
            if (ShortcutOn("gnomeplace"))
                Patch(typeof(FireFightingJob), "SetupTask", new Type[] { typeof(TaskId) }, typeof(FreGnomeHook), "TaskHook", "TaskOrig");
            if (ShortcutOn("jobstars"))
                Patch(typeof(ActiveCareer), "ShowJobCompletionXpEffect", new Type[] { typeof(Sim), typeof(string), typeof(float), typeof(int), typeof(int), typeof(int) }, typeof(FreStarsHook), "StarsHook", "StarsOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA's stars for a share of the range; the steps are EA's tuned ones.
        internal static int FreStars(float share, float[] steps)
        {
            int n = 1;
            for (int i = 0; i < steps.Length && !(share <= steps[i]); i++) n++;
            return n;
        }

        // The level at or below this one that has a uniform; -1: none.
        internal static int FreLevelWithGear(bool[] gear, int level)
        {
            for (int i = Math.Min(level, gear.Length) - 1; i >= 0; i--) if (gear[i]) return i;
            return -1;
        }

        // ---- windowtask ------------------------------------------------------------------------------------------------------

        static readonly List<OccupationNames> sFreSeen = new List<OccupationNames>();

        // A task whose label is written with other capitals than in the table of labels has no line in the panel.
        static void FreLabels(Occupation o)
        {
            if (sFreSeen.Contains(o.Guid)) return;
            OccupationStaticData d = Occupation.GetOccupationStaticData(o.Guid);
            if (d == null) return;
            IDictionary labels = (IDictionary)sFreLabels.GetValue(d);
            List<string> lost = new List<string>(), found = new List<string>();
            foreach (object t in ((IDictionary)sFreTasks.GetValue(d)).Values)
            {
                string name = ((TaskStaticData)t).TrackedAs;
                if (string.IsNullOrEmpty(name) || labels.Contains(name) || lost.Contains(name)) continue;
                foreach (object k in labels.Keys) if (string.Equals((string)k, name, StringComparison.OrdinalIgnoreCase)) { lost.Add(name); found.Add((string)k); break; }
            }
            if (lost.Count > 0)
            {
                if (!FreTry("windowtask", kFreTask)) return;
                for (int i = 0; i < lost.Count; i++) labels[lost[i]] = labels[found[i]];
                FreDone(labels.Contains(lost[0]), kFreTask);
            }
            sFreSeen.Add(o.Guid);
        }

        public class FreTaskHook
        {
            public Dictionary<uint, TaskInfo> ListHook(bool bShowCounts)
            {
                try { FreLabels((Occupation)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFreTask + 2]++; }
                return ListOrig(bShowCounts);
            }
            public Dictionary<uint, TaskInfo> ListOrig(bool bShowCounts) { return null; }
        }

        // ---- firereach -------------------------------------------------------------------------------------------------------

        // EA tests the way only when it also found a better spot nearby; a spot inside furniture is taken without a test.
        static bool FreCanReach(FireFightingJob job, Vector3 at)
        {
            Sim s = job.Occupation.OwnerDescription == null ? null : job.Occupation.OwnerDescription.CreatedSim;
            return s == null || at == Vector3.Invalid || s.CreateRoute().PlanToPointRadius(at, 0.5f).Succeeded();  // EA's own test
        }

        public class FreReachHook
        {
            public Vector3 FindHook()
            {
                Vector3 at = FindOrig(), first = at;
                try
                {
                    FireFightingJob job = (FireFightingJob)(object)this;
                    if (FreCanReach(job, at) || !FreTry("firereach", kFreReach)) return at;
                    for (int n = 0; n < 5; n++)  // as often as EA tries for one fire
                    {
                        at = FindOrig();
                        if (at == Vector3.Invalid || !FreCanReach(job, at)) continue;
                        FreDone(true, kFreReach);
                        return at;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFreReach + 2]++; }
                return first;  // nothing on this lot can be reached from here: EA's place
            }
            public Vector3 FindOrig() { return Vector3.Invalid; }
        }

        // ---- fireuniform -----------------------------------------------------------------------------------------------------

        public class FreGearHook
        {
            public ResourceKey GearHook(CASAgeGenderFlags age, bool isFemale)
            {
                ResourceKey key = GearOrig(age, isFemale);
                if (key != ResourceKey.kInvalidResourceKey) return key;
                try
                {
                    ActiveFireFighter f = (ActiveFireFighter)(object)this;
                    // a Sim who has gear keeps it, as EA does at a promotion to an even level
                    if (f.OwnerDescription == null || f.OwnerDescription.GetOutfitCount(OutfitCategories.AuxCareer) > 0) return key;
                    IList levels = (IList)sFreLevels.GetValue(null);
                    bool[] gear = new bool[levels.Count];
                    for (int i = 0; i < gear.Length; i++) gear[i] = levels[i] != null && ((FireFightingLevelStaticData)levels[i]).GetOutfitResourceKey(isFemale, age) != ResourceKey.kInvalidResourceKey;
                    int at = FreLevelWithGear(gear, f.CareerLevel);
                    if (at < 0 || !FreTry("fireuniform", kFreGear)) return key;
                    key = ((FireFightingLevelStaticData)levels[at]).GetOutfitResourceKey(isFemale, age);
                    FreDone(key != ResourceKey.kInvalidResourceKey, kFreGear);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFreGear + 2]++; }
                return key;
            }
            public ResourceKey GearOrig(CASAgeGenderFlags age, bool isFemale) { return ResourceKey.kInvalidResourceKey; }
        }

        // ---- gnomeplace ------------------------------------------------------------------------------------------------------

        public class FreGnomeHook
        {
            public bool TaskHook(TaskId taskId)
            {
                if (taskId != TaskId.AngryGnomes) return TaskOrig(taskId);
                try { return TaskOrig(taskId); }
                catch (NullReferenceException)
                {
                    if (!ShortcutOn("gnomeplace")) { PatchCounters()[kFreGnome]++; throw; }
                    PatchCounters()[kFreGnome + 1]++;
                    return false;  // EA's answer for every other task that finds no place: one gnome less
                }
            }
            public bool TaskOrig(TaskId taskId) { return false; }
        }

        // ---- jobstars --------------------------------------------------------------------------------------------------------

        public class FreStarsHook
        {
            public static void StarsHook(Sim sim, string icon, float xpGained, int lowEndXP, int highEndXP, int moneyEarned)
            {
                try
                {
                    float range = highEndXP - lowEndXP;
                    float[] steps = XpBasedCareer.kJobCompletionXPGainScale;
                    // EA divides the whole experience by the range; the part above its low end is meant
                    if (range > 0f && FreStars(xpGained / range, steps) != FreStars((xpGained - lowEndXP) / range, steps) && FreTry("jobstars", kFreStars))
                    {
                        FreDone(true, kFreStars);
                        xpGained -= lowEndXP;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFreStars + 2]++; }
                StarsOrig(sim, icon, xpGained, lowEndXP, highEndXP, moneyEarned);
            }
            public static void StarsOrig(Sim sim, string icon, float xpGained, int lowEndXP, int highEndXP, int moneyEarned) { }
        }
    }
}
