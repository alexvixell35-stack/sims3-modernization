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
    // decompiled]. Rules: SocialRelCore.cs, tools/selftest/socialrel. Nothing saved.
    //
    // Counters (block 22440-22479, PatchCounters): per fix would / fixed / errors. "would" = the bug case was seen and EA's
    // code ran because the switch (or the hh switch for a household Sim) is off; the detection is read-only and runs the
    // same way on and off (the hooks install at load whatever the switches say, so a runtime flip reaches them).
    //   ltrgainloss 22440-22442, kissmakeupliking 22443-22445, petbffactor 22446-22448, stcdecayoffender 22449-22451,
    //   contextswitchfun 22452-22454 (+ 22455 context snapshots taken), petbonushuman 22456-22458,
    //   dislikeschildrenvisit 22459-22461; 22462-22479 spare. SocialRelCheck("result <switch>") logs one line per fix.
    //
    // 1. ltrgainloss: LongTermRelationship.UpdateLiking multiplies every change by the Nurturing gain multiplier, the
    //    Super Nanny multiplier and the Store room-set bonus, losses and the midnight decay included (Shy and Diva
    //    have separate loss multipliers). A hook before EA's method divides a negative change by those factors first.
    // 2. kissmakeupliking: SocialCallback.OnKissMakeup / OnReboundKiss call ForceChangeState(RomanticInterest), which
    //    rolls the liking anew inside the state's CAS default range. After EA's callback the liking the pair had is
    //    put back (held inside that range) through EA's SetLiking. The bits ForceChangeState cuts stay cut.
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
        static int sSreErrors;  // of v0.3.6, used only by the kept released bodies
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
        const int kSreLoss = 22440, kSreKiss = 22443, kSreBff = 22446, kSreDecay = 22449, kSreFun = 22452, kSreFunSnaps = 22455, kSrePet = 22456, kSreDislikes = 22459;
        // Offsets inside a fix's three slots.
        const int kSreWould = 0, kSreFixed = 1, kSreErr = 2;
        static readonly string[] sSreNames = { "ltrgainloss", "kissmakeupliking", "petbffactor", "stcdecayoffender", "contextswitchfun", "petbonushuman", "dislikeschildrenvisit" };
        static readonly int[] sSreBases = { kSreLoss, kSreKiss, kSreBff, kSreDecay, kSreFun, kSrePet, kSreDislikes };

        // The fix acted (on) or would have (the bug case seen, switch or hh switch off: EA's code runs).
        static bool SreCount(int baseSlot, bool applies)
        {
            PatchCounters()[baseSlot + (applies ? kSreFixed : kSreWould)]++;
            return applies;
        }
        static void SreError(int baseSlot) { PatchCounters()[baseSlot + kSreErr]++; }

        static void ApplySocialRel()
        {
            if (sSreLtrParent == null) AppliedLog().Add("ltrgainloss: not found: LongTermRelationship.mParent");
            if (sSreNannyMult == null) AppliedLog().Add("ltrgainloss: not found: Daycare.kSuperNannyLikingMultipler (Super Nanny part off)");
            if (sSreScSim == null) AppliedLog().Add("dislikeschildrenvisit: not found: SocialComponent.mSim");
            Type[] cb = new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) };
            if (sSreLtrParent != null) Patch(typeof(LongTermRelationship), "UpdateLiking", new Type[] { typeof(float) }, typeof(SreLikingHook), "LikingHook", "LikingOrig");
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
            if (!(change < 0f)) return change;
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
            return SreCount(kSreLoss, SocialRelCore.Applies(ShortcutOn("ltrgainloss"), ShortcutOn("ltrgainlosshh"), IsPlayerDesc(a) || IsPlayerDesc(b))) ? input : change;
        }

        public class SreLikingHook
        {
            public void LikingHook(float change)
            {
                float c = change;
                try { c = SreLossInput((LongTermRelationship)(object)this, change); } catch (Exception) { SreError(kSreLoss); c = change; }
                LikingOrig(c);
            }

            // LikingHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void LikingHook_v036(float change)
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
            if (actor == null || target == null) return false;
            Relationship rel = Relationship.Get(actor, target, false);
            if (rel == null || rel.LTR == null) return false;  // a new relationship has no liking to keep: EA's roll
            const LongTermRelationship.InteractionBits partners = LongTermRelationship.InteractionBits.Propose | LongTermRelationship.InteractionBits.Marry | LongTermRelationship.InteractionBits.MakeCommitment;
            if ((rel.LTR.LTRInteractionBits & partners) != 0) return false;  // EA forces nothing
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
            if (!SreCount(kSreKiss, SocialRelCore.Applies(ShortcutOn("kissmakeupliking"), ShortcutOn("kissmakeuplikinghh"), IsPlayerSim(actor) || IsPlayerSim(target)))) return;
            rel.LTR.SetLiking(want);  // EA's setter: clamp + UpdateLTR
        }

        public class SreKissHook
        {
            public static void MakeupHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                float before = 0f;
                bool keep = false;
                try { keep = SreKissBefore(actor, target, out before); } catch (Exception) { SreError(kSreKiss); keep = false; }
                MakeupOrig(actor, target, interaction, topic, i);
                if (!keep) return;
                try { SreKissAfter(actor, target, before); } catch (Exception) { SreError(kSreKiss); }
            }

            // MakeupHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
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
                float before = 0f;
                bool keep = false;
                try { keep = SreKissBefore(actor, target, out before); } catch (Exception) { SreError(kSreKiss); keep = false; }
                ReboundOrig(actor, target, interaction, topic, i);
                if (!keep) return;
                try { SreKissAfter(actor, target, before); } catch (Exception) { SreError(kSreKiss); }
            }

            // ReboundHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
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
            return SreCount(kSreBff, SocialRelCore.Applies(ShortcutOn("petbffactor"), ShortcutOn("petbffactorhh"), IsPlayerSim(actor) || IsPlayerSim(newBFF)));
        }

        public class SreBffHook
        {
            public static void BffHook(Sim actor, Sim newBFF, bool isPetBFF)
            {
                bool swap = false;
                try { swap = SreBffSwap(actor, newBFF, isPetBFF); } catch (Exception) { SreError(kSreBff); swap = false; }
                if (swap) BffOrig(newBFF, actor, isPetBFF);
                else BffOrig(actor, newBFF, isPetBFF);
            }

            // BffHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static void BffHook_v036(Sim actor, Sim newBFF, bool isPetBFF)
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
            commodity = stc.CurrentCommodity;
            if (commodity == CommodityTypes.Undefined) return false;  // EA's Set does nothing for it
            perceived = stc.PerceivedSim;
            if (perceived == null) return false;
            other = stc.PerceivingSim;
            value = SocialRelCore.Decayed(stc.CurrentCommodityValue, decayRate);
            if (!SocialRelCore.KeepOffender(!CommodityData.IsSymmetric(commodity), true, other != null && other != perceived, value)) return false;
            return SreCount(kSreDecay, SocialRelCore.Applies(ShortcutOn("stcdecayoffender"), ShortcutOn("stcdecayoffenderhh"), IsPlayerDesc(perceived) || IsPlayerDesc(other)));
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
                try { keep = SreDecayKeep(stc, decayRate, out perceived, out other, out commodity, out value); } catch (Exception) { SreError(kSreDecay); keep = false; }
                if (keep) stc.Set(perceived, other, commodity, value);  // EA's else branch with the perceived Sim it had
                else DecayOrig(decayRate);
            }

            // DecayHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void DecayHook_v036(float decayRate)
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
            if (sim == null || target == null) return;  // taken with the switch off too (read-only), so the off arm can count "would"
            Relationship rel = Relationship.Get(sim, target, false);
            if (rel == null || rel.STC == null) return;
            if (sSreSnaps.Count > 4096) sSreSnaps.Clear();  // snapshots of socials that never finished
            SreSnap s = new SreSnap();
            s.Actor = sim.ObjectId.Value; s.Target = target.ObjectId.Value;
            s.Commodity = rel.STC.CurrentCommodity; s.Stc = rel.STC.CurrentSTC; s.Value = rel.STC.CurrentCommodityValue;
            s.Ticks = SimClock.CurrentTicks;
            sSreSnaps[SreKey(sim, target)] = s;
            PatchCounters()[kSreFunSnaps]++;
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
            Relationship rel = Relationship.Get(sim, target, false);
            if (rel == null || rel.STC == null) return;
            ShortTermContext stc = rel.STC;
            CommodityTypes now = stc.CurrentCommodity;
            int f = SocialRelCore.FunFlags(effect.LHS.IsActionIntentionallyPositive(), effect.LHS.IsActionUnintentionallyNegative(), effect.LHS.IsActionIntentionallyNegative(),
                CommodityData.IsPositive(s.Commodity), CommodityData.IsPositive(now), now == s.Commodity || s.Commodity == CommodityTypes.Neutral,
                s.Value, stc.CurrentCommodityValue, stc.CurrentSTC != s.Stc);
            if (f == 0) return;
            if (!SreCount(kSreFun, SocialRelCore.Applies(ShortcutOn("contextswitchfun"), ShortcutOn("contextswitchfunhh"), IsPlayerSim(sim) || IsPlayerSim(target)))) return;
            if ((f & SocialRelCore.kActorGain) != 0) SreAddFun(sim, Motive.PositiveContextSwitchFunGain);
            if ((f & SocialRelCore.kTargetGain) != 0) SreAddFun(target, Motive.PositiveContextSwitchFunGain);
            if ((f & SocialRelCore.kActorLoss) != 0) SreAddFun(sim, Motive.NegativeContextSwitchFunLoss);
            if ((f & SocialRelCore.kTargetLoss) != 0) SreAddFun(target, Motive.NegativeContextSwitchFunLoss);
        }

        public class SreFunBeforeHook
        {
            public void BeforeHook(Sim sim, Sim targetSim, SocialRule bestEffect)
            {
                BeforeOrig(sim, targetSim, bestEffect);  // creates the relationship, does not move the context
                try { SreFunNote(sim, targetSim); } catch (Exception) { SreError(kSreFun); }
            }

            // BeforeHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void BeforeHook_v036(Sim sim, Sim targetSim, SocialRule bestEffect)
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
                try { s = SreFunTake(sim, targetSim); } catch (Exception) { SreError(kSreFun); s = null; }
                AfterOrig(sim, targetSim, bestEffect);
                if (s == null) return;
                try { SreFunApply(sim, targetSim, bestEffect, s); } catch (Exception) { SreError(kSreFun); }
            }

            // AfterHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static void AfterHook_v036(Sim sim, Sim targetSim, SocialRule bestEffect)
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
            if (actor == null || target == null || actor.TraitManager == null) return false;
            if (!SocialRelCore.StripPetBonus(target.IsHuman, actor.TraitManager.HasAnyElement(TraitNames.AnimalLover, TraitNames.BelovedPet), actor.TraitManager.HasElement(TraitNames.RaisedbyWolves))) return false;
            return SreCount(kSrePet, SocialRelCore.Applies(ShortcutOn("petbonushuman"), ShortcutOn("petbonushumanhh"), IsPlayerSim(actor) || IsPlayerSim(target)));
        }

        public class SreAdjHook
        {
            public static void AdjHook(Sim actor, Sim targetSim, string action, out float currentLiking, out LongTermRelationshipTypes currentLTR, out ShortTermContextTypes currentSTC, out float targetSimMood)
            {
                bool strip = false;
                try { strip = SrePetBonusStrip(actor, targetSim); } catch (Exception) { SreError(kSrePet); strip = false; }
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

            // AdjHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static void AdjHook_v036(Sim actor, Sim targetSim, string action, out float currentLiking, out LongTermRelationshipTypes currentLTR, out ShortTermContextTypes currentSTC, out float targetSimMood)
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
            Sim me = sSreScSim.GetValue(sc) as Sim;
            if (me == null || me.TraitManager == null) return ea;
            if (!SocialRelCore.DislikesHolds(true, true, me.TraitManager.HasElement(TraitNames.DislikesChildren), r != null, r == null ? 0f : r.LTR.Liking, other.Household == me.Household)) return ea;
            float want = SocialRelCore.DislikesResult(me.BuffManager != null && me.BuffManager.HasElement(BuffNames.InnerBeauty),
                me.TraitManager.HasElement(TraitNames.SocialButterfly), SocialComponent.kSocialButterflyGroupAndLowLTRConversationMultiplyer, ea);
            if (want == ea) return ea;
            return SreCount(kSreDislikes, SocialRelCore.Applies(ShortcutOn("dislikeschildrenvisit"), ShortcutOn("dislikeschildrenvisithh"), IsPlayerSim(me) || IsPlayerSim(other))) ? want : ea;
        }

        public class SreMultHook
        {
            public float MultHook(Sim other, Relationship r)
            {
                float ea = MultOrig(other, r);
                try { return SreDislikes((SocialComponent)(object)this, other, r, ea); } catch (Exception) { SreError(kSreDislikes); return ea; }
            }

            // MultHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public float MultHook_v036(Sim other, Relationship r)
            {
                float ea = MultOrig(other, r);
                try { return SreDislikes((SocialComponent)(object)this, other, r, ea); } catch (Exception) { sSreErrors++; return ea; }
            }
            public float MultOrig(Sim other, Relationship r) { return 0f; } // receives SocialComponent.SocializeWithMultiplier's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string SreSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // 'status': hooks in place (9 on a full install) and, per fix, how often it acted this session: losses left
        // unscaled, kiss likings kept, BFF calls swapped, decays that kept the offender, context snapshots / Fun
        // changes, pet bonuses left out for a human target, Dislikes Children zeros kept.
        // 'result <switch>' (or 'result' for all seven): one line per fix, also written to ts3native.log for the queue:
        //   "<switch> result (switch on|off): would <slot>=<n>, fixed <slot>=<n>, errors <slot>=<n>"
        public static string SocialRelCheck(string op)
        {
            int[] c = PatchCounters();
            if (op != null && (op == "result" || op.StartsWith("result ")))
            {
                string want = op.Length > 7 ? op.Substring(7).Trim() : "";
                List<string> lines = new List<string>();
                for (int k = 0; k < sSreNames.Length; k++)
                {
                    if (want.Length > 0 && want != sSreNames[k]) continue;
                    int b = sSreBases[k];
                    string line = sSreNames[k] + " result (switch " + (ShortcutOn(sSreNames[k]) ? "on" : "off") + "): would " + (b + kSreWould) + "=" + c[b + kSreWould]
                        + ", fixed " + (b + kSreFixed) + "=" + c[b + kSreFixed] + ", errors " + (b + kSreErr) + "=" + c[b + kSreErr]
                        + (b == kSreFun ? ", snapshots " + kSreFunSnaps + "=" + c[kSreFunSnaps] : "");
                    DiagLine(line);
                    lines.Add(line);
                }
                if (lines.Count == 0) return "socialrel: result <" + string.Join("|", sSreNames) + ">";
                return string.Join("\n", lines.ToArray());
            }
            if (op != "status") return "socialrel <status|result [switch]>";
            int hooks = EpSwapCount(typeof(SreLikingHook)) + EpSwapCount(typeof(SreKissHook)) + EpSwapCount(typeof(SreBffHook)) + EpSwapCount(typeof(SreDecayHook))
                + EpSwapCount(typeof(SreFunBeforeHook)) + EpSwapCount(typeof(SreFunAfterHook)) + EpSwapCount(typeof(SreAdjHook)) + EpSwapCount(typeof(SreMultHook));
            string missing = (sSreLtrParent == null ? " LongTermRelationship.mParent" : "") + (sSreNannyMult == null ? " Daycare.kSuperNannyLikingMultipler" : "") + (sSreScSim == null ? " SocialComponent.mSim" : "");
            int errors = 0;
            foreach (int b in sSreBases) errors += c[b + kSreErr];
            return "socialrel: status hooks=" + hooks + "/9 ltrgainloss=" + c[kSreLoss + kSreFixed] + " kissmakeupliking=" + c[kSreKiss + kSreFixed] + " petbffactor=" + c[kSreBff + kSreFixed]
                + " stcdecayoffender=" + c[kSreDecay + kSreFixed] + " contextswitchfun=" + c[kSreFun + kSreFixed] + " fun-snapshots=" + c[kSreFunSnaps] + " petbonushuman=" + c[kSrePet + kSreFixed]
                + " dislikeschildrenvisit=" + c[kSreDislikes + kSreFixed] + " errors=" + errors + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + SreSw("ltrgainloss") + SreSw("kissmakeupliking") + SreSw("petbffactor") + SreSw("stcdecayoffender") + SreSw("contextswitchfun")
                + SreSw("petbonushuman") + SreSw("dislikeschildrenvisit");
        }
    }
}
