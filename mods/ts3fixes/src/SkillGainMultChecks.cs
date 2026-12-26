using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Skills;

namespace Ts3Fixes
{
    // skillgainmult harness check (docs/2950). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SkillGainMultCheck run: the pure rules (1 off per buff with EA's floor kept; the guard; Hive Mind's skill list;
        //   EA's skill lists), then the Sims in the world that hold one of the five buffs right now.
        //   result  one line "skillgainmult result (switch on|off): would 31001=, fixed 31000=, guard 31003=, errors 31002="
        //           (also to ts3native.log)
        public static object SkillGainMultCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("skillgainmult");
            if (what == "result")
            {
                string line = "skillgainmult result (switch " + (on ? "on" : "off") + "): would 31001=" + c[kSgmWould] + ", fixed 31000=" + c[kSgmFixed]
                    + ", guard 31003=" + c[kSgmGuard] + ", errors 31002=" + c[kSgmErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "skillgainmult <run|result>";
            int m;
            bool rows = SgmGain(2.5f, 1) == 1.5f && SgmGain(3f, 1) == 2f && SgmGain(4.5f, 2) == 2.5f && SgmGain(0.5f, 1) == 0f && SgmGain(0f, 1) == 0f
                && SgmGain(2.5f, 0) == 2.5f
                && SgmInSum(1.5f, 1.5f) && SgmInSum(1.75f, 1.5f) && !SgmInSum(0.25f, 1.5f) && !SgmInSum(1.25f, 1.5f) && !SgmInSum(0f, 0f)
                && SgmHiveCovers(SkillNames.Logic, new SkillNames[] { SkillNames.InfluenceNerd }) && !SgmHiveCovers(SkillNames.InfluenceNerd, new SkillNames[] { SkillNames.InfluenceNerd })
                && !SgmHiveCovers(SkillNames.None, null) && SgmHiveCovers(SkillNames.Logic, null)
                && SgmSets().Count == 29 && SgmSets().TryGetValue((ulong)SkillNames.Painting, out m) && m == kSgmCreative
                && SgmSets().TryGetValue((ulong)SkillNames.Logic, out m) && m == kSgmMind && !SgmSets().ContainsKey((ulong)SkillNames.Gardening);
            int sims = 0, holders = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.BuffManager == null) continue;
                sims++;
                BuffManager bm = s.BuffManager;
                if (bm.HasElement(BuffNames.FairyAuraEffectCreative) || bm.HasElement(BuffNames.FairyAuraProjectingCreative) || bm.HasElement(BuffNames.FairyAuraEffectMind)
                    || bm.HasElement(BuffNames.FairyAuraProjectingMind) || bm.HasElement(BuffNames.OrganicMidnightMudBuzz) || bm.HasElement(BuffNames.GeniusIQ)
                    || bm.HasElement(BuffNames.HiveMind)) holders++;
            }
            return "skillgainmult check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + sims + " Sims, " + holders
                + " holding a mis-scaled skill buff; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; would 31001=" + c[kSgmWould] + ", fixed 31000=" + c[kSgmFixed]
                + ", guard 31003=" + c[kSgmGuard] + ", errors 31002=" + c[kSgmErrors];
        }
    }
}
