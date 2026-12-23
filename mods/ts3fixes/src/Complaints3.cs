using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Three complaints of players that no fix covered (docs/12235). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   costumepartydress [114760-114762] ON  a costume is never the wrong dress at a costume party
    //   adoptpetarrive    [114763-114765] ON  an adopted pet arrives when the social worker cannot get through, and the nightly
    //                                         change of the pool leaves a promised pet alone
    //   newsimvoice       [114766-114768] OFF Sims the game makes get one of the three voices and a pitch of their own (our range)
    public static partial class Fixes
    {
        const int kCmpDress = 114760, kCmpPet = 114763, kCmpVoice = 114766;
        const float kCmpPitchLow = 0.25f, kCmpPitchHigh = 0.75f;  // our numbers: the middle half of the slider in Create a Sim (0 to 1)
        const BindingFlags kCmpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CmpDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CmpTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CmpDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CmpHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static FieldInfo sCmpService, sCmpPromised, sCmpIds, sCmpOffLot, sCmpPet;

        static void ApplyComplaints3()
        {
            if (ShortcutOn("costumepartydress"))
                Patch(typeof(Party), "IsClothingStyleInappropriate", new Type[] { typeof(Sim), typeof(OutfitCategories) }, typeof(CmpDressHook), "DressHook", "DressOrig");
            if (ShortcutOn("adoptpetarrive"))
            {
                Type service = typeof(SocialWorkerPetAdoptionSituation).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerPetAdoption", false);
                sCmpService = service == null ? null : service.GetField("sSocialWorker", kCmpAll);
                sCmpPromised = service == null ? null : service.GetField("mPetToAdopt", kCmpAll);
                sCmpIds = typeof(PetPool).GetField("mSimDescriptionIds", kCmpAll);
                sCmpOffLot = typeof(SocialWorkerPetAdoptionSituation).GetField("mParkedOffLot", kCmpAll);
                sCmpPet = typeof(SocialWorkerPetAdoptionSituation).GetField("mPetToAdopt", kCmpAll);
                if (CmpHave("adoptpetarrive", sCmpService, "SocialWorkerPetAdoption.sSocialWorker") && CmpHave("adoptpetarrive", sCmpPromised, "SocialWorkerPetAdoption.mPetToAdopt")
                    && CmpHave("adoptpetarrive", sCmpIds, "PetPool.mSimDescriptionIds") && CmpHave("adoptpetarrive", sCmpOffLot, "mParkedOffLot") && CmpHave("adoptpetarrive", sCmpPet, "mPetToAdopt"))
                {
                    Patch(typeof(SocialWorkerPetAdoptionSituation.RouteToLot), "OnRouteFailedCarless", new Type[] { typeof(Sim), typeof(float) }, typeof(CmpRouteHook), "FailHook", "FailOrig");
                    Patch(typeof(PetPoolManager), "RefreshPool", new Type[] { typeof(PetPoolType), typeof(int) }, typeof(CmpPoolHook), "RefreshHook", "RefreshOrig");
                }
            }
            if (ShortcutOn("newsimvoice"))
                Patch(typeof(Genetics), "MakeSim", new Type[] { typeof(SimBuilder), typeof(CASAgeGenderFlags), typeof(CASAgeGenderFlags), typeof(ResourceKey), typeof(float), typeof(Color[]), typeof(WorldName), typeof(uint), typeof(bool) },
                    typeof(CmpVoiceHook), "MakeHook", "MakeOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The game itself puts the guests of a costume party into an outfit of the category Special.
        internal static bool CmpCostume(bool wrong, bool costumeParty, OutfitCategories worn) { return wrong && costumeParty && worn == OutfitCategories.Special; }

        // The voice a Sim has when nobody chose one: the first type, pitch in the middle.
        internal static bool CmpDefaultVoice(VoiceVariationType v, float pitch) { return v == VoiceVariationType.A && pitch == 0.5f; }

        // ---- costumepartydress -------------------------------------------------------------------------------------------

        public class CmpDressHook
        {
            public bool DressHook(Sim sim, OutfitCategories clothingStyle)
            {
                bool wrong = DressOrig(sim, clothingStyle);  // simler90's body never says "wrong" here: then nothing is left to do
                if (CmpCostume(wrong, (object)this is CostumeParty, clothingStyle) && CmpTry("costumepartydress", kCmpDress))
                {
                    CmpDone(true, kCmpDress);
                    return false;
                }
                return wrong;
            }
            public bool DressOrig(Sim sim, OutfitCategories clothingStyle) { return false; }
        }

        // ---- adoptpetarrive ----------------------------------------------------------------------------------------------

        // Can the pet still move in? The questions EA asks when the social worker arrives.
        static bool CmpCanMoveIn(SocialWorkerPetAdoptionSituation s, SimDescription pet)
        {
            Household h = s.Lot == null ? null : s.Lot.EffectiveHousehold;
            return h != null && h.IsActive && pet != null && pet.IsValidDescription && pet.Household != h && s.Worker != null && !s.Worker.HasBeenDestroyed
                && !s.Lot.IsFireOnLot() && h.CanAddSpeciesToHousehold(pet.Species);
        }

        public class CmpRouteHook
        {
            public void FailHook(Sim actor, float x)
            {
                try
                {
                    SocialWorkerPetAdoptionSituation s = ((SocialWorkerPetAdoptionSituation.RouteToLot)(object)this).Parent;
                    SimDescription pet = (SimDescription)sCmpPet.GetValue(s);
                    if (CmpCanMoveIn(s, pet) && CmpTry("adoptpetarrive", kCmpPet))
                    {
                        sCmpOffLot.SetValue(s, true);  // EA's own way when there is no room for the car: the pet is put on the lot
                        s.SetState(new SocialWorkerPetAdoptionSituation.AdoptPet(s));
                        CmpDone(pet.Household == s.Lot.EffectiveHousehold, kCmpPet);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCmpPet + 2]++; }
                FailOrig(actor, x);
            }
            public void FailOrig(Sim actor, float x) { }
        }

        public class CmpPoolHook
        {
            public static void RefreshHook(PetPoolType type, int number)
            {
                PetPool pool = null;
                ulong promised = 0;
                try
                {
                    object service = sCmpService.GetValue(null);
                    SimDescription pet = service == null ? null : (SimDescription)sCmpPromised.GetValue(service);
                    if (pet != null && PetPoolManager.TryGetPetPool(type, out pool) && pool.SimDescriptionIds != null && pool.SimDescriptionIds.Contains(pet.SimDescriptionId)
                        && CmpTry("adoptpetarrive", kCmpPet))
                    {
                        promised = pet.SimDescriptionId;
                        pool.SimDescriptionIds.Remove(promised);  // out of the draw; he stays in the pet household
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCmpPet + 2]++; }
                try { RefreshOrig(type, number); }
                finally
                {
                    if (promised != 0)
                    {
                        List<ulong> ids = pool.SimDescriptionIds;
                        if (ids == null) sCmpIds.SetValue(pool, ids = new List<ulong>());  // EA drops an empty list
                        if (!ids.Contains(promised)) ids.Add(promised);
                        CmpDone(Household.PetHousehold != null && Household.PetHousehold.CurrentMembers.GetSimDescriptionFromId(promised) != null, kCmpPet);
                    }
                }
            }
            public static void RefreshOrig(PetPoolType type, int number) { }
        }

        // ---- newsimvoice -------------------------------------------------------------------------------------------------

        public class CmpVoiceHook
        {
            public static SimDescription MakeHook(SimBuilder builder, CASAgeGenderFlags age, CASAgeGenderFlags gender, ResourceKey skinTone, float skinToneIndex, Color[] hairColors, WorldName homeWorld, uint outfitCategoriesToBuild, bool isAlien)
            {
                SimDescription d = MakeOrig(builder, age, gender, skinTone, skinToneIndex, hairColors, homeWorld, outfitCategoriesToBuild, isAlien);
                try
                {
                    // Aliens get theirs from EA right after this call. simler90's body has given a voice already: not the default any more.
                    if (d != null && !isAlien && d.IsHuman && CmpDefaultVoice(d.VoiceVariation, d.VoicePitchModifier) && CmpTry("newsimvoice", kCmpVoice))
                    {
                        d.VoiceVariation = (VoiceVariationType)RandomUtil.GetInt(2);  // 0 to 2, as EA draws it for aliens
                        d.VoicePitchModifier = RandomUtil.GetFloat(kCmpPitchLow, kCmpPitchHigh);
                        CmpDone(true, kCmpVoice);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCmpVoice + 2]++; }
                return d;
            }
            public static SimDescription MakeOrig(SimBuilder builder, CASAgeGenderFlags age, CASAgeGenderFlags gender, ResourceKey skinTone, float skinToneIndex, Color[] hairColors, WorldName homeWorld, uint outfitCategoriesToBuild, bool isAlien) { return null; }
        }
    }
}
