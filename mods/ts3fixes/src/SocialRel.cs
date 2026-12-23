using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoreSystems;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Social and relationship fixes (docs/2026). Seven EA defects, each behind a base switch (default on, never a
    // household, selected or unknown-scope Sim) and an `...hh` switch (default on: each is an EA bug and the fix keeps
    // EA's own path) that widens it to those Sims. simler90's core has the same code in every place [verified,
    // decompiled]. Rules: SocialRelCore.cs, tools/selftest/socialrel. No counters, nothing saved; the numbers are
    // statics read by SocialRelCheck.
    //
    // 1. ltrgainloss: LongTermRelationship.UpdateLiking multiplies every change by the Nurturing gain multiplier, the
    //    Super Nanny multiplier and the Store room-set bonus, losses and the midnight decay included (Shy and Diva
    //    have separate loss multipliers). A hook before EA's method divides a negative change by those factors first.
    // 2. kissmakeupliking: SocialCallback.OnKissMakeup / OnReboundKiss call ForceChangeState(RomanticInterest), which
    //    rolls the liking anew inside the state's CAS default range. After EA's callback the liking the pair had is
    //    put back (held inside that range) through EA's SetLiking. The bits ForceChangeState cuts stay cut.
    // 2b. kissmakeupkeep (kKissMakeupKeep, ON, every Sim; docs/11901): EA forces Romantic Interest on every pair, so partners,
    //    engaged and married pairs too. Romantic Interest does not set a partner (LTR data, SetsPartner), so ChangeState ends the
    //    marriage (MidlifeCrisisManager.OnHaveDivorce, BreakUpDescriptionsShared). The social is offered to exactly these pairs:
    //    TestKissAndMakeUp wants a romance and a bad mood between the two, and on their own Sims only use it on their partner
    //    (TestKissBase). EA's own Relationship.GenieWishForLove leaves Partner, Fiancee and Spouse out of the same call. Fix: for
    //    a pair whose state sets a partner the state is not forced; the rest of the social (buffs, liking, the kiss) is EA's.
    //    Counters [106000] pairs kept, [106001] would (switch off), [106002] errors. The gameplay core mod's body has its own
    //    rule for these pairs and is called as it is (BodyOwner.cs).
    // 3. petbffactor: ShouldChangeStateToBFF calls FindAndRemoveBFF(SimA, SimB, isPetBFF: true); the method removes a
    //    BFF of its first argument, which has to be the pet. When the first Sim is the human, the two are swapped.
    // 4. stcdecayoffender: ShortTermContext.DecayCurrentCommodityValue writes the decayed value under Sim A (or the
    //    active Sim), whoever the perceived Sim was. For an asymmetric commodity that still is a context the hook
    //    calls EA's Set with the perceived Sim instead; every other case runs EA's method.
    // 5. contextswitchfun: Conversation.UpdateSimBeforeInteraction compares the short-term context with itself, so its
    //    Fun gain and loss for a context switch never fire. The values it copies are kept per pair (runtime table of
    //    object ids); after EA's UpdateSimAfterInteraction the same three tests run against the new context.
    // 6. petbonushuman: Conversation.GetAdjustedRelationshipValues gives the actor's Animal Lover / Beloved Pet and
    //    Raised By Wolves pet acceptance bonuses for human targets too. For a human target EA's method runs with the
    //    four bonus tunables at 0 (no other line reads them for a human target), then they are put back.
    // 7. dislikeschildrenvisit: SocialComponent.SocializeWithMultiplier sets 0 for a Dislikes Children Sim and a
    //    child of another home, then the party and visit branches overwrite it. When EA's own condition holds, the
    //    result is EA's tail run from 0 (Social Butterfly and Inner Beauty still lift it).
    public static partial class Fixes
    {
        sealed class SreSnap
        {
            public ulong Actor, Target;
            public CommodityTypes Commodity;
            public ShortTermContextTypes Stc;
            public float Value;
            public long Ticks;
        }

        const ulong kSreNurturing = 15630868647917566385uL, kSreSuperNanny = 13069727838963642403uL;  // the two guids of EA's CheckForTraitSpecificMultiplers
        static readonly FieldInfo sSreLtrParent = typeof(LongTermRelationship).GetField("mParent", kInstAll);
        static readonly FieldInfo sSreNannyMult = typeof(Daycare).GetField("kSuperNannyLikingMultipler", kStaticAll);
        static readonly FieldInfo sSreScSim = typeof(SocialComponent).GetField("mSim", kInstAll);
        static readonly Dictionary<ulong, SreSnap> sSreSnaps = new Dictionary<ulong, SreSnap>();  // pair key -> the context before the social
        static ulong sSreSetLot;
        static int sSreSetRoom;
        static long sSreSetTicks = -1;
        static bool sSreSetFound;
        static float sSreSetMult = 1f;
        static int sSreLoss, sSreKiss, sSreBff, sSreDecay, sSreFunSnaps, sSreFun, sSrePetBonus, sSreDislikes, sSreErrors;

        static void ApplySocialRel()
        {
            if (sSreLtrParent == null) AppliedLog().Add("ltrgainloss: not found: LongTermRelationship.mParent");
            if (sSreNannyMult == null) AppliedLog().Add("ltrgainloss: not found: Daycare.kSuperNannyLikingMultipler (Super Nanny part off)");
            if (sSreScSim == null) AppliedLog().Add("dislikeschildrenvisit: not found: SocialComponent.mSim");
            Type[] cb = new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) };
            if (sSreLtrParent != null) Patch(typeof(LongTermRelationship), "UpdateLiking", new Type[] { typeof(float) }, typeof(SreLikingHook), "LikingHook", "LikingOrig");
            sSreMakeupBody = BodyOwner(typeof(SocialCallback), "OnKissMakeup", cb);
            sSreReboundBody = BodyOwner(typeof(SocialCallback), "OnReboundKiss", cb);
            Patch(typeof(SocialCallback), "OnKissMakeup", cb, typeof(SreKissHook), "MakeupHook", "MakeupOrig");
            Patch(typeof(SocialCallback), "OnReboundKiss", cb, typeof(SreKissHook), "ReboundHook", "ReboundOrig");
            Patch(typeof(LongTermRelationship), "FindAndRemoveBFF", new Type[] { typeof(Sim), typeof(Sim), typeof(bool) }, typeof(SreBffHook), "BffHook", "BffOrig");
            Patch(typeof(ShortTermContext), "DecayCurrentCommodityValue", new Type[] { typeof(float) }, typeof(SreDecayHook), "DecayHook", "DecayOrig");
            Patch(typeof(Conversation), "UpdateSimBeforeInteraction", new Type[] { typeof(Sim), typeof(Sim), typeof(SocialRule) }, typeof(SreFunBeforeHook), "BeforeHook", "BeforeOrig");
            Patch(typeof(Conversation), "UpdateSimAfterInteraction", new Type[] { typeof(Sim), typeof(Sim), typeof(SocialRule) }, typeof(SreFunAfterHook), "AfterHook", "AfterOrig");
            Patch(typeof(Conversation), "GetAdjustedRelationshipValues", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(float).MakeByRefType(), typeof(LongTermRelationshipTypes).MakeByRefType(), typeof(ShortTermContextTypes).MakeByRefType(), typeof(float).MakeByRefType() }, typeof(SreAdjHook), "AdjHook", "AdjOrig");
            if (sSreScSim != null) Patch(typeof(SocialComponent), "SocializeWithMultiplier", new Type[] { typeof(Sim), typeof(Relationship) }, typeof(SreMultHook), "MultHook", "MultOrig");
        }

        // ---- 1. ltrgainloss ----------------------------------------------------------------------------------------
        // EA reads the room-set bonus of Sim A's room on every change; one answer per lot, room and tick is enough here
        // (the midnight decay walks every relationship of the same Sim).
        static bool SreRoomSet(Sim a, out float mult)
        {
            mult = 1f;
            if (a == null) return false;
            Lot lot = a.LotCurrent;
            ulong id = lot == null ? 0UL : lot.LotId;
            int room = a.RoomId;
            long now = SimClock.CurrentTicks;
            if (now != sSreSetTicks || id != sSreSetLot || room != sSreSetRoom)
            {
                float m = 1f;
                sSreSetFound = SetObjectHelper.TryGetLTRBonusForSets(lot, room, out m);
                sSreSetMult = m; sSreSetLot = id; sSreSetRoom = room; sSreSetTicks = now;
            }
            mult = sSreSetMult;
            return sSreSetFound;
        }

        static float SreLossInput(LongTermRelationship ltr, float change)
        {
            if (!(change < 0f) || !ShortcutOn("ltrgainloss")) return change;
            Relationship rel = sSreLtrParent.GetValue(ltr) as Relationship;
            if (rel == null) return change;
            SimDescription a = rel.SimDescriptionA, b = rel.SimDescriptionB;
            if (a == null || b == null) return change;
            bool aYoung = a.TeenOrBelow, bYoung = b.TeenOrBelow;
            bool nurturing = (bYoung && a.HasTrait(kSreNurturing)) || (aYoung && b.HasTrait(kSreNurturing));
            bool nanny = sSreNannyMult != null && ((bYoung && a.HasTrait(kSreSuperNanny)) || (aYoung && b.HasTrait(kSreSuperNanny)));
            float nannyMult = nanny ? (float)sSreNannyMult.GetValue(null) : 1f;
            float setMult = 1f;
            bool set = SreRoomSet(a.CreatedSim, out setMult);
            float input = SocialRelCore.LossInput(change, SocialRelCore.GainFactor(nurturing, TraitTuning.kNurturingTraitLtrGainMultiplier, nanny, nannyMult, set, setMult));
            if (input == change) return change;
            if (!SocialRelCore.Applies(ShortcutOn("ltrgainloss"), ShortcutOn("ltrgainlosshh"), IsPlayerDesc(a) || IsPlayerDesc(b))) return change;
            sSreLoss++;
            return input;
        }

        public class SreLikingHook
        {
            public void LikingHook(float change)
            {
                float c = change;
                try { c = SreLossInput((LongTermRelationship)(object)this, change); } catch (Exception) { sSreErrors++; c = change; }
                LikingOrig(c);
            }
            public void LikingOrig(float change) { } // receives LongTermRelationship.UpdateLiking(float)'s original header
        }

        // ---- 2. kissmakeupliking -----------------------------------------------------------------------------------
        static bool SreKissBefore(Sim actor, Sim target, out float before)
        {
            before = 0f;
            if (actor == null || target == null || !ShortcutOn("kissmakeupliking")) return false;
            Relationship rel = Relationship.Get(actor, target, false);
            if (rel == null || rel.LTR == null) return false;  // a new relationship has no liking to keep: EA's roll
            const LongTermRelationship.InteractionBits partners = LongTermRelationship.InteractionBits.Propose | LongTermRelationship.InteractionBits.Marry | LongTermRelationship.InteractionBits.MakeCommitment;
            if ((rel.LTR.LTRInteractionBits & partners) != 0) return false;  // kissmakeupkeep's pairs: no state is forced on them, so no liking is rolled
            if (!SocialRelCore.Applies(ShortcutOn("kissmakeupliking"), ShortcutOn("kissmakeuplikinghh"), IsPlayerSim(actor) || IsPlayerSim(target))) return false;
            before = rel.LTR.Liking;
            return true;
        }

        static void SreKissAfter(Sim actor, Sim target, float before)
        {
            Relationship rel = Relationship.Get(actor, target, false);
            if (rel == null || rel.LTR == null || rel.LTR.CurrentLTR != LongTermRelationshipTypes.RomanticInterest) return;
            LTRData d = LTRData.Get(LongTermRelationshipTypes.RomanticInterest);
            if (d == null) return;
            float rolled = rel.LTR.Liking;
            float want = SocialRelCore.KissLiking(before, rolled, d.MinDefaultLikingFromCAS, d.MaxDefaultLikingFromCAS);
            if (want == rolled) return;
            rel.LTR.SetLiking(want);  // EA's setter: clamp + UpdateLTR
            sSreKiss++;
        }

        const int kSreKeep = 106000, kSreKeepWould = 106001, kSreKeepErrors = 106002;
        static BodyOf sSreMakeupBody = BodyOf.Other, sSreReboundBody = BodyOf.Other;

        // kissmakeupkeep: true = these two are partners, engaged or married and EA's callback would end that: do not force the state.
        static bool SreKissKeeps(BodyOf body, Sim actor, Sim target)
        {
            try
            {
                Relationship rel = actor == null || target == null ? null : Relationship.Get(actor, target, false);
                LTRData d = rel == null || rel.LTR == null ? null : LTRData.Get(rel.LTR.CurrentLTR);
                int v = SocialRelCore.KissKeep(body == BodyOf.Ea, d != null && d.SetsPartner, ShortcutOn("kissmakeupkeep"));
                if (v == 1) PatchCounters()[kSreKeep]++;
                else if (v == 2) PatchCounters()[kSreKeepWould]++;
                return v == 1;
            }
            catch (Exception) { PatchCounters()[kSreKeepErrors]++; return false; }
        }

        public class SreKissHook
        {
            public static void MakeupHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                if (SreKissKeeps(sSreMakeupBody, actor, target)) return;  // EA's callback only forces the state
                float before = 0f;
                bool keep = false;
                try { keep = SreKissBefore(actor, target, out before); } catch (Exception) { sSreErrors++; keep = false; }
                MakeupOrig(actor, target, interaction, topic, i);
                if (!keep) return;
                try { SreKissAfter(actor, target, before); } catch (Exception) { sSreErrors++; }
            }
            // MakeupHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (docs/1021-old-hook-bodies.md). Frozen.
            public static void MakeupHook_v036(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                float before = 0f;
                bool keep = false;
                try { keep = SreKissBefore(actor, target, out before); } catch (Exception) { sSreErrors++; keep = false; }
                MakeupOrig(actor, target, interaction, topic, i);
                if (!keep) return;
                try { SreKissAfter(actor, target, before); } catch (Exception) { sSreErrors++; }
            }
            public static void MakeupOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.OnKissMakeup's original header

            public static void ReboundHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                if (SreKissKeeps(sSreReboundBody, actor, target)) { SocialCallback.OnKiss(actor, target, interaction, topic, i); return; }  // EA's callback without the forced state
                float before = 0f;
                bool keep = false;
                try { keep = SreKissBefore(actor, target, out before); } catch (Exception) { sSreErrors++; keep = false; }
                ReboundOrig(actor, target, interaction, topic, i);
                if (!keep) return;
                try { SreKissAfter(actor, target, before); } catch (Exception) { sSreErrors++; }
            }
            // ReboundHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (docs/1021-old-hook-bodies.md). Frozen.
            public static void ReboundHook_v036(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                float before = 0f;
                bool keep = false;
                try { keep = SreKissBefore(actor, target, out before); } catch (Exception) { sSreErrors++; keep = false; }
                ReboundOrig(actor, target, interaction, topic, i);
                if (!keep) return;
                try { SreKissAfter(actor, target, before); } catch (Exception) { sSreErrors++; }
            }
            public static void ReboundOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.OnReboundKiss's original header
        }

        // ---- 3. petbffactor ----------------------------------------------------------------------------------------
        static bool SreBffSwap(Sim actor, Sim newBFF, bool isPetBFF)
        {
            if (!isPetBFF || actor == null || newBFF == null || actor.SimDescription == null || newBFF.SimDescription == null) return false;
            if (!SocialRelCore.BffSwap(isPetBFF, actor.SimDescription.IsPet, newBFF.SimDescription.IsPet)) return false;
            if (!SocialRelCore.Applies(ShortcutOn("petbffactor"), ShortcutOn("petbffactorhh"), IsPlayerSim(actor) || IsPlayerSim(newBFF))) return false;
            sSreBff++;
            return true;
        }

        public class SreBffHook
        {
            public static void BffHook(Sim actor, Sim newBFF, bool isPetBFF)
            {
                bool swap = false;
                try { swap = SreBffSwap(actor, newBFF, isPetBFF); } catch (Exception) { sSreErrors++; swap = false; }
                if (swap) BffOrig(newBFF, actor, isPetBFF);
                else BffOrig(actor, newBFF, isPetBFF);
            }
            public static void BffOrig(Sim actor, Sim newBFF, bool isPetBFF) { } // receives LongTermRelationship.FindAndRemoveBFF's original header
        }

        // ---- 4. stcdecayoffender -----------------------------------------------------------------------------------
        static bool SreDecayKeep(ShortTermContext stc, float decayRate, out SimDescription perceived, out SimDescription other, out CommodityTypes commodity, out float value)
        {
            perceived = null; other = null; commodity = CommodityTypes.Undefined; value = 0f;
            if (!ShortcutOn("stcdecayoffender")) return false;
            commodity = stc.CurrentCommodity;
            if (commodity == CommodityTypes.Undefined) return false;  // EA's Set does nothing for it
            perceived = stc.PerceivedSim;
            if (perceived == null) return false;
            other = stc.PerceivingSim;
            value = SocialRelCore.Decayed(stc.CurrentCommodityValue, decayRate);
            if (!SocialRelCore.KeepOffender(!CommodityData.IsSymmetric(commodity), true, other != null && other != perceived, value)) return false;
            if (!SocialRelCore.Applies(ShortcutOn("stcdecayoffender"), ShortcutOn("stcdecayoffenderhh"), IsPlayerDesc(perceived) || IsPlayerDesc(other))) return false;
            sSreDecay++;
            return true;
        }

        public class SreDecayHook
        {
            public void DecayHook(float decayRate)
            {
                ShortTermContext stc = (ShortTermContext)(object)this;
                SimDescription perceived = null, other = null;
                CommodityTypes commodity = CommodityTypes.Undefined;
                float value = 0f;
                bool keep = false;
                try { keep = SreDecayKeep(stc, decayRate, out perceived, out other, out commodity, out value); } catch (Exception) { sSreErrors++; keep = false; }
                if (keep) stc.Set(perceived, other, commodity, value);  // EA's else branch with the perceived Sim it had
                else DecayOrig(decayRate);
            }
            public void DecayOrig(float decayRate) { } // receives ShortTermContext.DecayCurrentCommodityValue's original header
        }

        // ---- 5. contextswitchfun -----------------------------------------------------------------------------------
        static ulong SreKey(Sim a, Sim b) { return unchecked(a.ObjectId.Value * 1000003UL) ^ b.ObjectId.Value; }

        static void SreFunNote(Sim sim, Sim target)
        {
            if (sim == null || target == null || !ShortcutOn("contextswitchfun")) return;
            Relationship rel = Relationship.Get(sim, target, false);
            if (rel == null || rel.STC == null) return;
            if (sSreSnaps.Count > 4096) sSreSnaps.Clear();  // snapshots of socials that never finished
            SreSnap s = new SreSnap();
            s.Actor = sim.ObjectId.Value; s.Target = target.ObjectId.Value;
            s.Commodity = rel.STC.CurrentCommodity; s.Stc = rel.STC.CurrentSTC; s.Value = rel.STC.CurrentCommodityValue;
            s.Ticks = SimClock.CurrentTicks;
            sSreSnaps[SreKey(sim, target)] = s;
            sSreFunSnaps++;
        }

        static SreSnap SreFunTake(Sim sim, Sim target)
        {
            if (sim == null || target == null || sSreSnaps.Count == 0) return null;
            ulong key = SreKey(sim, target);
            SreSnap s = null;
            if (!sSreSnaps.TryGetValue(key, out s)) return null;
            sSreSnaps.Remove(key);
            if (s.Actor != sim.ObjectId.Value || s.Target != target.ObjectId.Value) return null;
            if (!SocialRelCore.SnapFresh(s.Ticks, SimClock.CurrentTicks, SimClock.ConvertToTicks(1f, TimeUnit.Hours))) return null;
            return s;
        }

        static void SreAddFun(Sim sim, float amount)
        {
            if (sim == null || sim.Motives == null) return;
            sim.Motives.SetValue(CommodityKind.Fun, sim.Motives.GetValue(CommodityKind.Fun) + amount);  // as EA writes it
        }

        static void SreFunApply(Sim sim, Sim target, SocialRule effect, SreSnap s)
        {
            if (effect == null || effect.LHS == null) return;
            if (!SocialRelCore.Applies(ShortcutOn("contextswitchfun"), ShortcutOn("contextswitchfunhh"), IsPlayerSim(sim) || IsPlayerSim(target))) return;
            Relationship rel = Relationship.Get(sim, target, false);
            if (rel == null || rel.STC == null) return;
            ShortTermContext stc = rel.STC;
            CommodityTypes now = stc.CurrentCommodity;
            int f = SocialRelCore.FunFlags(effect.LHS.IsActionIntentionallyPositive(), effect.LHS.IsActionUnintentionallyNegative(), effect.LHS.IsActionIntentionallyNegative(),
                CommodityData.IsPositive(s.Commodity), CommodityData.IsPositive(now), now == s.Commodity || s.Commodity == CommodityTypes.Neutral,
                s.Value, stc.CurrentCommodityValue, stc.CurrentSTC != s.Stc);
            if (f == 0) return;
            if ((f & SocialRelCore.kActorGain) != 0) SreAddFun(sim, Motive.PositiveContextSwitchFunGain);
            if ((f & SocialRelCore.kTargetGain) != 0) SreAddFun(target, Motive.PositiveContextSwitchFunGain);
            if ((f & SocialRelCore.kActorLoss) != 0) SreAddFun(sim, Motive.NegativeContextSwitchFunLoss);
            if ((f & SocialRelCore.kTargetLoss) != 0) SreAddFun(target, Motive.NegativeContextSwitchFunLoss);
            sSreFun++;
        }

        public class SreFunBeforeHook
        {
            public void BeforeHook(Sim sim, Sim targetSim, SocialRule bestEffect)
            {
                BeforeOrig(sim, targetSim, bestEffect);  // creates the relationship, does not move the context
                try { SreFunNote(sim, targetSim); } catch (Exception) { sSreErrors++; }
            }
            public void BeforeOrig(Sim sim, Sim targetSim, SocialRule bestEffect) { } // receives Conversation.UpdateSimBeforeInteraction's original header
        }

        public class SreFunAfterHook
        {
            public static void AfterHook(Sim sim, Sim targetSim, SocialRule bestEffect)
            {
                SreSnap s = null;
                try { s = SreFunTake(sim, targetSim); } catch (Exception) { sSreErrors++; s = null; }
                AfterOrig(sim, targetSim, bestEffect);
                if (s == null) return;
                try { SreFunApply(sim, targetSim, bestEffect, s); } catch (Exception) { sSreErrors++; }
            }
            public static void AfterOrig(Sim sim, Sim targetSim, SocialRule bestEffect) { } // receives Conversation.UpdateSimAfterInteraction's original header
        }

        // ---- 6. petbonushuman --------------------------------------------------------------------------------------
        static bool SrePetBonusStrip(Sim actor, Sim target)
        {
            if (actor == null || target == null || actor.TraitManager == null || !ShortcutOn("petbonushuman")) return false;
            if (!SocialRelCore.StripPetBonus(target.IsHuman, actor.TraitManager.HasAnyElement(TraitNames.AnimalLover, TraitNames.BelovedPet), actor.TraitManager.HasElement(TraitNames.RaisedbyWolves))) return false;
            if (!SocialRelCore.Applies(ShortcutOn("petbonushuman"), ShortcutOn("petbonushumanhh"), IsPlayerSim(actor) || IsPlayerSim(target))) return false;
            sSrePetBonus++;
            return true;
        }

        public class SreAdjHook
        {
            public static void AdjHook(Sim actor, Sim targetSim, string action, out float currentLiking, out LongTermRelationshipTypes currentLTR, out ShortTermContextTypes currentSTC, out float targetSimMood)
            {
                bool strip = false;
                try { strip = SrePetBonusStrip(actor, targetSim); } catch (Exception) { sSreErrors++; strip = false; }
                if (!strip) { AdjOrig(actor, targetSim, action, out currentLiking, out currentLTR, out currentSTC, out targetSimMood); return; }
                float smallLiking = SocialInteractionA.kGenericPetRejectSmallLikingBonus, bigLiking = SocialInteractionA.kGenericPetRejectBigLikingBonus;
                int smallMood = SocialInteractionA.kGenericPetRejectSmallMoodBonus, bigMood = SocialInteractionA.kGenericPetRejectBigMoodBonus;
                SocialInteractionA.kGenericPetRejectSmallLikingBonus = 0f; SocialInteractionA.kGenericPetRejectBigLikingBonus = 0f;
                SocialInteractionA.kGenericPetRejectSmallMoodBonus = 0; SocialInteractionA.kGenericPetRejectBigMoodBonus = 0;
                try { AdjOrig(actor, targetSim, action, out currentLiking, out currentLTR, out currentSTC, out targetSimMood); }
                finally
                {
                    SocialInteractionA.kGenericPetRejectSmallLikingBonus = smallLiking; SocialInteractionA.kGenericPetRejectBigLikingBonus = bigLiking;
                    SocialInteractionA.kGenericPetRejectSmallMoodBonus = smallMood; SocialInteractionA.kGenericPetRejectBigMoodBonus = bigMood;
                }
            }
            public static void AdjOrig(Sim actor, Sim targetSim, string action, out float currentLiking, out LongTermRelationshipTypes currentLTR, out ShortTermContextTypes currentSTC, out float targetSimMood)
            { currentLiking = 0f; currentLTR = LongTermRelationshipTypes.Stranger; currentSTC = ShortTermContextTypes.Ok; targetSimMood = 0f; } // receives Conversation.GetAdjustedRelationshipValues's original header
        }

        // ---- 7. dislikeschildrenvisit ------------------------------------------------------------------------------
        static float SreDislikes(SocialComponent sc, Sim other, Relationship r, float ea)
        {
            if (other == null || other.HasBeenDestroyed || !other.IsHuman || other.SimDescription == null || !other.SimDescription.ChildOrBelow) return ea;
            if (!ShortcutOn("dislikeschildrenvisit")) return ea;
            Sim me = sSreScSim.GetValue(sc) as Sim;
            if (me == null || me.TraitManager == null) return ea;
            if (!SocialRelCore.DislikesHolds(true, true, me.TraitManager.HasElement(TraitNames.DislikesChildren), r != null, r == null ? 0f : r.LTR.Liking, other.Household == me.Household)) return ea;
            float want = SocialRelCore.DislikesResult(me.BuffManager != null && me.BuffManager.HasElement(BuffNames.InnerBeauty),
                me.TraitManager.HasElement(TraitNames.SocialButterfly), SocialComponent.kSocialButterflyGroupAndLowLTRConversationMultiplyer, ea);
            if (want == ea) return ea;
            if (!SocialRelCore.Applies(ShortcutOn("dislikeschildrenvisit"), ShortcutOn("dislikeschildrenvisithh"), IsPlayerSim(me) || IsPlayerSim(other))) return ea;
            sSreDislikes++;
            return want;
        }

        public class SreMultHook
        {
            public float MultHook(Sim other, Relationship r)
            {
                float ea = MultOrig(other, r);
                try { return SreDislikes((SocialComponent)(object)this, other, r, ea); } catch (Exception) { sSreErrors++; return ea; }
            }
            public float MultOrig(Sim other, Relationship r) { return 0f; } // receives SocialComponent.SocializeWithMultiplier's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string SreSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // kissmakeupkeep: whose bodies, the pure rows and the counters (also in ts3native.log).
        public static object KissMakeupKeepCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("kissmakeupkeep");
            string body = "bodies " + BodyWord(sSreMakeupBody) + "/" + BodyWord(sSreReboundBody);
            string counters = "would " + kSreKeepWould + "=" + c[kSreKeepWould] + ", fixed " + kSreKeep + "=" + c[kSreKeep] + ", errors " + kSreKeepErrors + "=" + c[kSreKeepErrors];
            if (what == "result")
            {
                string line = "kissmakeupkeep result (switch " + (on ? "on" : "off") + ", " + body + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "kissmakeupkeep <run|result>";
            LTRData ri = LTRData.Get(LongTermRelationshipTypes.RomanticInterest), sp = LTRData.Get(LongTermRelationshipTypes.Spouse);
            bool rows = SocialRelCore.KissKeep(true, true, true) == 1 && SocialRelCore.KissKeep(false, true, true) == 0 && ri != null && sp != null && !ri.SetsPartner && sp.SetsPartner;
            return "kissmakeupkeep check (switch " + (on ? "on" : "off") + ", " + body + "): rows=" + rows + "; " + counters + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }

        // 'status': hooks in place (9 on a full install) and, per fix, how often it acted this session: losses left
        // unscaled, kiss likings kept, BFF calls swapped, decays that kept the offender, context snapshots / Fun
        // changes, pet bonuses left out for a human target, Dislikes Children zeros kept.
        public static string SocialRelCheck(string op)
        {
            if (op != "status") return "socialrel <status>";
            int hooks = EpSwapCount(typeof(SreLikingHook)) + EpSwapCount(typeof(SreKissHook)) + EpSwapCount(typeof(SreBffHook)) + EpSwapCount(typeof(SreDecayHook))
                + EpSwapCount(typeof(SreFunBeforeHook)) + EpSwapCount(typeof(SreFunAfterHook)) + EpSwapCount(typeof(SreAdjHook)) + EpSwapCount(typeof(SreMultHook));
            string missing = (sSreLtrParent == null ? " LongTermRelationship.mParent" : "") + (sSreNannyMult == null ? " Daycare.kSuperNannyLikingMultipler" : "") + (sSreScSim == null ? " SocialComponent.mSim" : "");
            return "socialrel: status hooks=" + hooks + "/9 ltrgainloss=" + sSreLoss + " kissmakeupliking=" + sSreKiss + " petbffactor=" + sSreBff
                + " stcdecayoffender=" + sSreDecay + " contextswitchfun=" + sSreFun + " fun-snapshots=" + sSreFunSnaps + " petbonushuman=" + sSrePetBonus
                + " dislikeschildrenvisit=" + sSreDislikes + " errors=" + sSreErrors + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + SreSw("ltrgainloss") + SreSw("kissmakeupliking") + SreSw("petbffactor") + SreSw("stcdecayoffender") + SreSw("contextswitchfun")
                + SreSw("petbonushuman") + SreSw("dislikeschildrenvisit");
        }
    }
}
