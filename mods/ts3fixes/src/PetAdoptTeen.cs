using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // petadoptteen (docs/12313), ON by default (EA bug fix). No tuning value changes, no numbers of our own. [verified, decompiled]
    // Counters: [116713] would (switch off), [116714] fixed, [116715] errors, [116716] of the fixed: nobody at all could be named.
    //
    // A pet delivered by the social worker joins the family first; then EA draws who receives it: a human teen or older who is at
    // home, else a grown-up of the family who is away. With no grown-up in the family and every teen away both lists are empty, the
    // draw throws, and everything after it is lost: arrival message, payment, the worker's drive home.
    // Fix, only in that case: a teen who is away takes the place of the grown-up who is away, and EA's own next step runs as always.
    // With no teen who has a body either, the same step is done without a receiver, up to EA's own ending, which allows for that.
    // Nothing is remembered in a static.
    public static partial class Fixes
    {
        const int kPadWould = 116713, kPadFixed = 116714, kPadErrors = 116715, kPadNobody = 116716;
        const BindingFlags kPadAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool PadAtHomeFn(GameObject o);
        delegate void PadNextFn(SocialWorkerPetAdoptionSituation parent, CASAgeGenderFlags species, Household family);
        delegate void PadEndFn(Sim worker, float x);

        static readonly Type sPadStep = typeof(SocialWorkerPetAdoptionSituation.AdoptPet);
        static readonly FieldInfo sPadWho = sPadStep.GetField("mAdultToGetPet", kPadAll);
        static readonly MethodInfo sPadNext = sPadStep.GetMethod("SetAdoptionInteractions", kPadAll);
        static readonly MethodInfo sPadEnd = sPadStep.GetMethod("OnAdoptionEnd", kPadAll);
        static readonly MethodInfo sPadAtHome = typeof(SocialWorkerSituation).GetMethod("IsAdultSimOnLot", kPadAll);
        static readonly FieldInfo sPadByCar = typeof(SocialWorkerPetAdoptionSituation).GetField("mUsedCarToRoute", kPadAll);
        static readonly FieldInfo sPadParkedOff = typeof(SocialWorkerPetAdoptionSituation).GetField("mParkedOffLot", kPadAll);

        static void ApplyPetAdoptTeen()
        {
            if (sPadWho == null || sPadNext == null || sPadEnd == null || sPadAtHome == null || sPadByCar == null || sPadParkedOff == null)
            {
                AppliedLog().Add("petadoptteen: a member of SocialWorkerPetAdoptionSituation was not found, not patched");
                return;
            }
            Patch(sPadStep, "PostPetTeleportToLot", new Type[] { typeof(Sim), typeof(float) }, typeof(PadHook), "ArrivedHook", "ArrivedOrig");
        }

        // Pure (also used by the check): would EA's two draws both find nobody?
        internal static bool PadNobody(int atHome, int grownUps) { return atHome == 0 && grownUps == 0; }

        // Would EA's draw at the door throw for this delivery?
        static bool PadEmpty(SocialWorkerPetAdoptionSituation s)
        {
            Household family = s == null || s.Lot == null ? null : s.Lot.EffectiveHousehold;
            if (family == null) return false;
            PadAtHomeFn atHome = (PadAtHomeFn)Bind(typeof(PadAtHomeFn), s, sPadAtHome);
            int home = 0;
            foreach (Sim o in s.Lot.GetObjects<Sim>()) if (atHome(o)) home++;
            return PadNobody(home, family.GetSimsOfType(CASAGSAvailabilityFlags.HumanYoungAdult | CASAGSAvailabilityFlags.HumanAdult | CASAGSAvailabilityFlags.HumanElder).Count);
        }

        static void PadFinish(SocialWorkerPetAdoptionSituation.AdoptPet step, Sim pet)
        {
            SocialWorkerPetAdoptionSituation s = step.Parent;
            Household family = s.Lot.EffectiveHousehold;
            if (!pet.InWorld) pet.AddToWorld();
            if (pet.IsHorse) pet.SwitchToOutfitWithoutSpin(OutfitCategories.Bridle);
            List<Sim> teens = new List<Sim>();
            foreach (Sim t in family.GetSimsOfType(CASAGSAvailabilityFlags.HumanTeen)) if (t.LotCurrent != s.Lot) teens.Add(t);  // one who is at home but fails EA's test (dying) greets nobody
            if (teens.Count > 0)
            {
                Sim teen = RandomUtil.GetRandomObjectFromList(teens);
                sPadWho.SetValue(step, teen);
                Relationship.CheckAddHumanParentFlagOnAdoption(teen, pet);
                ((PadNextFn)Bind(typeof(PadNextFn), step, sPadNext))(s, pet.SimDescription.Species, family);
                return;
            }
            PatchCounters()[kPadNobody]++;
            sPadWho.SetValue(step, null);
            if (!((bool)sPadParkedOff.GetValue(s) && pet.LotCurrent == s.Lot))
            {
                if ((bool)sPadByCar.GetValue(s) && s.SocialWorkerCar != null)
                {
                    s.SocialWorkerCar.PutInPassenger(pet);
                    Simulator.Sleep(30u);
                    pet.FadeIn(false);
                    s.SocialWorkerCar.GetOut(new Sim[] { pet, s.Worker });
                }
                else if (s.Lot.IsHouseboatLot() && s.Lot.GetHouseboat() != null) s.Lot.GetHouseboat().PlaceSimAtEntrance(pet);
            }
            ((PadEndFn)Bind(typeof(PadEndFn), step, sPadEnd))(s.Worker, 0f);  // EA's ending: message, pet goes in, payment, drive home
        }

        public class PadHook
        {
            public void ArrivedHook(Sim actor, float x)
            {
                SocialWorkerPetAdoptionSituation.AdoptPet step = (object)this as SocialWorkerPetAdoptionSituation.AdoptPet;
                bool fix = false;
                try
                {
                    if (step != null && actor != null && PadEmpty(step.Parent))
                    {
                        fix = ShortcutOn("petadoptteen");
                        PatchCounters()[fix ? kPadFixed : kPadWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { fix = false; PatchCounters()[kPadErrors]++; }
                if (!fix) { ArrivedOrig(actor, x); return; }
                try { PadFinish(step, actor); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPadErrors]++; throw; }  // as visible as EA's own error
            }
            public void ArrivedOrig(Sim actor, float x) { } // receives SocialWorkerPetAdoptionSituation.AdoptPet.PostPetTeleportToLot
        }
    }
}
