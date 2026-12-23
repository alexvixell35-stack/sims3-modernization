using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Two complaints of players that no fix covered (docs/12235). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   adoptpetarrive    [114760-114762] ON  an adopted pet arrives when the social worker cannot get through, and the nightly
    //                                         change of the pool leaves a promised pet alone
    //   newsimvoice       [114763-114765] OFF Sims the game makes get one of the three voices and a pitch of their own (our range)
    public static partial class Fixes
    {
        const int kCmpqPet = 114760, kCmpqVoice = 114763;
        const float kCmpqPitchLow = 0.25f, kCmpqPitchHigh = 0.75f;  // our numbers: the middle half of the slider in Create a Sim (0 to 1)
        const BindingFlags kCmpqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CmpqDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CmpqTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CmpqDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CmpqHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static FieldInfo sCmpqService, sCmpqPromised, sCmpqIds, sCmpqOffLot, sCmpqPet;

        static void ApplyComplaints3()
        {
            if (ShortcutOn("adoptpetarrive"))
            {
                Type service = typeof(SocialWorkerPetAdoptionSituation).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerPetAdoption", false);
                sCmpqService = service == null ? null : service.GetField("sSocialWorker", kCmpqAll);
                sCmpqPromised = service == null ? null : service.GetField("mPetToAdopt", kCmpqAll);
                sCmpqIds = typeof(PetPool).GetField("mSimDescriptionIds", kCmpqAll);
                sCmpqOffLot = typeof(SocialWorkerPetAdoptionSituation).GetField("mParkedOffLot", kCmpqAll);
                sCmpqPet = typeof(SocialWorkerPetAdoptionSituation).GetField("mPetToAdopt", kCmpqAll);
                if (CmpqHave("adoptpetarrive", sCmpqService, "SocialWorkerPetAdoption.sSocialWorker") && CmpqHave("adoptpetarrive", sCmpqPromised, "SocialWorkerPetAdoption.mPetToAdopt")
                    && CmpqHave("adoptpetarrive", sCmpqIds, "PetPool.mSimDescriptionIds") && CmpqHave("adoptpetarrive", sCmpqOffLot, "mParkedOffLot") && CmpqHave("adoptpetarrive", sCmpqPet, "mPetToAdopt"))
                {
                    Patch(typeof(SocialWorkerPetAdoptionSituation.RouteToLot), "OnRouteFailedCarless", new Type[] { typeof(Sim), typeof(float) }, typeof(CmpqRouteHook), "FailHook", "FailOrig");
                    Patch(typeof(PetPoolManager), "RefreshPool", new Type[] { typeof(PetPoolType), typeof(int) }, typeof(CmpqPoolHook), "RefreshHook", "RefreshOrig");
                }
            }
            if (ShortcutOn("newsimvoice"))
                Patch(typeof(Genetics), "MakeSim", new Type[] { typeof(SimBuilder), typeof(CASAgeGenderFlags), typeof(CASAgeGenderFlags), typeof(ResourceKey), typeof(float), typeof(Color[]), typeof(WorldName), typeof(uint), typeof(bool) },
                    typeof(CmpqVoiceHook), "MakeHook", "MakeOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The voice a Sim has when nobody chose one: the first type, pitch in the middle.
        internal static bool CmpqDefaultVoice(VoiceVariationType v, float pitch) { return v == VoiceVariationType.A && pitch == 0.5f; }

        // ---- adoptpetarrive ----------------------------------------------------------------------------------------------

        // Can the pet still move in? The questions EA asks when the social worker arrives.
        static bool CmpqCanMoveIn(SocialWorkerPetAdoptionSituation s, SimDescription pet)
        {
            Household h = s.Lot == null ? null : s.Lot.EffectiveHousehold;
            return h != null && h.IsActive && pet != null && pet.IsValidDescription && pet.Household != h && s.Worker != null && !s.Worker.HasBeenDestroyed
                && !s.Lot.IsFireOnLot() && h.CanAddSpeciesToHousehold(pet.Species);
        }

        public class CmpqRouteHook
        {
            public void FailHook(Sim actor, float x)
            {
                try
                {
                    SocialWorkerPetAdoptionSituation s = ((SocialWorkerPetAdoptionSituation.RouteToLot)(object)this).Parent;
                    SimDescription pet = (SimDescription)sCmpqPet.GetValue(s);
                    if (CmpqCanMoveIn(s, pet) && CmpqTry("adoptpetarrive", kCmpqPet))
                    {
                        sCmpqOffLot.SetValue(s, true);  // EA's own way when there is no room for the car: the pet is put on the lot
                        s.SetState(new SocialWorkerPetAdoptionSituation.AdoptPet(s));
                        CmpqDone(pet.Household == s.Lot.EffectiveHousehold, kCmpqPet);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCmpqPet + 2]++; }
                FailOrig(actor, x);
            }
            public void FailOrig(Sim actor, float x) { }
        }

        public class CmpqPoolHook
        {
            public static void RefreshHook(PetPoolType type, int number)
            {
                PetPool pool = null;
                ulong promised = 0;
                try
                {
                    object service = sCmpqService.GetValue(null);
                    SimDescription pet = service == null ? null : (SimDescription)sCmpqPromised.GetValue(service);
                    if (pet != null && PetPoolManager.TryGetPetPool(type, out pool) && pool.SimDescriptionIds != null && pool.SimDescriptionIds.Contains(pet.SimDescriptionId)
                        && CmpqTry("adoptpetarrive", kCmpqPet))
                    {
                        promised = pet.SimDescriptionId;
                        pool.SimDescriptionIds.Remove(promised);  // out of the draw; he stays in the pet household
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCmpqPet + 2]++; }
                try { RefreshOrig(type, number); }
                finally
                {
                    if (promised != 0)
                    {
                        List<ulong> ids = pool.SimDescriptionIds;
                        if (ids == null) sCmpqIds.SetValue(pool, ids = new List<ulong>());  // EA drops an empty list
                        if (!ids.Contains(promised)) ids.Add(promised);
                        CmpqDone(Household.PetHousehold != null && Household.PetHousehold.CurrentMembers.GetSimDescriptionFromId(promised) != null, kCmpqPet);
                    }
                }
            }
            public static void RefreshOrig(PetPoolType type, int number) { }
        }

        // ---- newsimvoice -------------------------------------------------------------------------------------------------

        public class CmpqVoiceHook
        {
            public static SimDescription MakeHook(SimBuilder builder, CASAgeGenderFlags age, CASAgeGenderFlags gender, ResourceKey skinTone, float skinToneIndex, Color[] hairColors, WorldName homeWorld, uint outfitCategoriesToBuild, bool isAlien)
            {
                SimDescription d = MakeOrig(builder, age, gender, skinTone, skinToneIndex, hairColors, homeWorld, outfitCategoriesToBuild, isAlien);
                try
                {
                    // Aliens get theirs from EA right after this call. simler90's body has given a voice already: not the default any more.
                    if (d != null && !isAlien && d.IsHuman && CmpqDefaultVoice(d.VoiceVariation, d.VoicePitchModifier) && CmpqTry("newsimvoice", kCmpqVoice))
                    {
                        d.VoiceVariation = (VoiceVariationType)RandomUtil.GetInt(2);  // 0 to 2, as EA draws it for aliens
                        d.VoicePitchModifier = RandomUtil.GetFloat(kCmpqPitchLow, kCmpqPitchHigh);
                        CmpqDone(true, kCmpqVoice);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCmpqVoice + 2]++; }
                return d;
            }
            public static SimDescription MakeOrig(SimBuilder builder, CASAgeGenderFlags age, CASAgeGenderFlags gender, ResourceKey skinTone, float skinToneIndex, Color[] hairColors, WorldName homeWorld, uint outfitCategoriesToBuild, bool isAlien) { return null; }
        }
    }
}
