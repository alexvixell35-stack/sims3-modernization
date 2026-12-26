using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Dancing and drill holes (docs/8206). Two switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   dancegainstop  [69160-69162] a dance partner stops learning when the dance is cut off
    //   drillgnome     [69163-69165] the Egyptian gnome from a drill hole is really made
    public static partial class Fixes
    {
        const int kHreDance = 69160, kHreGnome = 69163;
        const string kHreWrong = "MagicGnomeEypt", kHreRight = "MagicGnomeEgypt";
        const BindingFlags kHreAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HreDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HreTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HreDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HreHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sHreLook = typeof(DrillHole).GetNestedType("Investigate", kHreAll);
        static readonly FieldInfo sHreGnomes = sHreLook != null ? sHreLook.GetField("kGnomeList", kHreAll) : null;

        static readonly FieldInfo sHreRunning = typeof(InteractionInstance).GetField("mActiveCommodityUpdates", kHreAll), sHreDanced = typeof(Stereo.DanceTogetherA).GetField("mCumulativeDanceTime", kHreAll);

        static void ApplyHobbyRest()
        {
            if (ShortcutOn("dancegainstop") && HreHave("dancegainstop", sHreRunning, "InteractionInstance.mActiveCommodityUpdates") && HreHave("dancegainstop", sHreDanced, "DanceTogetherA.mCumulativeDanceTime"))
                Patch(typeof(Stereo.DanceTogetherA), "Cleanup", Type.EmptyTypes, typeof(HreDanceHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("drillgnome") && HreHave("drillgnome", sHreGnomes, "DrillHole+Investigate.kGnomeList"))
                Patch(sHreLook, "HandleInvestigateOutcome", Type.EmptyTypes, typeof(HreGnomeHook), "OutcomeHook", "OutcomeOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The list with the misspelled name put right, or null when there is nothing to do.
        internal static string[] HreNames(string[] list)
        {
            if (list == null || Array.IndexOf(list, kHreWrong) < 0) return null;
            string[] r = (string[])list.Clone();
            for (int i = 0; i < r.Length; i++) if (r[i] == kHreWrong) r[i] = kHreRight;
            return r;
        }

        // ---- dancegainstop ------------------------------------------------------------------------------------------------

        // Pure: is this the order that dances with the partner? EA begins the order's motive changes when both stand together, just before
        // the skill gain, and ends them after it. An order that waits, or is still on its way to a Sim who dances with another, has none.
        // The violin's Dance Together has no motive changes in EA's tuning: there the time danced, which EA notes in the order, says it.
        internal static bool HreHeld(int motiveChanges, float danced) { return motiveChanges > 0 || danced > 0f; }

        public class HreDanceHook
        {
            public void CleanupHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                System.Collections.IList running = sHreRunning.GetValue(i) as System.Collections.IList;
                bool held = HreHeld(running == null ? 0 : running.Count, (float)sHreDanced.GetValue(i));  // read first: EA's Cleanup empties the list
                CleanupOrig();
                if (!held) return;
                try
                {
                    Sim t = i.Target as Sim;
                    if (t == null || t.HasBeenDestroyed || t.SkillManager == null || t.CurrentInteraction is Stereo.DanceSolo || t.CurrentInteraction is Stereo.DanceTogetherA) return;  // dances on, with somebody else
                    foreach (SkillNames n in new SkillNames[] { SkillNames.Dancing, SkillNames.ClubDancing })
                    {
                        Skill s = t.SkillManager.GetElement(n);
                        if (s == null || s.SkillGainRate <= 0f || !HreTry("dancegainstop", kHreDance)) continue;  // 0 after a dance that ended by itself
                        t.SkillManager.StopSkillGain(n);
                        HreDone(s.SkillGainRate <= 0f, kHreDance);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHreDance + 2]++; }
            }
            public void CleanupOrig() { }
        }

        // ---- drillgnome ---------------------------------------------------------------------------------------------------

        public class HreGnomeHook
        {
            public void OutcomeHook()
            {
                try
                {
                    string[] right = HreNames((string[])sHreGnomes.GetValue(null));
                    if (right != null && HreTry("drillgnome", kHreGnome))
                    {
                        sHreGnomes.SetValue(null, right);  // the object is named MagicGnomeEgypt everywhere else in EA's code
                        HreDone(HreNames((string[])sHreGnomes.GetValue(null)) == null, kHreGnome);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHreGnome + 2]++; }
                OutcomeOrig();
            }
            public void OutcomeOrig() { }
        }
    }
}
