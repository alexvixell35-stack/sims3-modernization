using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Buff and moodlet fixes (docs/2041). Five EA defects, each behind a base switch (never a household, selected or
    // unknown-scope Sim) and an `...hh` switch that widens it to those Sims. simler90's core has the same code in every
    // place [verified, decompiled]. Rules: BuffFixCore.cs, tools/selftest/bufffix. No counters, nothing saved; the
    // numbers are statics read by BuffFixCheck.
    //
    // 1. fulfilledaxis (on/off): MoodManager keeps 6 axes, but UpdateMoodLerp sums axes 0 to 4, so a buff on the
    //    Fulfilled axis (SharedGreatIdea, WastedGreatIdea, FeelingImportant, SatisfyingAndSlimy, RareDelicacy) shows its
    //    value and never moves the mood. The add hands EA's AddBuff the Happy axis (EA's own axisEffected argument), the
    //    travel re-add and the load fixup move a Fulfilled instance to Happy before EA adds its effect. Lives in
    //    WriterMemos.cs's BuffAddHook (both AddBuff overloads are swapped there) and BfxLoadHook.
    // 2. zeromoodbuffs (on/off): four callers add a buff whose data has no EffectValue with the data default, so the
    //    moodlet is worth 0: Jukebox and portable MP3 player Enjoying Music, the science test subject's Rejuvenated, the
    //    pet bed's Comfy. The add gets EA's own value for that source (BuffEnjoyingMusic.IncreasedMoodScore, DaySpa's
    //    smallest treatment boost, PetHouse.kComfyScore). Also in BuffAddHook.
    // 3. meditatementalcat (on/on): Meditate removes a random negative Mental moodlet every 15 minutes, but no buff
    //    row has a Category, so EA's pick is always null. When EA finds none, our list of mental moodlets is used.
    // 5. singedreact (on/off): BuffSinged.OnAddition makes only service Sims run over and react (Service != null). After
    //    EA's method the other human witnesses react. hh off: household Sims would get routed reactions (A/B first).
    // 6. travelbuffsideeffects (on/on): StoreBuffsForTravel removes every buff, which runs each OnRemoval: Power Nap
    //    maxes six motives, Botinitus queues Become Plant Sim on the leaving Sim. Those two are skipped while the manager
    //    is being stored. Depleted Magic's reset of the witch's magic value stays EA's: the moodlet does not travel, and
    //    it is not proven that the value comes back without it (docs/2041).
    public static partial class Fixes
    {
        static readonly FieldInfo sBfxSpaBoosts = typeof(DaySpa).GetField("kTreatmentMoodBoosts", kStaticAll);
        static readonly FieldInfo sBfxSingedDist = typeof(BuffSinged).GetField("kDistanceForOtherSimsToReact", kStaticAll);

        // Our Mental list (docs/2041 §3): timed negative Stressed-axis moodlets of the mind, none with an OnRemoval of
        // its own (EA ships no Category column, so the list is a choice).
        static readonly BuffNames[] kBfxMental = {
            BuffNames.Scared, BuffNames.FeelingAnxious, BuffNames.Overworked, BuffNames.FrightenedByVR, BuffNames.Spooked,
            BuffNames.LifesNotFair, BuffNames.BloggedOut, BuffNames.BadDate, BuffNames.Defeat, BuffNames.HorrifiedSleep,
            BuffNames.Scolded, BuffNames.ShreddedDignity, BuffNames.NearDeathExperience, BuffNames.Gnightmare,
            BuffNames.MurphyClinophobia, BuffNames.MinorSetback, BuffNames.BadTestTaker, BuffNames.Sims4BadDream,
            BuffNames.FearOfHuman, BuffNames.BrainFry, BuffNames.NeedToBrood };

        static BuffManager sBfxStoring;  // the manager inside StoreBuffsForTravel (sim thread)
        static int sBfxAxisAdd, sBfxAxisLoad, sBfxZero, sBfxMentalN, sBfxSinged, sBfxTravel, sBfxErrors;

        static void ApplyBuffFix()
        {
            if (sBfxSpaBoosts == null) AppliedLog().Add("zeromoodbuffs: not found: DaySpa.kTreatmentMoodBoosts (Rejuvenated part off)");
            if (sBfxSingedDist == null) AppliedLog().Add("singedreact: not found: BuffSinged.kDistanceForOtherSimsToReact");
            Type[] bmbi = new Type[] { typeof(BuffManager), typeof(BuffInstance) };
            Type[] bmbit = new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) };
            Patch(typeof(BuffManager), "OnLoadFixup", Type.EmptyTypes, typeof(BfxLoadHook), "LoadHook", "LoadOrig");
            Patch(typeof(BuffManager), "GetRandomBuffOfGivenCategoryAndPolarity", new Type[] { typeof(BuffCategory), typeof(BuffPolarity) }, typeof(BfxMentalHook), "PickHook", "PickOrig");
            Patch(typeof(BuffSinged), "OnAddition", bmbit, typeof(BfxSingedHook), "AddHook", "AddOrig");
            Patch(typeof(BuffManager), "StoreBuffsForTravel", new Type[] { typeof(SimDescription) }, typeof(BfxStoreHook), "StoreHook", "StoreOrig");
            Patch(typeof(BuffPowerNap), "OnRemoval", bmbi, typeof(BfxNapHook), "RemHook", "RemOrig");
            Patch(typeof(BuffBotinitusMinorous), "OnRemoval", bmbi, typeof(BfxPlantHook), "RemHook", "RemOrig");
        }

        // ---- 1. fulfilledaxis (called from WriterMemos.cs BuffAddHook after the cheap Fulfilled test) -----------------
        static MoodAxis BfxAxis(BuffManager bm, MoodAxis passed, MoodAxis data)
        {
            try
            {
                MoodAxis want = (MoodAxis)BuffFixCore.AddAxis((int)passed, (int)data);
                if (want == passed || !BuffFixCore.Applies(ShortcutOn("fulfilledaxis"), ShortcutOn("fulfilledaxishh"), IsPlayerSim(bm.Actor))) return passed;
                sBfxAxisAdd++;
                return want;
            }
            catch (Exception) { sBfxErrors++; return passed; }
        }

        // the travel re-add (AddBuff(BuffInstance)) and the load fixup: the instance itself goes to Happy before EA adds its effect
        static void BfxAxisInstance(BuffManager bm, BuffInstance bi, bool load)
        {
            try
            {
                if (bi == null || bi.mAxisEffected != MoodAxis.Fulfilled || !BuffFixCore.Applies(ShortcutOn("fulfilledaxis"), ShortcutOn("fulfilledaxishh"), IsPlayerSim(bm.Actor))) return;
                bi.mAxisEffected = MoodAxis.Happy;
                if (load) sBfxAxisLoad++; else sBfxAxisAdd++;
            }
            catch (Exception) { sBfxErrors++; }
        }

        public class BfxLoadHook
        {
            public void LoadHook()
            {
                try
                {
                    BuffManager bm = (BuffManager)(object)this;
                    foreach (BuffInstance bi in bm.List) if (bi != null && bi.mAxisEffected == MoodAxis.Fulfilled) BfxAxisInstance(bm, bi, true);
                }
                catch (Exception) { sBfxErrors++; }
                LoadOrig();
            }
            public void LoadOrig() { } // receives BuffManager.OnLoadFixup's original header
        }

        // ---- 2. zeromoodbuffs (called from BuffAddHook for EnjoyingMusic / Rejuvinated / Comfy with the data default) -----
        static int BfxZeroMood(BuffManager bm, BuffNames guid, Origin origin, int moodValue, int dataValue)
        {
            try
            {
                int ea = 0;
                if (guid == BuffNames.EnjoyingMusic) { if (origin == Origin.FromJukeBox || origin == Origin.FromPortableMP3Player) ea = BuffEnjoyingMusic.IncreasedMoodScore; }
                else if (guid == BuffNames.Rejuvinated) { if (origin == Origin.FromBeingScienceTestSubject) ea = BfxSpaBoost(); }
                else if (guid == BuffNames.Comfy) { if (origin == Origin.FromSleepingInPetBed) ea = PetHouse.kComfyScore; }
                int want = BuffFixCore.ZeroMood(moodValue, dataValue, ea);
                if (want == moodValue || !BuffFixCore.Applies(ShortcutOn("zeromoodbuffs"), ShortcutOn("zeromoodbuffshh"), IsPlayerSim(bm.Actor))) return moodValue;
                sBfxZero++;
                return want;
            }
            catch (Exception) { sBfxErrors++; return moodValue; }
        }

        static int BfxSpaBoost()
        {
            int[] boosts = sBfxSpaBoosts == null ? null : sBfxSpaBoosts.GetValue(null) as int[];
            return boosts != null && boosts.Length > 0 ? boosts[0] : 0;
        }

        // ---- 3. meditatementalcat ----------------------------------------------------------------------------------
        static BuffInstance BfxMental(BuffManager bm)
        {
            if (!BuffFixCore.Applies(ShortcutOn("meditatementalcat"), ShortcutOn("meditatementalcathh"), IsPlayerSim(bm.Actor))) return null;
            List<BuffInstance> list = new List<BuffInstance>();
            foreach (BuffInstance bi in bm.List)
                if (bi != null && BuffFixCore.MentalPick(bi.PermaMoodlet, bi.UIBuffPolarity == BuffPolarity.Negative, Array.IndexOf(kBfxMental, bi.mBuffGuid) >= 0)) list.Add(bi);
            if (list.Count == 0) return null;
            sBfxMentalN++;
            return RandomUtil.GetRandomObjectFromList(list);
        }

        public class BfxMentalHook
        {
            public BuffInstance PickHook(BuffCategory category, BuffPolarity polarity)
            {
                BuffInstance ea = PickOrig(category, polarity);
                if (ea != null || category != BuffCategory.Mental || polarity != BuffPolarity.Negative) return ea;
                try { return BfxMental((BuffManager)(object)this); } catch (Exception) { sBfxErrors++; return null; }
            }
            public BuffInstance PickOrig(BuffCategory category, BuffPolarity polarity) { return null; } // receives BuffManager.GetRandomBuffOfGivenCategoryAndPolarity's original header
        }

        // ---- 5. singedreact ----------------------------------------------------------------------------------------
        static void BfxSingedWitnesses(BuffManager bm)
        {
            Sim actor = bm == null ? null : bm.Actor;
            if (actor == null || sBfxSingedDist == null || !ShortcutOn("singedreact")) return;
            bool hh = ShortcutOn("singedreacthh");
            Sim[] sims = Queries.GetObjects<Sim>(actor.Position, (float)sBfxSingedDist.GetValue(null));
            for (int i = 0; i < sims.Length; i++)
            {
                Sim s = sims[i];
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                if (!BuffFixCore.SingedWitness(s == actor, s.RoomId == actor.RoomId, s.SimDescription.ChildOrAbove, s.IsHuman, s.Service != null)) continue;
                if (!BuffFixCore.Applies(true, hh, IsPlayerSim(s))) continue;
                s.PlayReaction(ReactionTypes.Shocked, actor, ReactionSpeed.CriticalWithRoute);  // EA's call
                sBfxSinged++;
            }
        }

        public class BfxSingedHook
        {
            // IL frozen as released, the same as LsfGhostHook.GhostHook's: with other IL here, a released frame of this hook that
            // is found by checksum alone would resume in GhostHook.
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                AddOrig(bm, bi, travelReaddition);
                try { BfxSingedWitnesses(bm); } catch (Exception) { sBfxErrors++; }
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives BuffSinged.OnAddition's original header
        }

        // ---- 6. travelbuffsideeffects ------------------------------------------------------------------------------
        static bool BfxTravelSkip(BuffManager bm)
        {
            if (bm == null || !ReferenceEquals(bm, sBfxStoring)) return false;
            try
            {
                if (!BuffFixCore.TravelSkip(true, BuffFixCore.Applies(ShortcutOn("travelbuffsideeffects"), ShortcutOn("travelbuffsideeffectshh"), IsPlayerSim(bm.Actor)))) return false;
                sBfxTravel++;
                return true;
            }
            catch (Exception) { sBfxErrors++; return false; }
        }

        public class BfxStoreHook
        {
            public void StoreHook(SimDescription simDesc)
            {
                BuffManager prev = sBfxStoring;
                sBfxStoring = (BuffManager)(object)this;
                try { StoreOrig(simDesc); }
                finally { sBfxStoring = prev; }
            }
            public void StoreOrig(SimDescription simDesc) { } // receives BuffManager.StoreBuffsForTravel's original header
        }

        public class BfxNapHook
        {
            public void RemHook(BuffManager bm, BuffInstance bi) { if (!BfxTravelSkip(bm)) RemOrig(bm, bi); }
            public void RemOrig(BuffManager bm, BuffInstance bi) { } // receives BuffPowerNap.OnRemoval's original header (six motives to max)
        }

        public class BfxPlantHook
        {
            public void RemHook(BuffManager bm, BuffInstance bi) { if (!BfxTravelSkip(bm)) RemOrig(bm, bi); }
            public void RemOrig(BuffManager bm, BuffInstance bi) { } // receives BuffBotinitusMinorous.OnRemoval's original header (Become Plant Sim)
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string BfxSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // 'status': hooks in place (8 on a full install: 2 AddBuff swaps of WriterMemos.cs plus 6 here) and, per fix,
        // how often it acted this session.
        public static string BuffFixCheck(string op)
        {
            if (op != "status") return "bufffix <status>";
            int hooks = EpSwapCount(typeof(BuffAddHook)) + EpSwapCount(typeof(BfxLoadHook)) + EpSwapCount(typeof(BfxMentalHook))
                + EpSwapCount(typeof(BfxSingedHook)) + EpSwapCount(typeof(BfxStoreHook)) + EpSwapCount(typeof(BfxNapHook)) + EpSwapCount(typeof(BfxPlantHook));
            string missing = (sBfxSpaBoosts == null ? " DaySpa.kTreatmentMoodBoosts" : "") + (sBfxSingedDist == null ? " BuffSinged.kDistanceForOtherSimsToReact" : "");
            return "bufffix: status hooks=" + hooks + "/8 fulfilledaxis=" + sBfxAxisAdd + " fulfilled-loaded=" + sBfxAxisLoad + " zeromoodbuffs=" + sBfxZero
                + " meditatementalcat=" + sBfxMentalN
                + " singedreact=" + sBfxSinged + " travelbuffsideeffects=" + sBfxTravel + " errors=" + sBfxErrors + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + BfxSw("fulfilledaxis") + BfxSw("zeromoodbuffs") + BfxSw("meditatementalcat") + BfxSw("singedreact") + BfxSw("travelbuffsideeffects");
        }
    }
}
