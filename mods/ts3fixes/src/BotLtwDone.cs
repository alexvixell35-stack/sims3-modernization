using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // botltwdone / botltwdonehh (tuning kBotLtwDone / kBotLtwDoneHousehold, both default off; docs/2146).
    // EA bug [verified, ilspycmd ActiveDreamNode.OnCompletion + BuffManager.AddBuff, game data GameplayData.package
    // "Buffs"]: on the first lifetime-wish completion OnCompletion sets HasCompletedLifetimeWish, adds the Fulfilled
    // moodlet without checking the result, then calls SetVeryFulfilledText on GetElement(Fulfilled). AddBuff refuses any
    // buff to a Plumbot (IsEP11Bot) that has none of the buff's NeededTraitForRobot traits, and the shipped Fulfilled row
    // has none, so a Plumbot's first lifetime wish always throws there: no lifetime points, no popup, no notice, the wish
    // stays in its slot (never completed, never cancellable: HasCompletedLifetimeWish is already set), no
    // kPromisedDreamCompleted, and the rest of that wish update is skipped. EA meant bots to get here (the bot notice
    // branch right below, and the Sentience Chip lifetime-wish picker).
    // Fix (switch on): before EA's body, for that case only, the lifetime wish is marked completed, so EA's own body takes
    // its regular-wish branch (the Fulfilled add fails quietly there) and runs the rest unchanged: slot, UI, points
    // (Wish Master included), popup, event. After it, EA's lifetime-wish notice is shown under EA's own bot rule (chip 11).
    // Left out: the very-fulfilled moodlet (refused by EA's data) and the lifetime sting (the regular one plays).
    // Any other case, or any surprise, runs EA's body unchanged. Swapped only when a switch is on at load (ApplyTuned).
    // Counters 10800-10803 (block 10800-10849): [10800] completed (go), [10801] exempt (household, hh off), [10802] would
    // (switches off), [10803] errors.
    public static partial class Fixes
    {
        const int kBldGo = 10800, kBldExempt = 10801, kBldWould = 10802, kBldErrors = 10803;
        const ulong kBldNoticeChip = 11uL;   // EA's OnCompletion: bots show the lifetime-wish notice with trait chip 11
        static bool sBldPatched;

        static void ApplyBotLtwDone()
        {
            if (!Instantiator.kBotLtwDone && !Instantiator.kBotLtwDoneHousehold) return;
            Patch(typeof(ActiveDreamNode), "OnCompletion", Type.EmptyTypes, typeof(BldHook), "DoneHook", "DoneOrig");
            sBldPatched = true;
        }

        public static string BotLtwDoneCheck(string what)
        {
            int[] c = PatchCounters();
            return "botltwdone " + what + ": patched=" + (sBldPatched ? 1 : 0) + " hooks=" + EpSwapCount(typeof(BldHook)) + "/1"
                + " switch=" + (ShortcutOn("botltwdone") ? 1 : 0) + " hh=" + (ShortcutOn("botltwdonehh") ? 1 : 0)
                + " done=" + c[kBldGo] + " exempt=" + c[kBldExempt] + " would=" + c[kBldWould] + " errors=" + c[kBldErrors];
        }

        // EA's AddBuff robot rule for the Fulfilled moodlet: a bot needs one of the buff's NeededTraitList traits.
        static bool BldRefused(Sim sim)
        {
            if (!sim.IsEP11Bot) return false;
            BuffInstance bi;
            if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.Fulfilled, out bi) || bi == null || bi.mBuff == null) return false;
            List<TraitNames> need = bi.mBuff.NeededTraitList;
            if (need != null) foreach (TraitNames t in need) if (sim.TraitManager != null && sim.TraitManager.HasElement(t)) return false;
            return true;
        }

        // Returns true when the lifetime wish was marked completed ahead of EA's body (notice owed afterwards).
        static bool BldPrepare(ActiveDreamNode n)
        {
            Sim sim = n.Owner;
            if (sim == null || sim.SimDescription == null || sim.BuffManager == null) return false;
            bool firstLtw = n.IsPromised && n.IsMajorWish && !sim.SimDescription.HasCompletedLifetimeWish;
            bool refused = firstLtw && BldRefused(sim);
            int d = BotLtwDoneCore.Decide(ShortcutOn("botltwdone"), ShortcutOn("botltwdonehh"), IsPlayerSim(sim), firstLtw, refused);
            int[] c = PatchCounters();
            if (d == BotLtwDoneCore.kExempt) c[kBldExempt]++;
            else if (d == BotLtwDoneCore.kWould) c[kBldWould]++;
            if (d != BotLtwDoneCore.kGo) return false;
            sim.SimDescription.HasCompletedLifetimeWish = true;
            c[kBldGo]++;
            return true;
        }

        static void BldNotice(Sim sim)
        {
            if (sim.SimDescription.TraitChipManager == null || !sim.SimDescription.TraitChipManager.HasElement(kBldNoticeChip)) return;
            sim.ShowTNSIfSelectable(Localization.LocalizeString(sim.IsFemale, "Gameplay/DreamsAndPromises/DreamsAndPromisesManager:LifetimeWishSuccessTNS", sim),
                StyledNotification.NotificationStyle.kGameMessagePositive, ObjectGuid.InvalidObjectGuid, sim.ObjectId);
        }

        public class BldHook
        {
            public void DoneHook()
            {
                ActiveDreamNode n = (ActiveDreamNode)(object)this;
                bool notice = false;
                try { notice = BldPrepare(n); }
                catch (Exception) { PatchCounters()[kBldErrors]++; }
                DoneOrig();
                if (!notice) return;
                try { BldNotice(n.Owner); }
                catch (Exception) { PatchCounters()[kBldErrors]++; }
            }
            public void DoneOrig() { }  // receives ActiveDreamNode.OnCompletion's original body
        }
    }
}
