using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // transformbakeonce (tuning kTransformBakeOnce, ON by default, performance; docs/4203).
    //
    // [verified, decompiled Sim] A Sim under a transformation buff (Greenified, Orangified, Purplified, Redified, Yellified,
    // FeelingBlue / FeelingRed, InnerBeauty and others; BuffManager.TransformBuffInst set) bakes its transform outfit
    // (BuffTransformationInstance.GenerateTransformOutfit: a SimBuilder build plus CacheOutfit, and it releases the old
    // Supernatural outfit) in Sim.GetCategoryAndIndexToUse whenever the asked category has an outfit. A clothing spin by reason,
    // Sim.SwitchToOutfitWithSpin(reason), bakes up to three times for one change:
    //   1. its own GetCategoryAndIndexToUse, whose index it throws away;
    //   2. the GetCategoryAndIndexToUse of SwitchToOutfitWithSpin(reason, category, ignoreCurrent, laundry, ignoreTraits);
    //   3. SwitchOutfitHelper.Init(sim, category, index) (the helper that does the spin) bakes the final outfit again.
    // Only bake 3 is the one the spin shows. Bake 1 even runs when the later trait / age / career tests refuse the change, so the
    // worn Supernatural outfit is released and rebaked from a category the Sim never changes into (the docs/502 key hazard).
    // Fix: while a Sim runs one of these two SwitchToOutfitWithSpin overloads, the bake inside its GetCategoryAndIndexToUse is
    // skipped; the helper's Init(sim, category, index) clears the mark first, so bake 3 (and every other caller of
    // GetCategoryAndIndexToUse: SwitchOutfitHelper.Init by reason, outfit swaps, load) is EA's. The category and index EA picks do
    // not depend on the bake. Per Sim, so another Sim's spin is never affected; overrides of GenerateTransformOutfit
    // (FlightOfFelicity, StasisChamber) keep EA's behaviour.
    // Difference from EA: a refused change no longer rebakes the transform outfit (the Sim keeps the one it wears).
    //
    // Counters: [38820] bake skipped (NPC), [38821] bake skipped (household or selected Sim), [38822] errors, [38823] would (a bake
    // that would be skipped ran with the runtime switch off). Check: TransformBakeOnceChecks.cs.
    public static partial class Fixes
    {
        const int kTboNpc = 38820, kTboHh = 38821, kTboErrors = 38822, kTboWould = 38823;
        static readonly Dictionary<ulong, int> sTboSpin = new Dictionary<ulong, int>();  // Sims inside a spin-by-reason, before the helper
        static ulong sTboInCat;     // the Sim whose GetCategoryAndIndexToUse runs inside such a spin (0: none)
        static bool sTboReady;

        static void ApplyTransformBakeOnce()
        {
            if (!ShortcutOn("transformbakeonce")) return;
            bool ok = Patch(typeof(BuffTransformation.BuffTransformationInstance), "GenerateTransformOutfit", new Type[] { typeof(SimOutfit) }, typeof(TboBakeHook), "GtoHook", "GtoOrig")
                && Patch(typeof(Sim), "GetCategoryAndIndexToUse", new Type[] { typeof(Sim.ClothesChangeReason), typeof(OutfitCategories).MakeByRefType(), typeof(int).MakeByRefType() },
                    typeof(TboSimHook), "CatHook", "CatOrig");
            if (!ok) return;
            sTboReady = Patch(typeof(Sim.SwitchOutfitHelper), "Init", new Type[] { typeof(Sim), typeof(OutfitCategories), typeof(int) }, typeof(TboHelperHook), "InitHook", "InitOrig")
                & Patch(typeof(Sim), "SwitchToOutfitWithSpin", new Type[] { typeof(Sim.ClothesChangeReason) }, typeof(TboSimHook), "SpinReasonHook", "SpinReasonOrig")
                & Patch(typeof(Sim), "SwitchToOutfitWithSpin", new Type[] { typeof(Sim.ClothesChangeReason), typeof(OutfitCategories), typeof(bool), typeof(bool), typeof(bool) },
                    typeof(TboSimHook), "SpinFullHook", "SpinFullOrig");
            World.OnWorldQuitEventHandler += delegate { sTboSpin.Clear(); sTboInCat = 0; };
        }

        // Pure (also used by the check): is a bake skipped? Inside a spin-by-reason, before the helper, inside its category pick.
        internal static bool TboSkip(bool ready, bool inSpin, bool inCategoryPick, bool on)
        {
            return ready && inSpin && inCategoryPick && on;
        }

        internal static void TboEnter(Sim s) { int n; sTboSpin.TryGetValue(s.ObjectId.Value, out n); sTboSpin[s.ObjectId.Value] = n + 1; }
        internal static void TboLeave(Sim s)
        {
            int n;
            if (!sTboSpin.TryGetValue(s.ObjectId.Value, out n)) return;
            if (n <= 1) sTboSpin.Remove(s.ObjectId.Value); else sTboSpin[s.ObjectId.Value] = n - 1;
        }

        public class TboSimHook
        {
            public void SpinReasonHook(Sim.ClothesChangeReason reason)
            {
                Sim s = (Sim)(object)this;
                TboEnter(s);
                try { SpinReasonOrig(reason); }
                finally { TboLeave(s); }
            }
            public void SpinReasonOrig(Sim.ClothesChangeReason reason) { } // receives Sim.SwitchToOutfitWithSpin(ClothesChangeReason)'s original header

            public bool SpinFullHook(Sim.ClothesChangeReason reason, OutfitCategories category, bool ignoreCurrentCategory, bool placeLaundryPile, bool ignoreTraitEffects)
            {
                Sim s = (Sim)(object)this;
                TboEnter(s);
                try { return SpinFullOrig(reason, category, ignoreCurrentCategory, placeLaundryPile, ignoreTraitEffects); }
                finally { TboLeave(s); }
            }
            public bool SpinFullOrig(Sim.ClothesChangeReason reason, OutfitCategories category, bool ignoreCurrentCategory, bool placeLaundryPile, bool ignoreTraitEffects) { return false; } // receives the 5-argument overload's original header

            public void CatHook(Sim.ClothesChangeReason reason, ref OutfitCategories category, out int index)
            {
                Sim s = (Sim)(object)this;
                if (!sTboSpin.ContainsKey(s.ObjectId.Value)) { CatOrig(reason, ref category, out index); return; }
                ulong old = sTboInCat;
                sTboInCat = s.ObjectId.Value;
                try { CatOrig(reason, ref category, out index); }
                finally { sTboInCat = old; }
            }
            public void CatOrig(Sim.ClothesChangeReason reason, ref OutfitCategories category, out int index) { index = -1; } // receives Sim.GetCategoryAndIndexToUse's original header
        }

        public class TboHelperHook
        {
            public void InitHook(Sim sim, OutfitCategories category, int index)
            {
                if (sim != null) sTboSpin.Remove(sim.ObjectId.Value);  // the helper's bake (EA's bake 3) is the one the spin shows
                InitOrig(sim, category, index);
            }
            public void InitOrig(Sim sim, OutfitCategories category, int index) { } // receives SwitchOutfitHelper.Init(Sim, OutfitCategories, int)'s original header
        }

        public class TboBakeHook
        {
            public bool GtoHook(SimOutfit currentOutfit)
            {
                if (sTboInCat != 0)
                {
                    int[] c = PatchCounters();
                    try
                    {
                        Sims3.Gameplay.CAS.SimDescription d = ((BuffTransformation.BuffTransformationInstance)(object)this).TargetSim;
                        Sim s = d != null ? d.CreatedSim : null;
                        if (s != null && s.ObjectId.Value == sTboInCat)
                        {
                            if (!TboSkip(sTboReady, true, true, ShortcutOn("transformbakeonce"))) c[kTboWould]++;  // switch off after load: EA bakes
                            else { c[IsPlayerSim(s) ? kTboHh : kTboNpc]++; return false; }     // GetCategoryAndIndexToUse ignores the answer
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kTboErrors]++; }
                }
                return GtoOrig(currentOutfit);
            }
            public bool GtoOrig(SimOutfit currentOutfit) { return false; } // receives BuffTransformationInstance.GenerateTransformOutfit's original header
        }
    }
}
