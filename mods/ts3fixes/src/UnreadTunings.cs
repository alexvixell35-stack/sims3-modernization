using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three tunings that EA loads and then throws away (docs/7600), each with its own switch, all ON by default (EA bug fixes).
    // Every Sim (docs/1024). All causes [verified, decompiled and IL: ldsfld; pop]. No tuning value changes.
    //   martialfightskill: SocialCallback.DecideWinnerOfFightGeneral adds the athletic and trait terms to the chance, but not
    //     Conversation.kMartialArtsSkillFightModifier ("each level of difference ... changes the chance the Sim will win"). Now the
    //     winner is drawn again with that term when both Sims know martial arts and EA's fixed rules (Loser, bodybuilder) do not decide.
    //   firegasleak: EmergencyFireObject.SpreadChance looks for a leaking gas stove and multiplies with or without one. Now only with one.
    //   childtoyscore: ToyBoxToy and ToyBox.GetEnvironmentScore test for a child or a Childish Sim and add the bonus for everybody. Now only
    //     for them, as EA's own StuffedAnimal and Xylophone do.
    // Counters: would / fixed / errors each: [65000-65002] martialfightskill, [65003-65005] firegasleak, [65006-65008] childtoyscore.
    // 65009-65019 spare.
    public static partial class Fixes
    {
        const int kWutFight = 65000, kWutFire = 65003, kWutToy = 65006;
        const BindingFlags kWutStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void ApplyUnreadTunings()
        {
            if (ShortcutOn("martialfightskill"))
                Patch(typeof(SocialCallback), "DecideWinnerOfFightGeneral", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance), typeof(bool) }, typeof(WutFightHook), "FightHook", "FightOrig");
            if (ShortcutOn("firegasleak")) Patch(typeof(EmergencyFireObject), "SpreadChance", new Type[] { typeof(bool), typeof(Lot) }, typeof(WutFireHook), "SpreadHook", "SpreadOrig");
            if (ShortcutOn("childtoyscore"))
            {
                Patch(typeof(ToyBoxToy), "GetEnvironmentScore", new Type[] { typeof(Sim) }, typeof(WutToyHook), "ScoreHook", "ScoreOrig");
                Patch(typeof(ToyBox), "GetEnvironmentScore", new Type[] { typeof(Sim) }, typeof(WutToyBoxHook), "ScoreHook", "ScoreOrig");
            }
        }

        static void WutCount(string sw, int slot) { PatchCounters()[ShortcutOn(sw) ? slot + 1 : slot]++; }

        static float WutTuned(Type t, string field) { return (float)t.GetField(field, kWutStatic).GetValue(null); }

        // Pure: what the martial arts levels add to the actor's chance.
        internal static float WutSkillTerm(int actorLevel, int targetLevel, float perLevel) { return (actorLevel - targetLevel) * perLevel; }

        // Pure: the spread chance without the gas leak multiplier that EA has put in.
        internal static float WutNoLeak(float chance, float multiplier) { return multiplier > 0f ? chance / multiplier : chance; }

        static bool WutTough(Sim s)
        {
            return s.HasTrait(TraitNames.Brave) || s.BuffManager.HasElement(BuffNames.OddlyPowerful) || s.HasTrait(TraitNames.Evil) || s.HasTrait(TraitNames.MeanSpirited);
        }

        static bool WutBodyBuilder(Sim s)
        {
            Athletic a = s.SkillManager.GetSkill<Athletic>(SkillNames.Athletic);
            return a != null && a.IsBodyBuilder();
        }

        static float WutFightChance(Sim actor, Sim target, bool isTombMummy, int actorLevel, int targetLevel)
        {
            float c = isTombMummy ? WutTuned(typeof(SocialCallback), "kTombMummyAttackBaseVictoryChance") : 0.5f;
            c += (Math.Max(0, actor.SkillManager.GetSkillLevel(SkillNames.Athletic)) - Math.Max(0, target.SkillManager.GetSkillLevel(SkillNames.Athletic))) * Conversation.AthleticSkillFightModifier;
            if (WutTough(actor)) c += Conversation.TraitSimFightModifier;
            if (WutTough(target)) c -= Conversation.TraitSimFightModifier;
            if (actor.HasTrait(TraitNames.CanApprehendBurglar)) c += Police.PoliceFightModifier;
            return c + WutSkillTerm(actorLevel, targetLevel, Conversation.kMartialArtsSkillFightModifier);
        }

        public class WutFightHook
        {
            public static void FightHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i, bool isTombMummy)
            {
                FightOrig(actor, target, interaction, topic, i, isTombMummy);
                try
                {
                    SocialInteractionA social = i as SocialInteractionA;
                    if (social == null || actor.SimDescription.IsBonehilda || target.SimDescription.IsBonehilda) return;
                    int a = actor.SkillManager.GetSkillLevel(SkillNames.MartialArts), b = target.SkillManager.GetSkillLevel(SkillNames.MartialArts);
                    if (a <= 0 || b <= 0 || a == b) return;  // one trained Sim: EA lets him win; same level: nothing to add
                    if (actor.HasTrait(TraitNames.Loser) != target.HasTrait(TraitNames.Loser) || WutBodyBuilder(actor) != WutBodyBuilder(target)) return;  // EA's fixed rules
                    WutCount("martialfightskill", kWutFight);
                    if (ShortcutOn("martialfightskill")) social.ActorWinsFight = RandomUtil.RandomChance01(WutFightChance(actor, target, isTombMummy, a, b));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWutFight + 2]++; }
            }
            public static void FightOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i, bool isTombMummy) { }
        }

        public class WutFireHook
        {
            public static float SpreadHook(bool tileHasBurnableObject, Lot lot)
            {
                float ea = SpreadOrig(tileHasBurnableObject, lot);
                try
                {
                    if (lot != null) foreach (IStove s in lot.GetObjects<IStove>()) if (s.HasGasLeak) return ea;
                    WutCount("firegasleak", kWutFire);
                    return ShortcutOn("firegasleak") ? WutNoLeak(ea, WutTuned(typeof(EmergencyFireObject), "kFireSpreakMultiplier")) : ea;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWutFire + 2]++; return ea; }
            }
            public static float SpreadOrig(bool tileHasBurnableObject, Lot lot) { return 0f; }
        }

        static float sWutToyScore = float.NaN;  // ToyBoxToy.kChildishEnvironmentScore, read once: this runs for every toy a room is scored for

        // EA's score without the bonus for a Sim who is neither a child nor Childish.
        static float WutToyScore(float ea, Sim s, float bonus)
        {
            if (bonus == 0f || s.SimDescription.ChildOrBelow || s.TraitManager.HasElement(TraitNames.Childish)) return ea;
            WutCount("childtoyscore", kWutToy);
            return ShortcutOn("childtoyscore") ? ea - bonus : ea;
        }

        public class WutToyHook
        {
            public float ScoreHook(Sim sim)
            {
                float ea = ScoreOrig(sim);
                try
                {
                    if (float.IsNaN(sWutToyScore)) sWutToyScore = WutTuned(typeof(ToyBoxToy), "kChildishEnvironmentScore");
                    return WutToyScore(ea, sim, sWutToyScore);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWutToy + 2]++; return ea; }
            }
            public float ScoreOrig(Sim sim) { return 0f; }
        }

        public class WutToyBoxHook
        {
            public float ScoreHook(Sim sim)
            {
                float ea = ScoreOrig(sim);
                try { return WutToyScore(ea, sim, ((ToyBox)(object)this).ChildishEnvironmentScore); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWutToy + 2]++; return ea; }
            }
            public float ScoreOrig(Sim sim) { return 0f; }
        }
    }
}
