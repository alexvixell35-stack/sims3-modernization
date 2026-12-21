using System;
using System.Collections;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Rewards;

namespace Ts3Agent
{
    // repro_omniseedquality {amount?} (repro omniseedquality-forced, docs/2199). Test step: EA's RewardsManager.GiveRewards
    // (swapped) for the selected Sim with one reward, the RewardInfo EA's parser builds from the shipped Gardening opportunity
    // entry "OmniPlantSeeds,RandomQuality,<amount>" (mType OmniPlantSeeds, mGuid ulong.MaxValue = RandomQuality), amount
    // default 60. EA picks Enum.GetValues(Quality)[GetInt(Length - 1)] per seed; GetInt includes its max, so Quality.Any
    // (the last value) comes up 1 in 12 (60 seeds: 99.5 % at least once). Off: EA's Any seed throws in PlantableComponent
    // (caught here, threw: true) and would 11751 counts it; on: the seed gets EA's GetInt(1, 11) quality (fixed 11750).
    // Answer {sim, amount, given, seeds_added, threw, error}.
    public static partial class Handlers
    {
        static void RegisterReproOmniSeedQuality() { Dispatcher.Register("repro_omniseedquality", ReproOmniSeedQuality); }

        static object ReproOmniSeedQuality(Args a)
        {
            RequireLive();
            Sim sim = PlumbBob.SelectedActor;
            if (sim == null) throw new McpException("repro_omniseedquality: no selected Sim");
            int amount = (int)a.Long("amount", 60);
            RewardInfo info = new RewardInfo();
            info.mType = RewardType.OmniPlantSeeds;
            info.mGuid = ulong.MaxValue;
            info.mAmount = amount;
            ArrayList list = new ArrayList();
            list.Add(info);
            int before = sim.Inventory.AmountIn<IGameObject>();
            string text = "";
            Dictionary<string, object> r = Util.Obj();
            bool given = false, threw = false;
            try { given = RewardsManager.GiveRewards(list, sim, null, new List<IGameObject>(), null, Origin.None, ref text, false, false); }
            catch (Exception e) { threw = true; r["error"] = e.GetType().Name + ": " + e.Message; }
            r["sim"] = sim.FullName;
            r["amount"] = amount;
            r["given"] = given;
            r["seeds_added"] = sim.Inventory.AmountIn<IGameObject>() - before;
            r["threw"] = threw;
            return r;
        }
    }
}
