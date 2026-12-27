using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // outfitidxsync / outfitidxsynchh (tunings kOutfitIdxSync / kOutfitIdxSyncHousehold, off by default; docs/2110). EA bug
    // fix [verified, decompiled]: after CAS opened from an object (Dresser.CreateAnOutfit "Plan Outfit", FairyHouse,
    // ClothingPedestal, Saddle tack, Sim.CustomizeCollarAndCoats) EA re-reads the Sim's outfit info from the game object only
    // when `CurrentOutfitIndex > GetOutfitCount(CurrentOutfitCategory)`. SimDescriptionCore.GetOutfit treats
    // `Count <= index` as no outfit, so the valid range is index < count and the test misses index == count: the case left
    // when the player deletes the worn outfit and it was the last one of its category. The Sim then keeps an index no outfit
    // has until its next outfit change (GetOutfit(cat, CurrentOutfitIndex) is null: SwitchToOutfitWithoutSpin(cat, index)
    // fails, BuffTransformation builds no transform outfit) [inferred from the code paths, not run in game].
    // Fix: all five sites call HudModel.NotifySimChanged(sim) right after EA's test; the hook runs EA's own re-read
    // (Sim.UpdateOutfitInfo) when the index is not below the count and no outfit swap is pending. UpdateOutfitInfo keeps
    // EA's fallback (the old info) when the object's outfit is not one of the Sim's. The visible outfit info is saved Sim
    // data, so household, selected and unknown-scope Sims need outfitidxsynchh. The hook is installed only when one of the
    // switches is on at load.
    //
    // Counters: [10200] re-read changed the info (non-household), [10201] changed (household, outfitidxsynchh),
    // [10202] household Sim left to EA (outfitidxsynchh off), [10203] re-read, info unchanged, [10204] errors,
    // [16116] would-fix (both switches off at run time, EA leaves the index; repro outfitidxsync-forced).
    public static partial class Fixes
    {
        static void ApplyOutfitIdxSync()
        {
            if (!OutfitIdxSyncCore.Install(Instantiator.kOutfitIdxSync, Instantiator.kOutfitIdxSyncHousehold)) return;
            bool ok = Patch(typeof(HudModel), "NotifySimChanged", new Type[] { typeof(ObjectGuid) }, typeof(OisHook), "NotifyHook", "NotifyOrig");
            if (!ok) AppliedLog().Add("outfitidxsync: HudModel.NotifySimChanged not patched");
        }

        public static string OutfitIdxSyncCheck(string what)
        {
            int[] c = PatchCounters();
            return "outfitidxsync " + what + ": hook=" + EpSwapCount(typeof(OisHook)) + "/1 switch=" + (ShortcutOn("outfitidxsync") ? 1 : 0)
                + " hh=" + (ShortcutOn("outfitidxsynchh") ? 1 : 0) + " synced=" + c[10200] + " synchh=" + c[10201] + " hhleft=" + c[10202]
                + " same=" + c[10203] + " would=" + c[16116] + " errors=" + c[10204];
        }

        static void OisAfterCas(ObjectGuid g, bool on, bool onHh)
        {
            Sim sim = g.IsValid ? GameObject.GetObject<Sim>(g) : null;
            if (sim == null || sim.HasBeenDestroyed) return;
            SimDescription d = sim.SimDescription;
            if (d == null) return;
            OutfitCategories cat = sim.CurrentOutfitCategory;
            int index = sim.CurrentOutfitIndex;
            bool hh = IsPlayerSim(sim);
            bool pending = sim.IsOutfitPending();
            int count = d.GetOutfitCount(cat);
            int v = OutfitIdxSyncCore.Decide(on, onHh, hh, pending, index, count);
            if (v == OutfitIdxSyncCore.kHhLeft) { PatchCounters()[10202]++; return; }
            if (v != OutfitIdxSyncCore.kSync)
            {
                // would-fix: the switches off, the same read-only detection still sees the stale index (EA leaves it)
                if (!on && !onHh && OutfitIdxSyncCore.Decide(true, true, hh, pending, index, count) == OutfitIdxSyncCore.kSync) PatchCounters()[16116]++;
                return;
            }
            sim.UpdateOutfitInfo();
            if (sim.CurrentOutfitCategory != cat || sim.CurrentOutfitIndex != index) PatchCounters()[hh ? 10201 : 10200]++;
            else PatchCounters()[10203]++;
        }

        public class OisHook
        {
            public void NotifyHook(ObjectGuid simGuid)
            {
                try { OisAfterCas(simGuid, ShortcutOn("outfitidxsync"), ShortcutOn("outfitidxsynchh")); }
                catch (Exception) { PatchCounters()[10204]++; }
                NotifyOrig(simGuid);
            }
            public void NotifyOrig(ObjectGuid simGuid) { } // receives HudModel.NotifySimChanged's original body
        }
    }
}
