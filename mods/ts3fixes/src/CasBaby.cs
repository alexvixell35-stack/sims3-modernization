using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Six slips around children in Create-a-Sim and the designed baby of the future hospital (docs/12480). Each has its own switch, all ON.
    // No tuning changed, nothing of ours is in the save, nothing already saved is rewritten.
    //
    //   petgeneticstree  [120211-120213] Create-a-Sim genetics: a rolled pet is no longer entered as a child of its parents (EA passes true, humans get the caller's false).
    //   babydnasex       [120214-120216] "Customize baby" opened again for a boy: the window stores the button that is lit.
    //   babydnatest      [120217-120219] "Customize baby" is not offered to a Sim who isn't pregnant.
    //   babydnahair      [120220-120222] The custom hair colour of the last designed baby is not carried over to the next one.
    //   eyesnotloaded    [120223-120225] Eye colour: a grandparent who isn't loaded is skipped, as for the hair colour. Stands down beside simler90's core.
    //   genesseed        [120226-120228] Create-a-Sim genetics: another age or sex keeps the child's face. Births never take this path.
    // Counters each: found while off / done / errors.
    public static partial class Fixes
    {
        const int kCbgTree = 120211, kCbgSex = 120214, kCbgTest = 120217, kCbgHair = 120220, kCbgEyes = 120223, kCbgSeed = 120226;

        static readonly FieldInfo sCbgGender = typeof(CustomizeBabyDNAUI).GetField("mGender", kInstAll);
        static readonly FieldInfo sCbgSimId = typeof(CustomizeBabyDNAUI).GetField("mBabyCustomizerSimId", kInstAll);
        static readonly FieldInfo sCbgGrandChance = typeof(Genetics).GetField("kEyeColorChooseGrandparentChance", kStaticAll);
        static readonly FieldInfo sCbgMutate = typeof(Genetics).GetField("kMutateEyeColorChance", kStaticAll);
        static readonly FieldInfo sCbgGen = typeof(RandomGen).GetField("gRandomGen", kStaticAll);
        // simler90's core skips such grandparents itself.
        static readonly bool sCbgOtherEyes = typeof(Genetics).Assembly.GetType("simler90Extras.MakeSimStuff", false) != null;

        static Random sCbgRoll;  // the dice of the child the genetics screen is making, only during that call

        static void ApplyCasBaby()
        {
            Patch(typeof(CASLogic), "MakeDescendant", null, typeof(CbgMakeHook), "MakeHook", "MakeOrig");
            if (sCbgGender != null && sCbgSimId != null) Patch(typeof(CustomizeBabyDNAUI), "Init", null, typeof(CbgWindowHook), "InitHook", "InitOrig");
            else AppliedLog().Add("babydnasex, babydnahair: window members not found, not patched");
            Patch(typeof(Hospital.CustomizeBabyDNA.Definition), "Test", null, typeof(CbgOfferHook), "OfferHook", "OfferOrig");
            if (sCbgOtherEyes) AppliedLog().Add("eyesnotloaded: simler90's core does this itself, not patched");
            else if (sCbgGrandChance == null || sCbgMutate == null) AppliedLog().Add("eyesnotloaded: Genetics members not found, not patched");
            else Patch(typeof(Genetics), "InheritEyeColor", null, typeof(CbgEyesHook), "EyesHook", "EyesOrig");
            if (sCbgGen != null) Patch(typeof(Genetics), "InheritFacialBlends", null, typeof(CbgFaceHook), "FaceHook", "FaceOrig");
            else AppliedLog().Add("genesseed: RandomGen member not found, not patched");
        }

        static void CbgError(int slot, string name, Exception e) { if (PatchCounters()[slot + 2]++ < 3) DiagLine(name + ": error " + e.GetType().Name + ": " + e.Message); }

        // Counts the case; true when the switch is on.
        static bool CbgCase(string name, int slot)
        {
            bool on = ShortcutOn(name);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        // ---- petgeneticstree, genesseed: the only caller is the genetics screen ---------------------------------------
        static bool CbgPets(ISimDescription dad, ISimDescription mom)
        {
            return dad is SimDescription && mom is SimDescription && !(dad.IsHuman && mom.IsHuman) && ((dad.IsADogSpecies && mom.IsADogSpecies) || dad.Species == mom.Species);
        }

        public class CbgMakeHook
        {
            public ISimDescription MakeHook(ISimDescription dad, ISimDescription mom, CASAgeGenderFlags age, CASAgeGenderFlags gender, float averageMood, Random pregoRandom, bool interactive, bool updateGenealogy, bool setName)
            {
                if (!updateGenealogy && CbgPets(dad, mom) && CbgCase("petgeneticstree", kCbgTree))
                {
                    CASAgeGenderFlags species = pregoRandom.Next(2) == 0 ? mom.Species : dad.Species;
                    return GeneticsPet.MakePetDescendant((SimDescription)dad, (SimDescription)mom, age, gender, species, pregoRandom, false,
                        setName ? GeneticsPet.SetName.SetNameNonInteractive : GeneticsPet.SetName.DoNotSetName, 0, Sims3.UI.Hud.OccultTypes.None);
                }
                sCbgRoll = pregoRandom;
                try { return MakeOrig(dad, mom, age, gender, averageMood, pregoRandom, interactive, updateGenealogy, setName); }
                finally { sCbgRoll = null; }
            }
            public ISimDescription MakeOrig(ISimDescription dad, ISimDescription mom, CASAgeGenderFlags age, CASAgeGenderFlags gender, float averageMood, Random pregoRandom, bool interactive, bool updateGenealogy, bool setName) { return null; }
        }

        sealed class CbgSeeded : IRandom
        {
            readonly Random mRoll;
            public CbgSeeded(Random roll) { mRoll = roll; }
            public double NextDouble() { return mRoll.NextDouble(); }
        }

        public class CbgFaceHook
        {
            // EA rolls the face regions with the game's common dice and everything around them with the child's own.
            public static void FaceHook(SimBuilder target, SimDescription[] parentSims, Random rnd)
            {
                if (rnd == null || !ReferenceEquals(rnd, sCbgRoll) || parentSims == null || parentSims.Length < 2 || !CbgCase("genesseed", kCbgSeed)) { FaceOrig(target, parentSims, rnd); return; }
                // Loaded beforehand: EA's method then has nothing to wait for while the dice are changed.
                foreach (SimDescription p in parentSims)
                {
                    SimOutfit o = p == null ? null : p.GetOutfit(OutfitCategories.Everyday, 0);
                    if (o != null && o.Blends == null) break;
                }
                object common = sCbgGen.GetValue(null);
                sCbgGen.SetValue(null, new CbgSeeded(rnd));
                try { FaceOrig(target, parentSims, rnd); }
                finally { sCbgGen.SetValue(null, common); }
            }
            public static void FaceOrig(SimBuilder target, SimDescription[] parentSims, Random rnd) { }
        }

        // ---- babydnasex, babydnahair: the window is set up in Init, before it is shown ---------------------------------
        static void CbgHair(CustomizeBabyDNAUI window)
        {
            ICustomizeBabyDNAModel model = Sims3.UI.Responder.Instance.CustomizeBabyDNAModel;
            SimDescription mom = window.NeedToBePregnant ? SimDescription.Find((ulong)sCbgSimId.GetValue(window)) : null;
            Color[] own = null;  // of this baby, when no colour in the list matches it: it must not be lost by the clearing
            if (mom != null && mom.Pregnancy != null && mom.Pregnancy.IsBabyCustomized())
            {
                model.SetUpSim(mom.SimDescriptionId);
                if (model.FindCurrentHairColorPresetIndex() == -1) { own = new Color[4]; mom.Pregnancy.GetCustomizedBabyHairColor(ref own); }
            }
            bool left = model.HasCustomizedColorBeenSet();
            if (!left && own == null) return;
            if (!CbgCase("babydnahair", kCbgHair)) return;
            model.RefreshSelection();
            if (own != null) model.SetUpAdvancedHairColor(new List<Color>(own));
        }

        static void CbgSex(CustomizeBabyDNAUI window)
        {
            ICustomizeBabyDNAModel model = Sims3.UI.Responder.Instance.CustomizeBabyDNAModel;
            if (!window.NeedToBePregnant || !model.IsBabyAlreadyCustomized() || model.IsFemale() || !CbgCase("babydnasex", kCbgSex)) return;
            sCbgGender.SetValue(window, CASAgeGenderFlags.Male);
        }

        public class CbgWindowHook
        {
            public void InitHook()
            {
                CustomizeBabyDNAUI window = (CustomizeBabyDNAUI)(object)this;
                try { CbgHair(window); } catch (Exception e) { CbgError(kCbgHair, "babydnahair", e); }
                InitOrig();
                try { CbgSex(window); } catch (Exception e) { CbgError(kCbgSex, "babydnasex", e); }
            }
            public void InitOrig() { }
        }

        // ---- babydnatest ----------------------------------------------------------------------------------------------
        public class CbgOfferHook
        {
            public bool OfferHook(Sim a, Hospital target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (!OfferOrig(a, target, isAutonomous, ref tip)) return false;
                if (a == null || a.SimDescription == null || a.SimDescription.Pregnancy != null) return true;
                return !CbgCase("babydnatest", kCbgTest);
            }
            public bool OfferOrig(Sim a, Hospital target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- eyesnotloaded ---------------------------------------------------------------------------------------------
        // The grandparents who are loaded; missing = how many are not.
        static List<SimDescription> CbgGrandparents(List<SimDescription> parents, out int missing)
        {
            List<SimDescription> l = new List<SimDescription>();
            missing = 0;
            foreach (SimDescription p in parents)
                foreach (Genealogy g in p.Genealogy.Parents)
                {
                    SimDescription s = g == null ? null : g.SimDescription;
                    if (s == null) missing++; else l.Add(s);
                }
            return l;
        }

        // The relative whose eyes the baby gets, by EA's chances; null = a new colour.
        static SimDescription CbgEyesFrom(List<SimDescription> parents, List<SimDescription> grand, Random rnd)
        {
            bool old = grand.Count > 0 && rnd.NextDouble() * 100 < (float)sCbgGrandChance.GetValue(null);
            List<SimDescription> from = old ? grand : parents;
            SimDescription s = from[rnd.Next(from.Count)];
            return rnd.NextDouble() * 100 >= (float)sCbgMutate.GetValue(null) ? s : null;
        }

        static bool CbgGiveEyes(SimBuilder target, SimDescription from)
        {
            SimOutfit o = from == null ? null : from.GetOutfit(OutfitCategories.Naked, 0);
            if (o == null) return false;
            foreach (CASPart part in o.Parts)
            {
                if (part.BodyType != BodyTypes.EyeColor || !target.AddPart(part)) continue;
                string look = o.GetPartPreset(part.Key);
                if (!string.IsNullOrEmpty(look)) OutfitUtils.ApplyPresetStringToPart(target, part, look);
                return true;
            }
            return false;
        }

        public class CbgEyesHook
        {
            public static void EyesHook(SimBuilder target, SimDescription[] parentSims, Random rnd)
            {
                try
                {
                    List<SimDescription> parents = new List<SimDescription>();
                    foreach (SimDescription p in parentSims) if (p != null && p.Genealogy != null) parents.Add(p);
                    int missing;
                    List<SimDescription> grand = CbgGrandparents(parents, out missing);
                    if (missing != 0 && CbgCase("eyesnotloaded", kCbgEyes))
                    {
                        if (!CbgGiveEyes(target, CbgEyesFrom(parents, grand, rnd)) && Genetics.DefaultEyeColorKey.InstanceId != 0)
                            OutfitUtils.AddPartAndPreset(target, new CASPart(Genetics.DefaultEyeColorKey), true);
                        return;
                    }
                }
                catch (Exception e) { CbgError(kCbgEyes, "eyesnotloaded", e); }
                EyesOrig(target, parentSims, rnd);
            }
            public static void EyesOrig(SimBuilder target, SimDescription[] parentSims, Random rnd) { }
        }
    }
}
