using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.PetObjects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // docs/2066, one EA pet bug. dogdigweight + dogdigweighthh (default on, EA bug: household dogs too). Rule in PetFix1215Core.cs.
    //  dogdigweight  DogHuntingSkill.GetHuntable() and GetHuntable(CollectedRgmType) build each rock / gem / metal entry as
    //                new WeightedHuntingData(key, level, minLevel, maxLevel, huntingData.MaxWeight, huntingData.MaxWeight, bonus): the min weight is
    //                the max weight, so the interpolation over the skill level is constant. The fragment entries (GetFragmentData) pass
    //                MinWeight, MaxWeight. HuntingObjectData has MinWeight (the data table's MinHuntWeight).
    //                The weights are built inside one method and consumed there by the weighted pick, so no post-hook can reach them and the
    //                constructor is shared; instead the two public methods are replaced with EA's body line for line (the private helpers
    //                ShouldGiveSucceedObject, GetFragmentData, GiveOppBasedWeightBonus, MakeHuntableFromData, MakeFailureObject are called
    //                through reflection: they are not swapped) except the one argument. Switch off: EA's argument.
    // Numbers are statics read by PetFix1215Check.
    public static partial class Fixes
    {
        static MethodInfo sPtShould, sPtFrag, sPtBonus, sPtMake, sPtFail;
        static int sPtLogFrom = -1, sPtLogTo = -1, sPt15Picks, sPtFixedEntries, sPtErrors;

        static bool Pt15On(Sim a)
        {
            if (!ShortcutOn("dogdigweight")) return false;
            return ShortcutOn("dogdigweighthh") || a == null || !IsPlayerDesc(a.SimDescription);
        }

        static void ApplyPetFix1215()
        {
            sPtLogFrom = AppliedLog().Count;
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
            Type t = typeof(DogHuntingSkill);
            sPtShould = t.GetMethod("ShouldGiveSucceedObject", inst, null, Type.EmptyTypes, null);
            sPtFrag = t.GetMethod("GetFragmentData", inst);
            sPtBonus = t.GetMethod("GiveOppBasedWeightBonus", inst, null, new Type[] { typeof(CollectedRgmType) }, null);
            sPtMake = t.GetMethod("MakeHuntableFromData", inst, null, new Type[] { typeof(WeightedHuntingData) }, null);
            sPtFail = t.GetMethod("MakeFailureObject", inst, null, Type.EmptyTypes, null);
            if (sPtShould == null || sPtFrag == null || sPtBonus == null || sPtMake == null || sPtFail == null)
                AppliedLog().Add("dogdigweight: DogHuntingSkill helper not found, not patched");
            else
            {
                Patch(t, "GetHuntable", Type.EmptyTypes, typeof(Pt15HuntHook), "HuntHook", "HuntOrig");
                Patch(t, "GetHuntable", new Type[] { typeof(CollectedRgmType) }, typeof(Pt15HuntTypeHook), "HuntTypeHook", "HuntTypeOrig");
            }
            sPtLogTo = AppliedLog().Count;
        }

        // the rock / gem / metal entries of EA's two bodies, in RockGemMetalBase.sData order (also the probe's entry point); on = the fix
        static void Pt15Rgm(DogHuntingSkill skill, List<WeightedHuntingData> weightedData, bool byType, CollectedRgmType type, bool on)
        {
            foreach (KeyValuePair<RockGemMetal, RockGemMetalData> d in RockGemMetalBase.sData)
            {
                if (byType && d.Value.Type != type) continue;
                RGMHuntableData h = d.Value.HuntingData;
                if (h == null || skill.SkillLevel < h.MinSkillLevel || skill.SkillLevel > h.MaxSkillLevel) continue;
                int bonus = (bool)sPtBonus.Invoke(skill, new object[] { d.Value.Type }) ? h.BonusWeightAfterLifetimeOpp : 0;
                int minW = PetFix1215Core.MinWeightArg(on, h.MinWeight, h.MaxWeight);
                if (minW != h.MaxWeight) sPtFixedEntries++;
                weightedData.Add(new WeightedHuntingData((ulong)d.Key, skill.SkillLevel, h.MinSkillLevel, h.MaxSkillLevel, minW, h.MaxWeight, bonus));
            }
        }

        // EA's GetHuntable bodies in one place; byType = the CollectedRgmType overload
        static IGameObject Pt15Pick(DogHuntingSkill skill, bool byType, CollectedRgmType type)
        {
            sPt15Picks++;
            Sim owner = skill.SkillOwner == null ? null : skill.SkillOwner.CreatedSim;
            List<WeightedHuntingData> weightedData = new List<WeightedHuntingData>();
            if (!(bool)sPtShould.Invoke(skill, null)) return (IGameObject)sPtFail.Invoke(skill, null);
            object[] fragArgs = new object[] { weightedData };
            sPtFrag.Invoke(skill, fragArgs);
            weightedData = (List<WeightedHuntingData>)fragArgs[0];
            Pt15Rgm(skill, weightedData, byType, type, Pt15On(owner));
            WeightedHuntingData pick = RandomUtil.GetWeightedRandomObjectFromList(weightedData);
            return (IGameObject)sPtMake.Invoke(skill, new object[] { pick });
        }

        public class Pt15HuntHook
        {
            public IGameObject HuntHook()
            {
                try { return Pt15Pick((DogHuntingSkill)(object)this, false, CollectedRgmType.Gem); }
                catch (Exception) { sPtErrors++; }
                return HuntOrig();
            }
            public IGameObject HuntOrig() { return null; } // receives DogHuntingSkill.GetHuntable()'s original body
        }

        public class Pt15HuntTypeHook
        {
            public IGameObject HuntTypeHook(CollectedRgmType type)
            {
                try { return Pt15Pick((DogHuntingSkill)(object)this, true, type); }
                catch (Exception) { sPtErrors++; }
                return HuntTypeOrig(type);
            }
            public IGameObject HuntTypeOrig(CollectedRgmType type) { return null; } // receives DogHuntingSkill.GetHuntable(CollectedRgmType)'s original body
        }

        static string Pt15Missed()
        {
            if (sPtLogFrom < 0 || sPtLogTo < sPtLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sPtLogFrom; i < sPtLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (2 on a full install), refused ones, picks and entries the fix changed this session
        public static string PetFix1215Check(string op)
        {
            if (op != "status") return "petfix1215 <status>";
            return "petfix1215: status hooks=" + (EpSwapCount(typeof(Pt15HuntHook)) + EpSwapCount(typeof(Pt15HuntTypeHook))) + "/2 missed=" + Pt15Missed()
                + " picks=" + sPt15Picks + " fixedentries=" + sPtFixedEntries + " errors=" + sPtErrors
                + " switches=" + (ShortcutOn("dogdigweight") ? "1" : "0");
        }
    }
}
