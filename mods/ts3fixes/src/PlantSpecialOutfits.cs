using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // plantspecialoutfits (kPlantSpecialOutfits, ON, docs/7101): turning into a PlantSim or a genie, or being cured, keeps every special outfit
    // (costumes, skating boots, mascot). [verified, decompiled]
    // EA's SetSkinAndHairForAllOutfits gives each outfit the new skin. A special outfit is taken away by its place and put back at the end, but
    // the places noted for the others stay as they were: one name is left, often with the clothes of another outfit, and some outfits are skipped.
    // Fix: the new outfit goes to the place of the old one, as EA does it for all other outfits, so no place moves.
    // Lists that a saved game already has in disorder are not repaired. [120411] would, [120412] fixed, [120413] errors.
    public static partial class Fixes
    {
        const int kPloWould = 120411, kPloErrors = 120413;
        static readonly List<SimDescriptionCore> sPloBusy = new List<SimDescriptionCore>();  // Sims inside EA's method right now; it can yield
        static SimDescriptionCore sPloSim;  // set by EA's "take away", used by its "put back" right after it, with no yield between them
        static int sPloPlace;

        static void ApplyPlantSpecialOutfits()
        {
            if (Patch(typeof(SimDescriptionCore), "AddSpecialOutfit", new Type[] { typeof(SimOutfit), typeof(uint), typeof(bool) }, typeof(PloAddHook), "AddHook", "AddOrig"))
                Patch(typeof(SimDescriptionCore), "RemoveSpecialOutfitAtIndex", new Type[] { typeof(int) }, typeof(PloRemoveHook), "RemoveHook", "RemoveOrig");
        }

        // True = the caller runs EA's method and then calls PloEnd. A pregnant Sim is left to EA: its method reads one list and changes the other.
        static bool PloBegin(SimDescriptionCore d)
        {
            try
            {
                if (d.IsUsingMaternityOutfits || d.GetOutfitCount(OutfitCategories.Special) < 2 || !PcAct("plantspecialoutfits", kPloWould)) return false;
                sPloBusy.Add(d);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPloErrors]++; return false; }
        }

        static void PloEnd(SimDescriptionCore d)
        {
            sPloBusy.Remove(d);
            if (ReferenceEquals(sPloSim, d)) sPloSim = null;
        }

        public class PloRemoveHook
        {
            public void RemoveHook(int index)
            {
                SimDescriptionCore me = (SimDescriptionCore)(object)this;
                if (sPloBusy.Count == 0 || !sPloBusy.Contains(me)) { RemoveOrig(index); return; }
                sPloSim = me;
                sPloPlace = index;
            }
            public void RemoveOrig(int index) { }
        }

        public class PloAddHook
        {
            public int AddHook(SimOutfit outfit, uint key, bool ignoreInvalid)
            {
                SimDescriptionCore me = (SimDescriptionCore)(object)this;
                if (sPloSim == null || !ReferenceEquals(sPloSim, me)) return AddOrig(outfit, key, ignoreInvalid);
                sPloSim = null;
                if (outfit.IsValid)  // else the old outfit stays
                {
                    me.AddOutfit(outfit, OutfitCategories.Special, sPloPlace);
                    me.RemoveOutfit(OutfitCategories.Special, sPloPlace + 1, true);
                }
                return sPloPlace;
            }
            public int AddOrig(SimOutfit outfit, uint key, bool ignoreInvalid) { return 0; }
        }
    }
}
