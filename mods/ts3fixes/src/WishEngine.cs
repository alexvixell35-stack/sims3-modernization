using System;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Wish engine fixes (docs/924), each default off. Rules: WishEngineCore.cs. Counters 5541-5543.
    //   wishweightscalehh ActiveDreamNode.CalculateWeight: a wish with no weights and a gate (zero-check flag, required or
    //                     excluded trait) that the Sim passes gets weight 1, as one with no weights and no gate already does.
    //                     EA gives it 0.01, 100 times less likely than a plain sibling (docs/924 §5.1: 3,319 of EA's 8,386
    //                     visible wishes take that path). Changes which wishes household Sims are offered: household rule,
    //                     hence the hh name; the owner's call after an in-load A/B on the offered wishes.
    public static partial class Fixes
    {
        static void ApplyWishWeightScale()
        {
            Patch(typeof(ActiveDreamNode), "CalculateWeight", new Type[] { typeof(ActiveNodeBase), typeof(ActiveDreamNode.WeightData).MakeByRefType() },
                typeof(WeWeightHook), "WeightHook", "WeightOrig");
        }

        public class WeWeightHook
        {
            public float WeightHook(ActiveNodeBase parentNode, out ActiveDreamNode.WeightData weightData)
            {
                float w = WeightOrig(parentNode, out weightData);
                try
                {
                    ActiveDreamNode n = (object)this as ActiveDreamNode;
                    DreamNodeInstance ni = n != null ? n.NodeInstance : null;
                    if (ni == null) return w;
                    float sum = ni.SkillsWeight + ni.AgeWeight + ni.CareersWeight + ni.TraitsWeight + ni.MoodWeight + ni.RelationshipWeight;
                    if (!WishEngineCore.GatedZeroWeight(sum, w)) return w;
                    bool on = ShortcutOn("wishweightscalehh");
                    PatchCounters()[on ? 5541 : 5542]++;
                    return WishEngineCore.Weight(on, sum, w);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5543]++; return w; }
            }
            public float WeightOrig(ActiveNodeBase parentNode, out ActiveDreamNode.WeightData weightData) { weightData = null; return 0f; } // receives ActiveDreamNode.CalculateWeight
        }
    }
}
