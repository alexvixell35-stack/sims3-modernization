using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // autoskilldesire (tuning kAutoSkillDesire, ON by default: EA's own AddElement steps on EA's shortcut path; docs/4503).
    //
    // [verified, decompiled SkillManager] SkillManager.AddAutomaticSkill (skill classes via SetTakenClass, Telescope Logic,
    // RockBand, the Pianist role) adds a new skill with mValues.Add directly. SkillManager.AddElement instead goes through
    // InternalAddElement, which also (1) gives the Sim the skill's desire motive (AddDesireIfNecessary ->
    // Motives.CreateMotive for the skill's commodity), (2) refreshes the skills panel (UpdateSkillUI) and (3) updates the
    // Sim's preferred venues (MetaAutonomyManager.UpdatePreferredVenuesForSim) unless a character import is running. A Sim
    // who learns a skill from a class therefore has no autonomous pull to practise it and no venue preference for it until
    // the next load rebuilds motives (Motives load path calls SkillManager.AddDesires). AddAutomaticSkill also indexes EA's
    // static skill table with [], which throws KeyNotFoundException for a skill whose pack is missing.
    // Fix: around EA's AddAutomaticSkill: a skill missing from the static table returns quietly (EA would throw); when EA's
    // call added the skill, run the same three EA steps InternalAddElement runs. Nothing else changes (EA's level-1 bump and
    // OnSkillAddition already ran). Applies to all Sims.
    //
    // Counters: [40630] fixed (desire + UI + venues added), [40631] would (switch off: skill added without them),
    // [40632] missing skill skipped (EA would throw), [40633] errors.
    public static partial class Fixes
    {
        const int kAsdFixed = 40630, kAsdWould = 40631, kAsdMissing = 40632, kAsdErrors = 40633;

        static readonly MethodInfo sAsdDesire = typeof(SkillManager).GetMethod("AddDesireIfNecessary", BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(Sim), typeof(Skill) }, null);
        static readonly PropertyInfo sAsdImport = AsdImportProp();

        static PropertyInfo AsdImportProp()
        {
            Type t = typeof(SkillManager).Assembly.GetType("Sims3.Gameplay.WorldBuilderUtil.CharacterImportOnGameLoad");
            return t != null ? t.GetProperty("InProgress", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
        }

        static void ApplyAutoSkillDesire()
        {
            if (!ShortcutOn("autoskilldesire")) return;
            if (sAsdDesire == null) { AppliedLog().Add("tuned: autoskilldesire: SkillManager.AddDesireIfNecessary MISSING, not patched"); return; }
            Patch(typeof(SkillManager), "AddAutomaticSkill", null, typeof(AsdHook), "AddAutomaticSkillHook", "AddAutomaticSkillOrig");
        }

        static bool AsdImporting()
        {
            try { return sAsdImport != null && (bool)sAsdImport.GetValue(null, null); } catch (Exception) { return false; }
        }

        // The steps EA's InternalAddElement runs and AddAutomaticSkill skips. Returns whether the desire motive exists now.
        internal static bool AsdComplete(SkillManager m, SkillNames n, Skill s)
        {
            Sim a = m.ActorDescription != null ? m.ActorDescription.CreatedSim : null;
            sAsdDesire.Invoke(m, new object[] { a, s });
            m.UpdateSkillUI(n);
            if (!AsdImporting()) MetaAutonomyManager.UpdatePreferredVenuesForSim(a);
            return a != null && a.Autonomy != null && a.Autonomy.Motives != null && s.Commodity != CommodityKind.None && a.Autonomy.Motives.HasMotive(s.Commodity);
        }

        public class AsdHook
        {
            public void AddAutomaticSkillHook(SkillNames skillNames)
            {
                SkillManager m = (SkillManager)(object)this;
                bool had = m.HasElement(skillNames);
                if (!had && SkillManager.GetStaticSkill(skillNames) == null && ShortcutOn("autoskilldesire"))
                {
                    PatchCounters()[kAsdMissing]++;  // EA's sDictionary[...] would throw KeyNotFoundException here
                    return;
                }
                AddAutomaticSkillOrig(skillNames);
                if (had) return;
                int[] c = PatchCounters();
                try
                {
                    Skill s = m.GetElement(skillNames);
                    if (s == null) return;
                    if (!ShortcutOn("autoskilldesire")) { c[kAsdWould]++; return; }
                    AsdComplete(m, skillNames, s);
                    c[kAsdFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kAsdErrors]++; }
            }
            public void AddAutomaticSkillOrig(SkillNames skillNames) { }  // the original
        }

        // autoskilldesire harness check (docs/4503). Read-only.
        //   result  one line "autoskilldesire result (switch on|off): would 40631=, fixed 40630=, missing 40632=, errors 40633="
        //           (also to ts3native.log for the queue's logRequire)
        public static object AutoSkillDesireCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("autoskilldesire");
            string line = "autoskilldesire result (switch " + (on ? "on" : "off") + "): would 40631=" + c[kAsdWould] + ", fixed 40630=" + c[kAsdFixed]
                + ", missing 40632=" + c[kAsdMissing] + ", errors 40633=" + c[kAsdErrors];
            if (what == "result") { DiagLine(line); return line; }
            return "autoskilldesire <result>; " + line;
        }
    }
}
