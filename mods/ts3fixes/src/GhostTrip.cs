using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Three losses around a trip (docs/12718), each ON by default (EA bugs). No tuning change, nothing new in a save.
    // ghosthomecoming: a played ghost who changed age on the trip gets a new body at home. His old body's pocket, with his own gravestone in it, is thrown away while
    //   he has no body, and Urnstone.Dispose then deletes the Sim himself. Here the stone lets go of him first. His real stone comes home in the travelled pocket.
    // foodbeforebite: OccultManager.MergeOccults takes over the kind of Sim but not the favourite food from before, so the cure at home "gives back" the vampire or
    //   mermaid food. Here the food from before comes along.
    // dollstays: an imaginary friend doll in the pocket of a traveller whose owner stays home loses its owner and bond abroad (ImaginaryDoll.ImportContent finds no
    //   owner). Here it goes into the owner's own pocket before the trip, at the step where the game leaves gravestones of pets at home.
    public static partial class Fixes
    {
        const int kGtrGhost = 123590;  // ghosts of the family deleted on the way home (off) / kept (on) / errors
        const int kGtrFood = 123600;   // favourite foods lost (off) / brought home (on) / errors
        const int kGtrDoll = 123610;   // dolls taken away from their owner (off) / left with him (on) / errors
        static readonly FieldInfo sGtrTravel = typeof(GameStates).GetField("sTravelData", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public),
            sGtrAged = sGtrTravel == null ? null : sGtrTravel.FieldType.GetField("mSimDescriptionAgedUpFixUp", kInstAll),
            sGtrOwner = typeof(OccultManager).GetField("mOwnerDescription", kInstAll);

        static void ApplyGhostTrip()
        {
            if (sGtrAged == null) AppliedLog().Add("ghosthomecoming: not found: the list of Sims who changed age in GameStates.sTravelData");
            else Patch(typeof(Urnstone), "Dispose", Type.EmptyTypes, typeof(GtrStoneHook), "DisposeHook", "DisposeOrig");
            if (sGtrOwner == null) AppliedLog().Add("foodbeforebite: not found: OccultManager.mOwnerDescription");
            else Patch(typeof(OccultManager), "MergeOccults", new Type[] { typeof(OccultManager) }, typeof(GtrFoodHook), "MergeHook", "MergeOrig");
            Patch(typeof(GameStates), "LeavePetUrnstonesAtHome", new Type[] { typeof(Household) }, typeof(GtrDollHook), "LeaveHook", "LeaveOrig");
        }

        // Does the homecoming still need this Sim? He is on the game's list of those who get a new body.
        static bool GtrComesHome(SimDescription d)
        {
            object data = sGtrTravel.GetValue(null);
            List<GameStates.SimRefreshData> list = data == null ? null : sGtrAged.GetValue(data) as List<GameStates.SimRefreshData>;
            if (list == null) return false;
            foreach (GameStates.SimRefreshData r in list) if (r != null && r.mInWorldDesc == d) return true;
            return false;
        }

        static void GtrStone(Urnstone u)
        {
            SimDescription d = u.DeadSimsDescription;
            if (d == null || d.CreatedSim != null || !GtrComesHome(d)) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("ghosthomecoming")) { c[kGtrGhost]++; return; }
            u.DeadSimsDescription = null;
            c[kGtrGhost + 1]++;
        }

        // The food that this kind of Sim gets in place of his own; None for every other Sim.
        static FavoriteFoodType GtrKindFood(OccultManager m)
        {
            return m.HasOccultType(OccultTypes.Vampire) ? FavoriteFoodType.VampireFood : m.HasOccultType(OccultTypes.Mermaid) ? FavoriteFoodType.Kelp : FavoriteFoodType.None;
        }

        // After EA's merge the kinds at home are those of the travelled copy. A Sim cured on the trip has no kind any more, and his stored food is an old one.
        static void GtrFood(OccultManager home, OccultManager trip)
        {
            FavoriteFoodType before = trip == null ? FavoriteFoodType.None : trip.PreviousFavoriteFood, kind = GtrKindFood(home);
            SimDescription d = (SimDescription)sGtrOwner.GetValue(home);
            if (before == FavoriteFoodType.None || before == kind || home.PreviousFavoriteFood != FavoriteFoodType.None || kind == FavoriteFoodType.None || d == null || d.FavoriteFood != kind) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("foodbeforebite")) { c[kGtrFood]++; return; }
            home.PreviousFavoriteFood = before;
            c[kGtrFood + 1]++;
        }

        static void GtrDolls(Household h)
        {
            if (h == null || !GameStates.IsTravelling || !GameStates.HasTravelData) return;
            int[] c = PatchCounters();
            foreach (SimDescription d in new List<SimDescription>(h.AllSimDescriptions))
            {
                Sim s = d.CreatedSim;
                if (s == null || s.Inventory == null || !GameStates.IsIdTravelling(d.SimDescriptionId)) continue;
                foreach (ImaginaryDoll doll in s.Inventory.FindAll<ImaginaryDoll>(false))
                {
                    ulong id = doll.GetOwnerSimDescriptionId();
                    SimDescription owner = id == 0 || GameStates.IsIdTravelling(id) ? null : h.FindMember(id);
                    Sim home = owner == null ? null : owner.CreatedSim;
                    if (home == null || home.Inventory == null) continue;
                    if (!ShortcutOn("dollstays")) { c[kGtrDoll]++; continue; }
                    // not TryToMove: its add destroys the thing when the family is not the active one any more at this step
                    if (!home.Inventory.CanAdd(doll) || !s.Inventory.TryToRemove(doll)) continue;
                    if (home.Inventory.TryToAddTemporary(doll)) c[kGtrDoll + 1]++;
                    else s.Inventory.TryToAddTemporary(doll);
                }
            }
        }

        public class GtrStoneHook
        {
            public void DisposeHook()
            {
                if (GameStates.IsTravelling)
                {
                    try { GtrStone((Urnstone)(object)this); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kGtrGhost + 2]++; }
                }
                DisposeOrig();
            }
            public void DisposeOrig() { } // receives Urnstone.Dispose
        }

        public class GtrFoodHook
        {
            public void MergeHook(OccultManager mergedManager)
            {
                MergeOrig(mergedManager);
                try { GtrFood((OccultManager)(object)this, mergedManager); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGtrFood + 2]++; }
            }
            public void MergeOrig(OccultManager mergedManager) { } // receives OccultManager.MergeOccults
        }

        public class GtrDollHook
        {
            public static void LeaveHook(Household household)
            {
                try { GtrDolls(household); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGtrDoll + 2]++; }
                LeaveOrig(household);
            }
            public static void LeaveOrig(Household household) { } // receives GameStates.LeavePetUrnstonesAtHome
        }
    }
}
