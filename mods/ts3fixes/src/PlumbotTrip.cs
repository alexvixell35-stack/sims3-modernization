using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // What a Plumbot of the family loses on a trip (docs/12660). All ON by default (EA bugs). No tuning change, nothing new in a save.
    // The travel copy of a Sim is written out and read in, then merged into the Sim at home (SimDescription.MergeTravelInformation). The way out carries the
    // number of chip slots and the maker; the merge drops both.
    //   botchipslots: TraitChipManager.MergeTravelData never takes over the number of slots. Its AddTraitChip tests slot <= number with slots counted from 0,
    //     and the answer is not read: a chip in the first new slot stays, in a slot that counts as locked, and chips in the slots after it are gone. Here the number is raised, by EA's own upgrade, before EA merges.
    //   botmaker: the merge builds the robot data new through CASRobotData.Clone, which leaves out CreatorSim and CustomOutfitName. Clone also makes the double of
    //     the clone potion, which nobody built, so the two are put in after the merge and not in Clone.
    //   botwishtrip: only the kind of occult is carried, not the OccultRobot itself, so on the first arrival in a world EA adds it once more (OccultManager.RestoreOccults,
    //     some moments after the wishes were read in; a repeat visit reuses the old description, which still has its OccultRobot). Adding it ends the lifetime wish, which is right for a Sim who becomes a Plumbot, but not for a sentient one who is one
    //     already. Here the wish is set aside while EA restores, so its progress stays too.
    public static partial class Fixes
    {
        const int kBtrSlots = 121420, kBtrMaker = 121430, kBtrWish = 121440;  // each: would (off) / done (on) / errors
        static readonly FieldInfo sBtrPromises = typeof(DreamsAndPromisesManager).GetField("mPromiseNodes", kInstAll);

        static void ApplyPlumbotTrip()
        {
            Patch(typeof(TraitChipManager), "MergeTravelData", new Type[] { typeof(TraitChipManager) }, typeof(BtrChipHook), "MergeHook", "MergeOrig");
            Patch(typeof(SimDescription), "MergeTravelInformation", new Type[] { typeof(SimDescription) }, typeof(BtrMakerHook), "MergeHook", "MergeOrig");
            if (sBtrPromises == null) AppliedLog().Add("botwishtrip: not found: DreamsAndPromisesManager.mPromiseNodes");
            else Patch(typeof(OccultRobot), "OnAddition", new Type[] { typeof(SimDescription), typeof(bool), typeof(bool), typeof(bool) }, typeof(BtrWishHook), "AddHook", "AddOrig");
        }

        // ---- botchipslots ------------------------------------------------------------------------------------------------
        static void BtrRaise(TraitChipManager home, TraitChipManager trip)
        {
            int[] c = PatchCounters();
            try
            {
                if (trip == null || trip.NumTraitSlots <= home.NumTraitSlots) return;
                if (!ShortcutOn("botchipslots")) { c[kBtrSlots]++; return; }
                home.UpgradeNumTraitChips(trip.NumTraitSlots);
                c[home.NumTraitSlots == trip.NumTraitSlots ? kBtrSlots + 1 : kBtrSlots + 2]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBtrSlots + 2]++; }
        }

        public class BtrChipHook
        {
            public void MergeHook(TraitChipManager traitChipManager)
            {
                BtrRaise((TraitChipManager)(object)this, traitChipManager);
                MergeOrig(traitChipManager);
            }
            public void MergeOrig(TraitChipManager traitChipManager) { } // receives TraitChipManager.MergeTravelData
        }

        // ---- botmaker ----------------------------------------------------------------------------------------------------
        // before: the robot data of this Sim before the merge, which EA replaces. trip: the copy that comes in; its own data wins.
        static void BtrMaker(SimDescription d, CASRobotData before, CASRobotData trip)
        {
            int[] c = PatchCounters();
            try
            {
                CASRobotData now = d.SupernaturalData as CASRobotData;
                if (now == null || trip == null || object.ReferenceEquals(now, before)) return;
                ulong maker = trip.CreatorSim != 0 || before == null ? trip.CreatorSim : before.CreatorSim;
                string outfit = !string.IsNullOrEmpty(trip.CustomOutfitName) || before == null ? trip.CustomOutfitName : before.CustomOutfitName;
                bool lostMaker = maker != 0 && now.CreatorSim == 0, lostOutfit = !string.IsNullOrEmpty(outfit) && string.IsNullOrEmpty(now.CustomOutfitName);
                if (!lostMaker && !lostOutfit) return;
                if (!ShortcutOn("botmaker")) { c[kBtrMaker]++; return; }
                if (lostMaker) now.CreatorSim = maker;
                if (lostOutfit) now.CustomOutfitName = outfit;
                c[kBtrMaker + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBtrMaker + 2]++; }
        }

        public class BtrMakerHook
        {
            public void MergeHook(SimDescription importedDescription)
            {
                SimDescription d = (SimDescription)(object)this;
                CASRobotData before = d.SupernaturalData as CASRobotData, trip = importedDescription == null ? null : importedDescription.SupernaturalData as CASRobotData;
                MergeOrig(importedDescription);
                BtrMaker(d, before, trip);
            }
            public void MergeOrig(SimDescription importedDescription) { } // receives SimDescription.MergeTravelInformation(SimDescription)
        }

        // ---- botwishtrip -------------------------------------------------------------------------------------------------
        // The lifetime wish of a sentient Plumbot, taken out of its place so that EA finds none to end; null when there is nothing to keep.
        static ActiveDreamNode BtrTake(SimDescription d, bool restore, out ActiveDreamNode[] nodes)
        {
            nodes = null;
            int[] c = PatchCounters();
            try
            {
                if (!restore || d == null || d.TraitChipManager == null || !d.TraitChipManager.HasElement((ulong)TraitChipName.Sentience)) return null;
                Sim s = d.CreatedSim;
                if (s == null || s.DreamsAndPromisesManager == null) return null;
                ActiveDreamNode[] all = (ActiveDreamNode[])sBtrPromises.GetValue(s.DreamsAndPromisesManager);
                if (all == null || all[0] == null) return null;
                if (!ShortcutOn("botwishtrip")) { c[kBtrWish]++; return null; }
                ActiveDreamNode wish = all[0];
                nodes = all;
                all[0] = null;
                return wish;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBtrWish + 2]++; return null; }
        }

        public class BtrWishHook
        {
            public void AddHook(SimDescription simDes, bool overrideDefaultOutfit, bool isReward, bool fromRestore)
            {
                ActiveDreamNode[] nodes;
                ActiveDreamNode wish = BtrTake(simDes, fromRestore, out nodes);
                try { AddOrig(simDes, overrideDefaultOutfit, isReward, fromRestore); }
                finally
                {
                    if (wish != null)
                    {
                        if (nodes[0] == null) nodes[0] = wish;
                        PatchCounters()[object.ReferenceEquals(nodes[0], wish) ? kBtrWish + 1 : kBtrWish + 2]++;
                    }
                }
            }
            public void AddOrig(SimDescription simDes, bool overrideDefaultOutfit, bool isReward, bool fromRestore) { } // receives OccultRobot.OnAddition
        }
    }
}
