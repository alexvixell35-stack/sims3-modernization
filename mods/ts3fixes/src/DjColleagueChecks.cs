using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Skills;

namespace Ts3Fixes
{
    // Harness checks of DjColleague.cs (docs/12605). Real: EA's two functions, the DJ skill, two jobs. Given: a DJ booth that stands nowhere, the kind of music it plays, who is on whose list.
    public static partial class Fixes
    {
        public static object DjRandomCheck(string what) { return DcCheck("djrandom", kDcDj, what); }
        public static object ColleagueKnownCheck(string what) { return DcCheck("colleagueknown", kDcJob, what); }

        static object DcCheck(string sw, int slot, string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            string line = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                Sim a = PlumbBob.SelectedActor, b = null;
                if (a != null) foreach (Sim s in a.Household.Sims) if (s != a && s.IsHuman && s.SimDescription.YoungAdultOrAbove) { b = s; break; }
                if (what == "result") line += "would " + slot + "=" + (c[slot] > 0 ? 1 : 0) + ", done " + (slot + 1) + "=" + (c[slot + 1] > 0 ? 1 : 0) + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (b == null || !a.SimDescription.YoungAdultOrAbove) line += "two grown Sims needed; verdict: UNKNOWN";
                else line += sw == "djrandom" ? DcDjForce(b, on) : DcJobForce(a.SimDescription, b.SimDescription, on);
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        static string DcVerdict(bool good, bool broken, bool on) { return "; verdict: " + (good && on ? "FIXED" : broken && !on ? "BROKEN" : "WRONG"); }

        // 300 draws for each kind now playing: how many of the kinds repeat themselves, and is every other one drawn
        static string DcDraw(DJTurntable booth, FieldInfo now, Sim dj, out int repeats, out bool all)
        {
            int n = DcUnlocked(booth, dj);
            repeats = 0; all = true;
            for (int k = 0; k < n; k++)
            {
                int[] seen = new int[n];
                now.SetValue(booth, k);
                for (int i = 0; i < 300; i++)
                {
                    int g = booth.GetRandomGenre(dj);
                    if (g < 0 || g >= n) return "a kind that is not unlocked";
                    seen[g]++;
                }
                if (seen[k] > 0) repeats++;
                for (int g = 0; g < n; g++) if (g != k && seen[g] < 300 / n / 2) all = false;
            }
            return n + " kinds, " + repeats + " repeat, all others drawn " + all;
        }

        static string DcDjForce(Sim dj, bool on)
        {
            BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            DJTurntable booth = new DJTurntable();
            FieldInfo now = typeof(DJTurntable).GetField("mCurrentGenre", hidden), last = typeof(DJTurntable).GetField("mRandomGenreIndex", hidden);
            if (now == null || last == null) return "no field; verdict: UNKNOWN";
            last.SetValue(booth, DJTurntable.kGenreUnlockLevels.Length - 1);
            dj.SkillManager.RemoveElement(SkillNames.DJTurntable);
            Skill skill = dj.SkillManager.AddElement(SkillNames.DJTurntable);
            if (skill == null) return "no DJ skill; verdict: UNKNOWN";
            int few, many; bool fewAll, manyAll;
            string line = "beginner: " + DcDraw(booth, now, dj, out few, out fewAll);
            while (skill.SkillLevel < skill.MaxSkillLevel && skill.SkillLevel < 5) skill.ForceSkillLevelUp(skill.SkillLevel + 1);
            line += "; master: " + DcDraw(booth, now, dj, out many, out manyAll);
            dj.SkillManager.RemoveElement(SkillNames.DJTurntable);
            return line + DcVerdict(few == 0 && many == 0 && fewAll && manyAll, few > 0, on);
        }

        static string DcJobForce(SimDescription a, SimDescription b, bool on)
        {
            Career job = null;
            foreach (Career k in CareerManager.CareerList) if (k is LawEnforcement) { job = k; break; }
            if (job == null || job.Locations.Count == 0) return "no police station; verdict: UNKNOWN";
            foreach (SimDescription d in new SimDescription[] { a, b })
            {
                AcquireOccupationParameters ask = new AcquireOccupationParameters(job.Guid, job.Locations[0], false, false);
                ask.ForceAutomaticChange = true;  // no question window in a check
                d.CreatedSim.AcquireOccupation(ask);
                if (d.Occupation == null || d.Occupation.Coworkers == null) return "no job; verdict: UNKNOWN";
            }
            a.Occupation.RemoveCoworker(b); b.Occupation.RemoveCoworker(a);
            bool none = Occupation.HaveCoworkerRelation(a, b) || Occupation.HaveCoworkerRelation(b, a);
            b.Occupation.AddCoworker(a);
            bool first = Occupation.HaveCoworkerRelation(b, a), second = Occupation.HaveCoworkerRelation(a, b);
            b.Occupation.RemoveCoworker(a);
            string line = "on nobody's list " + none + "; on the list of the other: asked from there " + first + ", asked from here " + second;
            return line + DcVerdict(!none && first && second, !none && first && !second, on);
        }
    }
}
