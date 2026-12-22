using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // foosballteams (kFoosballTeams, ON by default: EA bug fix; docs/6501). [verified, decompiled] FoosballTable.GetWinnersAndLosers
    // decides every point as a chance for team A. Two of its rules work for one team only:
    //   fairies:  the bonus runs only for `num3 > 0`, so a fairy helps team A and never team B (the team B fallback for the sim is
    //             inside that branch and cannot be reached).
    //   hustlers: the difference is TeamA hustlers - TeamB SKILL LEVEL (GetTeamFoosballSkillLevel where GetTeamNumberOfHustlers
    //             belongs). Any skilled team B turns a point of team A over although nobody has the trait: with skill 5 and the
    //             shipped chance 0.5 it takes back 97% of them. EA's tuning comment: "Opposing hustlers cancel out".
    // Fix: our body, EA's formula and tunables, with the leading team's first fairy for either sign and hustlers minus hustlers. A
    // point where both rules agree with EA's takes EA's body. Counters [54020] would, [54021] fixed (points decided under a wrong
    // rule), [54022] errors. 54023-54029 spare.
    public static partial class Fixes
    {
        const int kFbtWould = 54020, kFbtFixed = 54021, kFbtErrors = 54022;
        static readonly FieldInfo sFbtA = typeof(FoosballTable).GetField("TeamA", kInstAll);
        static readonly FieldInfo sFbtB = typeof(FoosballTable).GetField("TeamB", kInstAll);

        static void ApplyFoosballTeams()
        {
            if (!ShortcutOn("foosballteams")) return;
            if (sFbtA == null || sFbtB == null) { AppliedLog().Add("foosballteams: not found: FoosballTable.TeamA / TeamB"); return; }
            Type team = typeof(FoosballTable.FoosballTeam).MakeByRefType();
            Patch(typeof(FoosballTable), "GetWinnersAndLosers", new Type[] { team, team }, typeof(FbtHook), "PointHook", "PointOrig");
        }

        // Pure (also used by the check): team A's chance to score.
        internal static float FbtChance(float even, float extraPlayer, float perSkill, float perFairy, int players, int skill, int fairies)
        {
            return even + Math.Sign(players) * extraPlayer + skill * perSkill + fairies * perFairy;
        }

        // Pure: the chance that the hustlers turn over a point the other team scored.
        internal static float FbtOverturn(float each, int hustlers) { return 1f - (float)Math.Pow(1f - each, Math.Abs(hustlers)); }

        // The fairy lead that counts: EA's rule for team A (nothing while the leading team's first fairy starves for moonlight), for both.
        static int FbtFairies(FoosballTable.FoosballTeam a, FoosballTable.FoosballTeam b)
        {
            int lead = a.GetTeamNumberOfFairies() - b.GetTeamNumberOfFairies();
            if (lead == 0) return 0;
            Sim f = (lead > 0 ? a : b).GetFirstFairyOnTeam();
            return f == null || f.BuffManager.HasElement(BuffNames.StarvingForMoonlight) ? 0 : lead;
        }

        public class FbtHook
        {
            public void PointHook(out FoosballTable.FoosballTeam winner, out FoosballTable.FoosballTeam loser)
            {
                int[] c = PatchCounters();
                try
                {
                    FoosballTable.FoosballTeam a = (FoosballTable.FoosballTeam)sFbtA.GetValue(this), b = (FoosballTable.FoosballTeam)sFbtB.GetValue(this);
                    int fairies = FbtFairies(a, b), hustlers = a.GetTeamNumberOfHustlers() - b.GetTeamNumberOfHustlers(), skillB = b.GetTeamFoosballSkillLevel();
                    if (fairies < 0 || b.GetTeamNumberOfHustlers() != skillB)
                    {
                        bool on = ShortcutOn("foosballteams");
                        c[on ? kFbtFixed : kFbtWould]++;
                        if (on)
                        {
                            bool aScores = RandomUtil.RandomChance01(FbtChance(FoosballTable.kBaseChanceOfScore, FoosballTable.kTwoOnOneBonus, FoosballTable.kBonusPerSkillLevelDifference,
                                FoosballTable.kBonusPerFairyDifference, a.NumPlayers == 0 || b.NumPlayers == 0 ? 0 : a.NumPlayers - b.NumPlayers, a.GetTeamFoosballSkillLevel() - skillB, fairies));
                            if (hustlers != 0 && aScores != hustlers > 0 && RandomUtil.RandomChance01(FbtOverturn(TraitTuning.TheHustlerFoosballOverturnPointChance, hustlers))) aScores = !aScores;
                            winner = aScores ? a : b;
                            loser = aScores ? b : a;
                            return;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFbtErrors]++; }
                PointOrig(out winner, out loser);
            }
            public void PointOrig(out FoosballTable.FoosballTeam winner, out FoosballTable.FoosballTeam loser) { winner = null; loser = null; }
        }
    }
}
