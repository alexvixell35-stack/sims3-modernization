using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Pet fixes (docs/2038). Nine EA defects in the pet and horse code, each behind a base switch and an `...hh` switch that
    // widens it to household, selected and unknown-scope Sims and pets. Defaults in v0.3.6 (Instantiator.cs): every pet switch OFF (returned to its contributor); lazyracing (+hh) is ON again since its in-game proof of 2026-12-21. Originally: every base switch on; every
    // hh switch on (an EA bug fix that keeps EA's own path) except horsethrowriderhh, OFF (a balance change). simler90's core has the same code in every place [verified,
    // decompiled]. Rules: PetFixCore.cs, tools/selftest/petfix. Nothing of ours saved.
    // Counters (PatchCounters, block 22920-22959; per fix would = the bug case seen with the base switch OFF and EA's code
    // ran, fixed = the fix acted, errors = its catches; the off-path detection is read-only and the same as the on path):
    //   horsethrowrider 22920 would / 22921 fixed (Untrained or Ornery mood change decided by EA's rule) / 22922 errors / 22923 throws queued
    //   horsemountltr 22924 / 22925 (mount refused below the mount threshold) / 22926     horsesleepspot 22927 (EA moved a horse's spot off the offered one) /
    //     22928 (dog-weight pass skipped) / 22929 / 22930 bed spots cleared     shoostrayroute 22931 / 22932 (EA's tail run) / 22933
    //   littledoggreet 22934 / 22935 (greet left out) / 22936     littledoggrowl 22937 / 22938 (little dog branch run) / 22939 / 22950 growls
    //   litterboxnausea 22940 / 22941 / 22942     feedtreatskittish 22943 / 22944 (roll on the pet) / 22945
    //   lazyracing 22946 / 22947 (share put back) / 22948 / 22949 repaired at load (22951-22959 spare). Check: PetFixCheck (status, result).
    //
    // 1. horsethrowrider: BeingRiddenPosture.OnHorseMoodChanged reads the Untrained "LTR" threshold (80) against the
    //    horse's mood and its percent chance (30) through RandomChance01, so it pushes a throw on every mood change, and
    //    ThrowRider's Test then throws only at mood <= -30. The Ornery threshold (25) is gated back to -30 by the same
    //    Test. For those two branches the hook runs EA's rule as tuned (liking, percent; Ornery's own mood) and queues
    //    EA's forced ThrowRider; every other horse runs EA's method. horsethrowriderhh is OFF by default: on the
    //    player's horses this is a big balance change (an untrained horse at liking <= 80 throws within minutes).
    // 2. horsemountltr: Sim.Mount.Run refuses an untrained horse below the SADDLE threshold (25); the mount threshold
    //    (50) is read nowhere. RideRunHook.MountHook (UnseenViewers.cs) refuses the mount before EA's Run when
    //    liking is in [saddle, mount) (no tuning is swapped; no reject animation).
    // 3. horsesleepspot: PetManager.CheckForChangeOfFavoriteSleepingSpot rolls the horse chance and, when it fails, goes
    //    on with the DOG weights: a horse can take a household Sim's bed position as its favourite. For a horse the
    //    method ends after EA's roll; a favourite position that is exactly a household Sim's bed is cleared first.
    // 4. shoostrayroute: Sim.ShooStray.Run returns false when the route fails; its kRouteRadius comment says the shoo
    //    still occurs. After a failed route (no cancel, the stray still on the lot) EA's tail runs.
    // 5. littledoggreet: Sim.RunPetGreetBehavior(considerLtr) has no LittleDog case: a little dog greets at liking 0.
    //    When a little dog lives there, EA's body (the findDoor-false path) runs with the dog threshold for it.
    // 6. littledoggrowl: SocialCallback.LetSniffHandProcAfter has no LittleDog case: an aggressive little dog at a low
    //    liking pushes nothing. For it EA's aggressive branch runs with "Growl At" (a little dog social in the data).
    // 7. litterboxnausea: EatFromLitterBox.Run adds the Skittish multiplier to the chance (30 + 1.1); its siblings
    //    multiply. While a pet runs EatFromLitterBox the multiplier returns the addend that makes EA's sum the product.
    // 8. feedtreatskittish: FeedTreatAfterCallback asks the Skittish multiplier of the actor (the human); the trait test
    //    on the same line reads the target. While EA's callback runs, the multiplier answers for the target.
    // 9. lazyracing: the Lazy share (1 - 0.5) of the Racing gain modifier is subtracted by the trait path and again by
    //    Racing.OnSkillAddition: -1.0, the gain factor is 0. When the table held exactly the trait path's share before
    //    EA's OnSkillAddition, the second share is put back. At world load a Lazy horse with Racing at exactly both
    //    shares gets one back (EA's own saved table).
    public static partial class Fixes
    {
        static readonly FieldInfo sPfMount = typeof(BeingRiddenPosture).GetField("mMount", kInstAll);
        static readonly Type sPfShooType = typeof(Sim).GetNestedType("ShooStray", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sPfShooLtr = sPfShooType == null ? null : sPfShooType.GetField("kLTRChange", kStaticAll);
        static readonly FieldInfo sPfLitterChance = typeof(LitterBox).GetField("kChanceNauseousFromEat", kStaticAll);
        static Sim sPfTreatActor, sPfTreatTarget;  // set only while EA's FeedTreatAfterCallback runs (no yield)
        const int kPfThrowWould = 22920, kPfThrowFixed = 22921, kPfThrowErr = 22922, kPfThrowQueued = 22923;
        const int kPfMountWould = 22924, kPfMountFixed = 22925, kPfMountErr = 22926;
        const int kPfSpotWould = 22927, kPfSpotFixed = 22928, kPfSpotErr = 22929, kPfSpotCleared = 22930;
        const int kPfShooWould = 22931, kPfShooFixed = 22932, kPfShooErr = 22933;
        const int kPfGreetWould = 22934, kPfGreetFixed = 22935, kPfGreetErr = 22936;
        const int kPfGrowlWould = 22937, kPfGrowlFixed = 22938, kPfGrowlErr = 22939, kPfGrowls = 22950;
        const int kPfLitterWould = 22940, kPfLitterFixed = 22941, kPfLitterErr = 22942;
        const int kPfTreatWould = 22943, kPfTreatFixed = 22944, kPfTreatErr = 22945;
        const int kPfLazyWould = 22946, kPfLazyFixed = 22947, kPfLazyErr = 22948, kPfLazyRepaired = 22949;

        static int sPfErrors, sPfTreat;  // written only by the hook bodies as released in v0.3.6 (kept as they are, tools/selftest/hookbodies)

        static void PfCount(int slot) { PatchCounters()[slot]++; }

        static void ApplyPetFix()
        {
            if (sPfMount == null) AppliedLog().Add("horsethrowrider: not found: BeingRiddenPosture.mMount (not patched)");
            if (sPfShooLtr == null) AppliedLog().Add("shoostrayroute: not found: Sim.ShooStray.kLTRChange (not patched)");
            if (sPfLitterChance == null) AppliedLog().Add("litterboxnausea: not found: LitterBox.kChanceNauseousFromEat (off)");
            if (sPfMount != null) Patch(typeof(BeingRiddenPosture), "OnHorseMoodChanged", Type.EmptyTypes, typeof(PfThrowHook), "MoodHook", "MoodOrig");
            Patch(typeof(PetManager), "CheckForChangeOfFavoriteSleepingSpot", new Type[] { typeof(IGameObject), typeof(Vector3) }, typeof(PfSpotHook), "SpotHook", "SpotOrig");
            if (sPfShooLtr != null) Patch(sPfShooType, "Run", Type.EmptyTypes, typeof(PfShooHook), "RunHook", "RunOrig");
            Patch(typeof(Sim), "RunPetGreetBehavior", new Type[] { typeof(bool), typeof(bool) }, typeof(PfGreetHook), "GreetHook", "GreetOrig");
            Type[] cb = new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) };
            Patch(typeof(SocialCallback), "LetSniffHandProcAfter", cb, typeof(PfSniffHook), "SniffHook", "SniffOrig");
            Patch(typeof(SocialCallback), "FeedTreatAfterCallback", cb, typeof(PfTreatHook), "TreatHook", "TreatOrig");
            Patch(typeof(PetManager), "GetSkittishPetNausousMultiplier", new Type[] { typeof(Sim) }, typeof(PfNauseaHook), "MultHook", "MultOrig");
            Patch(typeof(Racing), "OnSkillAddition", new Type[] { typeof(bool) }, typeof(PfLazyHook), "AddHook", "AddOrig");
            World.OnWorldLoadFinishedEventHandler -= PfWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += PfWorldLoaded;
            World.OnWorldQuitEventHandler -= PfWorldQuit;
            World.OnWorldQuitEventHandler += PfWorldQuit;
        }

        // ---- 1. horsethrowrider ------------------------------------------------------------------------------------
        static bool PfThrowOwn(BeingRiddenPosture p)
        {
            try
            {
                Sim horse = sPfMount.GetValue(p) as Sim, rider = p.Rider;
                if (horse == null || rider == null || horse.TraitManager == null || horse.MoodManager == null || horse.InteractionQueue == null) return false;
                int branch = PetFixCore.ThrowBranch(horse.TraitManager.HasElement(TraitNames.UntrainedHorse), horse.TraitManager.HasElement(TraitNames.MeanPet));
                if (branch == PetFixCore.kThrowEa) return false;
                if (!ShortcutOn("horsethrowrider")) { PfCount(kPfThrowWould); return false; }
                if (!PetFixCore.Applies(ShortcutOn("horsethrowrider"), ShortcutOn("horsethrowriderhh"), IsPlayerSim(horse) || IsPlayerSim(rider))) return false;
                Relationship r = branch == PetFixCore.kThrowUntrained ? Relationship.Get(horse, rider, false) : null;
                float chance = PetFixCore.FixThrowP(branch, r == null ? 0f : r.CurrentLTRLiking, horse.MoodManager.MoodValue,
                    TraitTuning.UntrainedHorseThrowRiderLtrThreshold, TraitTuning.UntrainedHorseChanceToThrowRider,
                    BeingRiddenPosture.kOrneryMoodThresholdToThrowRider, BeingRiddenPosture.kOrneryChanceToThrowRiderWhileInBadMood);
                PfCount(kPfThrowFixed);
                if (chance > 0f && RandomUtil.RandomChance01(chance))
                {
                    // EA's PushThrowRider with EA's forced definition (as BuffOnFire and PetStartleBehavior use it)
                    InteractionInstance ii = new Sim.ThrowRider.Definition(true).CreateInstance(rider, horse, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), true, false);
                    if (horse.InteractionQueue.AddAfterCheckingForDuplicates(ii)) PfCount(kPfThrowQueued);
                }
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PfCount(kPfThrowErr); return false; }
        }

        public class PfThrowHook
        {
            public void MoodHook()
            {
                bool own = false;
                try { own = PfThrowOwn((BeingRiddenPosture)(object)this); } catch (Exception) { sPfErrors++; own = false; }
                if (!own) MoodOrig();
            }
            public void MoodOrig() { } // receives BeingRiddenPosture.OnHorseMoodChanged's original header
        }

        // ---- 2. horsemountltr (called from RideRunHook.MountHook, UnseenViewers.cs) --------------------------------
        // True = refuse this mount now (the hook returns false). No tuning is swapped: the saddle threshold is a static
        // that Saddle.Run and other riders' Mount.Run read while this Run yields, so a swap leaked to them (review 12-20).
        // Cost: the refusal has no reject animation (EA's RunGenericPetReject needs the social begun).
        internal static bool PfMountBefore(object o)
        {
            try
            {
                Sim.Mount m = o as Sim.Mount;
                if (m == null) return false;
                Sim rider = m.Actor, horse = m.Target;
                if (rider == null || horse == null || !horse.HasTrait(TraitNames.UntrainedHorse)) return false;
                Relationship r = Relationship.Get(rider, horse, false);
                if (!PetFixCore.MountSwap(r != null, r == null ? 0f : r.CurrentLTRLiking, TraitTuning.UntrainedHorseSaddleLtrThreshold, TraitTuning.UntrainedHorseMountLtrThreshold)) return false;
                if (!ShortcutOn("horsemountltr")) { PfCount(kPfMountWould); return false; }
                if (!PetFixCore.Applies(ShortcutOn("horsemountltr"), ShortcutOn("horsemountltrhh"), IsPlayerSim(rider) || IsPlayerSim(horse))) return false;
                PfCount(kPfMountFixed);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PfCount(kPfMountErr); return false; }
        }

        static void PfWorldQuit(object sender, EventArgs e)
        {
            sPfTreatActor = null; sPfTreatTarget = null;
        }

        // ---- 3. horsesleepspot -------------------------------------------------------------------------------------
        static bool PfOnBed(SimDescription owner, Vector3 p)
        {
            if (p == Vector3.Invalid || owner.Household == null) return false;
            foreach (Sim s in owner.Household.Sims)
            {
                IGameObject bed = s == null ? null : s.Bed;
                if (bed != null && bed.Position == p) return true;
            }
            return false;
        }

        static bool PfSpotOwn(PetManager pm, IGameObject obj, Vector3 pos)
        {
            SimDescription owner = pm.Owner;
            if (owner == null || !owner.IsHorse || !PetFixCore.Applies(ShortcutOn("horsesleepspot"), ShortcutOn("horsesleepspothh"), IsPlayerDesc(owner))) return false;
            if (PetFixCore.BedSpot(pm.FavoriteSleepingSpotObject == null, pm.FavoriteSleepingSpotPosition != Vector3.Invalid, PfOnBed(owner, pm.FavoriteSleepingSpotPosition)))
            {
                pm.ChangeSleepingSpot(null, Vector3.Invalid);
                PfCount(kPfSpotCleared);
            }
            // EA's method up to its horse return; the dog weights after a failed roll are left out
            if (PetFixCore.SameSpot(obj != null, pm.FavoriteSleepingSpotObject == obj, pm.FavoriteSleepingSpotObject == null, pos != Vector3.Invalid, pm.FavoriteSleepingSpotPosition == pos)) return true;
            if (RandomUtil.RandomChance(PetManager.kHorseFavoriteSleepingSpotChance)) pm.ChangeSleepingSpot(obj, pos);
            else PfCount(kPfSpotFixed);
            return true;
        }

        public class PfSpotHook
        {
            public void SpotHook(IGameObject obj, Vector3 pos)
            {
                PetManager pm = (PetManager)(object)this;
                bool own = false, watch = false;
                IGameObject oldObj = null;
                Vector3 oldPos = Vector3.Invalid;
                try
                {
                    own = PfSpotOwn(pm, obj, pos);
                    // switch off: EA moved a horse's favourite off the offered spot, so its dog weights ran (a bed or a Sim's spot)
                    watch = !own && !ShortcutOn("horsesleepspot") && pm.Owner != null && pm.Owner.IsHorse;
                    if (watch) { oldObj = pm.FavoriteSleepingSpotObject; oldPos = pm.FavoriteSleepingSpotPosition; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PfCount(kPfSpotErr); own = false; watch = false; }
                if (own) return;
                SpotOrig(obj, pos);
                try
                {
                    if (watch && (pm.FavoriteSleepingSpotObject != oldObj || pm.FavoriteSleepingSpotPosition != oldPos)
                        && (pm.FavoriteSleepingSpotObject != obj || pm.FavoriteSleepingSpotPosition != pos)) PfCount(kPfSpotWould);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PfCount(kPfSpotErr); }
            }
            // SpotHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it).
            public void SpotHook_v036(IGameObject obj, Vector3 pos)
            {
                bool own = false;
                try { own = PfSpotOwn((PetManager)(object)this, obj, pos); } catch (Exception) { sPfErrors++; own = false; }
                if (!own) SpotOrig(obj, pos);
            }
            public void SpotOrig(IGameObject obj, Vector3 pos) { } // receives PetManager.CheckForChangeOfFavoriteSleepingSpot's original header
        }

        // ---- 4. shoostrayroute -------------------------------------------------------------------------------------
        static bool PfShooTail(object o)
        {
            try
            {
                Interaction<Sim, Sim> i = o as Interaction<Sim, Sim>;
                Sim actor = i == null ? null : i.Actor, target = i == null ? null : i.Target;
                if (actor == null || target == null || actor.SimDescription == null || target.SimDescription == null) return false;
                if (!PetFixCore.ShooAnyway(false, actor.HasExitReason(ExitReason.CancelExternal), target.HasBeenDestroyed || target.LotCurrent != actor.LotHome)) return false;
                if (!ShortcutOn("shoostrayroute")) { PfCount(kPfShooWould); return false; }
                if (!PetFixCore.Applies(ShortcutOn("shoostrayroute"), ShortcutOn("shoostrayroutehh"), IsPlayerSim(actor) || IsPlayerSim(target))) return false;
                // EA's Run after its route (Sim.ShooStray.Run)
                actor.RouteTurnToFace(target.Position);
                ThoughtBalloonManager.BalloonData balloonData = new ThoughtBalloonManager.BalloonData(target.GetThumbnailKey());
                balloonData.LowAxis = ThoughtBalloonAxis.kDislike;
                balloonData.BalloonType = ThoughtBalloonTypes.kScreamBalloon;
                actor.ThoughtBalloonManager.ShowBalloon(balloonData);
                string animationName = actor.SimDescription.Child ? "c_neutral_shoo_x" : "a_neutral_shoo_x";
                actor.PlaySoloAnimation(animationName);
                Relationship relationship = Relationship.Get(actor, target, true);
                relationship.LTR.UpdateLiking((float)sPfShooLtr.GetValue(null));
                if (target.IsStray) Sim.MakeSimGoHome(target, false);
                else
                {
                    NPCAnimal role = target.SimDescription.AssignedRole as NPCAnimal;
                    if (role != null) role.OnShooed(actor.LotCurrent);
                }
                PfCount(kPfShooFixed);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PfCount(kPfShooErr); return false; }
        }

        public class PfShooHook
        {
            public bool RunHook()
            {
                if (RunOrig()) return true;
                try { return PfShooTail(this); } catch (Exception) { sPfErrors++; return false; }
            }
            public bool RunOrig() { return false; } // receives Sim.ShooStray.Run's original header
        }

        // ---- 5. littledoggreet -------------------------------------------------------------------------------------
        static int PfSpecies(CASAgeGenderFlags s)
        {
            return s == CASAgeGenderFlags.Dog ? PetFixCore.kDog : s == CASAgeGenderFlags.Cat ? PetFixCore.kCat : s == CASAgeGenderFlags.Horse ? PetFixCore.kHorse
                : s == CASAgeGenderFlags.LittleDog ? PetFixCore.kLittleDog : PetFixCore.kOther;
        }

        static bool PfLittleDog(Sim s) { return s != null && s.SimDescription != null && s.SimDescription.Species == CASAgeGenderFlags.LittleDog; }

        // No side effects: true when EA's body has to run here (a little dog of that home the fix covers). Switch off: counts
        // the little dogs of that home EA greets below the dog threshold (liking in [0, dog threshold)) as would.
        static bool PfGreetWill(Sim me)
        {
            try
            {
                Lot lot = me.LotCurrent;
                if (lot == null || lot.Household == null) return false;
                if (!ShortcutOn("littledoggreet"))
                {
                    foreach (Sim pet in lot.Household.Pets)
                    {
                        if (!PfLittleDog(pet)) continue;
                        Relationship r = me.GetRelationship(pet, false);
                        if (r != null && r.CurrentLTRLiking >= 0f && r.CurrentLTRLiking < Sim.PetGreetSim.kRequiredLtrToGreetDog) PfCount(kPfGreetWould);
                    }
                    return false;
                }
                foreach (Sim pet in lot.Household.Pets)
                    if (PfLittleDog(pet) && PetFixCore.Applies(ShortcutOn("littledoggreet"), ShortcutOn("littledoggreethh"), IsPlayerSim(me) || IsPlayerSim(pet))) return true;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PfCount(kPfGreetErr); return false; }
        }

        // EA's RunPetGreetBehavior for findDoor false (its only considerLtr caller, VisitSituation), the LittleDog case added
        static void PfGreetRun(Sim me)
        {
            try
            {
                if (!GameStates.IsLiveState || !me.IsHuman) return;
                Lot lot = me.LotCurrent;
                if (lot == null || lot.Household == null) return;
                foreach (Sim pet in lot.Household.Pets)
                {
                    if (!pet.IsAtHome || pet.RoomId == 0 || !Sim.PetGreetSim.Definition.ShouldRun(pet)) continue;
                    InteractionInstance headInteraction = pet.InteractionQueue.GetHeadInteraction();
                    InteractionPriority interactionPriority = new InteractionPriority(InteractionPriorityLevel.UserDirected, -1f);
                    if (headInteraction != null && !(headInteraction.GetPriority() < interactionPriority)) continue;
                    Relationship relationship = me.GetRelationship(pet, false);
                    if (relationship == null) continue;
                    bool fix = PfLittleDog(pet) && PetFixCore.Applies(ShortcutOn("littledoggreet"), ShortcutOn("littledoggreethh"), IsPlayerSim(me) || IsPlayerSim(pet));
                    float num = PetFixCore.GreetLtr(PfSpecies(pet.SimDescription.Species), Sim.PetGreetSim.kRequiredLtrToGreetDog, Sim.PetGreetSim.kRequiredLtrToGreetCat, Sim.PetGreetSim.kRequiredLtrToGreetHorse, fix);
                    if (relationship.CurrentLTRLiking < num)
                    {
                        if (fix && !(relationship.CurrentLTRLiking < 0f)) PfCount(kPfGreetFixed);  // EA would have greeted
                        continue;
                    }
                    Sim.PetGreetSim.Definition definition = new Sim.PetGreetSim.Definition(null);
                    InteractionInstance instance = definition.CreateInstance(me, pet, interactionPriority, false, true);
                    pet.InteractionQueue.AddNextIfPossible(instance);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PfCount(kPfGreetErr); }
        }

        public class PfGreetHook
        {
            public void GreetHook(bool findDoor, bool considerLtr)
            {
                Sim me = (Sim)(object)this;
                bool own = false;
                try { own = !findDoor && considerLtr && PfGreetWill(me); } catch (Exception) { sPfErrors++; own = false; }
                if (!own) { GreetOrig(findDoor, considerLtr); return; }
                try { PfGreetRun(me); } catch (Exception) { sPfErrors++; }
            }
            public void GreetOrig(bool findDoor, bool considerLtr) { } // receives Sim.RunPetGreetBehavior's original header
        }

        // ---- 6. littledoggrowl -------------------------------------------------------------------------------------
        static bool PfSniffWill(Sim actor, Sim target)
        {
            try
            {
                if (actor == null || !PfLittleDog(target) || !target.HasTrait(TraitNames.AggressivePet)) return false;
                if (!ShortcutOn("littledoggrowl"))
                {
                    // EA's body pushes nothing for it; would = the liking where the growl branch would roll
                    Relationship r = Relationship.Get(actor, target, false);
                    if (r != null && r.LTR.Liking <= PetSocialTunables.kLetSniffHandAggroNegativeSocLTR) PfCount(kPfGrowlWould);
                    return false;
                }
                return PetFixCore.Applies(ShortcutOn("littledoggrowl"), ShortcutOn("littledoggrowlhh"), IsPlayerSim(actor) || IsPlayerSim(target));
            }
            catch (ResetException) { throw; }
            catch (Exception) { PfCount(kPfGrowlErr); return false; }
        }

        // EA's LetSniffHandProcAfter, aggressive branch, with the LittleDog case
        static void PfSniffRun(Sim actor, Sim target, InteractionInstance i)
        {
            try
            {
                string text = string.Empty;
                PfCount(kPfGrowlFixed);
                Relationship relationship = Relationship.Get(actor, target, true);
                float liking = relationship.LTR.Liking;
                if (liking <= PetSocialTunables.kLetSniffHandAggroNegativeSocLTR && RandomUtil.RandomChance01(PetSocialTunables.kLetSniffHandAggroNegativeSocChance))
                {
                    text = PetFixCore.AggroSocial(PetFixCore.kLittleDog, true);
                    PfCount(kPfGrowls);
                }
                else if (liking >= PetSocialTunables.kLetSniffHandSniffLTRAggressive && RandomUtil.RandomChance01(PetSocialTunables.kLetSniffHandSniffChanceAggressive))
                {
                    text = "Sniff";
                }
                if (!string.IsNullOrEmpty(text)) Sim.ForceSocial(target, actor, text, i.GetPriority().Level, i.CancellableByPlayer);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PfCount(kPfGrowlErr); }
        }

        public class PfSniffHook
        {
            public static void SniffHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                bool own = false;
                try { own = PfSniffWill(actor, target); } catch (Exception) { sPfErrors++; own = false; }
                if (!own) { SniffOrig(actor, target, interaction, topic, i); return; }
                try { PfSniffRun(actor, target, i); } catch (Exception) { sPfErrors++; }
            }
            public static void SniffOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.LetSniffHandProcAfter's original header
        }

        // ---- 7. litterboxnausea / 8. feedtreatskittish --------------------------------------------------------------
        static float PfLitterValue(Sim pet, float m)
        {
            try
            {
                if (sPfLitterChance == null || pet == null || !(pet.CurrentInteraction is LitterBox.EatFromLitterBox)) return m;
                if (!ShortcutOn("litterboxnausea")) { PfCount(kPfLitterWould); return m; }
                if (!PetFixCore.Applies(ShortcutOn("litterboxnausea"), ShortcutOn("litterboxnauseahh"), IsPlayerSim(pet))) return m;
                PfCount(kPfLitterFixed);
                return PetFixCore.LitterAddend((float)(int)sPfLitterChance.GetValue(null), m);  // EA adds this to its chance
            }
            catch (ResetException) { throw; }
            catch (Exception) { PfCount(kPfLitterErr); return m; }
        }

        public class PfNauseaHook
        {
            public static float MultHook(Sim pet)
            {
                Sim who = pet;
                if (sPfTreatActor != null && pet == sPfTreatActor) { who = sPfTreatTarget; sPfTreat++; }
                float m = MultOrig(who);
                try { return PfLitterValue(pet, m); } catch (Exception) { sPfErrors++; return m; }
            }
            public static float MultOrig(Sim pet) { return 1f; } // receives PetManager.GetSkittishPetNausousMultiplier's original header
        }

        static bool PfTreatSwap(Sim actor, Sim target)
        {
            try
            {
                if (actor == null || target == null || actor == target || !target.HasTrait(TraitNames.SkittishPet)) return false;
                if (!ShortcutOn("feedtreatskittish")) { PfCount(kPfTreatWould); return false; }
                if (!PetFixCore.Applies(ShortcutOn("feedtreatskittish"), ShortcutOn("feedtreatskittishhh"), IsPlayerSim(actor) || IsPlayerSim(target))) return false;
                PfCount(kPfTreatFixed);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PfCount(kPfTreatErr); return false; }
        }

        public class PfTreatHook
        {
            public static void TreatHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                bool swap = false;
                try { swap = PfTreatSwap(actor, target); } catch (Exception) { sPfErrors++; swap = false; }
                if (!swap) { TreatOrig(actor, target, interaction, topic, i); return; }
                sPfTreatActor = actor; sPfTreatTarget = target;
                try { TreatOrig(actor, target, interaction, topic, i); }
                finally { sPfTreatActor = null; sPfTreatTarget = null; }
            }
            public static void TreatOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.FeedTreatAfterCallback's original header
        }

        // ---- 9. lazyracing -----------------------------------------------------------------------------------------
        static float PfLazyShareOf(SimDescription d)
        {
            if (d == null || !d.IsHorse || d.TraitManager == null || d.SkillManager == null || !d.TraitManager.HasElement(TraitNames.LazyHorse)) return 0f;
            return PetFixCore.LazyShare(TraitTuning.LazyPetRacingSkillMultiplier);
        }

        static bool PfLazyBefore(Skill s, out float share)
        {
            share = 0f;
            try
            {
                SimDescription d = s.SkillOwner;
                share = PfLazyShareOf(d);
                if (!PetFixCore.LazyShareHeld(d == null || d.SkillManager == null ? 0f : d.SkillManager.GetSkillGainModifier(SkillNames.Racing), share)) return false;
                if (!ShortcutOn("lazyracing")) { PfCount(kPfLazyWould); return false; }
                return PetFixCore.Applies(ShortcutOn("lazyracing"), ShortcutOn("lazyracinghh"), IsPlayerDesc(d));
            }
            catch (ResetException) { throw; }
            catch (Exception) { PfCount(kPfLazyErr); return false; }
        }

        static void PfLazyAfter(Skill s, float share)
        {
            try
            {
                SimDescription d = s.SkillOwner;
                if (d == null || d.SkillManager == null || !PetFixCore.LazyDoubled(d.SkillManager.GetSkillGainModifier(SkillNames.Racing), share)) return;
                d.SkillManager.AddToSkillGainModifier(SkillNames.Racing, share);
                PfCount(kPfLazyFixed);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PfCount(kPfLazyErr); }
        }

        public class PfLazyHook
        {
            public void AddHook(bool suppressTNS)
            {
                float share = 0f;
                bool undo = false;
                try { undo = PfLazyBefore((Skill)(object)this, out share); } catch (Exception) { sPfErrors++; undo = false; }
                AddOrig(suppressTNS);
                if (!undo) return;
                try { PfLazyAfter((Skill)(object)this, share); } catch (Exception) { sPfErrors++; }
            }
            public void AddOrig(bool suppressTNS) { } // receives Racing.OnSkillAddition's original header
        }

        static void PfWorldLoaded(object sender, EventArgs e)
        {
            try
            {
                bool on = ShortcutOn("lazyracing");
                foreach (SimDescription d in SimDescription.GetSimDescriptionsInWorld())
                {
                    float share = PfLazyShareOf(d);
                    if (share <= 0f || d.SkillManager.GetElement(SkillNames.Racing) == null) continue;
                    if (!PetFixCore.LazyDoubled(d.SkillManager.GetSkillGainModifier(SkillNames.Racing), share)) continue;
                    if (!on) { PfCount(kPfLazyWould); continue; }
                    if (!PetFixCore.Applies(true, ShortcutOn("lazyracinghh"), IsPlayerDesc(d))) continue;
                    d.SkillManager.AddToSkillGainModifier(SkillNames.Racing, share);
                    PfCount(kPfLazyRepaired);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PfCount(kPfLazyErr); }
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string PfSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        static bool PfMountHooked()
        {
            MethodInfo run = typeof(Sim.Mount).GetMethod("Run", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            List<Type> on;
            return run != null && sHooksOn.TryGetValue(run.MethodHandle.Value, out on) && on.Contains(typeof(RideRunHook));
        }

        static readonly string[] sPfNames = { "horsethrowrider", "horsemountltr", "horsesleepspot", "shoostrayroute", "littledoggreet", "littledoggrowl", "litterboxnausea", "feedtreatskittish", "lazyracing" };
        static readonly int[] sPfFirst = { kPfThrowWould, kPfMountWould, kPfSpotWould, kPfShooWould, kPfGreetWould, kPfGrowlWould, kPfLitterWould, kPfTreatWould, kPfLazyWould };

        static string PfSlot(int[] c, string what, int slot) { return what + " " + slot + "=" + c[slot]; }

        // "<sw> result (switch on|off): would <slot>=<n>, fixed <slot>=<n>, errors <slot>=<n>[, ...]", also written to ts3native.log
        static string PfResult(int i)
        {
            int[] c = PatchCounters();
            string sw = sPfNames[i];
            int w = sPfFirst[i];
            string extra = i == 0 ? ", " + PfSlot(c, "throws queued", kPfThrowQueued) : i == 2 ? ", " + PfSlot(c, "bed spots cleared", kPfSpotCleared)
                : i == 5 ? ", " + PfSlot(c, "growls", kPfGrowls) : i == 8 ? ", " + PfSlot(c, "repaired at load", kPfLazyRepaired) : "";
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): " + PfSlot(c, "would", w) + ", " + PfSlot(c, "fixed", w + 1)
                + ", " + PfSlot(c, "errors", w + 2) + extra;
            DiagLine(line);
            return line;
        }

        // 'status': hooks in place (8 on a full install, plus Mount.Run through RideRunHook) and, per fix, how often it
        // acted this session: throws queued / Untrained and Ornery mood changes decided, mounts refused at the mount
        // threshold, dog-weight passes skipped / bed spots cleared, shoos after a failed route, little dog greets left
        // out, little dog growls, litter rolls multiplied, treat rolls on the pet, Lazy shares put back / repaired at load.
        // 'result' / 'result <sw>': the result line of every fix / of one (PfResult).
        public static string PetFixCheck(string op)
        {
            if (op == "result") { string all = ""; for (int i = 0; i < sPfNames.Length; i++) all += (i == 0 ? "" : "\n") + PfResult(i); return all; }
            if (op != null && op.StartsWith("result ")) { int i = Array.IndexOf(sPfNames, op.Substring(7)); if (i >= 0) return PfResult(i); }
            if (op != "status") return "petfix <status|result|result <switch>>";
            int[] c = PatchCounters();
            int errors = sPfErrors;
            foreach (int w in sPfFirst) errors += c[w + 2];
            int hooks = EpSwapCount(typeof(PfThrowHook)) + EpSwapCount(typeof(PfSpotHook)) + EpSwapCount(typeof(PfShooHook)) + EpSwapCount(typeof(PfGreetHook))
                + EpSwapCount(typeof(PfSniffHook)) + EpSwapCount(typeof(PfTreatHook)) + EpSwapCount(typeof(PfNauseaHook)) + EpSwapCount(typeof(PfLazyHook));
            string missing = (sPfMount == null ? " BeingRiddenPosture.mMount" : "")
                + (sPfShooLtr == null ? " Sim.ShooStray.kLTRChange" : "") + (sPfLitterChance == null ? " LitterBox.kChanceNauseousFromEat" : "");
            return "petfix: status hooks=" + hooks + "/8 mounthook=" + (PfMountHooked() ? "in" : "out") + " horsethrowrider=" + c[kPfThrowQueued] + "/" + c[kPfThrowFixed]
                + " horsemountltr=" + c[kPfMountFixed] + " horsesleepspot=" + c[kPfSpotFixed] + " bed-spots-cleared=" + c[kPfSpotCleared]
                + " shoostrayroute=" + c[kPfShooFixed] + " littledoggreet=" + c[kPfGreetFixed] + " littledoggrowl=" + c[kPfGrowls] + " litterboxnausea=" + c[kPfLitterFixed]
                + " feedtreatskittish=" + c[kPfTreatFixed] + " lazyracing=" + c[kPfLazyFixed] + " lazy-repaired=" + c[kPfLazyRepaired] + " errors=" + errors
                + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + PfSw("horsethrowrider") + PfSw("horsemountltr") + PfSw("horsesleepspot") + PfSw("shoostrayroute") + PfSw("littledoggreet")
                + PfSw("littledoggrowl") + PfSw("litterboxnausea") + PfSw("feedtreatskittish") + PfSw("lazyracing");
        }
    }
}
