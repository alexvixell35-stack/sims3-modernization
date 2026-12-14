using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // docs/2053, three EA genetics bugs, all default on, each with a ...hh twin on (EA bugs: household Sims too). Rules in
    // GenFix1214Core.cs; EA's code stays EA's, the hooks wrap it. Verified against the decompile.
    //  bodyhairmom      Genetics.MakeDescendant: `if (!flag3 || num < dad + mom)` is true whenever mom's branch ran, so dad's
    //                   InheritBodyHairstyle always overwrote mom's. Hook on InheritBodyHairstyle (its only caller): a call on a
    //                   baby whose previous call copied something is skipped (the second call is dad's).
    //  magicairoccult   Pregnancy.mChanceOfRandomOccultMutation (Magic in the Air) is read only by PetPregnancy; hook on
    //                   Genetics.MakeBaby / MakeCustomizedBaby (Pregnancy.CreateNewborns' calls): after EA, a baby without an
    //                   occult rolls the chance and takes EA's ChooseARandomOccultMutation() the way MakeDescendant applies one.
    //                   shortcut: the pregnancy is found as mom.Pregnancy (still set while the baby is made); a birth without it
    //                   (adoption) never rolls.
    //  plantcloneoutcome ScientificSample.CloneFromSample.CreateConedPlantSimBaby: Good -> kEvilTraits, Bad -> kNormalTraits;
    //                   the hook swaps the two static lists for the call (try/finally) so Good reads Normal and Bad reads Evil.
    // No counters, nothing saved; numbers are statics read by GenFix1214Check.
    public static partial class Fixes
    {
        static readonly FieldInfo sGfChance = typeof(Pregnancy).GetField("mChanceOfRandomOccultMutation", kInstAll);
        static readonly FieldInfo sGfEvil = typeof(ForbiddenFruitTree.HarvestPlantSim).GetField("kEvilTraits", kStaticAll);
        static readonly FieldInfo sGfNormal = typeof(ForbiddenFruitTree.HarvestPlantSim).GetField("kNormalTraits", kStaticAll);
        static int sGfLogFrom = -1, sGfLogTo = -1;
        static int sGfBody, sGfOccult, sGfPlant, sGfErrors;
        static SimDescription sGfBabyBody;  // the baby InheritBodyHairstyle last ran for
        static bool sGfBodyCopied;          // and whether that call copied anything

        static bool GfOn(string sw, string hh, SimDescription who) { return ShortcutOn(sw) && (ShortcutOn(hh) || !IsPlayerDesc(who)); }

        static void ApplyGenFix1214()
        {
            sGfLogFrom = AppliedLog().Count;
            Patch(typeof(Genetics), "InheritBodyHairstyle", new Type[] { typeof(SimDescription), typeof(SimDescription) }, typeof(GfHooks), "BodyHook", "BodyOrig");
            Patch(typeof(Genetics), "MakeBaby", new Type[] { typeof(SimDescription), typeof(SimDescription), typeof(CASAgeGenderFlags), typeof(float), typeof(Random), typeof(bool) }, typeof(GfHooks), "BabyHook", "BabyOrig");
            Patch(typeof(Genetics), "MakeCustomizedBaby", new Type[] { typeof(SimDescription), typeof(SimDescription), typeof(CASAgeGenderFlags), typeof(float), typeof(Random), typeof(bool), typeof(Pregnancy.BabyCustomizeData) }, typeof(GfHooks), "CustomHook", "CustomOrig");
            Type outcome = typeof(ScientificSample.CloneFromSample).GetNestedType("CloneOutcome", BindingFlags.NonPublic | BindingFlags.Public);
            if (outcome != null)  // private enum: the hook takes it as an int (same stack shape)
                Patch(typeof(ScientificSample.CloneFromSample), "CreateConedPlantSimBaby", new Type[] { typeof(ScientificSample.DnaSampleSubject), outcome }, typeof(GfPlantHook), "PlantHook", "PlantOrig");
            sGfLogTo = AppliedLog().Count;
        }

        public static class GfHooks
        {
            public static bool BodyHook(SimDescription babySim, SimDescription parent)
            {
                try
                {
                    if (babySim != null && ReferenceEquals(sGfBabyBody, babySim) && GenFix1214Core.SkipSecondBodyHair(sGfBodyCopied) && GfOn("bodyhairmom", "bodyhairmomhh", parent))
                    {
                        sGfBabyBody = null;
                        sGfBody++;
                        return false;  // EA ignores the second call's result
                    }
                }
                catch (Exception) { sGfErrors++; }
                bool r = BodyOrig(babySim, parent);
                sGfBabyBody = babySim;
                sGfBodyCopied = r;
                return r;
            }
            public static bool BodyOrig(SimDescription babySim, SimDescription parent) { return false; } // receives Genetics.InheritBodyHairstyle's original body

            public static SimDescription BabyHook(SimDescription dad, SimDescription mom, CASAgeGenderFlags gender, float averageMood, Random pregoRandom, bool interactive)
            {
                SimDescription r = BabyOrig(dad, mom, gender, averageMood, pregoRandom, interactive);
                GfOccult(r, dad, mom, pregoRandom);
                return r;
            }
            public static SimDescription BabyOrig(SimDescription dad, SimDescription mom, CASAgeGenderFlags gender, float averageMood, Random pregoRandom, bool interactive) { return null; } // receives Genetics.MakeBaby's original body

            public static SimDescription CustomHook(SimDescription dad, SimDescription mom, CASAgeGenderFlags gender, float averageMood, Random pregoRandom, bool interactive, Pregnancy.BabyCustomizeData customizeData)
            {
                SimDescription r = CustomOrig(dad, mom, gender, averageMood, pregoRandom, interactive, customizeData);
                GfOccult(r, dad, mom, pregoRandom);
                return r;
            }
            public static SimDescription CustomOrig(SimDescription dad, SimDescription mom, CASAgeGenderFlags gender, float averageMood, Random pregoRandom, bool interactive, Pregnancy.BabyCustomizeData customizeData) { return null; } // receives Genetics.MakeCustomizedBaby's original body
        }

        static void GfOccult(SimDescription baby, SimDescription dad, SimDescription mom, Random rnd)
        {
            try
            {
                if (baby == null || mom == null || sGfChance == null || !GfOn("magicairoccult", "magicairocculthh", mom)) return;
                Pregnancy p = mom.Pregnancy;
                if (p == null) return;
                float chance = (float)sGfChance.GetValue(p);
                if (!GenFix1214Core.MutationPossible(chance) || baby.OccultManager.CurrentOccultTypes != OccultTypes.None) return;
                if (!RandomUtil.RandomChance01(chance)) return;
                OccultTypes t = Pregnancy.ChooseARandomOccultMutation();  // EA's list: kOccultsDisallowedForRandomOccultBaby
                if (t == OccultTypes.None) return;
                if (t == OccultTypes.Fairy)  // as MakeDescendant: wings first
                {
                    baby.AddSupernaturalData(OccultTypes.Fairy);
                    CASFairyData fd = baby.SupernaturalData as CASFairyData;
                    if (fd != null)
                    {
                        Sims3.SimIFace.Vector3 wingColor;
                        WingTypes wingShape;
                        Genetics.InheritWings(baby, mom, dad, rnd, out wingColor, out wingShape);
                        fd.WingType = wingShape;
                        fd.WingColor = wingColor;
                    }
                }
                baby.SetAlienDNAPercentage(0f);
                baby.OccultManager.AddOccultType(t, false, false, false);
                sGfOccult++;
            }
            catch (Exception) { sGfErrors++; }
        }

        public class GfPlantHook
        {
            public Sim PlantHook(ScientificSample.DnaSampleSubject dnaSubject, int outcome)
            {
                bool swapped = false;
                object evil = null, normal = null;
                try
                {
                    Sim actor = ((ScientificSample.CloneFromSample)(object)this).Actor;
                    if (sGfEvil != null && sGfNormal != null && GenFix1214Core.SwapPlantLists(outcome) && GfOn("plantcloneoutcome", "plantcloneoutcomehh", actor == null ? null : actor.SimDescription))
                    {
                        evil = sGfEvil.GetValue(null);
                        normal = sGfNormal.GetValue(null);
                        sGfEvil.SetValue(null, normal);
                        sGfNormal.SetValue(null, evil);
                        swapped = true;
                        sGfPlant++;
                    }
                }
                catch (Exception) { sGfErrors++; }
                try { return PlantOrig(dnaSubject, outcome); }
                finally
                {
                    if (swapped)
                    {
                        sGfEvil.SetValue(null, evil);
                        sGfNormal.SetValue(null, normal);
                    }
                }
            }
            public Sim PlantOrig(ScientificSample.DnaSampleSubject dnaSubject, int outcome) { return null; } // receives CloneFromSample.CreateConedPlantSimBaby's original body
        }

        static string GfMissed()
        {
            if (sGfLogFrom < 0 || sGfLogTo < sGfLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sGfLogFrom; i < sGfLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (4 on a full install), refused ones, how often each fix changed EA's result this session
        public static string GenFix1214Check(string op)
        {
            if (op != "status") return "genfix1214 <status>";
            return "genfix1214: status hooks=" + (EpSwapCount(typeof(GfHooks)) + EpSwapCount(typeof(GfPlantHook))) + "/4 missed=" + GfMissed() + " bodyhair=" + sGfBody
                + " occult=" + sGfOccult + " plant=" + sGfPlant + " errors=" + sGfErrors + " not-found=" + (sGfChance == null || sGfEvil == null || sGfNormal == null ? "field" : "none")
                + " switches=" + (ShortcutOn("bodyhairmom") ? "1" : "0") + (ShortcutOn("magicairoccult") ? "1" : "0") + (ShortcutOn("plantcloneoutcome") ? "1" : "0");
        }
    }
}
