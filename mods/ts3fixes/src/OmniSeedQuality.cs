using System;
using System.Collections;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Rewards;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2199: omniseedquality (+ omniseedqualityhh), default off. Rules in OmniSeedQualityCore.cs.
    //  [verified, ilspycmd RewardsManager] GiveRewards' OmniPlantSeeds case with "RandomQuality" (the shipped Gardening skill
    //  opportunity GardeningSkill_SpecialPlants3 gives "OmniPlantSeeds,RandomQuality,3") picks
    //  Enum.GetValues(typeof(Quality)).GetValue(RandomUtil.GetInt(values.Length - 1)). GetInt includes its max, so all 12
    //  values can come up, Quality.Any (-1) too, 1 in 12 per seed. PlantableComponent's constructor then reads
    //  Plant.GetQualityLevelMedian(Any) = kQualityLevels[-2] and throws, inside the seed's OnCreation. EA's own random
    //  quality elsewhere is RandomUtil.GetInt(1, 11) (RandomPlantable rewards in the same method, Sim.GetRandomQuality), and
    //  ShowStage skips Any by hand when it walks the enum.
    //  Fix: GiveRewards records its Sim for the call; PlantableNonIngredient.Create made inside it with Quality.Any gets
    //  EA's GetInt(1, 11) instead. The seeds go to the reward Sim's inventory: household Sims (every opportunity reward) need
    //  omniseedqualityhh too. Swapped only when omniseedquality is on at load (ApplyTuned).
    //  Counters: [11750] Any seeds given a real quality, [11751] left to EA (hh switch off or Sim out of scope), [11752] errors.
    public static partial class Fixes
    {
        static Sim sOsqActor;

        static bool OsqOn(Sim actor)
        {
            if (!ShortcutOn("omniseedquality")) return false;
            if (ShortcutOn("omniseedqualityhh")) return true;
            return actor != null && actor.SimDescription != null && !IsPlayerDesc(actor.SimDescription);
        }

        static void ApplyOmniSeedQuality()
        {
            if (!ShortcutOn("omniseedquality")) return;
            Patch(typeof(RewardsManager), "GiveRewards", new Type[] { typeof(ArrayList), typeof(Sim), typeof(GameObject), typeof(List<IGameObject>),
                typeof(Opportunity), typeof(Origin), typeof(string).MakeByRefType(), typeof(bool), typeof(bool) }, typeof(OsqHooks), "GiveHook", "GiveOrig");
            Patch(typeof(PlantableNonIngredient), "Create", new Type[] { typeof(PlantableNonIngredientData), typeof(Quality), typeof(bool),
                typeof(PlayerDisclosure), typeof(ProductVersion) }, typeof(OsqHooks), "CreateHook", "CreateOrig");
        }

        static Quality OsqQuality(Quality quality)
        {
            if (quality != Quality.Any) return quality;
            Sim actor = sOsqActor;
            if (actor == null) return quality;   // not a reward seed: EA's path
            try
            {
                if (!OsqOn(actor)) { PatchCounters()[11751]++; return quality; }
                int q = OmniSeedQualityCore.Fixed((int)quality, RandomUtil.GetInt(OmniSeedQualityCore.kLowest, OmniSeedQualityCore.kHighest));
                if (q == (int)quality) return quality;
                PatchCounters()[11750]++;
                return (Quality)q;
            }
            catch (Exception) { PatchCounters()[11752]++; return quality; }
        }

        public class OsqHooks
        {
            public static bool GiveHook(ArrayList rewardsList, Sim Actor, GameObject Target, List<IGameObject> objectList, Opportunity opportunity,
                Origin origin, ref string rewardText, bool isPassport, bool isHost)
            {
                Sim prev = sOsqActor;
                sOsqActor = Actor;
                try { return GiveOrig(rewardsList, Actor, Target, objectList, opportunity, origin, ref rewardText, isPassport, isHost); }
                finally { sOsqActor = prev; }
            }
            public static bool GiveOrig(ArrayList rewardsList, Sim Actor, GameObject Target, List<IGameObject> objectList, Opportunity opportunity,
                Origin origin, ref string rewardText, bool isPassport, bool isHost) { return false; } // receives RewardsManager.GiveRewards' original body

            public static IGameObject CreateHook(PlantableNonIngredientData data, Quality quality, bool isSeed, PlayerDisclosure playerKnowledgeOfPlantableType, ProductVersion version)
            {
                return CreateOrig(data, OsqQuality(quality), isSeed, playerKnowledgeOfPlantableType, version);
            }
            public static IGameObject CreateOrig(PlantableNonIngredientData data, Quality quality, bool isSeed, PlayerDisclosure playerKnowledgeOfPlantableType, ProductVersion version) { return null; } // receives PlantableNonIngredient.Create's original body
        }
    }
}
