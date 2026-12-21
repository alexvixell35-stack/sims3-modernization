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
    // Counters (PatchCounters, block 24160-24199): [24160] picks run through the hooks, [24161] would (a pick with rock/gem/metal entries
    // whose min and max weight differ, built with EA's argument: switch off, or hh twin off for a household dog), [24162] fixed (such a
    // pick built with the fix), [24163] entries the fix changed, [24164] errors (EA's original body ran). Read by PetFix1215Check.
    public static partial class Fixes
    {
        static MethodInfo sPtShould, sPtFrag, sPtBonus, sPtMake, sPtFail;
        static int sPtLogFrom = -1, sPtLogTo = -1;
        const int kPt15Picks = 24160, kPt15Would = 24161, kPt15Fixed = 24162, kPt15Entries = 24163, kPt15Errors = 24164;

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

        // the rock / gem / metal entries of EA's two bodies, in RockGemMetalBase.sData order (also the probe's entry point); on = the fix.
        // Returns how many entries have min weight != max weight (the ones EA builds flat; the fix interpolates them).
        static int Pt15Rgm(DogHuntingSkill skill, List<WeightedHuntingData> weightedData, bool byType, CollectedRgmType type, bool on)
        {
            int differ = 0;
            foreach (KeyValuePair<RockGemMetal, RockGemMetalData> d in RockGemMetalBase.sData)
            {
                if (byType && d.Value.Type != type) continue;
                RGMHuntableData h = d.Value.HuntingData;
                if (h == null || skill.SkillLevel < h.MinSkillLevel || skill.SkillLevel > h.MaxSkillLevel) continue;
                int bonus = (bool)sPtBonus.Invoke(skill, new object[] { d.Value.Type }) ? h.BonusWeightAfterLifetimeOpp : 0;
                int minW = PetFix1215Core.MinWeightArg(on, h.MinWeight, h.MaxWeight);
                if (h.MinWeight != h.MaxWeight) differ++;
                if (minW != h.MaxWeight) PatchCounters()[kPt15Entries]++;
                weightedData.Add(new WeightedHuntingData((ulong)d.Key, skill.SkillLevel, h.MinSkillLevel, h.MaxSkillLevel, minW, h.MaxWeight, bonus));
            }
            return differ;
        }

        // EA's GetHuntable bodies in one place; byType = the CollectedRgmType overload
        static IGameObject Pt15Pick(DogHuntingSkill skill, bool byType, CollectedRgmType type)
        {
            int[] c = PatchCounters();
            c[kPt15Picks]++;
            Sim owner = skill.SkillOwner == null ? null : skill.SkillOwner.CreatedSim;
            List<WeightedHuntingData> weightedData = new List<WeightedHuntingData>();
            if (!(bool)sPtShould.Invoke(skill, null)) return (IGameObject)sPtFail.Invoke(skill, null);
            object[] fragArgs = new object[] { weightedData };
            sPtFrag.Invoke(skill, fragArgs);
            weightedData = (List<WeightedHuntingData>)fragArgs[0];
            bool on = Pt15On(owner);
            if (Pt15Rgm(skill, weightedData, byType, type, on) > 0) c[on ? kPt15Fixed : kPt15Would]++;
            WeightedHuntingData pick = RandomUtil.GetWeightedRandomObjectFromList(weightedData);
            return (IGameObject)sPtMake.Invoke(skill, new object[] { pick });
        }

        public class Pt15HuntHook
        {
            public IGameObject HuntHook()
            {
                try { return Pt15Pick((DogHuntingSkill)(object)this, false, CollectedRgmType.Gem); }
                catch (Exception) { PatchCounters()[kPt15Errors]++; }
                return HuntOrig();
            }
            public IGameObject HuntOrig() { return null; } // receives DogHuntingSkill.GetHuntable()'s original body
        }

        public class Pt15HuntTypeHook
        {
            public IGameObject HuntTypeHook(CollectedRgmType type)
            {
                try { return Pt15Pick((DogHuntingSkill)(object)this, true, type); }
                catch (Exception) { PatchCounters()[kPt15Errors]++; }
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
        // 'result': one line "dogdigweight result (switch on|off): would 24161=, fixed 24162=, errors 24164=, entries 24163=, picks 24160="
        //           (also to ts3native.log for the queue's logRequire)
        public static string PetFix1215Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string line = "dogdigweight result (switch " + (ShortcutOn("dogdigweight") ? "on" : "off") + "): would 24161=" + c[kPt15Would]
                    + ", fixed 24162=" + c[kPt15Fixed] + ", errors 24164=" + c[kPt15Errors] + ", entries 24163=" + c[kPt15Entries] + ", picks 24160=" + c[kPt15Picks];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "petfix1215 <status|result>";
            return "petfix1215: status hooks=" + (EpSwapCount(typeof(Pt15HuntHook)) + EpSwapCount(typeof(Pt15HuntTypeHook))) + "/2 missed=" + Pt15Missed()
                + " picks=" + c[kPt15Picks] + " would=" + c[kPt15Would] + " fixed=" + c[kPt15Fixed] + " fixedentries=" + c[kPt15Entries] + " errors=" + c[kPt15Errors]
                + " switches=" + (ShortcutOn("dogdigweight") ? "1" : "0");
        }
    }
}
