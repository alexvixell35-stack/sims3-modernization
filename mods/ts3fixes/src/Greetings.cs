using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // animalloverwave, couplewave, greetnext, clothingkin: four EA faults in what Sims do when they see somebody. Tunings
    // kAnimalLoverWave, kCoupleWave, kGreetNext, kClothingKin, all ON by default; docs/12407.
    //
    // Every 2 sim-minutes a Sim goes through the Sims around him (SimUpdate.DoSimEnvironmentUpdateInternal). The first greeting
    // of a round sets reactionPlayed and ends the round's greetings [verified, decompiled].
    // animalloverwave: CheckForPetReaction asks for "Animal Lover or the trait of this species" and has no test for people, so an
    // Animal Lover is thrilled by every person, and never waves. People are now left out.
    // couplewave: CheckForWave asks AreFriends(), which is false for every romantic state (shipped data: IsFriendly 0). Couples who
    // like each other now get EA's own wave, EA's once a day; not two who live together, in their own home.
    // greetnext: the flag is set without asking whether anything was played. A friend who was greeted earlier today silences the
    // greeting of everybody after him. The flag now stays only if this Sim was reacted to at this moment.
    // Bonehilda, the enemy, the horse and the newlyweds keep EA's flag: they flee, or play by another way.
    //
    // clothingkin: Sim.ConsiderReactingToClothing lets everybody pine for a revealing outfit whose taste includes the gender, with
    // no test of age or kinship. Where CanHaveRomanceWith says no, EA's other branch runs. simler90's core has the same test
    // [verified, its body read]: with it both ways end in the same reaction.
    //
    // Counters: [119781] animalloverwave would (switch off), [119782] person left out, [119783] errors; [119786] couplewave would,
    // [119787] waves played, [119788] errors; [119791] greetnext would, [119792] flag taken back, [119793] errors;
    // [119796] clothingkin would, [119797] other reaction taken, [119798] errors.
    public static partial class Fixes
    {
        const int kGrtPetWould = 119781, kGrtPetDone = 119782, kGrtPetErrors = 119783;
        const int kGrtPairWould = 119786, kGrtPairDone = 119787, kGrtPairErrors = 119788;
        const int kGrtNextWould = 119791, kGrtNextDone = 119792, kGrtNextErrors = 119793;
        const int kGrtKinWould = 119796, kGrtKinDone = 119797, kGrtKinErrors = 119798;
        const BindingFlags kGrtAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sGrtSim = typeof(SimUpdate).GetField("mSim", kGrtAny);
        static readonly FieldInfo sGrtSeen = typeof(LookAtManager).GetField("mLastReactTime", kGrtAny);
        static readonly FieldInfo sGrtPrio = typeof(SimUpdate).GetField("kFriendReactPriority", kGrtAny);
        static readonly FieldInfo sGrtOutfit = typeof(Sim).GetField("mVisibleOutfitInfo", kGrtAny);
        static readonly FieldInfo sGrtWrong = typeof(Sim).GetField("mIsDressedInappropriately", kGrtAny);
        static readonly MethodInfo sGrtPlay = typeof(Sim).GetMethod("PlayClothingReaction", kGrtAny);
        static readonly Type sGrtKind = typeof(Sim).GetNestedType("ClothingReaction", BindingFlags.NonPublic | BindingFlags.Public);
        static int sGrtSwaps, sGrtWavePrio = -1;  // EA's tuned priority of a wave, read once (a read by reflection allocates)

        static void ApplyGreetings()
        {
            if (sGrtSim != null && sGrtSeen != null && sGrtPrio != null)
            {
                Type[] a = new Type[] { typeof(Sim), typeof(bool).MakeByRefType() };
                if (Patch(typeof(SimUpdate), "CheckForPetReaction", a, typeof(GrtPetHook), "PetHook", "PetOrig")) sGrtSwaps++;
                if (Patch(typeof(SimUpdate), "CheckForMilitarySalute", a, typeof(GrtSaluteHook), "SaluteHook", "SaluteOrig")) sGrtSwaps++;
                if (Patch(typeof(SimUpdate), "CheckForWave", new Type[] { typeof(Sim), typeof(Relationship), typeof(bool).MakeByRefType() }, typeof(GrtWaveHook), "WaveHook", "WaveOrig")) sGrtSwaps++;
            }
            if (sGrtOutfit != null && sGrtWrong != null && sGrtPlay != null && sGrtKind != null
                && Patch(typeof(Sim), "ConsiderReactingToClothing", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(GrtClothesHook), "ClothesHook", "ClothesOrig")) sGrtSwaps++;
        }

        static void GrtFail(string name, int at, Exception e)
        {
            if (PatchCounters()[at]++ < 5) DiagLine(name + ": error " + e.GetType().Name + ": " + e.Message);
        }

        // Did 'me' start a reaction to 'seen' at this very moment? EA writes the time only when the reaction was taken.
        static bool GrtPlayed(Sim me, Sim seen)
        {
            Dictionary<SimDescription, DateAndTime> d = (Dictionary<SimDescription, DateAndTime>)sGrtSeen.GetValue(me.LookAtManager);
            DateAndTime t;
            return d != null && d.TryGetValue(seen.SimDescription, out t) && t.Ticks == SimClock.CurrentTime().Ticks;
        }

        // After one of EA's checks set the flag: true = keep it.
        static bool GrtKeep(SimUpdate u, Sim seen)
        {
            try
            {
                if (GrtPlayed((Sim)sGrtSim.GetValue(u), seen)) return true;
                if (!ShortcutOn("greetnext")) { PatchCounters()[kGrtNextWould]++; return true; }
                PatchCounters()[kGrtNextDone]++;
                return false;
            }
            catch (Exception e) { GrtFail("greetnext", kGrtNextErrors, e); return true; }
        }

        // True = EA's test for pets has nothing to say about this one: a person.
        static bool GrtPerson(SimUpdate u, Sim seen)
        {
            try
            {
                if (seen == null || !seen.IsHuman) return false;
                Sim me = (Sim)sGrtSim.GetValue(u);
                if (!me.TraitManager.HasElement(TraitNames.AnimalLover)) return false;
                if (!ShortcutOn("animalloverwave")) { PatchCounters()[kGrtPetWould]++; return false; }
                PatchCounters()[kGrtPetDone]++;
                return true;
            }
            catch (Exception e) { GrtFail("animalloverwave", kGrtPetErrors, e); return false; }
        }

        internal static bool GrtFond(bool romantic, float liking, bool atHomeTogether) { return romantic && liking > 0f && !atHomeTogether; }

        // EA's wave for a couple. True = the flag is set, as after EA's wave to a friend.
        static bool GrtPairWave(SimUpdate u, Sim seen, Relationship r)
        {
            try
            {
                LTRData d = LTRData.Get(r.LTR.CurrentLTR);
                if (d == null || !d.IsRomantic || !seen.IsHuman) return false;
                Sim me = (Sim)sGrtSim.GetValue(u);
                if (!me.IsHuman || !GrtFond(true, r.LTR.Liking, me.Household == seen.Household && me.LotCurrent == me.LotHome)) return false;
                if (!ShortcutOn("couplewave")) { PatchCounters()[kGrtPairWould]++; return false; }
                if (sGrtWavePrio < 0) sGrtWavePrio = (int)sGrtPrio.GetValue(null);
                me.LookAtManager.ReactToSim(seen.SimDescription, ReactionTypes.Wave, ThoughtBalloonAxis.kNeutral, sGrtWavePrio, ReactionSpeed.NowOrLater, true);
                if (GrtPlayed(me, seen)) PatchCounters()[kGrtPairDone]++;
                return true;
            }
            catch (Exception e) { GrtFail("couplewave", kGrtPairErrors, e); return false; }
        }

        public class GrtPetHook
        {
            public void PetHook(Sim sim, ref bool reactionPlayed)
            {
                if (GrtPerson((SimUpdate)(object)this, sim)) return;
                PetOrig(sim, ref reactionPlayed);
                if (reactionPlayed) reactionPlayed = GrtKeep((SimUpdate)(object)this, sim);
            }
            public void PetOrig(Sim sim, ref bool reactionPlayed) { } // receives SimUpdate.CheckForPetReaction's original header
        }

        public class GrtSaluteHook
        {
            public void SaluteHook(Sim sim, ref bool reactionPlayed)
            {
                SaluteOrig(sim, ref reactionPlayed);
                if (reactionPlayed) reactionPlayed = GrtKeep((SimUpdate)(object)this, sim);
            }
            public void SaluteOrig(Sim sim, ref bool reactionPlayed) { } // receives SimUpdate.CheckForMilitarySalute's original header
        }

        public class GrtWaveHook
        {
            public void WaveHook(Sim sim, Relationship r, ref bool reactionPlayed)
            {
                WaveOrig(sim, r, ref reactionPlayed);
                if (!reactionPlayed) reactionPlayed = GrtPairWave((SimUpdate)(object)this, sim, r);
                if (reactionPlayed) reactionPlayed = GrtKeep((SimUpdate)(object)this, sim);
            }
            public void WaveOrig(Sim sim, Relationship r, ref bool reactionPlayed) { } // receives SimUpdate.CheckForWave's original header
        }

        // ---- clothingkin ----
        // EA would choose "attractive", but age or kinship rules romance out.
        static bool GrtNoRomance(Sim dressed, Sim seer)
        {
            SimDescription d = dressed.SimDescription, s = seer == null ? null : seer.SimDescription;
            return d != null && s != null && s.CanAutonomouslyBeRomanticWithGender(d.Gender) && !s.CanHaveRomanceWith(d)
                && ((Sim.OutfitInfo)sGrtOutfit.GetValue(dressed)).RevealingScore > 0;
        }

        static bool GrtAtHome(Sim s)
        {
            if (s.LotHome == s.LotCurrent) return true;
            VisitSituation v = VisitSituation.FindVisitSituationInvolvingGuest(s);
            return v != null && v.AllowedToStayOver;
        }

        // EA's other branch: both at home nothing, else the reaction to wrong clothes by what the seer wears.
        static void GrtPlainReaction(Sim dressed, Sim seer)
        {
            if (GrtAtHome(seer) && GrtAtHome(dressed)) return;
            string kind = !(bool)sGrtWrong.GetValue(seer) ? "NormalSeeingInappropriate"
                : ((Sim.OutfitInfo)sGrtOutfit.GetValue(seer)).RevealingScore > 0 ? "AttractiveSeeingInappropriate" : "InappropriateSeeingInappropriate";
            sGrtPlay.Invoke(null, new object[] { seer, dressed, Enum.Parse(sGrtKind, kind) });
        }

        // True = handled here.
        static bool GrtClothes(Sim dressed, Sim seer)
        {
            bool ours = false;
            try
            {
                if (!GrtNoRomance(dressed, seer)) return false;
                if (!ShortcutOn("clothingkin")) { PatchCounters()[kGrtKinWould]++; return false; }
                ours = true;
                GrtPlainReaction(dressed, seer);
                PatchCounters()[kGrtKinDone]++;
            }
            catch (Exception e) { GrtFail("clothingkin", kGrtKinErrors, e); }  // no reaction rather than the wrong one
            return ours;
        }

        public class GrtClothesHook
        {
            public void ClothesHook(Sim otherSim, ReactionBroadcaster broadcaster)
            {
                if (!GrtClothes((Sim)(object)this, otherSim)) ClothesOrig(otherSim, broadcaster);
            }
            public void ClothesOrig(Sim otherSim, ReactionBroadcaster broadcaster) { } // receives Sim.ConsiderReactingToClothing's original header
        }
    }
}
