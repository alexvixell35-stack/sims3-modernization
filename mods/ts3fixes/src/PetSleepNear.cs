using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // petsleepnear (tuning kPetSleepNear, ON by default, restores EA intent; docs/5601).
    //
    // [verified, decompiled PetManager.CheckForChangeOfFavoriteSleepingSpot] after a cat or dog sleeps, EA rolls one of three
    // weighted cases (kCat/kDogFavoriteSleepingSpotWeights, + kFavoriteSleepingSpotWeightNearHighRelSimIfLoyal on case 1 for
    // Loyal pets): 0 = the spot just used becomes the favourite (only an object on the home lot, or a floor spot), 1 = "near a
    // loved Sim's bed": a household Sim with liking > kLikingThresholdToConsiderSleepingNearBed and a bed on the home lot,
    // then ChangeSleepingSpot(obj, thatBed.Position), 2 = no change. ChangeSleepingSpot keeps obj whenever obj != null and
    // drops the position, and the callers pass the object slept on (PetBed, SleepAndNapOnObject's sofa or Sim bed). So
    // case 1 forms its bed spot only after a floor nap; after an object sleep it makes that object the favourite instead,
    // with no home-lot test (a pet bed on a friend's lot or in a park), and the home bed loses its favourite score.
    // [verified] FavoriteSleepingSpotPosition is read by PetSurfacePosture (where a pet lies down) and Sim.cs pet sleep.
    // Fix: case 1 sets the position (ChangeSleepingSpot(null, bedPos)), as its floor-nap path does. The method is
    // re-run here for cats and dogs (the same rolls in EA's order) inside PetFix's existing swap (PfSpotHook; horses keep
    // horsesleepspot's path). All households: an EA bug fix, no teleport or save-format change.
    //
    // Counters: [47210] fixed (case 1 set the bed position for a pet that slept on an object), [47211] would (switch off,
    // EA made the object the favourite in case 1), [47212] errors.
    public static partial class Fixes
    {
        const int kPsnFixed = 47210, kPsnWould = 47211, kPsnErrors = 47212;

        // Pure (also used by the check): the object case 1 passes to ChangeSleepingSpot (null = the bed position is kept).
        internal static bool PsnKeepObject(bool on, bool objectSlept)
        {
            return objectSlept && !on;
        }

        // PfSpotOwn's cat and dog path; an error leaves the call to EA's original (false).
        static bool PsnOwnSafe(PetManager pm, SimDescription owner, IGameObject obj, Vector3 pos)
        {
            try { return PsnOwn(pm, owner, obj, pos); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPsnErrors]++; return false; }
        }

        // PfSpotOwn's cat and dog path: EA's method body with case 1 fixed. true = handled (EA's original is not run).
        static bool PsnOwn(PetManager pm, SimDescription owner, IGameObject obj, Vector3 pos)
        {
            if ((obj != null && pm.FavoriteSleepingSpotObject == obj)
                || (pm.FavoriteSleepingSpotObject == null && pos != Vector3.Invalid && pm.FavoriteSleepingSpotPosition == pos)) return true;
            float[] w = new float[3];
            if (owner.IsCat) PetManager.kCatFavoriteSleepingSpotWeights.CopyTo(w, 0);
            else PetManager.kDogFavoriteSleepingSpotWeights.CopyTo(w, 0);
            if (owner.TraitManager.HasElement(TraitNames.LoyalPet)) w[1] += PetManager.kFavoriteSleepingSpotWeightNearHighRelSimIfLoyal;
            switch (RandomUtil.GetWeightedIndex(w))
            {
                case 0:
                    if (obj == null || obj.LotCurrent == owner.LotHome) pm.ChangeSleepingSpot(obj, pos);
                    break;
                case 1:
                {
                    List<Sim> near = null;
                    foreach (Sim sim in owner.Household.Sims)
                    {
                        Relationship r = Relationship.Get(owner, sim.SimDescription, false);
                        if (r != null && r.LTR.Liking > PetManager.kLikingThresholdToConsiderSleepingNearBed)
                        {
                            IGameObject bed = sim.Bed;
                            if (bed != null && bed.LotCurrent == owner.LotHome) { if (near == null) near = new List<Sim>(); near.Add(sim); }
                        }
                    }
                    if (near == null || near.Count == 0) break;
                    Vector3 bedPos = RandomUtil.GetRandomObjectFromList(near).Bed.Position;
                    bool on = ShortcutOn("petsleepnear");
                    if (PsnKeepObject(on, obj != null)) { pm.ChangeSleepingSpot(obj, bedPos); PatchCounters()[kPsnWould]++; }  // EA
                    else
                    {
                        pm.ChangeSleepingSpot(null, bedPos);  // changed when on: the bed position, not the object slept on
                        if (obj != null) PatchCounters()[kPsnFixed]++;
                    }
                    break;
                }
            }
            return true;
        }

        // PetSleepNearCheck run|result (read-only). Rows: an object sleep keeps the object only with the switch off; a floor
        // nap never passes one. result: one line, also logged.
        public static object PetSleepNearCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "petsleepnear result (switch " + (ShortcutOn("petsleepnear") ? "on" : "off") + "): would " + kPsnWould + "=" + c[kPsnWould]
                    + ", fixed " + kPsnFixed + "=" + c[kPsnFixed] + ", errors " + kPsnErrors + "=" + c[kPsnErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "petsleepnear <run|result>";
            bool on = ShortcutOn("petsleepnear");
            bool rows = PsnKeepObject(false, true) && !PsnKeepObject(true, true) && !PsnKeepObject(false, false) && !PsnKeepObject(true, false);
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "petsleepnear check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; hooks=" + EpSwapCount(typeof(PfSpotHook))
                + "/1 (PetFix's swap); verdict: " + verdict + "; would " + kPsnWould + "=" + c[kPsnWould] + ", fixed " + kPsnFixed + "=" + c[kPsnFixed]
                + ", errors " + kPsnErrors + "=" + c[kPsnErrors];
        }
    }
}
