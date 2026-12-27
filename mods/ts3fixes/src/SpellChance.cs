using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // spellchance / spellchancehh (tuning kSpellChance / kSpellChanceHh, default off; docs/2229). Two bugs in a witch's
    // wand success chance [verified, ilspycmd on Sims3GameplaySystems]:
    //   1. MagicWand.SuccessChance (both overloads) returns BaseSuccessChance (80, hands 100) + level * 3 - spell level * 4
    //      - 10 (low on magic) - skeptic bump + kMoonPhaseSuccessRateModifier[World.GetLunarPhase()], and every caller
    //      rolls it with RandomUtil.RandomChance (0-100). The shipped moon row is 0.25 at full moon and 0 elsewhere (code
    //      default 0.2 full / -0.2 new moon), a 0-1 scale, so the full-moon bonus is a quarter of one percent.
    //   2. MagicallyUpgrade.Run asks SuccessChance(Actor, SpellType.IceBlast, level) (ldc.i4.5), so Upgrade (shipped level
    //      3) is rolled with Ice Blast's level (2): 4 points too easy against EA's own spell-level table.
    // Fix: the hook runs EA's SuccessChance, then adds SpellChanceCore.Delta: the moon entry times (MoonScale - 1), and for
    // the Upgrade roll (the caster's current interaction is MagicallyUpgrade and the spell asked is IceBlast) the
    // difference of the two spell levels times kSpellLevelSuccessRateMultiplier. A Depleted Magic caster keeps EA's 0.
    // Spell outcomes change household Sims, so an active-household (or unknown-scope) caster needs spellchancehh.
    // Hooks install only when either switch is True at load; the runtime switches decide per call. A missing field
    // (another game version) leaves EA's result. Counters [12250-12254]: moon terms scaled / Upgrade rolls on Upgrade's
    // level / of them a household caster / would (off or scope) / errors.
    public static partial class Fixes
    {
        static void ApplySpellChance()
        {
            if (!Instantiator.kSpellChance && !Instantiator.kSpellChanceHh) return;
            Patch(typeof(MagicWand), "SuccessChance", new Type[] { typeof(Sim), typeof(MagicWand.SpellType), typeof(int) }, typeof(ScHook), "TypeHook", "TypeOrig");
            Patch(typeof(MagicWand), "SuccessChance", new Type[] { typeof(Sim), typeof(int), typeof(int) }, typeof(ScHook), "LevelHook", "LevelOrig");
        }

        public class ScHook
        {
            public float TypeHook(Sim actor, MagicWand.SpellType typeOfSpell, int spellcastingLevel)
            {
                float r = TypeOrig(actor, typeOfSpell, spellcastingLevel);
                return r + ScDelta(actor, typeOfSpell == MagicWand.SpellType.IceBlast);
            }
            public float TypeOrig(Sim actor, MagicWand.SpellType typeOfSpell, int spellcastingLevel) { return 0f; }  // receives MagicWand.SuccessChance(Sim, SpellType, int)

            public float LevelHook(Sim actor, int spellLevel, int spellcastingLevel)
            {
                float r = LevelOrig(actor, spellLevel, spellcastingLevel);
                return r + ScDelta(actor, false);
            }
            public float LevelOrig(Sim actor, int spellLevel, int spellcastingLevel) { return 0f; }  // receives MagicWand.SuccessChance(Sim, int, int)
        }

        static FieldInfo sScMoon, sScLevels, sScPerLevel;

        static FieldInfo ScField(string name)
        {
            FieldInfo f = typeof(MagicWand).GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) throw new MissingFieldException("MagicWand", name);
            return f;
        }

        // What to add to EA's chance (0 = EA's result).
        static float ScDelta(Sim actor, bool askedIceBlast)
        {
            try
            {
                if (actor == null || actor.BuffManager == null || actor.BuffManager.HasElement(BuffNames.DepletedMagic)) return 0f;  // EA's 0 stays
                if (sScMoon == null) { sScMoon = ScField("kMoonPhaseSuccessRateModifier"); sScLevels = ScField("kSpellLevels"); sScPerLevel = ScField("kSpellLevelSuccessRateMultiplier"); }
                float[] row = (float[])sScMoon.GetValue(null);
                int phase = (int)World.GetLunarPhase();
                float moon = row != null && phase >= 0 && phase < row.Length ? row[phase] : 0f;
                bool upgrade = askedIceBlast && actor.CurrentInteraction is MagicWand.MagicallyUpgrade;
                int ice = 0, up = 0;
                if (upgrade)
                {
                    int[] levels = (int[])sScLevels.GetValue(null);
                    int i = (int)MagicWand.SpellType.IceBlast, u = (int)MagicWand.SpellType.Upgrade;
                    if (levels == null || levels.Length <= u) upgrade = false;
                    else { ice = levels[i]; up = levels[u]; }
                }
                float d = SpellChanceCore.Delta(moon, SpellChanceCore.MoonScale(row), upgrade, ice, up, (float)sScPerLevel.GetValue(null));
                if (d == 0f) return 0f;
                Household act = Household.ActiveHousehold;
                bool household = IsPlayerSim(actor) || actor.Household == null || act == null || actor.Household == act;
                if (!SpellChanceCore.Want(household, ShortcutOn("spellchance"), ShortcutOn("spellchancehh"))) { PatchCounters()[12253]++; return 0f; }
                int[] n = PatchCounters();
                if (moon != 0f) n[12250]++;
                if (upgrade && ice != up) n[12251]++;
                if (household) n[12252]++;
                return d;
            }
            catch (Exception) { PatchCounters()[12254]++; return 0f; }
        }
    }
}
