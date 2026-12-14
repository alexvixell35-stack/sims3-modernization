using System;
using System.Collections;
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
    // Buff and moodlet fixes (docs/2041). Six EA defects, each behind a base switch (never a household, selected or
    // unknown-scope Sim) and an `...hh` switch that widens it to those Sims. simler90's core has the same code in every
    // place [verified, decompiled]. Rules: BuffFixCore.cs, tools/selftest/bufffix. No counters, nothing saved; the
    // numbers are statics read by BuffFixCheck.
    //
    // 1. fulfilledaxis (on/on): MoodManager keeps 6 axes, but UpdateMoodLerp sums axes 0 to 4, so a buff on the
    //    Fulfilled axis (SharedGreatIdea, WastedGreatIdea, FeelingImportant, SatisfyingAndSlimy, RareDelicacy) shows its
    //    value and never moves the mood. The add hands EA's AddBuff the Happy axis (EA's own axisEffected argument), the
    //    travel re-add and the load fixup move a Fulfilled instance to Happy before EA adds its effect. Lives in
    //    WriterMemos.cs's BuffAddHook (both AddBuff overloads are swapped there) and BfxLoadHook.
    // 2. zeromoodbuffs (on/on): four callers add a buff whose data has no EffectValue with the data default, so the
    //    moodlet is worth 0: Jukebox and portable MP3 player Enjoying Music, the science test subject's Rejuvenated, the
    //    pet bed's Comfy. The add gets EA's own value for that source (BuffEnjoyingMusic.IncreasedMoodScore, DaySpa's
    //    smallest treatment boost, PetHouse.kComfyScore). Also in BuffAddHook.
    // 3. meditatementalcat (off/off): Meditate removes a random negative Mental moodlet every 15 minutes, but no buff
    //    row has a Category, so EA's pick is always null. When EA finds none, our list of mental moodlets is used.
    // 4. cozyfirerestore (on/on): BuffWarmed.OnAddition removes Cozy Fire with the ref counts cleared, so the fireplace's
    //    source is lost; OnRemoval re-adds it with the data default (0). The entry is kept and the removal re-adds with
    //    the list's mood, timeout and origin, as BuffManager.RemoveElement(guid, id) does.
    // 5. singedreact (on/off): BuffSinged.OnAddition makes only service Sims run over and react (Service != null). After
    //    EA's method the other human witnesses react. hh off: household Sims would get routed reactions (A/B first).
    // 6. travelbuffsideeffects (on/on): StoreBuffsForTravel removes every buff, which runs each OnRemoval: Power Nap
    //    maxes six motives, Depleted Magic resets MagicFatigue, Botinitus queues Become Plant Sim on the leaving Sim.
    //    Those three are skipped while the manager is being stored.
    public static partial class Fixes
    {
        static readonly FieldInfo sBfxSpaBoosts = typeof(DaySpa).GetField("kTreatmentMoodBoosts", kStaticAll);
        static readonly FieldInfo sBfxSingedDist = typeof(BuffSinged).GetField("kDistanceForOtherSimsToReact", kStaticAll);
        static readonly Type sBfxListType = typeof(BuffManager).GetNestedType("BuffSourcesList", BindingFlags.NonPublic);
        static readonly PropertyInfo sBfxListMood = sBfxListType == null ? null : sBfxListType.GetProperty("Mood", kInstAll);
        static readonly PropertyInfo sBfxListOrigin = sBfxListType == null ? null : sBfxListType.GetProperty("SourceOrigin", kInstAll);
        static readonly PropertyInfo sBfxListTimeout = sBfxListType == null ? null : sBfxListType.GetProperty("MaxTimeout", kInstAll);
        static readonly PropertyInfo sBfxListOther = sBfxListType == null ? null : sBfxListType.GetProperty("CountOther", kInstAll);
        static readonly MethodInfo sBfxListTimeoutSources = sBfxListType == null ? null : sBfxListType.GetMethod("TimeoutSources", kInstAll);

        // Our Mental list (docs/2041 §3): timed negative Stressed-axis moodlets of the mind, none with an OnRemoval of
        // its own (EA ships no Category column, so the list is a choice).
        static readonly BuffNames[] kBfxMental = {
            BuffNames.Scared, BuffNames.FeelingAnxious, BuffNames.Overworked, BuffNames.FrightenedByVR, BuffNames.Spooked,
            BuffNames.LifesNotFair, BuffNames.BloggedOut, BuffNames.BadDate, BuffNames.Defeat, BuffNames.HorrifiedSleep,
            BuffNames.Scolded, BuffNames.ShreddedDignity, BuffNames.NearDeathExperience, BuffNames.Gnightmare,
            BuffNames.MurphyClinophobia, BuffNames.MinorSetback, BuffNames.BadTestTaker, BuffNames.Sims4BadDream,
            BuffNames.FearOfHuman, BuffNames.BrainFry, BuffNames.NeedToBrood };

        static BuffManager sBfxStoring;  // the manager inside StoreBuffsForTravel (sim thread)
        static int sBfxAxisAdd, sBfxAxisLoad, sBfxZero, sBfxMentalN, sBfxCozyKept, sBfxCozyRestored, sBfxCozyDropped, sBfxSinged, sBfxTravel, sBfxErrors;

        static void ApplyBuffFix()
        {
            if (sBfxSpaBoosts == null) AppliedLog().Add("zeromoodbuffs: not found: DaySpa.kTreatmentMoodBoosts (Rejuvenated part off)");
            if (sBfxSingedDist == null) AppliedLog().Add("singedreact: not found: BuffSinged.kDistanceForOtherSimsToReact");
            if (sBrmCountsF == null || sBfxListMood == null || sBfxListOrigin == null || sBfxListTimeout == null || sBfxListOther == null || sBfxListTimeoutSources == null)
                AppliedLog().Add("cozyfirerestore: not found: BuffManager.mBuffCountList / BuffSourcesList members");
            Type[] bmbi = new Type[] { typeof(BuffManager), typeof(BuffInstance) };
            Type[] bmbit = new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) };
            Patch(typeof(BuffManager), "OnLoadFixup", Type.EmptyTypes, typeof(BfxLoadHook), "LoadHook", "LoadOrig");
            Patch(typeof(BuffManager), "GetRandomBuffOfGivenCategoryAndPolarity", new Type[] { typeof(BuffCategory), typeof(BuffPolarity) }, typeof(BfxMentalHook), "PickHook", "PickOrig");
            Patch(typeof(BuffWarmed), "OnAddition", bmbit, typeof(BfxWarmedHook), "AddHook", "AddOrig");
            Patch(typeof(BuffWarmed), "OnRemoval", bmbi, typeof(BfxWarmedHook), "RemHook", "RemOrig");
            Patch(typeof(BuffSinged), "OnAddition", bmbit, typeof(BfxSingedHook), "AddHook", "AddOrig");
            Patch(typeof(BuffManager), "StoreBuffsForTravel", new Type[] { typeof(SimDescription) }, typeof(BfxStoreHook), "StoreHook", "StoreOrig");
            Patch(typeof(BuffPowerNap), "OnRemoval", bmbi, typeof(BfxNapHook), "RemHook", "RemOrig");
            Patch(typeof(BuffDepletedMagic), "OnRemoval", bmbi, typeof(BfxMagicHook), "RemHook", "RemOrig");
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

        // ---- 4. cozyfirerestore ------------------------------------------------------------------------------------
        static bool BfxCozyReady() { return sBrmCountsF != null && sBfxListMood != null && sBfxListOrigin != null && sBfxListTimeout != null && sBfxListOther != null && sBfxListTimeoutSources != null; }

        // Warmed's removal: true when it was handled here (EA's method then does not run)
        static bool BfxCozyRestore(BuffManager bm)
        {
            if (bm == null || bm.Actor == null || bm.Actor.HasBeenDestroyed || !BfxCozyReady()) return false;
            int active = bm.BuffActiveCount(BuffNames.CozyFire);
            if (active <= 0) return false;  // EA's method does nothing either
            if (!BuffFixCore.Applies(ShortcutOn("cozyfirerestore"), ShortcutOn("cozyfirerestorehh"), IsPlayerSim(bm.Actor))) return false;
            IDictionary counts = sBrmCountsF.GetValue(bm) as IDictionary;
            object list = counts == null ? null : counts[BuffNames.CozyFire];
            if (list == null) return false;
            bool storing = ReferenceEquals(bm, sBfxStoring);
            if (!storing) sBfxListTimeoutSources.Invoke(list, new object[] { 0f });  // EA's RemoveElement(guid, id) does this first
            int mode = BuffFixCore.CozyMode(true, active, storing, storing ? 0 : (int)sBfxListOther.GetValue(list, null));
            if (mode == BuffFixCore.kCozyDrop)
            {
                counts.Remove(BuffNames.CozyFire);  // leaving: no re-add (RemoveAllElements would take it off again), no stale source
                sBfxCozyDropped++;
                return true;
            }
            int mood = (int)sBfxListMood.GetValue(list, null);
            float timeout = (float)sBfxListTimeout.GetValue(list, null);
            Origin origin = (Origin)sBfxListOrigin.GetValue(list, null);
            if (mode == BuffFixCore.kCozyReAdd) bm.AddElementIgnoreDelay(BuffNames.CozyFire, mood, timeout, origin);
            else bm.AddElementPaused(BuffNames.CozyFire, origin, timeout);
            sBfxCozyRestored++;
            return true;
        }

        public class BfxWarmedHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                bool keep = false;
                try { keep = bm != null && BfxCozyReady() && BuffFixCore.Applies(ShortcutOn("cozyfirerestore"), ShortcutOn("cozyfirerestorehh"), IsPlayerSim(bm.Actor)); } catch (Exception) { sBfxErrors++; keep = false; }
                if (!keep) { AddOrig(bm, bi, travelReaddition); return; }
                if (bm.BuffActiveCount(BuffNames.CozyFire) > 0) sBfxCozyKept++;
                bm.RemoveElement((ulong)BuffNames.CozyFire, false);  // EA's body with the fireplace's ref-count entry kept
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives BuffWarmed.OnAddition's original header

            public void RemHook(BuffManager bm, BuffInstance bi)
            {
                bool done = false;
                try { done = BfxCozyRestore(bm); } catch (Exception) { sBfxErrors++; done = false; }
                if (!done) RemOrig(bm, bi);
            }
            public void RemOrig(BuffManager bm, BuffInstance bi) { } // receives BuffWarmed.OnRemoval's original header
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

        public class BfxMagicHook
        {
            public void RemHook(BuffManager bm, BuffInstance bi) { if (!BfxTravelSkip(bm)) RemOrig(bm, bi); }
            public void RemOrig(BuffManager bm, BuffInstance bi) { } // receives BuffDepletedMagic.OnRemoval's original header (MagicFatigue reset)
        }

        public class BfxPlantHook
        {
            public void RemHook(BuffManager bm, BuffInstance bi) { if (!BfxTravelSkip(bm)) RemOrig(bm, bi); }
            public void RemOrig(BuffManager bm, BuffInstance bi) { } // receives BuffBotinitusMinorous.OnRemoval's original header (Become Plant Sim)
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string BfxSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // 'status': hooks in place (11 on a full install: 2 AddBuff swaps of WriterMemos.cs plus 9 here) and, per fix,
        // how often it acted this session.
        public static string BuffFixCheck(string op)
        {
            if (op != "status") return "bufffix <status>";
            int hooks = EpSwapCount(typeof(BuffAddHook)) + EpSwapCount(typeof(BfxLoadHook)) + EpSwapCount(typeof(BfxMentalHook)) + EpSwapCount(typeof(BfxWarmedHook))
                + EpSwapCount(typeof(BfxSingedHook)) + EpSwapCount(typeof(BfxStoreHook)) + EpSwapCount(typeof(BfxNapHook)) + EpSwapCount(typeof(BfxMagicHook)) + EpSwapCount(typeof(BfxPlantHook));
            string missing = (sBfxSpaBoosts == null ? " DaySpa.kTreatmentMoodBoosts" : "") + (sBfxSingedDist == null ? " BuffSinged.kDistanceForOtherSimsToReact" : "")
                + (BfxCozyReady() ? "" : " BuffManager.BuffSourcesList");
            return "bufffix: status hooks=" + hooks + "/11 fulfilledaxis=" + sBfxAxisAdd + " fulfilled-loaded=" + sBfxAxisLoad + " zeromoodbuffs=" + sBfxZero
                + " meditatementalcat=" + sBfxMentalN + " cozyfire-kept=" + sBfxCozyKept + " cozyfirerestore=" + sBfxCozyRestored + " cozyfire-travel=" + sBfxCozyDropped
                + " singedreact=" + sBfxSinged + " travelbuffsideeffects=" + sBfxTravel + " errors=" + sBfxErrors + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + BfxSw("fulfilledaxis") + BfxSw("zeromoodbuffs") + BfxSw("meditatementalcat") + BfxSw("cozyfirerestore") + BfxSw("singedreact") + BfxSw("travelbuffsideeffects");
        }
    }
}
