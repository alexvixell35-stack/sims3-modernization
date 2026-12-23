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
    // place [verified, decompiled]. Rules: BuffFixCore.cs, tools/selftest/bufffix. Nothing saved.
    // Counters (PatchCounters, block 23040-23079, BuffFixCheck status / result): per fix a would (switch off, or the Sim
    // out of scope: the bug case was seen and EA's code ran), fixed and errors slot. fulfilledaxis 23040 would, 23041 fixed
    // (add), 23042 fixed (load), 23043 errors; zeromoodbuffs 23044-23046; meditatementalcat 23047-23049; cozyfirerestore
    // 23050 would, 23051 fixed (source kept at Warmed's add), 23052 fixed (restored), 23053 fixed (dropped for travel),
    // 23054 errors; singedreact 23055 would (per witness), 23056 fixed, 23057 errors; travelbuffsideeffects 23058-23060.
    // The off-path detection is the on path's read-only test: the same pre-filters (Fulfilled axis, the three zero-mood
    // sources, EA's Mental pick empty, Cozy Fire counted, the store of this manager); singedreact scans the witnesses on
    // every Singed add (a rare add, one radius query).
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
    // 4. cozyfirerestore (on/on): BuffWarmed.OnAddition removes Cozy Fire with the ref counts cleared, so the fireplace's
    //    source is lost; OnRemoval re-adds it with the data default (0). The entry is kept and the removal re-adds with
    //    the list's mood, timeout and origin, as BuffManager.RemoveElement(guid, id) does.
    // 5. singedreact (on/off): BuffSinged.OnAddition makes only service Sims run over and react (Service != null). After
    //    EA's method the other human witnesses react. hh off: household Sims would get routed reactions (A/B first).
    // 6. travelbuffsideeffects (on/on): StoreBuffsForTravel removes every buff, which runs each OnRemoval: Power Nap
    //    maxes six motives, Botinitus queues Become Plant Sim on the leaving Sim. Those two are skipped while the manager
    //    is being stored. Depleted Magic's reset of the witch's magic value stays EA's: the moodlet does not travel, and
    //    it is not proven that the value comes back without it (docs/2041).
    public static partial class Fixes
    {
        static int sBfxErrors;  // of v0.3.6, used only by the kept released bodies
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
        const int kBfxAxisWould = 23040, kBfxAxisAdd = 23041, kBfxAxisLoad = 23042, kBfxAxisErr = 23043;
        const int kBfxZeroWould = 23044, kBfxZero = 23045, kBfxZeroErr = 23046;
        const int kBfxMentalWould = 23047, kBfxMentalFixed = 23048, kBfxMentalErr = 23049;
        const int kBfxCozyWould = 23050, kBfxCozyKept = 23051, kBfxCozyRestored = 23052, kBfxCozyDropped = 23053, kBfxCozyErr = 23054;
        const int kBfxSingedWould = 23055, kBfxSinged = 23056, kBfxSingedErr = 23057;
        const int kBfxTravelWould = 23058, kBfxTravel = 23059, kBfxTravelErr = 23060;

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
            Patch(typeof(BuffBotinitusMinorous), "OnRemoval", bmbi, typeof(BfxPlantHook), "RemHook", "RemOrig");
        }

        // ---- 1. fulfilledaxis (called from WriterMemos.cs BuffAddHook after the cheap Fulfilled test) -----------------
        static MoodAxis BfxAxis(BuffManager bm, MoodAxis passed, MoodAxis data)
        {
            try
            {
                MoodAxis want = (MoodAxis)BuffFixCore.AddAxis((int)passed, (int)data);
                if (want == passed) return passed;
                if (!BuffFixCore.Applies(ShortcutOn("fulfilledaxis"), ShortcutOn("fulfilledaxishh"), IsPlayerSim(bm.Actor))) { PatchCounters()[kBfxAxisWould]++; return passed; }
                PatchCounters()[kBfxAxisAdd]++;
                return want;
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBfxAxisErr]++; return passed; }
        }

        // the travel re-add (AddBuff(BuffInstance)) and the load fixup: the instance itself goes to Happy before EA adds its effect
        static void BfxAxisInstance(BuffManager bm, BuffInstance bi, bool load)
        {
            try
            {
                if (bi == null || bi.mAxisEffected != MoodAxis.Fulfilled) return;
                if (!BuffFixCore.Applies(ShortcutOn("fulfilledaxis"), ShortcutOn("fulfilledaxishh"), IsPlayerSim(bm.Actor))) { PatchCounters()[kBfxAxisWould]++; return; }
                bi.mAxisEffected = MoodAxis.Happy;
                PatchCounters()[load ? kBfxAxisLoad : kBfxAxisAdd]++;
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBfxAxisErr]++; }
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
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBfxAxisErr]++; }
                LoadOrig();
            }

            // LoadHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void LoadHook_v036()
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
                if (want == moodValue) return moodValue;
                if (!BuffFixCore.Applies(ShortcutOn("zeromoodbuffs"), ShortcutOn("zeromoodbuffshh"), IsPlayerSim(bm.Actor))) { PatchCounters()[kBfxZeroWould]++; return moodValue; }
                PatchCounters()[kBfxZero]++;
                return want;
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBfxZeroErr]++; return moodValue; }
        }

        static int BfxSpaBoost()
        {
            int[] boosts = sBfxSpaBoosts == null ? null : sBfxSpaBoosts.GetValue(null) as int[];
            return boosts != null && boosts.Length > 0 ? boosts[0] : 0;
        }

        // ---- 3. meditatementalcat ----------------------------------------------------------------------------------
        // EA's pick found none: our list's candidates (read-only); with the switch off they are only counted (would)
        static BuffInstance BfxMental(BuffManager bm)
        {
            List<BuffInstance> list = new List<BuffInstance>();
            foreach (BuffInstance bi in bm.List)
                if (bi != null && BuffFixCore.MentalPick(bi.PermaMoodlet, bi.UIBuffPolarity == BuffPolarity.Negative, Array.IndexOf(kBfxMental, bi.mBuffGuid) >= 0)) list.Add(bi);
            if (list.Count == 0) return null;
            if (!BuffFixCore.Applies(ShortcutOn("meditatementalcat"), ShortcutOn("meditatementalcathh"), IsPlayerSim(bm.Actor))) { PatchCounters()[kBfxMentalWould]++; return null; }
            PatchCounters()[kBfxMentalFixed]++;
            return RandomUtil.GetRandomObjectFromList(list);
        }

        public class BfxMentalHook
        {
            public BuffInstance PickHook(BuffCategory category, BuffPolarity polarity)
            {
                BuffInstance ea = PickOrig(category, polarity);
                if (ea != null || category != BuffCategory.Mental || polarity != BuffPolarity.Negative) return ea;
                try { return BfxMental((BuffManager)(object)this); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBfxMentalErr]++; return null; }
            }

            // PickHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public BuffInstance PickHook_v036(BuffCategory category, BuffPolarity polarity)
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
                PatchCounters()[kBfxCozyDropped]++;
                return true;
            }
            int mood = (int)sBfxListMood.GetValue(list, null);
            float timeout = (float)sBfxListTimeout.GetValue(list, null);
            Origin origin = (Origin)sBfxListOrigin.GetValue(list, null);
            if (mode == BuffFixCore.kCozyReAdd) bm.AddElementIgnoreDelay(BuffNames.CozyFire, mood, timeout, origin);
            else bm.AddElementPaused(BuffNames.CozyFire, origin, timeout);
            PatchCounters()[kBfxCozyRestored]++;
            return true;
        }

        public class BfxWarmedHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                bool keep = false;
                try
                {
                    if (bm != null && BfxCozyReady())
                    {
                        keep = BuffFixCore.Applies(ShortcutOn("cozyfirerestore"), ShortcutOn("cozyfirerestorehh"), IsPlayerSim(bm.Actor));
                        if (!keep && bm.BuffActiveCount(BuffNames.CozyFire) > 0) PatchCounters()[kBfxCozyWould]++;  // EA's clearRefCounts drops the fireplace's source
                    }
                }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBfxCozyErr]++; keep = false; }
                if (!keep) { AddOrig(bm, bi, travelReaddition); return; }
                if (bm.BuffActiveCount(BuffNames.CozyFire) > 0) PatchCounters()[kBfxCozyKept]++;
                bm.RemoveElement((ulong)BuffNames.CozyFire, false);  // EA's body with the fireplace's ref-count entry kept
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives BuffWarmed.OnAddition's original header

            public void RemHook(BuffManager bm, BuffInstance bi)
            {
                bool done = false;
                try { done = BfxCozyRestore(bm); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBfxCozyErr]++; done = false; }
                if (!done) RemOrig(bm, bi);
            }
            public void RemOrig(BuffManager bm, BuffInstance bi) { } // receives BuffWarmed.OnRemoval's original header
        }

        // ---- 5. singedreact ----------------------------------------------------------------------------------------
        static void BfxSingedWitnesses(BuffManager bm)
        {
            Sim actor = bm == null ? null : bm.Actor;
            if (actor == null || sBfxSingedDist == null) return;
            bool on = ShortcutOn("singedreact"), hh = ShortcutOn("singedreacthh");
            int[] c = PatchCounters();
            Sim[] sims = Queries.GetObjects<Sim>(actor.Position, (float)sBfxSingedDist.GetValue(null));
            for (int i = 0; i < sims.Length; i++)
            {
                Sim s = sims[i];
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                if (!BuffFixCore.SingedWitness(s == actor, s.RoomId == actor.RoomId, s.SimDescription.ChildOrAbove, s.IsHuman, s.Service != null)) continue;
                if (!BuffFixCore.Applies(on, hh, IsPlayerSim(s))) { c[kBfxSingedWould]++; continue; }  // EA skipped this witness
                s.PlayReaction(ReactionTypes.Shocked, actor, ReactionSpeed.CriticalWithRoute);  // EA's call
                c[kBfxSinged]++;
            }
        }

        public class BfxSingedHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                AddOrig(bm, bi, travelReaddition);
                try { BfxSingedWitnesses(bm); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBfxSingedErr]++; }
            }

            // AddHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void AddHook_v036(BuffManager bm, BuffInstance bi, bool travelReaddition)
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
                if (!BuffFixCore.TravelSkip(true, BuffFixCore.Applies(ShortcutOn("travelbuffsideeffects"), ShortcutOn("travelbuffsideeffectshh"), IsPlayerSim(bm.Actor)))) { PatchCounters()[kBfxTravelWould]++; return false; }
                PatchCounters()[kBfxTravel]++;
                return true;
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBfxTravelErr]++; return false; }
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

        // one 'result' line per switch: "<sw> result (switch on|off): would <slot>=<n>, fixed <slot>=<n>[, ...], errors <slot>=<n>"
        static string BfxResult(string sw)
        {
            int[] c = PatchCounters();
            string h = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            switch (sw)
            {
                case "fulfilledaxis": return h + "would 23040=" + c[kBfxAxisWould] + ", fixed 23041=" + c[kBfxAxisAdd] + ", fixed loaded 23042=" + c[kBfxAxisLoad] + ", errors 23043=" + c[kBfxAxisErr];
                case "zeromoodbuffs": return h + "would 23044=" + c[kBfxZeroWould] + ", fixed 23045=" + c[kBfxZero] + ", errors 23046=" + c[kBfxZeroErr];
                case "meditatementalcat": return h + "would 23047=" + c[kBfxMentalWould] + ", fixed 23048=" + c[kBfxMentalFixed] + ", errors 23049=" + c[kBfxMentalErr];
                case "cozyfirerestore": return h + "would 23050=" + c[kBfxCozyWould] + ", fixed 23052=" + c[kBfxCozyRestored] + ", fixed kept 23051=" + c[kBfxCozyKept] + ", fixed travel 23053=" + c[kBfxCozyDropped] + ", errors 23054=" + c[kBfxCozyErr];
                case "singedreact": return h + "would 23055=" + c[kBfxSingedWould] + ", fixed 23056=" + c[kBfxSinged] + ", errors 23057=" + c[kBfxSingedErr];
                case "travelbuffsideeffects": return h + "would 23058=" + c[kBfxTravelWould] + ", fixed 23059=" + c[kBfxTravel] + ", errors 23060=" + c[kBfxTravelErr];
            }
            return null;
        }

        static readonly string[] kBfxSwitches = { "fulfilledaxis", "zeromoodbuffs", "meditatementalcat", "cozyfirerestore", "singedreact", "travelbuffsideeffects" };

        // 'status': hooks in place (10 on a full install: 2 AddBuff swaps of WriterMemos.cs plus 8 here) and, per fix,
        // how often it acted this session. 'result' (all six switches) or 'result <switch>': the counter lines, also
        // written to ts3native.log.
        public static string BuffFixCheck(string op)
        {
            int[] c = PatchCounters();
            if (op != null && (op == "result" || op.StartsWith("result ")))
            {
                string one = op.Length > 7 ? op.Substring(7).Trim() : null;
                List<string> lines = new List<string>();
                foreach (string sw in kBfxSwitches)
                {
                    if (one != null && one != sw) continue;
                    string l = BfxResult(sw);
                    DiagLine(l);
                    lines.Add(l);
                }
                return lines.Count == 0 ? "bufffix: result: unknown switch " + one : string.Join("\n", lines.ToArray());
            }
            if (op != "status") return "bufffix <status|result [switch]>";
            int hooks = EpSwapCount(typeof(BuffAddHook)) + EpSwapCount(typeof(BfxLoadHook)) + EpSwapCount(typeof(BfxMentalHook)) + EpSwapCount(typeof(BfxWarmedHook))
                + EpSwapCount(typeof(BfxSingedHook)) + EpSwapCount(typeof(BfxStoreHook)) + EpSwapCount(typeof(BfxNapHook)) + EpSwapCount(typeof(BfxPlantHook));
            string missing = (sBfxSpaBoosts == null ? " DaySpa.kTreatmentMoodBoosts" : "") + (sBfxSingedDist == null ? " BuffSinged.kDistanceForOtherSimsToReact" : "")
                + (BfxCozyReady() ? "" : " BuffManager.BuffSourcesList");
            int errors = c[kBfxAxisErr] + c[kBfxZeroErr] + c[kBfxMentalErr] + c[kBfxCozyErr] + c[kBfxSingedErr] + c[kBfxTravelErr];
            return "bufffix: status hooks=" + hooks + "/10 fulfilledaxis=" + c[kBfxAxisAdd] + " fulfilled-loaded=" + c[kBfxAxisLoad] + " zeromoodbuffs=" + c[kBfxZero]
                + " meditatementalcat=" + c[kBfxMentalFixed] + " cozyfire-kept=" + c[kBfxCozyKept] + " cozyfirerestore=" + c[kBfxCozyRestored] + " cozyfire-travel=" + c[kBfxCozyDropped]
                + " singedreact=" + c[kBfxSinged] + " travelbuffsideeffects=" + c[kBfxTravel] + " errors=" + errors + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + BfxSw("fulfilledaxis") + BfxSw("zeromoodbuffs") + BfxSw("meditatementalcat") + BfxSw("cozyfirerestore") + BfxSw("singedreact") + BfxSw("travelbuffsideeffects");
        }
    }
}
