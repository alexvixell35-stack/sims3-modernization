using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two slips in EA's code (docs/12604), each with its own switch, both on. [verified, decompiled]
    //   roastfish: a fish roasted at the fire pit is taken out of the inventory into the world, only its filet is on the skewer. The skewer and the filet go after the meal, the fish stays in the world for ever.
    //   trashtrauma: the moodlet "Traumatized by Trash" makes a Sim neat for its time and takes Neat away at the end, also from a Sim who was neat before.
    // Counters: roastfish [120900] would / [120901] put right / [120902] errors, trashtrauma [120903-120905] the same.
    public static partial class Fixes
    {
        const int kRtFish = 120900, kRtTrash = 120903;
        static readonly FieldInfo sRtSkewer = typeof(FirePit.Roast).GetField("Skewer", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyRoastTrash()
        {
            if (sRtSkewer != null) Patch(typeof(FirePit.Roast), "Cleanup", Type.EmptyTypes, typeof(RtRoastHook), "EndHook", "EndOrig");
            else AppliedLog().Add("roastfish: FirePit.Roast.Skewer not found, not patched");
            Patch(typeof(BuffTraumatizedByTrash), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(RtTrashHook), "NeatHook", "NeatOrig");
        }

        // the fish behind the filets on a skewer that is about to go; one that went back into an inventory (a cancelled roast) is kept
        static void RtEaten(FirePit.Skewer skewer)
        {
            int slot = kRtFish + (ShortcutOn("roastfish") ? 1 : 0);
            foreach (GameObject o in skewer.Items)
            {
                Fish fish = o as Fish;
                if (fish == null || fish.HasBeenDestroyed || fish.InInventory) continue;
                PatchCounters()[slot]++;
                if (slot != kRtFish) fish.Destroy();
            }
        }

        public class RtRoastHook
        {
            public void EndHook()
            {
                try { if (sRtSkewer.GetValue(this) != null) RtEaten((FirePit.Skewer)sRtSkewer.GetValue(this)); }
                catch (Exception) { PatchCounters()[kRtFish + 2]++; }
                EndOrig();
            }

            public void EndOrig() { } // receives FirePit.Roast.Cleanup
        }

        public class RtTrashHook
        {
            // EA's own way back: at the end it takes Neat away and gives back the trait noted here
            public void NeatHook(BuffManager bm, BuffInstance bi, bool travel)
            {
                BuffTraumatizedByTrash.BuffInstanceTraumatizedByTrash trash = bi as BuffTraumatizedByTrash.BuffInstanceTraumatizedByTrash;
                if (trash == null || bm.Actor == null || !bm.Actor.TraitManager.HasElement(TraitNames.Neat)) { NeatOrig(bm, bi, travel); return; }
                if (!ShortcutOn("trashtrauma")) { PatchCounters()[kRtTrash]++; NeatOrig(bm, bi, travel); return; }
                // travel adds the moodlet again: Neat may be the moodlet's own then, and the trait to give back is already noted
                if (!travel) trash.TraitRemoved = TraitNames.Neat;
                PatchCounters()[kRtTrash + 1]++;
            }

            public void NeatOrig(BuffManager bm, BuffInstance bi, bool travel) { } // receives BuffTraumatizedByTrash.OnAddition
        }
    }
}
