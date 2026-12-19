using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2122: starmass (+ starmasshh), default off. Rules in StarMassCore.cs.
    //  [verified, ilspycmd Telescope.CreateStar] a star found by Search the Galaxy gets three weighted rolls, colour (5), type (6)
    //  and mass (6). EA builds the mass chances in array3 from kStarMassWeights / kStarMassDifficulties and the Logic level, then
    //  rolls the mass with GetWeightedIndex(array), the colour chances: the mass follows the colour tuning, ignores the mass
    //  tuning, and the sixth mass (Ginormus, the top kStarMassValues entry) is never rolled. The star's value is computed lazily
    //  (TelescopeDiscovery.Value) after CreateStar returns, and the naming dialog and the payout read it later.
    //  Fix: after EA's CreateStar, the mass is rolled again from the mass chances EA built. Colour and type stay EA's rolls.
    //  The discovery is kept in the finder's Logic skill (household data), so household Sims need starmasshh too; EA creates
    //  stars only for selectable Sims (RunSearchGalaxyCallback), so starmass alone changes nothing for a played household.
    //  Counters: [10400] masses rolled from the mass chances, [10401] stars rolled with the colour chances (switch off or Sim
    //  out of scope), [10402] errors.
    public static partial class Fixes
    {
        static readonly FieldInfo sSmWeights = typeof(Telescope).GetField("kStarMassWeights", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sSmDiffs = typeof(Telescope).GetField("kStarMassDifficulties", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        static bool SmOn(Sim s)
        {
            if (!ShortcutOn("starmass")) return false;
            return ShortcutOn("starmasshh") || s == null || !IsPlayerDesc(s.SimDescription);
        }

        static void ApplyStarMass()
        {
            if (sSmWeights == null || sSmDiffs == null) { AppliedLog().Add("starmass: not found: Telescope.kStarMassWeights / kStarMassDifficulties"); return; }
            Patch(typeof(Telescope), "CreateStar", new Type[] { typeof(Sim) }, typeof(StarMassHook), "CreateHook", "CreateOrig");
        }

        static void SmFix(Sim s, Telescope.StarDiscovery star)
        {
            if (star == null) return;
            try
            {
                if (!SmOn(s)) { PatchCounters()[10401]++; return; }
                int level = 0;
                LogicSkill logic = s == null ? null : s.SkillManager.GetSkill<LogicSkill>(SkillNames.Logic);
                if (logic != null) level = logic.SkillLevel;
                float[] chances = StarMassCore.MassChances(level, sSmWeights.GetValue(null) as float[], sSmDiffs.GetValue(null) as float[]);
                if (!StarMassCore.Usable(chances)) return;
                int mass = RandomUtil.GetWeightedIndex(chances);   // EA's own weighted pick, as for colour and type
                if (mass < 0 || mass >= (int)Telescope.StarMass.MaxNum) return;
                star.Mass = (Telescope.StarMass)mass;
                PatchCounters()[10400]++;
            }
            catch (Exception) { PatchCounters()[10402]++; }
        }

        public class StarMassHook
        {
            public static Telescope.StarDiscovery CreateHook(Sim s)
            {
                Telescope.StarDiscovery star = CreateOrig(s);
                SmFix(s, star);
                return star;
            }
            public static Telescope.StarDiscovery CreateOrig(Sim s) { return null; } // receives Telescope.CreateStar's original body
        }
    }
}
